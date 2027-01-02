"""Which DOTween a checkout is built with. This module alone decides it; everything else asks here.

  pro   DOTween Pro, the builder's own purchase (stage dotween_pro). The game's animation components stay what they are. Every
        released Lustre is built this way.
  free  the free DOTween (stage dotween_standard), for a developer without Pro. The game's animation components become Lustre's own
        (Lustre.Animation.SceneTween) in the project's assets, in the edit layer and in everything such a player converts.

What is made one way does not fit the other. So setup decides once, before its first stage, and writes the answer into its config
(dotween_route); a project, a player and a package say by what they hold which one they are, and parts of both are refused.
"""
import json
import os
from pathlib import Path
import zlib

from normalise_inputs import purchase_candidates
from tween_inputs import reject_legacy_tween_inputs

PRO, FREE = "pro", "free"
ROUTES = (PRO, FREE)
KEY = "dotween_route"                                            # (in the setup config)
STAGES = {PRO: "dotween_pro", FREE: "dotween_standard"}
NAMES = {PRO: "DOTween Pro", FREE: "the free DOTween"}
PRO_FOLDERS = ("Assets/Plugins/Demigiant/DOTweenPro", "Assets/DOTweenProSources")
FREE_LIBRARY = "Assets/Plugins/Demigiant/DOTween/DOTween.dll"     # (Pro's package has it too)
# The layouts that make a player's converter turn the game's animation components into Lustre's own (Converter/Packs.cs)
MIGRATION = ("Lustre.Player|Lustre.Animation|SceneTween", "Lustre.Player|Lustre.Animation|SceneTweenLifecycle")
NOT_RELEASED = ("this is built with the free DOTween, and a released Lustre is built with DOTween Pro: game data prepared by the one "
                "does not fit the other, so every player would have to prepare the game again (--free-dotween makes a test package "
                "all the same, NOT FOR RELEASE)")


def purchase(config):
    """The builder's DOTween Pro package: the configured one, else the Unity Asset Store's cache; None without one."""
    if config.get("dotween_pro"):
        return Path(config["dotween_pro"])
    return next((root / name for root, names in purchase_candidates(config) for name in names if (root / name).is_file()), None)


def installed(project):
    """What the project's plugin folders hold, or None before either stage ran."""
    project = Path(project)
    if any((project / folder).exists() for folder in PRO_FOLDERS):
        return PRO
    return FREE if (project / FREE_LIBRARY).is_file() else None


def of_project(project):
    """The route of a project that is set up. One without either says Pro: what it lacks is then named by the step that needs it."""
    return installed(project) or PRO


def of_stages(state):
    """What the finished setup stages (<work>/state.json) were run for, or None: normalise names the DOTween it read."""
    if STAGES[FREE] in state:
        return FREE
    return PRO if STAGES[PRO] in state or "normalise" in state else None


def decide(project, config, state=None, wanted=None):
    """The checkout's route: what its parts already are, else `wanted` (asked for on the command line), else the config's, else Pro
    when a purchase is found. A route that differs from the parts is refused: assets, game DLL and player were all made for the other."""
    asked = wanted or config.get(KEY)
    if asked not in (None, *ROUTES):
        raise ValueError("setup config: %s is %r, not one of %s" % (KEY, asked, " / ".join(ROUTES)))
    have = {installed(project), of_stages(state or {})} - {None}
    if len(have) > 1:
        raise ValueError("this checkout holds parts of both %s and %s: start again in a new clone" % (NAMES[PRO], NAMES[FREE]))
    made = have.pop() if have else None
    if made and asked and asked != made:
        raise ValueError("this checkout was set up with %s and cannot change to %s: use a new clone for that" % (NAMES[made], NAMES[asked]))
    return made or asked or (PRO if purchase(config) else FREE)


def current():
    """The configured checkout's route, for a setup stage."""
    import paths
    try:
        with open(os.path.join(paths.WORK, "state.json"), encoding="utf-8") as f:
            state = json.load(f)
    except FileNotFoundError:
        state = {}
    try:
        return decide(paths.PROJECT, paths.CFG, state)
    except ValueError as error:
        raise SystemExit("DOTween: %s" % error)


def describe(route, config):
    """The line setup prints."""
    if route == PRO:
        return "DOTween: Pro, your own purchase, as in the released Lustre (%s)" % (purchase(config) or "installed")
    return ("DOTween: the free one, for development without DOTween Pro. No release can be made from this "
            "checkout. With your own purchase, name it in a new clone: --dotween-pro <DOTween Pro.unitypackage>")


def need(route, stage):
    """A stage of one route never runs in a checkout of the other."""
    if route != current():
        raise SystemExit("%s: this checkout is set up with %s; %s is not for it" % (stage, NAMES[current()], stage))


# ---- built players

def manifest_route(editlayer):
    """What an edit layer says it was built for (EditLayer.cs: no word for Pro, as in every released one), or None without one."""
    try:
        lines = (Path(editlayer) / "manifest.tsv").read_text(encoding="utf-8").splitlines()
    except FileNotFoundError:
        return None
    said = dict(line.split("\t", 1) for line in lines if "\t" in line and not line.startswith("#")).get("dotween", PRO)
    if said not in ROUTES:
        raise ValueError("%s names an unknown DOTween: %s" % (editlayer, said))
    return said


def pack_route(scripts_pack):
    """What a converter's scripts.pack makes of the game's animation components."""
    raw = Path(scripts_pack).read_bytes()
    scripts = json.loads(zlib.decompress(raw) if raw[:1] == b"x" else raw)["scripts"]
    have = [key in scripts for key in MIGRATION]
    if any(have) != all(have):
        raise ValueError("%s has only one of Lustre's two animation layouts" % scripts_pack)
    return FREE if all(have) else PRO


def of_player(managed, editlayer=None):
    """A built player's route, from its assemblies and its edit layer; refuses one that holds parts of both."""
    managed = Path(managed)
    library = PRO if (managed / "DOTweenPro.dll").is_file() else FREE if (managed / "DOTween.dll").is_file() else None
    said = manifest_route(editlayer) if editlayer else None
    if library and said and library != said:
        raise ValueError("%s has the assemblies of %s and the edit layer of %s" % (managed, NAMES[library], NAMES[said]))
    route = library or said or PRO
    if route == FREE:
        for folder in (managed, editlayer):
            if folder:
                reject_legacy_tween_inputs(folder)
    return route


def same(one, other, what):
    if one != other:
        raise ValueError("%s: one was built with %s, the other with %s" % (what, NAMES[one], NAMES[other]))
