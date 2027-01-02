#!/usr/bin/env python3
"""BDSP PC rebuild - automated project setup: turns the user's own game dump into this Unity project's assets.

  python setup/setup.py --dump <folder with exefs\\ and romfs\\> [--unity <Unity.exe of the project's version>] [--wwise <project with the
                        Launcher's Wwise integration>] [--assetripper <AssetRipper.GUI.Free.exe>] [--work <folder>]
                        [--dotween-pro <your DOTween Pro.unitypackage> | --dotween <the free DOTween's ZIP> | --download-dotween]
                        [--from STAGE] [--only STAGE] [--until STAGE] [--keep-backups] [--list] [--phones]

The project never holds game source: it opens on the game DLL the player generates from the dump (stage gamecode: the product
player, built from this checkout's own files, and its edit-layer step; stage editor_mode installs that DLL before the project's
first Unity import).

The player converts the game's shaders itself at first start: stage converter installs the shader converter this checkout
pins (setup/data/shader_converter.json); the product player is not built without it.

DOTween: with your own purchase of DOTween Pro (--dotween-pro, or found in the Unity Asset Store's cache) the project is built as
the released Lustre is. Without one it is built with the free DOTween; no release can be made from it. Setup decides before its
first stage and says so, and a checkout stays what it is (setup/lib/tween_route.py).

Phones (setup config "phones": true, or --phones once): stages base and shaders also run - the recovered shaders the phones'
shader pack is built from, which only uDPR's published base carries (setup config "base_git": a local uDPR clone holding the
base commit, read instead of downloading it). Desktop setups skip both: desktop players convert the game's shaders themselves.

Each stage runs as its own process with a log in <work>/logs/<stage>.log; <work>/state.json records the finished stages, so
running the command again resumes after the last one that finished (--from / --only re-run on purpose). Settings given once are
kept in <work>/config.json.
"""
import argparse
import datetime
import hashlib
import importlib
import importlib.util
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "lib"))
import paths  # noqa: E402
import tween_route  # noqa: E402
from tween_inputs import STANDARD_ARCHIVE  # noqa: E402

PY = [sys.executable, "-I"]
STAGES_DIR = os.path.join(paths.SETUP, "stages")


GENERATED_EDITOR = os.path.join(paths.SETUP, "generated_editor.py")
STARTED = time.time()                    # editor_mode's Play report must come from this run


def configured_unity():
    """The setup's Unity editor for a stage command; checked (version, presence) only when the stage runs."""
    try:
        return paths.unity()
    except SystemExit as refused:
        # never hand on an editor the version guard refused: a path that is no file stops the stage before any editor starts,
        # and names the guard's reason
        return "<setup config unity refused: %s>" % refused


def stage_cmd(script, *args):
    return PY + [os.path.join(STAGES_DIR, script)] + [str(x) for x in args]


def unity_cmd(method, marker=None, *extra):
    return PY + [os.path.join(paths.SETUP, "lib", "unity.py"), "--method", method] + (["--marker", marker] if marker else []) \
        + list(extra)


