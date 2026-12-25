#!/usr/bin/env python3
"""Optional stage build: a standalone Windows game (setup.cmd -Build) - Builds/win64_<time>/Lustre.exe - or, with the setup config
`build_target: "linux64"`, a native Linux game - Builds/linux64_<time>/Lustre.x86_64.

Sub-steps, each recorded in <work>/build/steps.json (an interrupted run resumes at the one that did not finish):
   1 prereq    Unity's Build Support module for the target (the CoreCLR player variations); a C++ compiler only for the phones' IL2CPP test player
   2 manifest  setup/bin/DprManifestDump.exe: the dump's Dpr.bin (shipped AssetAssistant manifest) -> dpr_manifest_shipped.tsv
   3 plan      template_copies.py (dump layers: a mod's template-copied bundles matched to their exports by content), then
               winbuild_plan.py: the 13,651-bundle Windows build plan, named exactly like the shipped bundles
   4 variants  shader_variants_shipped.py: the shader variants the shipped shaders bundle carries
   5 check     Unity BdspWinBuild.WinBuild.Check (plan vs project, no build)
   6 bundles   Unity BdspWinBuild.WinBuild.BuildBundlesFull (about 40 min, ~7 GB)
   7 player    Unity BdspWinBuild.WinBuild.BuildPlayerRelease (CoreCLR desktop player, bundles hard-linked), then the converter's
               packs from its own bundles (release.make_packs), so its first start on a new --data folder can convert
   8 editlayer setup/stages/editlayer.py: the edit layer's bundle in the new desktop player - the game assembly its first start
               makes from the user's own generated code (skipped for the IL2CPP + HybridCLR test player)
   9 product   setup/stages/product.py: the product player - an owned Unity project with no game code and no game data, built
               into Builds/product_<target>_<time> with its own edit-layer bundle (desktop CoreCLR only; setup config
               `product: false` skips it). This is the player release.py packages. A Windows product player takes its edit
               layer from a Linux product player of the same commit (--editlayer-from, default: the newest
               Builds/product_linux64_*), and its release is checked against that player's Managed/ (release.py --managed-like).
Inputs and reports live in <work>/build; the output in <project>/Builds (BdspWinBuild reads BDSP_SETUP_WORK / BDSP_DUMP_DATA).
Every run after a finished build is a REBUILD (setup.cmd -Build after a git pull): all steps again, the bundles incrementally
(Unity rewrites only the bundles whose content changed), the player into a new Builds/win64_<time> folder. A player folder
hard-links the bundle files, so before the bundles step every bundle file an earlier player still shares gets its own copy - the
earlier player keeps exactly the files it was built with.

  python -I setup/stages/build.py [--from STEP] [--until STEP] [--release] [--editlayer-from LINUX_PRODUCT_PLAYER]
--until: checkpoint after that sub-step, allowing the shared Editor lock to be released between build phases.
--release (or setup config "release_after_build": true): then the release stage (release.py) packages the new player as players
get it - without the game's content, with the converter's packs - into Builds/release/. A product package carries the desktop
Kraken helper: setup config "ooz_helper" names a Resources/ooz folder built outside the checkout with native/ooz/build.py
(release.py --ooz), or "ooz_helper": false leaves it out on purpose (--without-ooz); unset, the release is refused before the build.
"""
import argparse
import glob
import json
import os
import shutil
import subprocess
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402
import targets  # noqa: E402
import unity  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
STEPS = ["prereq", "manifest", "plan", "variants", "check", "bundles", "player", "editlayer", "product"]
TARGET = (paths.CFG.get("build_target") or "win64").lower()    # win64 | linux64
targets.need(TARGET, ("win64", "linux64"), "build")
os.environ["BDSP_BUILD_TARGET"] = TARGET                    # read by BdspWinBuild in the editor
UNITY_ARGS = ["-buildTarget", "Linux64" if TARGET == "linux64" else "Win64"]
PLAYER = "Lustre.x86_64" if TARGET == "linux64" else "Lustre.exe"
LINUX_PRODUCT = None        # Windows product builds: the Linux product player (main() checks it before the first step)


