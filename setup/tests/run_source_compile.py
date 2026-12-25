#!/usr/bin/env python3
"""Run authored selected-method compile/graft controls with an installed SDK and current player. No Unity or downloads."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "decompiler", "player", "managed", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    dotnet, decompiler, player, managed, work = (getattr(args, n).resolve() for n in ("dotnet", "decompiler", "player", "managed", "work"))
    if work.exists():
        raise RuntimeError("Refusing existing test output: " + str(work))
    work.mkdir(parents=True)
    def version(path):
        return tuple(int(v) for v in path.name.split(".") if v.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    refpack = next((pack / "ref").iterdir())
    references = list(refpack.glob("*.dll"))
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    if runtime.split(".")[0] != pack.name.split(".")[0]:
        raise RuntimeError("SDK reference/runtime major versions differ")
    root = Path(__file__).resolve().parents[2]
    imports = work / "Imports.cs"
    imports.write_text("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic;\n")
    tools = [decompiler, player, sdk / "Roslyn/bincore/Microsoft.CodeAnalysis.dll", sdk / "Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll"]
    tools += [managed / (n + ".dll") for n in ("AsmResolver", "AsmResolver.DotNet", "AsmResolver.PE", "AsmResolver.PE.File")]
    for path in tools:
        shutil.copy2(path, work / ("Lustre.Player.dll" if path == player else path.name))
    def compile_file(name, sources, executable=False):
        output = work / name
        response = work / (name + ".rsp")
        lines = ["-nologo", "-nostdlib", "-langversion:latest", "-nullable:disable", "-target:" + ("exe" if executable else "library"), '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in references + (tools if executable else [])]
        lines += ['"' + str(p) + '"' for p in [imports, *sources]]
        response.write_text("\n".join(lines) + "\n")
        with (work / (name + ".compile.log")).open("w") as log:
            subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT, check=True)
        return output
    fixture = compile_file("Assembly-CSharp.dll", [root / "setup/tests/SourceWorkspaceFixture.cs"])
    runner = compile_file("Lustre.DevTools.dll", [root / "setup/tests/SourceCompileChecks.cs", *sorted((root / "tools/source_workspace").glob("*.cs"))], True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {"tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    with (work / "run.log").open("w") as log:
        subprocess.run([str(dotnet), str(runner), str(fixture), str(work / "cases"), str(refpack)], stdout=log, stderr=subprocess.STDOUT, check=True)
    print((work / "run.log").read_text(), end="")


if __name__ == "__main__":
    main()