def build_stages(route=tween_route.PRO, download_dotween=False):
    """(name, what it does, [command, ...] or None while not ported yet) - built after the config is written, so the paths in
    the commands are the configured ones. route: which DOTween (tween_route); each has a stage of its own, in its own place:
    the free one's library has to be there before normalise, Pro's package is installed over the merged assets."""
    W, AA, P = paths.work, paths.AA, paths.PROJECT
    stages = [
        ("base", "PHONES: the recovered shaders from upstream uDPR (setup/data/shaders): download, check, apply this project's edits",
         [stage_cmd("lustre_base.py", "--project", P, *(["--git", paths.CFG["base_git"]] if paths.CFG.get("base_git") else []))]),
        ("generator", "the code generator the player runs at first start: our Cpp2IL fork built at the pinned commit "
         "(setup/data/generator.json) into Assets/Plugins/Cpp2IL", [stage_cmd("generator.py")]),
        ("converter", "the shader converter the player runs at first start: this checkout's pinned translator and GLSL "
         "compiler builds (setup/data/shader_converter.json) into Assets/Plugins/LustreShaderConvert, computers and phones",
         [stage_cmd("shader_convert.py", "--project", P)]),
        ("check", "preflight: dump, Unity, Wwise, tools, disk, RAM", [stage_cmd("check.py")]),
        ("export", "AssetRipper exports the dump into <work>/export", [stage_cmd("ar_export.py")]),
        ("fix_arrays", "repair the negative values the free AssetRipper export damages in hex arrays", [stage_cmd("fix_arrays.py")]),
        ("wwise", "copy the Wwise integration files in (this project's .meta GUIDs); AkInitializer.LateUpdate / "
         "AkGameObj.SetPosition public", [stage_cmd("wwise.py")]),
        ("dotween_standard", "FREE DOTWEEN: install the pinned official archive (your copy; fetched only with --download-dotween)",
         [stage_cmd("dotween_standard.py", *(["--download"] if download_dotween else []))]),
        ("normalise", "the export's random asset GUIDs -> this project's GUIDs; package/Wwise/DOTween script references",
         [stage_cmd("normalise_guids.py")]),
        ("merge", "move the exported asset folders into Assets/ (sound banks Switch -> Windows)", [stage_cmd("merge.py")]),
        ("dotween_pro", "DOTWEEN PRO: install the builder's local purchased package (no download); preserve component GUIDs",
         [stage_cmd("dotween_pro.py")]),
        ("startup", "StartupSettings: load assets from the project in the editor", [stage_cmd("startup.py")]),
        ("shaders", "PHONES: install the recovered shaders over the exported placeholders", [stage_cmd("shaders.py")]),
        ("containers", "scan the shipped bundles' container tables; map them to project files", [
            stage_cmd("bundle_containers.py", "scan", AA, "--out", W("atlas", "bundle_containers.json")),
            stage_cmd("bundle_containers.py", "map", "--containers", W("atlas", "bundle_containers.json"), "--project", P,
                      "--out", W("atlas", "bundle_map.json"), "--report", W("atlas", "bundle_map_report.txt"))]),
        ("atlas_spec", "SpriteAtlas rebuild spec from the shipped atlases", [
            stage_cmd("spriteatlas_spec.py", "--aa", AA, "--containers", W("atlas", "bundle_containers.json"),
                      "--map", W("atlas", "bundle_map.json"), "--project", P, "--out", W("atlas", "spriteatlas_spec.json"),
                      "--report", W("atlas", "spriteatlas_report.txt"))]),
        ("sprite_bake", "bake the atlas binding into packed sprites", [
            stage_cmd("sprite_bake.py", "--spec", W("atlas", "spriteatlas_spec.json"), "--project", P,
                      "--backup", W("atlas", "sprite_bake_backup"), "--report", W("atlas", "sprite_bake_report.txt"),
                      "--apply")]),
        ("gamecode", "the game's code from your own dump: the product player (this checkout's own files) and its edit-layer "
         "step - the player generates the game assemblies and flattens the edit layer into the game DLL its first start installs",
         [PY + [GENERATED_EDITOR, "gamecode", "--project", P, "--setup-work", W(""),
                "--target", (paths.CFG.get("build_target") or "win64").lower()]]),
        ("editor_mode", "the project opens on that generated game DLL (setup/generated_editor.py): the project's first Unity "
         "import (it creates the Wwise settings), then every script reference bound to the DLL", [
            PY + [GENERATED_EDITOR, "editor-mode", "--project", P, "--setup-work", W(""), "--editor", configured_unity(),
                  "--metadata", os.path.join(paths.DATA or "", "Managed", "Metadata", "global-metadata.dat"),
                  "--target", (paths.CFG.get("build_target") or "win64").lower()]]),
        ("atlases", "build the sprite atlases; preserve existing identities and assign stable new ones (Unity editor)", [
            stage_cmd("pin_atlases.py")]),
        ("placeholders", "point the exported SpriteAtlas placeholders at the rebuilt atlases; write bundle_map.tsv", [
            stage_cmd("placeholders.py"),
            stage_cmd("bundle_containers.py", "map", "--containers", W("atlas", "bundle_containers.json"), "--project", P,
                      "--out", W("atlas", "bundle_map.json"), "--report", W("atlas", "bundle_map_report.txt"),
                      "--tsv", paths.TSV)]),
        ("sprite_restore", "restore the shipped sprite geometry", [
            stage_cmd("sprite_shipped_index.py"),
            stage_cmd("sprite_restore_shipped.py", "--apply")]),
        ("d7", "every texture holds the shipped texels (incl. the editor template + verify steps)", [stage_cmd("d7.py")]),
        ("untag", "empty the runtime atlas tags of packed sprites (needed for Windows bundles)", [
            stage_cmd("sprite_untag.py", "--apply", "--project", P, "--backup", W("build", "sprite_untag_backup"))]),
        ("atlas_index", "write each sprite atlas's sprite list next to it (read by the game from Unity 6.7 on)", [
            stage_cmd("atlas_index.py")]),
        ("verify", "reimport, audits, a Play session that must advance with zero errors (Unity editor)", [
            stage_cmd("verify.py"),
            PY + [GENERATED_EDITOR, "play-check", "--play-dir", W("play"), "--since", "%.0f" % STARTED, "--project", P]]),
        ("build", "OPTIONAL (--build): standalone desktop game in Builds/ (bundles + CoreCLR player)", [stage_cmd("build.py")]),
    ]
    return [stage for stage in stages if stage[0] in names_of(route)]


