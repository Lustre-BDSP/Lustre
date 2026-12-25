#!/usr/bin/env python3
"""Compile Graft/Modules.cs and PatchFieldType.cs with GraftModulesChecks.cs and local AsmResolver, and check that a module's
references resolve from its own folder (and added search directories) only, never from the machine (a GAC), and that field_type
tells a referenced value type from a class through the folders given for it, or stops. No Unity or game inputs.

  python3 setup/tests/run_graft_modules.py --dotnet <Unity's DotNetSdk/dotnet> --asmresolver <Assets/Plugins/Cpp2IL> --work <new dir>
          [--mono <a Mono prefix's lib/mono, e.g. the Unity editor's MonoBleedingEdge/lib/mono>]
"""
import argparse
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("dotnet", "asmresolver", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--mono", type=Path, help="also show what a .NET Framework resolver with this GAC would resolve")
    args = parser.parse_args()
    dotnet, libraries, work = (p.resolve() for p in (args.dotnet, args.asmresolver, args.work))
    dependencies = [libraries / n for n in ("AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll")]
    if not dotnet.is_file() or any(not p.is_file() for p in dependencies):
        raise FileNotFoundError("Need an installed SDK and all four local AsmResolver DLLs")
    if work.exists():
        raise RuntimeError("Refusing existing fixture output: " + str(work))
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    refs = list(next((pack / "ref").iterdir()).glob("*.dll"))
    app, elsewhere, bin_ = work / "app", work / "elsewhere", work / "bin"
    for d in (app, elsewhere, bin_):
        d.mkdir(parents=True)

    def compile_file(output, sources, extra=(), executable=False):
        response = output.with_suffix(".rsp")
        lines = ["-nologo", "-nostdlib", "-nullable:enable", "-langversion:latest", "-target:" + ("exe" if executable else "library"),
                 '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in refs + list(extra)]
        lines += ['"' + str(p) + '"' for p in sources]
        response.write_text("\n".join(lines) + "\n")
        with output.with_suffix(".compile.log").open("w") as log:
            subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT,
                           check=True)
        return output

    (work / "Dep.cs").write_text("namespace Dep { public class Thing { } public struct Value { } }\n")
    (work / "App.cs").write_text("namespace App { public class User : Dep.Thing { public Dep.Value V; } }\n")
    dep = compile_file(elsewhere / "Dep.dll", [work / "Dep.cs"])
    compile_file(app / "App.dll", [work / "App.cs"], [dep])
    graft = ROOT / "Assets/Scripts/_Ours/Player/Graft"
    runner = compile_file(bin_ / "GraftModulesChecks.dll", [graft / "Modules.cs", graft / "PatchFieldType.cs",
                                                            Path(__file__).with_name("GraftModulesChecks.cs")], dependencies, True)
    for d in dependencies:
        (bin_ / d.name).write_bytes(d.read_bytes())
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    cmd = [str(dotnet), str(runner), str(app), str(elsewhere)] + ([str(args.mono.resolve())] if args.mono else [])
    result = subprocess.run(cmd, capture_output=True, text=True)
    print(result.stdout + result.stderr, end="")
    raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
