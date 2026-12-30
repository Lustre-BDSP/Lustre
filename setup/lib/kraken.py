"""The Kraken decoder in players, packages and apps: Lustre's own library (native/kraken), which the National Dex import calls. Committed for every system in
Assets/Plugins and pinned in setup/data/kraken.json. On iOS it is linked into the app; Unity's Xcode project holds it as the file it is here."""
import hashlib
import json
import os

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(PROJECT, "setup", "data", "kraken.json")


def pin(target):
    """{path, size, sha256} of the library for this target."""
    with open(DATA, encoding="utf-8") as f:
        return json.load(f)["files"][target]


def wanted(target):
    """The SHA-256 values the library may have in a player: as committed, and for a Mac also as a finished app carries it (macsign.signed_library)."""
    entry = pin(target)
    out = {entry["sha256"]}
    if target == "macos":
        import macsign
        with open(os.path.join(PROJECT, *entry["path"].split("/")), "rb") as f:
            data = f.read()
        if hashlib.sha256(data).hexdigest() == entry["sha256"]:
            out.add(hashlib.sha256(macsign.signed_library(data, os.path.basename(entry["path"]))).hexdigest())
    return out


def problem(player, target):
    """Why this player, package or Xcode project cannot go out with its decoder, or None."""
    name = os.path.basename(pin(target)["path"])
    found = [os.path.join(root, f) for root, _, files in os.walk(player) for f in files if f.lower() == name.lower()]
    if len(found) != 1:
        return ("no %s: a National Dex import from Scarlet/Violet or a Legends game needs it (Assets/Plugins, setup/data/kraken.json)" % name if not found
                else "more than one %s: %s" % (name, ", ".join(sorted(os.path.relpath(p, player) for p in found))))
    with open(found[0], "rb") as f:
        have = hashlib.sha256(f.read()).hexdigest()
    return None if have in wanted(target) else "%s is not the build setup/data/kraken.json names" % os.path.relpath(found[0], player)
