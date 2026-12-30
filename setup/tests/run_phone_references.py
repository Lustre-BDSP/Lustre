#!/usr/bin/env python3
"""Compile the step that points the game's code at the defining assemblies for a phone, with an authored control; no Unity or game inputs."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "asmresolver", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    dotnet, libraries, work = (p.resolve() for p in (args.dotnet, args.asmresolver, args.work))
    dependencies = [libraries / name for name in ("AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll")]
    if not dotnet.is_file() or any(not p.is_file() for p in dependencies):
        raise FileNotFoundError("Need installed SDK and all four local AsmResolver DLLs")
    work.mkdir(parents=True)        # (an existing folder is refused)
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version)
    graft = ROOT / "Assets/Scripts/_Ours/Player/Graft"
    sources = [graft / "PhoneReferences.cs", graft / "Modules.cs", Path(__file__).with_name("PhoneReferencesChecks.cs")]
    runner = work / "PhoneReferencesChecks.dll"
    lines = ["-nologo", "-nostdlib", "-optimize", "-target:exe", "-langversion:latest", "-nullable:annotations", "-nowarn:CS8632", '-out:"%s"' % runner]
    lines += ['-r:"%s"' % p for p in list(next((pack / "ref").iterdir()).glob("*.dll")) + dependencies] + ['"%s"' % p for p in sources]
    (work / "compile.rsp").write_text("\n".join(lines) + "\n")
    subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(work / "compile.rsp")], check=True)
    managed = work / "managed"
    managed.mkdir()
    for library in list(runtime.glob("*.dll")) + dependencies:
        shutil.copy2(library, managed / library.name)
    for dependency in dependencies:
        shutil.copy2(dependency, work / dependency.name)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.name.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime.name}}}) + "\n")
    subprocess.run([str(dotnet), str(runner), str(work), str(managed)], check=True)


if __name__ == "__main__":
    main()