def run(script, *args):
    print(">> " + " ".join([script] + list(args)), flush=True)
    if subprocess.run([sys.executable, "-I", os.path.join(HERE, script)] + list(args), stdin=subprocess.DEVNULL).returncode:
        sys.exit("%s failed" % script)


def prereq():
    unity_exe = paths.unity()
    hybrid = os.environ.get("BDSP_PLAYER_HYBRID") == "1"
    if hybrid and TARGET != "linux64":
        sys.exit("BDSP_PLAYER_HYBRID is the Linux IL2CPP test player; desktop releases use CoreCLR")
    backend = "il2cpp" if hybrid else "coreclr"
    support = "LinuxStandaloneSupport" if TARGET == "linux64" else "WindowsStandaloneSupport"
    prefix = "linux64_player_" if TARGET == "linux64" else "win64_player_"
    variations = os.path.join(os.path.dirname(unity_exe), "Data", "PlaybackEngines", support, "Variations")
    bad = []
    for mode in ("nondevelopment", "development"):
        variation = os.path.join(variations, prefix + mode + "_" + backend)
        if not os.path.isdir(variation):
            bad.append("Unity's %s %s player variation is missing: %s (add the target's Build Support module in Unity Hub)"
                       % (TARGET, backend, variation))
    # CoreCLR does not run IL2CPP or compile the game with a native toolchain. Only the optional Linux phone-path test does.
    if hybrid and not (shutil.which("clang++") or shutil.which("g++")):
        bad.append("no C++ compiler (clang++ or g++) for the IL2CPP test player")
    for problem in bad:
        print("PROBLEM " + problem)
    if bad:
        sys.exit(1)
    print("prerequisites OK (%s %s player module%s)" %
          (TARGET, backend, "; C++ compiler available" if hybrid else ""), flush=True)


def unshare_bundles():
    """Give every bundle file that an earlier player folder hard-links its own copy (BdspWinBuild.LinkLayout links them; the
    incremental bundle build rewrites a changed bundle in place, which would change it inside the earlier player too)."""
    shared, size = [], 0
    for d in ("bundles_" + TARGET, "bundles_" + TARGET + "_side"):
        for dp, dn, fn in os.walk(os.path.join(paths.PROJECT, "Builds", d)):
            for f in fn:
                p = os.path.join(dp, f)
                st = os.stat(p)
                if st.st_nlink > 1:
                    shared.append(p)
                    size += st.st_size
    if not shared:
        print("bundles: no bundle file is shared with an earlier player", flush=True)
        return
    free = shutil.disk_usage(paths.PROJECT).free
    if free - size < 8 * 2 ** 30:
        sys.exit("an earlier player in Builds\\ shares %d bundle files (%.1f GB); keeping its own copies needs more free space than "
                 "the drive has - delete the Builds\\win64_* folders you no longer need, then run setup.cmd -Build again"
                 % (len(shared), size / 2 ** 30))
    for p in shared:
        tmp = p + ".unshare"
        shutil.copy2(p, tmp)
        os.replace(tmp, p)                   # the earlier player's link keeps the old file
    print("bundles: %d files (%.1f GB) shared with an earlier player now have their own copy" % (len(shared), size / 2 ** 30),
          flush=True)


