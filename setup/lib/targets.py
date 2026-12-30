"""The systems a product player is built for, and where each keeps its parts (paths relative to the player folder)."""
import os
import sys

UNITY = {"linux64": "Linux64", "win64": "Win64", "macos": "OSXUniversal", "ios": "iOS", "android": "Android"}     # Unity's -buildTarget
PROGRAM = {"linux64": "Lustre.x86_64", "win64": "Lustre.exe", "macos": "Lustre.app/Contents/MacOS/Lustre",
           "ios": "Data", "android": "unityLibrary"}                                            # (an Xcode project, a Gradle project)
DATA = {"linux64": "Lustre_Data", "win64": "Lustre_Data", "macos": "Lustre.app/Contents/Resources/Data", "ios": "Data",
        "android": "unityLibrary/src/main/assets"}
APP = "Lustre.app"                                                                              # (the Mac: the app holds everything)


def of(player):
    """The system a player folder is for."""
    if os.path.isdir(os.path.join(player, APP)):
        return "macos"
    if any(n.endswith(".xcodeproj") for n in (os.listdir(player) if os.path.isdir(player) else ())):
        return "ios"
    if os.path.isfile(os.path.join(player, "unityLibrary", "build.gradle")):
        return "android"
    return "win64" if os.path.exists(os.path.join(player, PROGRAM["win64"])) else "linux64"


def data(player):
    """The player's data folder."""
    return os.path.join(player, *DATA[of(player)].split("/"))


def managed(player):
    """The player's Managed/ folder, or None: under the data folder, except in Windows CoreCLR players (beside Lustre.exe)."""
    for p in (os.path.join(player, "Managed"), os.path.join(data(player), "Managed")):
        if os.path.isdir(p):
            return p
    return None


def need(target, known, what):
    """Stops with a clear message when a step does not handle this system yet."""
    if target not in UNITY:
        sys.exit("setup config build_target must be win64, linux64, macos, ios or android, not %r" % target)
    if target not in known:
        sys.exit("%s: not for %s yet (docs/PORTING_%s.md); setup/stages/product.py builds the test player" %
                 ((what,) + {"ios": ("an iPhone", "IOS"), "android": ("Android", "ANDROID")}.get(target, ("a Mac", "MACOS"))))
