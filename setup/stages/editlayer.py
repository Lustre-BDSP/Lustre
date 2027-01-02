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
import filecmp
import glob
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "lib"))
sys.path.insert(0, HERE)
import paths  # noqa: E402
import targets  # noqa: E402
import generator  # noqa: E402  (find_dotnet)
import tween_route  # noqa: E402

TARGET = (paths.CFG.get("build_target") or "win64").lower()
targets.need(TARGET, ("win64", "linux64"), "editlayer")
PLAYER = targets.PROGRAM[TARGET]


def tween_option(player):
    """What the player's command is told of the DOTween: nothing with Pro. The player has to be built with the one this project has."""
    try:
        route = tween_route.of_project(paths.PROJECT)
        tween_route.same(tween_route.of_player(targets.managed(player) or player), route, "%s and %s" % (player, paths.PROJECT))
    except ValueError as error:
        sys.exit("editlayer: %s" % error)
    return ["--dotween", "free"] if route == tween_route.FREE else []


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
           "--dump", paths.DUMP, "--work", work, "--refpack", packs[-1], *tween_option(player)]
    print(">> " + " ".join(cmd), flush=True)
    if os.name == "nt" and exe == "Lustre.exe":
        # CoreCLR locks DLLs beside the executable until the player exits.
        managed = targets.managed(player)
        if managed is None:
            sys.exit("editlayer: the player has no Managed/ directory")
        with tempfile.TemporaryDirectory(prefix=".lustre-editlayer-", dir=player) as temporary:
            staged = os.path.join(temporary, "Managed")
            shutil.copytree(managed, staged)
            env = dict(os.environ, LUSTRE_EDITLAYER_MANAGED_STAGING=staged)
            result = subprocess.run(cmd, env=env, stdin=subprocess.DEVNULL)
            if result.returncode == 0:
                for name in sorted(glob.glob(os.path.join(staged, "*.dll"))):
                    target = os.path.join(managed, os.path.basename(name))
                    if not os.path.isfile(target) or not filecmp.cmp(name, target, shallow=False):
                        os.replace(name, target)
    else:
        result = subprocess.run(cmd, stdin=subprocess.DEVNULL)
    if result.returncode:
        sys.exit("editlayer: the player's --build-editlayer failed (exit %d) - %s" % (result.returncode, log))
    return 0


if __name__ == "__main__":
    sys.exit(main())