def step(name):
    if name == "product":
        if os.environ.get("BDSP_PLAYER_HYBRID") == "1" or paths.CFG.get("product") is False:
            print("build: product skipped (%s)" % ("the HybridCLR test player" if os.environ.get("BDSP_PLAYER_HYBRID") == "1"
                                                 else "setup config product: false"), flush=True)
            return
        if TARGET != "linux64" and paths.CFG.get("editlayer") is not False:
            run("product.py", "--editlayer-from", LINUX_PRODUCT)
        else:
            run("product.py")
        return
    if name == "editlayer":
        if os.environ.get("BDSP_PLAYER_HYBRID") == "1" or paths.CFG.get("editlayer") is False:
            print("build: editlayer skipped (%s)" % ("the HybridCLR test player" if os.environ.get("BDSP_PLAYER_HYBRID") == "1"
                                                   else "setup config editlayer: false"), flush=True)
            return
        players = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", TARGET + "_*", PLAYER)), key=os.path.getmtime)
        if not players:
            sys.exit("editlayer: no player found under Builds")
        run("editlayer.py", "--player", os.path.dirname(players[-1]))
    elif name == "prereq":
        prereq()
    elif name == "manifest":
        dpr = os.path.join(paths.need(paths.AA, "dump"), "Dpr.bin")
        out = paths.work("build", "dpr_manifest_shipped.tsv")
        print(">> DprManifestDump.exe", flush=True)
        tool = [os.path.join(paths.SETUP, "bin", "DprManifestDump.exe")]
        if sys.platform != "win32":       # a .NET Framework 4 program: run it with the Mono that ships with Unity
            tool = [os.path.join(os.path.dirname(paths.unity()), "Data", "MonoBleedingEdge", "bin",
                                 "mono")] + tool
        if subprocess.run(tool + [dpr, out]).returncode:
            sys.exit("DprManifestDump failed (it needs the .NET Framework 4 that ships with Windows 10/11)")
    elif name == "plan":
        run("template_copies.py")        # dump layers: which exported set belongs to which template-copied mod bundle
        subset_file = os.environ.get("BDSP_BUNDLE_SUBSET")
        if subset_file:
            names = []
            for line in open(subset_file, encoding="utf-8"):
                line = line.strip()
                if "bundle: " in line:
                    line = line.split("bundle: ", 1)[1].strip()
                if line and not line.startswith("#") and line not in names:
                    names.append(line)
            if not names:
                # (an empty --subset would leave an earlier run's bundle_plan_subset.tsv for the bundles step to build)
                sys.exit("BDSP_BUNDLE_SUBSET: %s names no bundle" % subset_file)
            run("winbuild_plan.py", "--subset", ",".join(names))
        else:
            run("winbuild_plan.py")
    elif name == "variants":
        run("shader_variants_shipped.py")
    else:
        # the player's code generator (Lustre.Player compiles against it): the setup stage generator puts it there
        if not os.path.isfile(os.path.join(paths.ASSETS, "Plugins", "Cpp2IL", "Cpp2IL.Core.dll")):
            sys.exit("the code generator's assemblies are not in Assets/Plugins/Cpp2IL - run setup.py --only generator first")
        if name == "bundles":
            unshare_bundles()
        # BDSP_PLAYER_DEVELOPMENT=1: a development player (Unity's GraphicsStateCollection traces pipeline states only in
        # development builds - the -psotrace list for PcPsoWarmup is recorded with one)
        dev = os.environ.get("BDSP_PLAYER_DEVELOPMENT") == "1"
        # BDSP_BUNDLE_SUBSET=<file>: build only the bundles named in <file> (one per line, e.g. the "[PcPlatform] bundle: <name>"
        # lines of a run with bundle_log=1) + their dependencies, and a player on them - minutes instead of a full build
        sub = bool(os.environ.get("BDSP_BUNDLE_SUBSET"))
        # BDSP_PLAYER_HYBRID=1 (Linux): the IL2CPP + HybridCLR test player instead - the phones' code path on the desktop
        hybrid = os.environ.get("BDSP_PLAYER_HYBRID") == "1"
        method, tag = {"check": ("Check", "check"),
                       "bundles": ("BuildBundlesSubset", "bundles_subset") if sub else ("BuildBundlesFull", "bundles_full"),
                       "player": (("BuildPlayerSubsetDev", "player_subset_dev") if dev else ("BuildPlayerSubsetRelease", "player_subset_release"))
                       if sub else ("BuildPlayerHybridTest", "player_hybrid_test") if hybrid
                       else (("BuildPlayerDev", "player_dev") if dev else ("BuildPlayerRelease", "player_release"))}[name]
        if not unity.run("BdspWinBuild.WinBuild." + method, "BDSP_WINBUILD_DONE %s OK" % tag, min_disk=8.0, extra=UNITY_ARGS):
            sys.exit("BdspWinBuild.%s failed - report in %s" % (method, paths.work("build", "reports", "")))
        if name == "player":
            preload_plugins()
            converter_packs()


