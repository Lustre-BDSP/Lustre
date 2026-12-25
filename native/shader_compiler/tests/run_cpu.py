#!/usr/bin/env python3
"""Run the 39 GlslCompiler.cs checks against a built native compiler library, using an installed .NET 10 SDK."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time

HERE = Path(__file__).resolve().parent
DEFAULT_ADAPTER = HERE.parents[2] / 'setup/runtime_shader_sources/compiler/GlslCompiler.cs'

def need(ok, why):
    if not ok:
        raise ValueError(why)

def sha(path):
    digest = hashlib.sha256()           # (incremental: hashlib.file_digest needs Python 3.11)
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(1 << 20), b''):
            digest.update(block)
    return digest.hexdigest()

def save(path, value):
    with Path(path).open('x', encoding='utf-8') as stream:
        json.dump(value, stream, sort_keys=True, indent=2, allow_nan=False)
        stream.write('\n')

def response_text(arguments):
    # Csc response files need their own quoting even though subprocess uses argv.
    need(all(not any(x in value for x in ('\n', '\r', '\0', '"')) for value in arguments),
         'response-file arguments contain unsupported control/quote characters')
    return ''.join('"'+value+'"\n' for value in arguments)

def installed_versions(folder, minimum_major=0, exact_major=None):
    rows = []
    if folder.is_dir():
        for path in folder.iterdir():
            match = re.fullmatch(r'(\d+)\.(\d+)\.(\d+)', path.name)
            if match and path.is_dir():
                version = tuple(map(int, match.groups()))
                if version[0] >= minimum_major and (exact_major is None or version[0] == exact_major):
                    rows.append((version, path))
    need(rows, 'required installed stable SDK/reference/runtime version missing: '+str(folder))
    return max(rows)[1]

def check(plugin, sdk_root, work, adapter=None, netstandard_ref=None, spirv_val=None):
    plugin, sdk_root = Path(plugin).resolve(), Path(sdk_root).resolve()
    adapter = Path(adapter or DEFAULT_ADAPTER).resolve()
    work = Path(work).absolute()
    need(plugin.is_file() and adapter.is_file(), 'existing plugin and adapter source required')
    need(not work.exists() and not work.is_symlink(), 'work directory already exists; choose a new path')
    need(HERE.parent not in work.resolve().parents and
         not any(x.casefold() == 'assets' for x in work.parts), 'work directory must be outside this folder and any Unity Assets folder')
    need(not any(p.is_symlink() for p in (work, *work.parents)), 'output symlink ancestry refused')
    sdk = installed_versions(sdk_root/'sdk', minimum_major=10)
    framework = installed_versions(sdk_root/'packs/Microsoft.NETCore.App.Ref', exact_major=10)/'ref/net10.0'
    runtime = installed_versions(sdk_root/'shared/Microsoft.NETCore.App', exact_major=10)
    dotnet = sdk_root/('dotnet.exe' if os.name == 'nt' else 'dotnet')
    csc = sdk/'Roslyn/bincore/csc.dll'
    if netstandard_ref is None:
        candidates = [sdk_root/'packs/NETStandard.Library.Ref/2.1.0/ref/netstandard2.1',
                      Path.home()/'.nuget/packages/netstandard.library.ref/2.1.0/ref/netstandard2.1']
        netstandard_ref = next((p for p in candidates if p.is_dir()), candidates[0])
    netstandard_ref = Path(netstandard_ref).resolve()
    refs, host_refs = sorted(netstandard_ref.glob('*.dll')), sorted(framework.glob('*.dll'))
    need(dotnet.is_file() and csc.is_file() and refs and host_refs,
         'SDK, netstandard2.1 and net10 reference assemblies not found')
    need((netstandard_ref/'netstandard.dll').is_file(), 'netstandard2.1 reference directory required')
    fixtures = [HERE/'Program.cs', HERE/'AssemblyInfo.cs']
    need(all(p.is_file() for p in fixtures), 'test sources missing')
    validator = Path(spirv_val).resolve() if spirv_val else None
    need(validator is None or validator.is_file(), 'explicit installed spirv-val required')
    paths = [plugin, adapter, Path(__file__).resolve(), *fixtures, dotnet, csc,
             *refs, *host_refs, runtime/'Microsoft.NETCore.App.deps.json']
    if validator:
        paths.append(validator)
    inputs = {str(p): sha(p) for p in paths}
    work.mkdir(parents=True)
    copies = work/'source'
    copies.mkdir()
    for source in [adapter, *fixtures]:
        shutil.copy2(source, copies/source.name)
    materialized = {str(p): sha(p) for p in copies.iterdir()}
    env = {k:v for k,v in os.environ.items() if k not in
           ('LD_PRELOAD', 'LD_LIBRARY_PATH', 'DOTNET_STARTUP_HOOKS', 'DOTNET_ADDITIONAL_DEPS',
            'DOTNET_SHARED_STORE', 'DOTNET_HOST_PATH', 'MONO_PATH')}
    env.update(DOTNET_ROOT=str(sdk_root), DOTNET_PROCESSOR_COUNT='2', DOTNET_MULTILEVEL_LOOKUP='0',
               DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DO_NOT_TRACK='1')
    commands = []
    started = time.monotonic()
    def run(label, args):
        with (work/(label+'.stdout')).open('x') as log:
            result = subprocess.run(list(map(str, args)), cwd=work, env=env,
                                    stdout=log, stderr=subprocess.STDOUT, timeout=120)
        commands.append(dict(Argv=list(map(str, args)), ExitCode=result.returncode))
        need(result.returncode == 0, label+' failed; see '+str(work/(label+'.stdout')))
    try:
        compiled_adapter = work/'Lustre.GlslCompiler.dll'
        adapter_rsp = work/'adapter.rsp'
        common = ['/nologo', '/langversion:9', '/nullable:disable', '/nostdlib+', '/deterministic+', '/optimize+']
        adapter_rsp.write_text(response_text([*common, '/target:library', '/unsafe+', '/out:'+str(compiled_adapter),
                                        *['/r:'+str(p) for p in refs], str(copies/adapter.name),
                                        str(copies/'AssemblyInfo.cs')]), encoding='utf-8')
        run('compile-adapter', [dotnet, csc, '@'+str(adapter_rsp)])
        host = work/'InteropTests.dll'
        host_rsp = work/'host.rsp'
        host_rsp.write_text(response_text([*common, '/target:exe', '/out:'+str(host), '/r:'+str(compiled_adapter),
                                     *['/r:'+str(p) for p in host_refs], str(copies/'Program.cs')]), encoding='utf-8')
        run('compile-fixture', [dotnet, csc, '@'+str(host_rsp)])
        save(work/'InteropTests.runtimeconfig.json', {'runtimeOptions':{'tfm':'net10.0',
             'framework':{'name':'Microsoft.NETCore.App', 'version':runtime.name}}})
        emitted = work/'emitted'
        run('cpu39', [dotnet, host, plugin, emitted])
        actual = json.loads((work/'cpu39.stdout').read_text())
        need(actual['Status'] == 'AUTHORED_GLSL_COMPILER_ADAPTER_CPU39_PASS_NOT_PLAYER' and
             len(actual['Checks']) == 39 and actual['TargetFramework'] == '.NETStandard,Version=v2.1',
             'unexpected test status, check count or target framework')
        modules = {}
        for stage, key in [('vertex', 'VertexSha256'), ('fragment', 'FragmentSha256')]:
            need(sha(emitted/(stage+'.spv')) == actual[key], 'emitted module identity')
            if validator:
                run('validate-'+stage, [validator, '--target-env', 'vulkan1.1', emitted/(stage+'.spv')])
            modules[stage] = dict(GlslSha256=sha(emitted/(stage+'.glsl')), SpirvSha256=actual[key])
        need(all(sha(p) == value for p,value in {**inputs, **materialized}.items()), 'input bytes changed')
        result = dict(Status='CPU39_PASS',
                     Inputs=inputs, MaterializedSources=materialized, PluginPath=str(plugin),
                     PluginSha256=inputs[str(plugin)], AdapterSourcePath=str(adapter),
                     AdapterSourceSha256=inputs[str(adapter)], AdapterSha256=sha(compiled_adapter),
                     Profile=actual['Profile'], FixtureResult=actual, Modules=modules,
                     SpirvValidated=validator is not None, SdkVersion=sdk.name, RuntimeVersion=runtime.name,
                     FrameworkReferences=str(framework), NetstandardReferences=str(netstandard_ref),
                     Commands=commands, Seconds=time.monotonic()-started,
                     OutputHashes={p.relative_to(work).as_posix():sha(p) for p in work.rglob('*') if p.is_file()})
        save(work/'result.json', result)
        return result
    except BaseException as error:
        save(work/'failure.json', dict(Status='FAILED', Error=repr(error),
                                     Inputs=inputs, Commands=commands))
        raise

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('plugin', 'sdk-root', 'work'):
        parser.add_argument('--'+name, type=Path, required=True)
    parser.add_argument('--adapter', type=Path, help='adapter source (default: setup/runtime_shader_sources/compiler/GlslCompiler.cs)')
    parser.add_argument('--netstandard-ref', type=Path, help='netstandard2.1 reference assembly directory')
    parser.add_argument('--spirv-val', type=Path, help='spirv-val executable; validates the emitted modules')
    args = parser.parse_args()
    try:
        result = check(args.plugin, args.sdk_root, args.work, args.adapter, args.netstandard_ref, args.spirv_val)
        print('compiler checks: PASS (39 checks)', result['PluginSha256'])
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print('compiler checks: FAIL: '+str(error), file=sys.stderr)
        raise SystemExit(1)
