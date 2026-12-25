#!/usr/bin/env python3
"""check_game_code_compiles.py <player folder> [--dotnet <dotnet>]: the runtime accepts every method of the player's game assembly.

A method the generator got wrong is only noticed when the game calls it: it throws InvalidProgramException there and then (a Rare
Candy used from the Bag, 2026-12-23). This compiles them all. The player is one that has done its first start (its Managed folder
holds Assembly-CSharp.dll). Run it after every refresh of the generated code or the edit layer.

The runtime has to be the player's, .NET 10: a newer one refuses more (.NET 11: PlayerWork.CustomLoadOperation, which works). The
default is the .NET of the Unity editor this checkout names, else the installed one. Exit 1 = a method outside KNOWN, a KNOWN one
that compiles now (take it out), a type that does not load, or no .NET 10."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
# never called on a computer: the infrared camera of the Joy-Con and Nintendo's online libraries
KNOWN = {
    "nn.irsensor.HandAnalysis::GetSilhouetteState",
    "NexPlugin.Detail+DataStore::DataStore_RatingInfoResult",
    "NexPlugin.Detail+DataStore::DataStore_RatingInfoWithLogResult",
    "NexPlugin.Detail+Utility+UniqueIdInfoInt::ExchangePtrToStruct",
}


def editor_dotnet():
    version = re.search(r"m_EditorVersion: (\S+)", (ROOT / "ProjectSettings/ProjectVersion.txt").read_text())[1]
    path = Path.home() / "Unity/Hub/Editor" / version / "Editor/Data/DotNetSdk/dotnet"
    return str(path) if path.is_file() else "dotnet"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("player", type=Path)
    parser.add_argument("--dotnet", default=None)
    args = parser.parse_args()
    dotnet = args.dotnet or editor_dotnet()
    # Linux players have Managed in Lustre_Data, Windows ones beside Lustre.exe (PcGameAssembly.ManagedDir)
    managed = next((m for m in (args.player / "Lustre_Data/Managed", args.player / "Managed") if (m / "Assembly-CSharp.dll").is_file()), None)
    if managed is None:
        sys.exit("%s has no game assembly: this player has not done its first start" % args.player)
    sdk = subprocess.run([dotnet, "--list-sdks"], capture_output=True, text=True, check=True).stdout.splitlines()[-1]
    version, folder = re.match(r"(\S+) \[(.+)\]", sdk).groups()
    shared = subprocess.run([dotnet, "--list-runtimes"], capture_output=True, text=True, check=True).stdout
    runtimes = re.findall(r"^Microsoft\.NETCore\.App (10\.\S+) \[(.+)\]", shared, re.M)
    if not runtimes:
        sys.exit("%s has no .NET 10 runtime, the player's: another one refuses other methods. Name one that has it with --dotnet" % dotnet)
    runtime, base = runtimes[-1]
    with tempfile.TemporaryDirectory() as temp:
        program = Path(temp) / "check.dll"
        references = [f for f in (Path(base) / runtime).glob("*.dll") if f.name.startswith(("System.", "Microsoft.", "netstandard", "mscorlib"))
                      and ".Native" not in f.name]
        subprocess.run([dotnet, str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "-nologo", "-noconfig", "-nostdlib", "-nowarn:1701",
                        "-out:" + str(program)] + ["-r:" + str(f) for f in references] + [str(ROOT / "tools/tests/GameCodeCompiles.cs")], check=True)
        program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}, "rollForward": "LatestPatch"}}))
        run = subprocess.run([dotnet, str(program), str(managed / "Assembly-CSharp.dll"), str(managed)], capture_output=True, text=True)
    lines = [line.split("\t") for line in run.stdout.splitlines() if "\t" in line]
    done = [line[1] for line in lines if line[0] == "DONE"]
    if not done:
        sys.exit("the check did not finish: exit %s %s" % (run.returncode, run.stderr[-800:]))
    missing = [line[1] for line in lines if line[0] == "NOT LOADED"]
    refused = {line[1]: line[0] for line in lines if line[0] not in ("DONE", "NOT LOADED")}
    print(done[0])
    for reason in missing:
        print("type not loaded: " + reason)
    for name in sorted(set(refused) - KNOWN):
        print("%s %s" % (refused[name], name))
    for name in sorted(KNOWN - set(refused)):
        print("compiles now, take it out of KNOWN: " + name)
    sys.exit(1 if set(refused) != KNOWN or run.returncode else 0)


if __name__ == "__main__":
    main()