def product_enabled():
    return paths.CFG.get("product") is not False and os.environ.get("BDSP_PLAYER_HYBRID") != "1"


def linux_product_player(given):
    """A Windows product player cannot run its own edit layer step here: product.py takes the edit layer from a Linux product
    player of the same commit, and release.py checks the Windows package's Managed/ against it. given: --editlayer-from
    (default: the newest Builds/product_linux64_* of this checkout). Checked before the first step, not after the bundles."""
    if given:
        player = os.path.abspath(given)
    else:
        found = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", "product_linux64_*", "Lustre.x86_64")),
                       key=os.path.getmtime)
        if not found:
            sys.exit("build: a Windows product player takes its edit layer from a Linux product player of the same commit - "
                     "build that first (build_target linux64), or pass --editlayer-from <Builds/product_linux64_...>, or set "
                     "the setup config's product: false")
        player = os.path.dirname(found[-1])
    import source_state  # noqa: E402
    why = source_state.mismatch(player, paths.PROJECT)
    if why and not given:
        # the newest Linux player can be an older checkout's (a pull that changed a hook): its edit layer would ship stale
        sys.exit("build: the newest Linux product player %s is not from this checkout as it is now (%s) - build the Linux "
                 "product again (build_target linux64), or name one with --editlayer-from" % (player, why))
    if why:
        print("build: warning: --editlayer-from %s is not from this checkout as it is now (%s)" % (player, why), flush=True)
    if not os.path.isfile(os.path.join(player, "Lustre.x86_64")):
        sys.exit("build: --editlayer-from must be a Linux product player folder (with Lustre.x86_64): " + player)
    if paths.CFG.get("editlayer") is not False and \
            not os.path.isfile(os.path.join(player, "Lustre_Data", "StreamingAssets", "Lustre", "editlayer", "manifest.tsv")):
        sys.exit("build: %s has no edit layer (run its edit layer step first)" % player)
    print("build: Linux product player for the Windows product: %s" % player, flush=True)
    return player


def converter_packs(player=None):
    """The converter's packs (shaders.pack, scripts.pack, bundles.txt) in the new development player, made from its own
    bundles as release.py makes them for a package: a first start converts the dump's content with them, and refuses to start
    without them ("This player is incomplete") on a --data folder that holds no converted content yet. player: the player
    folder (default: the newest development player of this checkout)."""
    if HERE not in sys.path:
        sys.path.insert(0, HERE)        # (python -I leaves the script's folder off the path)
    import release  # noqa: E402
    if player is None:
        players = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", TARGET + "_*", PLAYER)), key=os.path.getmtime)
        if not players:
            sys.exit("converter_packs: no player found under Builds")
        player = os.path.dirname(players[-1])
    sa = os.path.join(player, "Lustre_Data", "StreamingAssets")
    release.make_packs(os.path.join(sa, "AssetAssistant"), os.path.join(sa, "Lustre", "converter"))


