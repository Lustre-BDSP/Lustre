"""The checkout a product player was built from: its commit and a digest of its uncommitted tracked changes, kept beside the
player folder (never inside it: a release copies the folder). A Windows product build reuses a Linux
product player's edit layer only when that player was built from the checkout as it is now.
The record lives in Builds/.product-sources/<player folder>.json: no `Builds/product_*` pattern picks it up as a player."""
import hashlib
import json
import os
import subprocess

FOLDER = ".product-sources"


def current(project):
    """{"commit": HEAD, "changes": sha256 of `git diff HEAD --binary`} of the checkout; None when git cannot tell."""
    def git(*args):
        r = subprocess.run(["git", "-C", project] + list(args), capture_output=True)
        return r.stdout if r.returncode == 0 else None
    head, diff = git("rev-parse", "HEAD"), git("diff", "HEAD", "--binary")
    if head is None or diff is None:
        return None
    return {"commit": head.decode().strip(), "changes": hashlib.sha256(diff).hexdigest()}


def path_for(player):
    player = os.path.abspath(player).rstrip("/\\")
    return os.path.join(os.path.dirname(player), FOLDER, os.path.basename(player) + ".json")


def record(player, project):
    """Write the record for a player just built from project (removed when git cannot tell the state)."""
    state, p = current(project), path_for(player)
    if state is None:
        if os.path.exists(p):
            os.remove(p)
        return None
    os.makedirs(os.path.dirname(p), exist_ok=True)
    tmp = p + ".new"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(state, f, indent=1)
    os.replace(tmp, p)
    return state


def recorded(player):
    try:
        with open(path_for(player), encoding="utf-8") as f:
            state = json.load(f)
    except (OSError, ValueError):
        return None
    return state if isinstance(state, dict) and {"commit", "changes"} <= set(state) else None


def mismatch(player, project):
    """None when the player was built from the checkout as it is now, else why not (for the message). A checkout git cannot
    read (no git, not a repository) cannot be compared: None, as before records existed."""
    have, now = recorded(player), current(project)
    if now is None:
        return None
    if have is None:
        return "it has no source record (%s)" % path_for(player)
    if have["commit"] != now["commit"]:
        return "it was built from commit %s, this checkout is at %s" % (have["commit"][:12], now["commit"][:12])
    if have["changes"] != now["changes"]:
        return "it was built with other uncommitted changes than this checkout has now"
    return None
