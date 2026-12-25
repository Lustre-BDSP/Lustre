#!/usr/bin/env python3
"""Roadmap item 4: the calculator app and SequenceEditor.Macro.float_Parse work when .NET runs without culture data.

Compiles InvariantCultureChecks.cs and runs it on an edit-layer game DLL (the build's <setup work>/editlayer/check/
Assembly-CSharp.dll, which holds hooks m182 and m183) twice: with DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 and without. Both runs
must pass. --unpatched (the generated Assembly-CSharp.dll before the edit layer, <setup work>/editlayer/generated/gen) is the
control: in invariant mode its two sites must throw CultureNotFoundException.

  python setup/tests/run_invariant_culture.py --dotnet <dotnet> --game <check/Assembly-CSharp.dll> --lib <folder> [--lib ...]
                                              [--unpatched <generated Assembly-CSharp.dll>] --work <new folder>
--lib: where the game DLL's references are (the generated assemblies, a player's Managed/ for UnityEngine).
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--game", type=Path, required=True)
    parser.add_argument("--unpatched", type=Path)
    parser.add_argument("--lib", type=Path, action="append", default=[])
    parser.add_argument("--work", type=Path, required=True)
    args = parser.parse_args()
    dotnet, work = args.dotnet.resolve(), args.work.absolute()
    if work.exists():
        raise SystemExit("Refusing existing output: " + str(work))
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    refs = list(next((pack / "ref").iterdir()).glob("*.dll"))
    work.mkdir(parents=True)
    runner = work / "InvariantCultureChecks.dll"
    response = work / "InvariantCultureChecks.rsp"
    response.write_text("\n".join(["-nologo", "-nostdlib", "-target:exe", '-out:"%s"' % runner]
                                  + ['-r:"%s"' % p for p in refs] + ['"%s"' % Path(__file__).with_name("InvariantCultureChecks.cs")]) + "\n")
    subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], check=True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    libs = [str(p.resolve()) for p in args.lib]
    runs = [("patched, invariant", args.game, "pass", True), ("patched, culture data", args.game, "pass", False)]
    if args.unpatched:
        runs.append(("unpatched, invariant", args.unpatched, "throw", True))
    failed = 0
    for name, game, expect, invariant in runs:
        env = {k: v for k, v in os.environ.items() if k != "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"}
        if invariant:
            env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
        print("== " + name, flush=True)
        failed += subprocess.run([str(dotnet), str(runner), str(game.resolve()), expect, *libs], env=env).returncode != 0
    print("INVARIANT_CULTURE " + ("PASS" if not failed else "FAIL (%d runs)" % failed), flush=True)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