def preload_plugins(player=None, project=None):
    """The player loads the native plugins named in its BuildSettings at start-up, before the graphics device exists, but
    Unity's editor leaves that list empty for Linux builds even for a plugin set to "Load on startup" (6000.7.0b9). Those
    plugins (isPreloaded: 1 in their .meta under Assets/Plugins, enabled for the target) are added to the new player's
    globalgamemanagers here - liblustre_fsr4.so / lustre_fsr4.dll has to catch Vulkan's initialisation to give the device what
    FSR 4 needs. (Windows players too: a name the editor already listed is kept once.) player / project: the player folder and
    the Unity project it was built from (default: the newest development player of this checkout)."""
    ext, platform = (".so", "Linux64") if TARGET == "linux64" else (".dll", "Win64")
    names = []
    for meta in sorted(glob.glob(os.path.join(project or paths.PROJECT, "Assets", "Plugins", "**", "*" + ext + ".meta"),
                                 recursive=True)):
        text = open(meta, encoding="utf-8").read()
        if "isPreloaded: 1" in text and platform + ":\n      enabled: 1" in text:
            base = os.path.basename(meta)[:-len(ext + ".meta")]
            names.append(base[3:] if base.startswith("lib") and ext == ".so" else base)
    if not names:
        return
    if player is None:
        players = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", TARGET + "_*", PLAYER)), key=os.path.getmtime)
        if not players:
            sys.exit("preload_plugins: no player found under Builds")
        player = os.path.dirname(players[-1])
    ggm = os.path.join(player, "Lustre_Data", "globalgamemanagers")
    if subprocess.run([sys.executable, "-I", os.path.join(paths.SETUP, "lib", "preload_plugins.py"), ggm] + names).returncode:
        sys.exit("preload_plugins failed for " + ggm)


def main():
    global LINUX_PRODUCT
    ap = argparse.ArgumentParser()
    ap.add_argument("--from", dest="start", choices=STEPS)
    ap.add_argument("--until", choices=STEPS, help="checkpoint after this sub-step; later steps run on the next invocation")
    ap.add_argument("--release", action="store_true", help="then package the new player (setup/stages/release.py)")
    ap.add_argument("--editlayer-from", metavar="LINUX_PLAYER",
                    help="Windows product builds: the Linux product player of the same commit whose edit layer the product "
                         "player takes and whose Managed/ its release is checked against (default: the newest "
                         "Builds/product_linux64_*)")
    a = ap.parse_args()
    if a.start and a.until and STEPS.index(a.start) > STEPS.index(a.until):
        ap.error("--from must not follow --until")
    if a.release and a.until and a.until != STEPS[-1]:
        ap.error("--release requires all build sub-steps")
    state_path = paths.work("build", "steps.json" if TARGET == "win64" else "steps_%s.json" % TARGET)
    done = json.load(open(state_path, encoding="utf-8")) if os.path.exists(state_path) else []
    if a.start:
        done = done[:STEPS.index(a.start)]
    elif all(s in done for s in STEPS):
        print("build: the previous build finished - building again (bundles incrementally, the player into a new folder)",
              flush=True)
        done = []
    # (an unfinished build - a failed step after the player, or an --until checkpoint - resumes at its first unfinished step)
    releasing = bool(a.release or paths.CFG.get("release_after_build")) and not (a.until and a.until != STEPS[-1])
    if releasing and product_enabled() and paths.CFG.get("ooz_helper") is None:
        sys.exit('build: a product release carries the desktop Kraken helper: setup config "ooz_helper": <Resources/ooz folder built '
                 'with native/ooz/build.py>, or "ooz_helper": false to leave it out')
    runs_product = "product" not in done and not (a.until and STEPS.index(a.until) < STEPS.index("product"))
    if TARGET != "linux64" and product_enabled() and \
            ((runs_product and paths.CFG.get("editlayer") is not False) or releasing):
        LINUX_PRODUCT = linux_product_player(a.editlayer_from)
    for name in STEPS:
        if a.until and STEPS.index(name) > STEPS.index(a.until):
            break
        if name in done:
            print("build: %s already done" % name, flush=True)
            continue
        print("build: %s" % name, flush=True)
        step(name)
        done.append(name)
        with open(state_path, "w", encoding="utf-8") as f:
            json.dump(done, f)
    if a.until and a.until != STEPS[-1]:
        next_step = STEPS[STEPS.index(a.until) + 1]
        print("build checkpoint: %s; resume with --from %s" % (a.until, next_step), flush=True)
        return
    players = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", TARGET + "_*", PLAYER)), key=os.path.getmtime)
    if players:
        prune_players([os.path.dirname(p) for p in players])
    print("build OK: %s" % (players[-1] if players else "(no %s found under Builds)" % PLAYER))
    if players and (a.release or paths.CFG.get("release_after_build")):
        if not product_enabled():
            args = ["--dev", "--player", os.path.dirname(players[-1])]
        elif TARGET != "linux64":
            args = ["--managed-like", LINUX_PRODUCT]     # (release.py refuses a Windows product package without it)
        else:
            args = []
        if product_enabled():
            ooz = paths.CFG.get("ooz_helper")
            args += ["--without-ooz"] if ooz is False else ["--ooz", os.path.abspath(ooz)]
        r = subprocess.run([sys.executable, "-I", os.path.join(HERE, "release.py")] + args)
        if r.returncode:
            sys.exit("build: the player is built, the release stage failed")