OPTIONAL = {"build"}       # runs only when asked for (--build / setup.cmd -Build) - and then every time: a rebuild
PHONES_ONLY = {"base", "shaders"}    # only with setup config phones: true (the phones' shader pack inputs)

# Stage versions. Bump a stage's number when a change to it must reach setups that already ran it: the next setup.cmd runs that
# stage again on the finished project (with BDSP_STAGE_FRESH=1, so the stage starts its own sub-steps over and may update what it
# installed earlier), then `verify`. Only stages in RERUNNABLE are known to be safe on a finished project; a newer version of any
# other stage stops with "this update needs a fresh setup". A NEW stage needs no version: setups that never ran it run it - so a
# new stage must also work on a finished project (see fix_arrays). Stages missing here are version 1.
# shaders 2: the shipped fallbacks (TextMeshPro Distance Field / Overlay -> Mobile Distance Field, the stencil-mask shader -> Diffuse)
# shaders 3: Unity 6 - the TextMeshPro shaders read ugui 2.0's vertex layout (scale in TEXCOORD0.w, face UV in TEXCOORD1.xy)
# wwise 2: Unity 6.7 - an EntityId version of each Wwise file that uses Object.GetInstanceID / EditorUtility.InstanceIDToObject
# wwise 3: AkCommonPlatformSettings tests IntPtr.Size instead of the deprecated UNITY_64
# shaders 4: installed for the project's render pipeline (URP: pass tags UniversalForward / ShadowCaster)
# dotween_pro 2: local Unity 7 Editor API compatibility must also reach already installed purchases.
# atlas_index 2: after editor_mode the indexes name the generated DLL's PcSpriteAtlasIndex (the source is switched off there)
VERSIONS = {"wwise": 4, "shaders": 13, "dotween_pro": 2, "atlas_index": 2}
RERUNNABLE = {"fix_arrays", "wwise", "dotween_standard", "dotween_pro", "startup", "shaders", "atlas_index", "verify"}


NAMES = ["base", "generator", "converter", "check", "export", "fix_arrays", "wwise", "dotween_standard", "normalise", "merge",
         "dotween_pro", "startup", "shaders", "containers", "atlas_spec", "sprite_bake", "gamecode", "editor_mode", "atlases", "placeholders", "sprite_restore", "d7",
         "untag", "atlas_index", "verify", "build"]


def names_of(route):
    """The stages of a checkout with this DOTween: without the other one's."""
    return [n for n in NAMES if n not in tween_route.STAGES.values() or n == tween_route.STAGES[route]]


def route_of(cfg, a):
    """tween_route.decide for this run: a package or archive named on the command line asks for its route, Pro when both are."""
    wanted = tween_route.PRO if a.dotween_pro else tween_route.FREE if a.dotween or a.download_dotween else None
    state_path = os.path.join(os.path.abspath(cfg.get("work") or paths.DEFAULT_WORK), "state.json")
    state = json.load(open(state_path, encoding="utf-8")) if os.path.exists(state_path) else {}
    try:
        return tween_route.decide(paths.PROJECT, cfg, state, wanted)
    except ValueError as error:
        sys.exit("DOTween: %s" % error)


