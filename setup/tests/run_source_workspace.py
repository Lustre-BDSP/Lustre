#!/usr/bin/env python3
"""Compile and run authored source-workspace checks using an installed SDK/decompiler. No download, Unity or game inputs."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "decompiler", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    dotnet, decompiler, work = (p.resolve() for p in (args.dotnet, args.decompiler, args.work))
    if work.exists():
        raise RuntimeError("Refusing existing test output: " + str(work))
    if not dotnet.is_file() or not decompiler.is_file():
        raise FileNotFoundError("Provide the existing SDK and ICSharpCode.Decompiler.dll")
    work.mkdir(parents=True)
    def version(path):
        return tuple(int(v) for v in path.name.split(".") if v.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    references = list(next((pack / "ref").iterdir()).glob("*.dll"))
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    if runtime.split(".")[0] != pack.name.split(".")[0]:
        raise RuntimeError("SDK reference/runtime major versions differ")
    csc = sdk / "Roslyn/bincore/csc.dll"
    root = Path(__file__).resolve().parents[2]
    tests = root / "setup/tests"
    imports = work / "Imports.cs"
    imports.write_text("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic;\n")
    tools = [decompiler, sdk / "Roslyn/bincore/Microsoft.CodeAnalysis.dll", sdk / "Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll"]
    for path in tools:
        shutil.copy2(path, work / path.name)

    def compile_file(name, sources, executable=False):
        output = work / name
        response = work / (name + ".rsp")
        lines = ["-nologo", "-nostdlib", "-langversion:latest", "-nullable:disable",
                 "-target:" + ("exe" if executable else "library"), '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in references + (tools if executable else [])]
        lines += ['"' + str(p) + '"' for p in [imports, *sources]]
        response.write_text("\n".join(lines) + "\n")
        with (work / (name + ".compile.log")).open("w") as log:
            subprocess.run([str(dotnet), str(csc), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT, check=True)
        return output

    fixture = compile_file("AuthoredWorkspace.dll", [tests / "SourceWorkspaceFixture.cs"])
    runner = compile_file("SourceChecks.dll", [tests / "SourceWorkspaceChecks.cs", root / "tools/source_workspace/SourceWorkspace.cs"], True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    with (work / "run.log").open("w") as log:
        subprocess.run([str(dotnet), str(runner), str(fixture), str(work / "workspace"), str(root)], stdout=log, stderr=subprocess.STDOUT, check=True)
    print((work / "run.log").read_text(), end="")


if __name__ == "__main__":
    main()
