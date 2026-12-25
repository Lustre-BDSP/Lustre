#!/usr/bin/env python3
"""Setup stage `editlayer` (run by `build` after the player step): the edit layer's bundle for a built desktop player.

Everything happens inside the built player: its developer command --build-editlayer (Lustre.DevTools, EditLayerBuild.cs)
generates the game's code from the developer's own dump, takes the edits, compiles and validates the patch assembly and
writes the bundle into that player (StreamingAssets/Lustre/editlayer + Managed/'s facades). This stage only starts it.
tools/editlayer/README.md.

  python -I setup/stages/editlayer.py [--player <Builds/linux64_...>]

Setup config: `dump` (the developer's own ExeFS + RomFS). The edit layer's ported changes are committed in tools/editlayer/ported:
the build reads no uDPR or game source. Desktop (CoreCLR) players only.
"""
import argparse
import glob
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "lib"))
sys.path.insert(0, HERE)
import paths  # noqa: E402
import targets  # noqa: E402
import generator  # noqa: E402  (find_dotnet)

TARGET = (paths.CFG.get("build_target") or "win64").lower()
targets.need(TARGET, ("win64", "linux64"), "editlayer")
PLAYER = targets.PROGRAM[TARGET]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--player", help="the built player folder (default: the newest Builds/<target>_*)")
    a = ap.parse_args()
    exe = PLAYER
    if a.player:
        player = os.path.abspath(a.player)
        # The folder's own player, whatever build_target says; the configured one when it holds both or neither.
        present = [n for n in ("Lustre.x86_64", "Lustre.exe") if os.path.isfile(os.path.join(player, n))]
        if len(present) == 1:
            exe = present[0]
    else:
        found = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", TARGET + "_*", PLAYER)), key=os.path.getmtime)
        if not found:
            sys.exit("editlayer: no player under Builds - run the build stage first")
        player = os.path.dirname(found[-1])
    if not paths.DUMP:
        sys.exit("editlayer: the setup config has no dump (the developer's own ExeFS + RomFS)")
    dotnet = generator.find_dotnet()
    packs = sorted(glob.glob(os.path.join(os.path.dirname(dotnet), "packs", "Microsoft.NETCore.App.Ref", "*", "ref", "net*"))) if dotnet else []
    if not packs:
        sys.exit("editlayer: no .NET reference pack (the Unity editor's Data/DotNetSdk) - the patch assembly compiles against it")
    work = paths.work("editlayer")
    os.makedirs(work, exist_ok=True)
    log = os.path.join(work, "player.log")
    cmd = [os.path.join(player, exe), "-batchmode", "-nographics", "-logFile", log, "--build-editlayer", "--project", paths.PROJECT,
           "--dump", paths.DUMP, "--work", work, "--refpack", packs[-1]]
    print(">> " + " ".join(cmd), flush=True)
    r = subprocess.run(cmd, stdin=subprocess.DEVNULL)
    if r.returncode:
        sys.exit("editlayer: the player's --build-editlayer failed (exit %d) - %s" % (r.returncode, log))
    return 0


if __name__ == "__main__":
    sys.exit(main())