def editor_dll_changed():
    """The project opens on generated DLLs other than the newest ones the gamecode stage made (e.g. after --build), or an
    update of them did not finish: generated_editor.stale, on the keys editor_mode compares."""
    spec = importlib.util.spec_from_file_location("generated_editor", os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                                                                    "generated_editor.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.stale(paths.PROJECT, paths.WORK, (paths.CFG.get("build_target") or "win64").lower())   # (as stage editor_mode)


def generator_changed():
    """The project's code generator is not the build this checkout pins (a newer pin, or its files were changed)."""
    spec = importlib.util.spec_from_file_location("generator", os.path.join(STAGES_DIR, "generator.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    with open(os.path.join(paths.SETUP_DATA, "generator.json"), encoding="utf-8") as f:
        return not module.installed_ok(json.load(f), paths.work("generator", "installed.json"))


def converter_changed():
    """The project's shader converter is not the one this checkout pins (a newer pin, or its files were changed)."""
    spec = importlib.util.spec_from_file_location("shader_convert", os.path.join(STAGES_DIR, "shader_convert.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    try:
        return bool(module.stale(module.Path(paths.PROJECT)))
    except SystemExit:
        return True                              # (the stage itself says what is wrong)


def log(msg):
    line = "%s %s" % (datetime.datetime.now().strftime("%H:%M:%S"), msg)
    print(line, flush=True)
    with open(paths.work("logs", "setup.log"), "a", encoding="utf-8") as f:
        f.write(line + "\n")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for k in ("dump", "unity", "wwise", "assetripper", "work"):
        ap.add_argument("--" + k)
    ap.add_argument("--dotween-pro", dest="dotween_pro", help="your own DOTween Pro.unitypackage (default: the Asset Store cache): the way releases are built")
    ap.add_argument("--dotween", help="development without DOTween Pro: the free DOTween's ZIP, %s" % STANDARD_ARCHIVE)
    ap.add_argument("--download-dotween", action="store_true", help="development without DOTween Pro: fetch that ZIP from its maker's site")
    ap.add_argument("--from", dest="start", choices=NAMES)
    ap.add_argument("--only", choices=NAMES)
    ap.add_argument("--until", choices=NAMES)
    ap.add_argument("--keep-backups", action="store_true")
    ap.add_argument("--build", action="store_true", help="also run the optional build stage (standalone Windows game)")
    ap.add_argument("--list", action="store_true")
    ap.add_argument("--plan", action="store_true", help="print what a run would do, run nothing")
    ap.add_argument("--phones", action="store_true", help="also run the phones' stages (base, shaders) from now on")
    a = ap.parse_args()
    global paths
    if a.list:
        for n, what, cmds in build_stages(route_of(paths.CFG, a)):
            print("%-15s %s%s" % (n, what, "" if cmds else "   [not ported yet]"))
        return
    cfg = {k: v for k, v in paths.CFG.items() if k not in paths.DEFAULTS or k in paths.load_config()}   # defaults stay unsaved
    for k in ("dump", "unity", "wwise", "assetripper", "work", "dotween_pro", "dotween"):
        v = getattr(a, k)
        if v:
            cfg[k] = os.path.abspath(v)
    if a.keep_backups:
        cfg["keep_backups"] = True
    if a.phones:
        cfg["phones"] = True
    route = cfg[tween_route.KEY] = route_of(cfg, a)
    print(tween_route.describe(route, cfg), flush=True)
    os.makedirs(os.path.dirname(paths.CONFIG_PATH), exist_ok=True)
    with open(paths.CONFIG_PATH, "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=1)
    os.environ["BDSP_SETUP_CONFIG"] = paths.CONFIG_PATH
    if sys.platform != "win32":                  # /tmp is often RAM (tmpfs): the stages' temporary files go to the work folder
        tmp = os.path.join(os.path.abspath(cfg.get("work") or paths.DEFAULT_WORK), "tmp")
        os.makedirs(tmp, exist_ok=True)
        # Unity 6's script compiler (Bee) opens Unix domain sockets under TMPDIR (<TMPDIR>/<8.3 name>/ipc_<pid>_htc_0), and such a
        # path may be at most 107 bytes: a long work folder path gets a short symlink to it (the files still land in the folder)
        if len(tmp) > 60:
            base = os.environ.get("XDG_RUNTIME_DIR") or os.path.join(os.path.expanduser("~"), ".cache")
            link = os.path.join(base, "udpr-tmp-" + hashlib.sha1(tmp.encode("utf-8")).hexdigest()[:8])
            if os.path.realpath(link) != os.path.realpath(tmp):
                os.makedirs(base, exist_ok=True)     # a new account has no ~/.cache yet
                if os.path.lexists(link):
                    os.remove(link)
                os.symlink(tmp, link)
            tmp = link
        os.environ["TMPDIR"] = tmp
    paths = importlib.reload(paths)              # the configured paths, for the stage commands built below
    state_path = paths.work("state.json")
    stages, names = build_stages(route, a.download_dotween), names_of(route)
    assert [s[0] for s in stages] == names
    for n in (a.only, a.start, a.until):
        if n and n not in names:
            sys.exit("stage %s is not for this checkout, which is built with %s" % (n, tween_route.NAMES[route]))
    state = json.load(open(state_path, encoding="utf-8")) if os.path.exists(state_path) else {}
    if a.only:
        names = [a.only]
    else:
        if a.start:
            names = names[names.index(a.start):]
        if a.until:
            names = names[:names.index(a.until) + 1]
    if cfg.get("editlayer") is False and "gamecode" in names:
        sys.exit("setup config editlayer: false leaves the project no game code (stage gamecode is the edit-layer step): drop it")
    phones = bool(cfg.get("phones"))
    say = print if a.plan else log
    ran = False                                  # a non-optional stage ran -> verify runs again at the end
    for n, what, cmds in stages:
        if n not in names:
            continue
        if n in PHONES_ONLY and not phones:
            say("skip %-14s (phones only - setup config phones: true)" % n)
            continue
        if n in OPTIONAL and not (a.build or a.only == n or a.start == n):
            say("skip %-14s (optional - add --build / setup.cmd -Build)" % n)
            continue
        st = state.get(n, {})
        want_v, have_v = VERSIONS.get(n, 1), st.get("version", 1)
        fresh = False
        if st.get("done") and not (a.only or a.start) and n not in OPTIONAL:
            if have_v < want_v:
                if n not in RERUNNABLE:
                    say("STOP %-14s version %d -> %d, and this stage cannot run again on a finished project" % (n, have_v, want_v))
                    sys.exit("this update changes the '%s' stage, which needs a fresh setup: run setup.cmd in a new clone of the "
                             "repository (your current project is left as it is)" % n)
                say("UPDATE %-12s version %d -> %d: runs again on the finished project" % (n, have_v, want_v))
                fresh = True
            elif n == "editor_mode" and editor_dll_changed():
                say("AGAIN %-13s (a newer generated game DLL)" % n)
            elif n == "generator" and generator_changed():
                say("AGAIN %-13s (the installed code generator is not this checkout's pinned one)" % n)
            elif n == "converter" and converter_changed():
                say("AGAIN %-13s (the installed shader converter is not this checkout's pinned one)" % n)
            elif n == "verify" and ran:
                say("AGAIN %-13s (stages ran above)" % n)
            elif n == "verify" and st.get("unity") != paths.UNITY_VERSION:
                # the project was opened in another Unity version since (an upgrade): its import, compile and play are new
                say("AGAIN %-13s (Unity %s -> %s)" % (n, st.get("unity", "unknown"), paths.UNITY_VERSION))
            else:
                say("skip %-14s (done %s)" % (n, st["done"]))
                continue
        if cmds is None:
            sys.exit("stage '%s' is not ported yet - stopping before it" % n)
        if a.plan:
            say("RUN  %-14s %s" % (n, what))
            if n not in OPTIONAL:
                ran = True
            continue
        log("STAGE %-13s %s" % (n, what))
        # forget an earlier "done" before running: a stage run again (a version bump, or verify after stages ran) that fails or
        # is killed must run again next time, not be skipped as done
        if state.pop(n, None) is not None:
            with open(state_path, "w", encoding="utf-8") as f:
                json.dump(state, f, indent=1)
        env = dict(os.environ, BDSP_STAGE_FRESH="1") if fresh else None
        for cmd in cmds:
            with open(paths.work("logs", n + ".log"), "a", encoding="utf-8") as lf:
                lf.write("\n=== %s %s\n" % (datetime.datetime.now().isoformat(timespec="seconds"), " ".join(cmd)))
                lf.flush()
                p = subprocess.Popen(cmd, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                     text=True, encoding="utf-8", errors="replace", env=env)
                for line in p.stdout:
                    lf.write(line)
                    print("    " + line.rstrip(), flush=True)
                rc = p.wait()
            if rc != 0:
                log("FAILED %s (exit %d) - see %s; fix and run again to resume here" % (n, rc,
                                                                                          paths.work("logs", n + ".log")))
                sys.exit(rc)
        state[n] = {"done": datetime.datetime.now().isoformat(timespec="seconds"), "version": VERSIONS.get(n, 1)}
        if n == "verify":
            state[n]["unity"] = paths.UNITY_VERSION      # a later Unity upgrade runs verify again
        with open(state_path, "w", encoding="utf-8") as f:
            json.dump(state, f, indent=1)
        if n not in OPTIONAL:
            ran = True
    if a.plan:
        return
    log("finished: %s" % ", ".join(n for n in names if state.get(n, {}).get("done")))


if __name__ == "__main__":
    main()
