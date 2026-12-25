#!/usr/bin/env python3
"""Offline compile/API-boundary controls; no Editor, SDK asset creation or downloads.

Uses the selected Editor's installed compiler/reference assemblies. Runtime controls
use authored API/SDK fixtures, not an actual Wwise invocation. Sources stay read-only.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--unity', type=Path, required=True)
    parser.add_argument('--work', type=Path, required=True)
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[2]
    source = root / 'Assets/Editor/LustreSetup/WwiseSettingsCreator.cs'
    fixture = Path(__file__).with_name('WwiseEditorBoundaryFixture.cs')
    editor = args.unity.resolve().parent
    sdk = editor / 'Data/DotNetSdk'
    dotnet = sdk / ('dotnet.exe' if os.name == 'nt' else 'dotnet')
    cscs = list((sdk / 'sdk').glob('*/Roslyn/bincore/csc.dll'))
    packs = list((sdk / 'packs/Microsoft.NETCore.App.Ref').glob('*/ref/net10.0'))
    if len(cscs) != 1 or len(packs) != 1:
        raise ValueError('Select the project Editor with one installed compiler and net10.0 reference pack')
    work = args.work.absolute()
    if work.exists() or work.resolve().is_relative_to(root / 'Assets'):
        raise ValueError('Select a new owned work directory outside Assets')
    if any(p.is_symlink() for p in [work, *work.parents]):
        raise ValueError('Work directory cannot traverse symlinks')
    work.mkdir(parents=True)
    sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    original = {str(p): sha(p) for p in (source, fixture, Path(__file__), dotnet, cscs[0])}
    helper = work / source.name
    test = work / fixture.name
    shutil.copy2(source, helper)
    shutil.copy2(fixture, test)
    refs = sorted(packs[0].glob('*.dll'))
    records = []

    def compile(name, inputs, references, defines=(), executable=False, destination=work):
        output = destination / (name + '.dll')
        response = destination / (name + '.rsp')
        flags = ['/nologo', '/nostdlib+', '/langversion:9', '/nowarn:0649',
                 '/target:' + ('exe' if executable else 'library'), '/out:' + str(output)]
        flags += ['/reference:' + str(p) for p in [*refs, *references]]
        if defines:
            flags += ['/define:' + ','.join(defines)]
        flags += [str(p) for p in inputs]
        response.write_text('\n'.join('"' + arg + '"' for arg in flags) + '\n')
        log = destination / (name + '.compile.log')
        with log.open('x') as stream:
            subprocess.run([str(dotnet), str(cscs[0]), '/noconfig', '@' + str(response)], stdout=stream, stderr=subprocess.STDOUT, check=True, timeout=90)
        records.append({'Kind': 'Compile', 'Output': str(output), 'Sha256': sha(output), 'ResponseSha256': sha(response)})
        return output

    managed = editor / 'Data/Managed'
    actual = [managed / 'UnityEngine.dll', managed / 'UnityEditor.dll', *sorted((managed / 'UnityEngine').glob('*.dll'))]
    original.update({str(p): sha(p) for p in [*refs, *actual]})
    compile('ActualEditorApi', [helper], actual)
    engine = compile('Authored.Engine', [test], [], ['ENGINE_FIXTURE'])
    api = compile('Lustre.Setup.Editor', [helper], [engine])
    app = compile('Controls', [test], [engine, api], ['CONTROLS'], executable=True)
    cases = {'fresh': (), 'sdk-created': (), 'missing-sdk': None,
             'wrong-request': (), 'foreign-file': (), 'bad-names': ('BAD_NAMES',),
             'missing-list': ('MISSING_LIST',), 'bad-platform': ('BAD_PLATFORM',), 'null-list': ('NULL_LIST',)}
    for name, symbols in cases.items():
        case = work / name
        case.mkdir()
        for path in (engine, api, app):
            shutil.copy2(path, case / path.name)
        if symbols is not None:
            compile('AkWwise', [test], [engine], ['SDK_FIXTURE', *symbols], destination=case)
        (case / 'Controls.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'tfm': 'net10.0', 'framework': {'name': 'Microsoft.NETCore.App', 'version': packs[0].parents[1].name}}}))
        project = case / 'project'
        project.mkdir()
        with (case / 'run.log').open('x') as log:
            subprocess.run([str(dotnet), str(case / app.name), name], cwd=project,
                           stdout=log, stderr=subprocess.STDOUT, check=True, timeout=30)
        records.append({'Kind': 'AuthoredRuntimeControl', 'Case': name, 'Exit': 0, 'LogSha256': sha(case / 'run.log')})
    if {p: sha(Path(p)) for p in original} != original:
        raise ValueError('Original source changed during validation')
    proof = {'Status': 'WWISE_EDITOR_DEPENDENCY_BOUNDARY_CHECKS_PASS', 'Inputs': original,
             'ActualEditorApiCompileWithoutAkWwise': True, 'AuthoredRuntimeControls': len(cases),
             'Records': records, 'ActualWwiseAssetCreationVerified': False, 'UnityStarted': False}
    (work / 'proof.json').write_text(json.dumps(proof, indent=2) + '\n')
    print(proof['Status'], 'authored_controls=' + str(len(cases)))


if __name__ == '__main__':
    main()
