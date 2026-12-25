"""SDL3 in players and packages: the controller library Lustre ships on Windows (and on a Mac, once there is a Mac player). Linux
players use the system's SDL3 or SDL2 and carry none. Pinned in setup/data/sdl3.json; nothing is downloaded here."""
import hashlib
import json
import os

DATA = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data", "sdl3.json")
NAMES = {"win64": "SDL3.dll", "macos": "libSDL3.0.dylib"}        # (what PcSdlPad asks for on each system)
LICENCE = "SDL3-LICENSE.txt"


def pin(target):
    """The SHA-256 of the SDL3 library a player for this target must carry, or None (Linux: the system's is used)."""
    with open(DATA, encoding="utf-8") as f:
        entry = json.load(f)["files"].get(target)
    return entry["sha256"] if entry else None


def signed(target, want):
    """The SHA-256 of the pinned library as a finished Mac app carries it: with a library's signature (macsign.signed_library). None on
    other systems."""
    if target != "macos":
        return None
    import macsign
    with open(os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(DATA))), "Assets", "Plugins", "macOS", NAMES[target]), "rb") as f:
        data = f.read()
    return hashlib.sha256(macsign.signed_library(data, NAMES[target])).hexdigest() if hashlib.sha256(data).hexdigest() == want else None


def problem(player, target, licence=False):
    """Why this player or package cannot go out with its controller library, or None. licence: it must carry SDL's licence too
    (packages: licenses/SDL3-LICENSE.txt)."""
    want = pin(target)
    if want is None:
        return None
    name = NAMES[target]
    found = [os.path.join(root, f) for root, _, files in os.walk(player) for f in files if f.lower() == name.lower()]
    if not found:
        return "no %s: Windows and Mac players bring SDL3 for the controllers (Assets/Plugins, setup/data/sdl3.json)" % name
    if len(found) > 1:
        return "more than one %s: %s" % (name, ", ".join(sorted(os.path.relpath(p, player) for p in found)))
    with open(found[0], "rb") as f:
        have = hashlib.sha256(f.read()).hexdigest()
    if have != want and have != signed(target, want):
        return "%s is not the pinned SDL3 (%s, setup/data/sdl3.json names %s)" % (os.path.relpath(found[0], player), have[:16], want[:16])
    folders = (("licenses",), ("Lustre.app", "Contents", "Resources", "licenses"))
    if licence and not any(os.path.isfile(os.path.join(player, *f, LICENCE)) for f in folders):
        return "no licenses/%s beside the shipped SDL3" % LICENCE
    return None
