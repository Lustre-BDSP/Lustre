#!/usr/bin/env python3
"""The assemblies a phone's player builds the game's code against: the desktop player's Managed folder without the code, all but our
stand-ins for the Switch's types (References.cs).

  python -I setup/lib/references.py <Managed folder of the Linux product player> <output folder>

Needs the .NET SDK of the setup and the AsmResolver assemblies the setup stage generator installed."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup" / "stages"))
sys.path.insert(0, str(ROOT / "setup" / "lib"))


from tween_inputs import reject_legacy_tween_inputs


def make(managed, output):
    inputs, into = Path(managed).resolve(), Path(output).resolve()
    if into == inputs or into in inputs.parents:                 # (the output folder is emptied first)
        sys.exit("references: the output folder %s holds the assemblies that are read" % into)
    try:
        reject_legacy_tween_inputs(inputs)
    except ValueError as error:
        sys.exit(f"references: {error}")
    import generator  # noqa: E402  (find_dotnet)
    found = generator.find_dotnet()
    if not found:
        sys.exit("references: no .NET SDK")
    dotnet, libraries = Path(found).resolve(), ROOT / "Assets/Plugins/Cpp2IL"
    needs = [libraries / n for n in ("AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll")]
    if not all(p.is_file() for p in needs):
        sys.exit("references: no AsmResolver in %s: run the setup stage generator" % libraries)
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    newest = lambda folder: max((dotnet.parent / folder).iterdir(), key=version)
    sdk, pack, runtime = newest("sdk"), newest("packs/Microsoft.NETCore.App.Ref"), newest("shared/Microsoft.NETCore.App")
    shutil.rmtree(output, ignore_errors=True)
    with tempfile.TemporaryDirectory() as temp:
        program = Path(temp) / "References.dll"
        lines = ["-nologo", "-nostdlib", "-optimize", "-target:exe", "-langversion:latest", '-out:"%s"' % program]
        lines += ['-r:"%s"' % p for p in list(next((pack / "ref").iterdir()).glob("*.dll")) + needs] + ['"%s"' % Path(__file__).with_name("References.cs")]
        (Path(temp) / "compile.rsp").write_text("\n".join(lines) + "\n")
        subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(Path(temp) / "compile.rsp")], check=True, stdin=subprocess.DEVNULL)
        for p in needs:
            shutil.copy2(p, temp)
        program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "tfm": "net" + runtime.name.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime.name}}}) + "\n")
        subprocess.run([str(dotnet), str(program), str(managed), str(output)], check=True, stdin=subprocess.DEVNULL)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    make(os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2]))
