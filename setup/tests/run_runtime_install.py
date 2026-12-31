#!/usr/bin/env python3
"""Check actual compiled owned install/cache code with authored DLLs; no Unity process, game dump, packages or network."""
import argparse
import json
from pathlib import Path
import subprocess


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "player", "managed", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--registry-assembly", type=Path)
    parser.add_argument("--registry-managed", type=Path)
    parser.add_argument("--windows-player", type=Path, help="also check a compiled Windows-define Lustre.Player.dll without running Windows APIs")
    args = parser.parse_args()
    dotnet, player, managed, work = (p.resolve() for p in (args.dotnet, args.player, args.managed, args.work))
    if work.exists():
        raise RuntimeError("Refusing existing test output: " + str(work))
    for path in (dotnet, player, managed):
        if not path.exists():
            raise FileNotFoundError(path)
    work.mkdir(parents=True)
    def versions(path):
        return tuple(int(v) for v in path.name.split(".") if v.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=versions)
    reference_pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=versions)
    references = list(next((reference_pack / "ref").iterdir()).glob("*.dll"))
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=versions).name
    if reference_pack.name.split(".")[0] != runtime.split(".")[0]:
        raise RuntimeError("SDK reference/runtime major versions differ")
    sources = Path(__file__).resolve().parent
    csc = sdk / "Roslyn/bincore/csc.dll"

    def compile_file(name, source, extra=(), executable=False):
        output, response = work / name, work / (name + ".rsp")
        lines = ["-nologo", "-nostdlib", "-langversion:latest", "-nullable:enable",
                 "-target:" + ("exe" if executable else "library"), '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in references + list(extra)]
        if executable:
            imports = work / "Imports.cs"
            imports.write_text("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic;\n")
            lines.append('"' + str(imports) + '"')
        lines.append('"' + str(source) + '"')
        response.write_text("\n".join(lines) + "\n")
        with (work / (name + ".compile.log")).open("w") as log:
            subprocess.run([str(dotnet), str(csc), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT, check=True)
        return output

    payload = compile_file("Assembly-CSharp.dll", sources / "RuntimeCallbacksFixture.cs", extra=[
        managed / "UnityEngine.CoreModule.dll", managed / "UnityEngine.ScriptingModule.dll"])
    stand_ins = compile_file("UnityEngine.CoreModule.dll", sources / "UnityStandIns.cs")
    runner = compile_file("InstallChecks.dll", sources / "RuntimeInstallChecks.cs", executable=True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0",
        "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    extra = []
    if args.registry_assembly or args.registry_managed:
        if not (args.registry_assembly and args.registry_managed):
            parser.error("--registry-assembly and --registry-managed must be used together")
        extra = [str(args.registry_assembly.resolve()), str(args.registry_managed.resolve())]
    with (work / "run.log").open("w") as log:
        run = subprocess.run([str(dotnet), str(runner), str(player), str(managed), str(payload), str(work / "cases"), str(stand_ins)] + extra,
                             stdout=log, stderr=subprocess.STDOUT)
    print((work / "run.log").read_text(), end="")      # (every check's line, failed ones too)
    if run.returncode != 0:
        raise RuntimeError("runtime install checks failed (exit %d): see the FAIL lines above" % run.returncode)
    if args.windows_player:
        windows = compile_file("WindowsChecks.dll", sources / "WindowsPlayerBoundaryChecks.cs", executable=True)
        windows.with_suffix(".runtimeconfig.json").write_bytes(runner.with_suffix(".runtimeconfig.json").read_bytes())
        with (work / "windows.log").open("w") as log:
            subprocess.run([str(dotnet), str(windows), str(args.windows_player.resolve()), str(managed)],
                           stdout=log, stderr=subprocess.STDOUT, check=True)
        print((work / "windows.log").read_text(), end="")


if __name__ == "__main__":
    main()