def prune_players(folders):
    """Builds/<target>_<time> folders, oldest first: keep the newest `keep_builds` (setup config, default 2; 0 = keep all) and
    point Builds/latest at the newest (a symlink; skipped where the file system cannot make one). An old player folder is several
    GB of its own (its bundle files became its own copies when a later build rewrote them, plus the IL2CPP backup folder)."""
    keep = int(paths.CFG.get("keep_builds", 2))
    newest = folders[-1]
    link = os.path.join(paths.PROJECT, "Builds", "latest")
    try:
        if os.path.islink(link) or not os.path.exists(link):
            tmp = link + ".new"
            if os.path.lexists(tmp):
                os.remove(tmp)
            os.symlink(os.path.basename(newest), tmp)
            os.replace(tmp, link)
            print("build: Builds/latest -> %s" % os.path.basename(newest), flush=True)
    except OSError as e:
        print("build: Builds/latest not updated (%s)" % e, flush=True)
    # an older player is renamed to Builds/.pruning_<name> before it is deleted: a deletion that fails part-way (its executable
    # may be gone already, so it is no longer found as a player) is finished by the next build
    for left in sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", ".pruning_" + TARGET + "_*"))):
        remove_player(left, os.path.basename(left)[len(".pruning_"):])
    if keep <= 0:
        return
    for old in folders[:-keep]:
        if player_running(old):
            # deleting it would pull the bundles out from under the running game (it loads them as it goes)
            print("build: kept the older player %s - a game started from it is running" % os.path.basename(old), flush=True)
            continue
        trash = os.path.join(os.path.dirname(old), ".pruning_" + os.path.basename(old))
        try:
            os.rename(old, trash)
        except OSError as e:
            print("build: could not remove the older player %s (%s) - the next build tries again" % (os.path.basename(old), e),
                  flush=True)
            continue
        if remove_player(trash, os.path.basename(old)):
            print("build: removed the older player %s (keep_builds = %d)" % (os.path.basename(old), keep), flush=True)


def remove_player(folder, name):
    shutil.rmtree(folder, ignore_errors=True)
    if os.path.lexists(folder):
        print("build: the older player %s is only partly removed (%s is left) - the next build tries again" % (name, folder),
              flush=True)
        return False
    return True


def player_running(folder):
    """A process started from this player folder is running (Linux / macOS: its executable or working folder is inside it,
    from /proc; Windows: its .exe cannot be opened for writing while it runs)."""
    folder = os.path.realpath(folder)
    inside = lambda p: p == folder or p.startswith(folder + os.sep)
    if os.path.isdir("/proc/self"):
        for pid in os.listdir("/proc"):
            if not pid.isdigit():
                continue
            for what in ("exe", "cwd"):
                try:
                    if inside(os.path.realpath(os.readlink("/proc/%s/%s" % (pid, what)))):
                        return True
                except OSError:
                    pass
        return False
    for name in os.listdir(folder):
        if name.lower().endswith(".exe"):
            try:
                with open(os.path.join(folder, name), "r+b"):
                    pass
            except PermissionError:
                return True
            except OSError:
                pass
    return False


if __name__ == "__main__":
    main()
