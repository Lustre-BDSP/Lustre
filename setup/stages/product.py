#!/usr/bin/env python3
"""Build step `product`: the player as players get it - no compiled game code and no game data in it (docs/PLAYER_PACKAGING.md).

The development player (steps bundles + player) is built from this checkout's Unity project, which also holds the developer's
exported game and the generated game DLL. The product player is built from a second, owned Unity project that this step assembles
(paths.product_project: <work>/product/project, or <project>.product when the work folder is inside the project) from this
checkout's own files only:
   Assets/Scripts/_Ours/Player (Lustre.Player: first-run screen, converter, generator, graft, install), the owned shader
   resources of _Ours, Assets/Plugins (vendor and native plugins; the stray Plugins/DOTween copy left out), the Wwise
   integration, the URP settings, StreamingAssets/AK + Lustre/generator (profiles only: no splice lists) + Lustre/colours, link.xml,
   Assets/Editor/LustreProduct (the builder) + LustreFsr4Redist, ProjectSettings, Packages (embedded packages copied; the
   registry packages taken from this checkout's resolved Library/PackageCache, so nothing is downloaded - or, before the
   checkout was ever opened in Unity (a new setup's gamecode stage), resolved by Unity from its packages-lock.json).
Then Unity builds it (LustreProduct.LustreProductBuild: one owned bootstrap scene, CoreCLR, Vulkan) into
Builds/product_<target>_<time>, the native preload list is completed (build.py preload_plugins) and the player's own
--build-editlayer writes the edit-layer bundle into it (setup/stages/editlayer.py). Finally the player is checked: no game
assembly, no game start-up callback, no game script assembly in its native index, no game Resources.

  python -I setup/stages/product.py [--installed-from <checkout>] [--until project|player|editlayer] [--player <folder>]
                                    [--record <profile>=<dump> ...] [--only-record]
--installed-from: where the setup-installed, git-ignored parts come from (Assets/Plugins/Cpp2IL, Assets/Plugins/Demigiant,
  Assets/Wwise, Library/PackageCache); default this checkout. --player: run only the later steps on an existing product player.
Heavy (a Unity editor run): run it under the machine's heavy-job lock.
"""
import argparse
import datetime
import glob
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "lib"))
import paths  # noqa: E402
import references  # noqa: E402
import sdl3  # noqa: E402
import kraken  # noqa: E402
import native_calls  # noqa: E402
import targets  # noqa: E402
import pe_exports  # noqa: E402
from tween_inputs import reject_legacy_tween_inputs  # noqa: E402
import tween_route  # noqa: E402

TARGET = (paths.CFG.get("build_target") or "win64").lower()
targets.need(TARGET, targets.UNITY, "product")
PLAYER = targets.PROGRAM[TARGET]
UNITY_TARGET = targets.UNITY[TARGET]
MARKER = "lustre-product.json"
GAME_ASSEMBLIES = ("Assembly-CSharp", "AssetAssistant", "nn", "DebugLog", "DOTweenPro.Scripts")
# The start-up scene's and Resources' game script names a game-free player must not carry, by the first 24 hex digits of their
# SHA-256 (the names themselves are the game's: not written down here). check_player hashes each identifier in the files.
GAME_WORD_HASHES = {"753c97f1dd19e081b337b477", "b3b1bf2f773728bc24272d9e", "a2dca3325cb7b0778ea95aef", "b236aa18da17fd02ee217841"}


def game_words(blob, hashes=None):
    """The hashes (GAME_WORD_HASHES) of the identifiers in blob that are game script names."""
    hashes = GAME_WORD_HASHES if hashes is None else hashes
    found, seen = set(), set()
    for m in re.finditer(rb"[A-Za-z_][A-Za-z0-9_]{3,63}", blob):
        word = m.group()
        if word in seen:
            continue
        seen.add(word)
        h = hashlib.sha256(word).hexdigest()[:24]
        if h in hashes:
            found.add(h)
    return sorted(found)

# (path relative to the project, root) - root "own": this checkout's sources; "installed": the setup-installed parts;
# "optional": a setup-installed part from --installed-from or else this checkout, left out when neither has it
# "local-first": a setup-installed part from --installed-from, with the files this checkout's own install has laid over it
# (the code generator: this checkout's generator.json pins its build; the .meta files can come from --installed-from)
# "converter": a setup-installed part from this checkout, else from --installed-from; the product is never built without it
ROSTER = [
    ("Assets/Scripts.meta", "own"), ("Assets/Scripts/_Ours.meta", "own"),
    ("Assets/Scripts/_Ours/Player.meta", "own"), ("Assets/Scripts/_Ours/Player", "own"),
    ("Assets/Scripts/_Ours/PcPlatform.meta", "own"), ("Assets/Scripts/_Ours/PcPlatform/Resources.meta", "own"),
    ("Assets/Scripts/_Ours/PcPlatform/Resources", "own"),
    # Linux players read Wwise's Windows bank folder and platform settings (AkBasePathGetter's hook; an asmref into AkWwise):
    # without it the sound engine does not start on Linux, and battles wait for it
    ("Assets/Scripts/_Ours/Wwise.meta", "own"), ("Assets/Scripts/_Ours/Wwise", "own"),
    ("Assets/Scripts/_Ours/Species.meta", "own"), ("Assets/Scripts/_Ours/Species/Resources.meta", "own"),
    ("Assets/Scripts/_Ours/Species/Resources", "own"),
    ("Assets/Plugins.meta", "own"),
    ("Assets/Plugins/Linux.meta", "own"), ("Assets/Plugins/Linux", "own"),
    ("Assets/Plugins/Windows.meta", "own"), ("Assets/Plugins/Windows", "own"),
    ("Assets/Plugins/macOS.meta", "own"), ("Assets/Plugins/macOS", "own"),
    ("Assets/Plugins/SharpCompress.meta", "own"), ("Assets/Plugins/SharpCompress", "own"),
    # the code generator: this checkout's install (its setup/data/generator.json pins it) when it has one, else --installed-from's
    ("Assets/Plugins/Cpp2IL.meta", "local-first"), ("Assets/Plugins/Cpp2IL", "local-first"),
    ("Assets/Plugins/Demigiant.meta", "installed"), ("Assets/Plugins/Demigiant", "installed"),
    # the shader converter (setup stage converter, git-ignored): converts the game's shaders at first start. Desktop packages
    # carry no shader pack (shaders-7), so a player without it cannot convert the game.
    ("Assets/Plugins/LustreShaderConvert.meta", "converter"), ("Assets/Plugins/LustreShaderConvert", "converter"),
    ("Assets/Wwise.meta", "installed"), ("Assets/Wwise", "installed"),
    ("Assets/WwiseSettings.xml", "installed"), ("Assets/WwiseSettings.xml.meta", "installed"),
    ("Assets/RenderPipeline.meta", "own"), ("Assets/RenderPipeline", "own"),
    ("Assets/UniversalRenderPipelineGlobalSettings.asset", "own"),
    ("Assets/UniversalRenderPipelineGlobalSettings.asset.meta", "own"),
    # the settings copied below name these by GUID (NetCodeClientAndServerSettings -> NetcodeConfig, the URP global settings ->
    # DefaultVolumeProfile): without this checkout's copies Unity makes new ones under new GUIDs, and the next run's settings
    # name the missing GUID again, so Unity adds "NetcodeConfig 1.asset" beside the earlier one
    ("Assets/NetcodeConfig.asset", "own"), ("Assets/NetcodeConfig.asset.meta", "own"),
    ("Assets/DefaultVolumeProfile.asset", "own"), ("Assets/DefaultVolumeProfile.asset.meta", "own"),
    ("Assets/StreamingAssets.meta", "own"), ("Assets/StreamingAssets/AK.meta", "own"), ("Assets/StreamingAssets/AK", "own"),
    ("Assets/StreamingAssets/Lustre.meta", "own"), ("Assets/StreamingAssets/Lustre/generator.meta", "own"),
    ("Assets/StreamingAssets/Lustre/generator", "own"),
    ("Assets/StreamingAssets/Lustre/colours.meta", "own"), ("Assets/StreamingAssets/Lustre/colours", "own"),
    ("Assets/link.xml", "own"), ("Assets/link.xml.meta", "own"),
    ("Assets/_Ours.meta", "own"), ("Assets/_Ours", "own"),
    ("Assets/Editor.meta", "own"), ("Assets/Editor/LustreProduct.meta", "own"), ("Assets/Editor/LustreProduct", "own"),
    ("Assets/Editor/LustreFsr4Redist.meta", "own"), ("Assets/Editor/LustreFsr4Redist", "own"),
    ("ProjectSettings", "own"),
    ("native/lustre_fsr4/redist", "own"),          # Fsr4Redist's input (relative to the project root)
]
# never copied: per-game derived lists that setup stages put beside the profiles
SKIP_NAMES = {"keys.txt", "keys.txt.meta"}


def editor_mode_files():
    """The definitions the setup's editor_mode puts in the development project to switch its script sources off (the scopes of
    setup/data/generated_editor_profile.json: <Root>/<Name>.asmdef + .meta). Never copied: in the product project the
    DOTween modules' definition would take them out of Assembly-CSharp-firstpass, which the edit layer and editor_mode need."""
    profile = json.load(open(os.path.join(paths.SETUP_DATA, "generated_editor_profile.json"), encoding="utf-8"))
    return {"%s/%s.asmdef%s" % (s["Root"], s["Name"], m) for s in profile.get("Scopes", []) for m in ("", ".meta")}
# made by Unity or by the builder inside the product project; kept between runs
KEEP_TOP = {"Library", "Logs", "Temp", "UserSettings", "Packages", MARKER, "Assets", "UnityProject.Build.props"}
# Compile-time path mapping (-pathmap): the PDB path and source paths the compiler writes into every DLL Unity compiles for
# the player name this machine's folders otherwise (release.py refuses such a file). Unity.Sdk imports
# <project>/UnityProject.Build.props for the project's own assemblies and Library/MSBuild/UnityProps/Player/*.props for
# every assembly of a player build, packages included; both carry the map (applied once).
PATHMAP_FILES = ("UnityProject.Build.props", os.path.join("Library", "MSBuild", "UnityProps", "Player", "LustrePathMap.props"))
KEEP_ASSETS = {"LustreProduct", "LustreProduct.meta", "DefaultNetworkPrefabs.asset", "DefaultNetworkPrefabs.asset.meta"}


def product_root():
    root = paths.product_project()
    nested = os.path.join(paths.WORK, "product", "project")
    if root != nested and os.path.isdir(nested):        # an earlier setup's copy inside the project: it breaks the Editor's compile
        print("product: removing the earlier product project %s (inside the development project)" % nested, flush=True)
        shutil.rmtree(nested)
    return root


def mirror_file(src, dst):
    """Copy when the content may differ (size or mtime); keep mtimes so Unity sees unchanged files as unchanged."""
    try:
        s, d = os.stat(src), os.stat(dst)
        if s.st_size == d.st_size and int(s.st_mtime) == int(d.st_mtime):
            return False
    except FileNotFoundError:
        pass
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    tmp = dst + ".lustre-new"
    shutil.copy2(src, tmp)
    os.replace(tmp, dst)
    return True


def skip_key(path):
    """A path as mirror's skip_files compares it: ROSTER paths use "/", os.walk the host's separator (and Windows ignores case)."""
    return os.path.normcase(os.path.normpath(path))


def mirror(src, dst, skip_dirs=(), skip_files=()):
    """src (file or folder) -> dst: changed files copied, files dst has and src has not removed. Returns (copied, removed).
    skip_files: files under src (skip_key of their paths) neither copied nor kept."""
    copied = removed = 0
    if os.path.isfile(src):
        return int(mirror_file(src, dst)), 0
    want = set()
    for dp, dn, fn in os.walk(src):
        dn[:] = [d for d in dn if os.path.join(dp, d) not in skip_dirs]
        rel = os.path.relpath(dp, src)
        for f in fn:
            if f in SKIP_NAMES or skip_key(os.path.join(dp, f)) in skip_files:
                continue
            r = os.path.normpath(os.path.join(rel, f))
            want.add(r)
            copied += mirror_file(os.path.join(dp, f), os.path.join(dst, r))
    if os.path.isdir(dst):
        for dp, dn, fn in os.walk(dst, topdown=False):
            rel = os.path.relpath(dp, dst)
            for f in fn:
                if os.path.normpath(os.path.join(rel, f)) not in want:
                    os.remove(os.path.join(dp, f))
                    removed += 1
            if dp != dst and not os.listdir(dp):
                os.rmdir(dp)
    return copied, removed


# Registry package sources fixed in the product project's embedded copies: (package, file, pattern, replacement). Each pattern
# must match exactly once in a copy that still needs it; the replacement is what is there after.
# - com.unity.netcode 7.2 (Unity 7000.0.0a23): GhostSendSystemData.m_ImportanceScalingMultiplier is `internal` with no
#   [SerializeField]. The editor writes it to NetcodeConfig.asset and the player reads it, but the player build's writer leaves it
#   out, so the player's NetcodeConfig (a preloaded asset) fails to load: "A scripted object (probably
#   Unity.Netcode.NetcodeConfig?) has a different serialization layout when loading. (Read 48 bytes but expected 312 bytes)",
#   and link play ran on a config that was never read. Marked [SerializeField], the build writes it and the asset loads.
PACKAGE_FIXES = [
    ("com.unity.netcode", os.path.join("Runtime", "Snapshot", "GhostSendSystem.cs"),
     re.compile(r"(?<!\[SerializeField\] )internal ushort m_ImportanceScalingMultiplier;"),
     "[SerializeField] internal ushort m_ImportanceScalingMultiplier;"),
]


def fix_packages(pk):
    """Apply PACKAGE_FIXES to the embedded copies under pk (the product project's Packages), right after mirror copied them. A
    source that already has the fix is left as it is; a package that is not embedded (the product project resolves it itself) or
    whose source no longer has the pattern is reported, not failed: the player's own log shows whether the layout problem is
    still there. Returns the files changed.
    mtime: the fixed file gets the copied source's mtime + 1 s. Unity misses an edit that keeps the mtime (it kept the old
    compiled Unity.NetCode.dll), and a new mtime on every run would recompile the package on every build; mirror copies the
    source back each run (the sizes differ), so source mtime + 1 is the same value every run, and it changes when the source
    does."""
    changed = 0
    for package, rel, pattern, replacement in PACKAGE_FIXES:
        path = os.path.join(pk, package, rel)
        if not os.path.isfile(path):
            print("product: %s not embedded - its fix (%s) not applied" % (package, rel), flush=True)
            continue
        with open(path, encoding="utf-8", newline="") as f:
            text = f.read()
        if replacement in text:
            continue
        found = len(pattern.findall(text))
        if found != 1:
            print("product: %s %s: the source to fix is not there (%d matches) - not changed" % (package, rel, found), flush=True)
            continue
        st = os.stat(path)
        with open(path, "w", encoding="utf-8", newline="") as f:
            f.write(pattern.sub(replacement, text))
        os.utime(path, (st.st_atime, st.st_mtime + 1))
        print("product: %s %s fixed (%s)" % (package, rel, replacement), flush=True)
        changed += 1
    return changed


def package_fix_problems(project, packages):
    """What is wrong with PACKAGE_FIXES in a set-up product project (setup test; [] = all in place). packages: the product
    project's Packages folder. Each fixed file there must have the replacement, and every source of it the checkout resolved
    (its embedded Packages/<package> or Library/PackageCache/<package>@*) must still have the pattern once or already the
    replacement: a package bump that moved or renamed the line would otherwise leave the player's NetcodeConfig unread again,
    with only a line in the setup log to say so."""
    problems = []
    for package, rel, pattern, replacement in PACKAGE_FIXES:
        copy = os.path.join(packages, package, rel)
        if not os.path.isfile(copy):
            problems.append("%s: no %s in the product project" % (package, rel))
        elif replacement not in open(copy, encoding="utf-8", newline="").read():
            problems.append("%s %s: the product copy does not have the fix (%s)" % (package, rel, replacement))
        sources = [os.path.join(project, "Packages", package)] + glob.glob(os.path.join(project, "Library", "PackageCache",
                                                                                         package + "@*"))
        for src in (os.path.join(s, rel) for s in sources):
            if not os.path.isfile(src):
                continue
            text = open(src, encoding="utf-8", newline="").read()
            if replacement not in text and len(pattern.findall(text)) != 1:
                problems.append("%s: the fix no longer applies to %s (%d matches) - update PACKAGE_FIXES"
                                % (package, src, len(pattern.findall(text))))
    return problems


def lock_packages(installed):
    """The registry packages the checkout resolved: name -> folder in its Library/PackageCache. None when the checkout was
    never opened in Unity (a new setup builds the product player before that, stage gamecode): then the product project
    resolves them itself from the checkout's packages-lock.json (Unity's package registry)."""
    lock = json.load(open(os.path.join(paths.PROJECT, "Packages", "packages-lock.json"), encoding="utf-8"))["dependencies"]
    cache = os.path.join(installed, "Library", "PackageCache")
    if not os.path.isdir(cache):
        return None
    found, missing = {}, []
    for name, info in sorted(lock.items()):
        if info.get("source") != "registry":
            continue
        dirs = sorted(glob.glob(os.path.join(cache, name + "@*")), key=os.path.getmtime)
        dirs = [d for d in dirs if os.path.isfile(os.path.join(d, "package.json"))
                and json.load(open(os.path.join(d, "package.json"), encoding="utf-8")).get("version") == info.get("version")]
        if dirs:
            found[name] = dirs[-1]
        else:
            missing.append("%s %s" % (name, info.get("version")))
    if missing:
        sys.exit("product: these registry packages are not resolved in %s (open the project in Unity once): %s"
                 % (cache, ", ".join(missing)))
    return found


TEXT_ASSETS = (".asset", ".prefab", ".unity", ".mat", ".xml", ".json", ".controller", ".anim", ".playable")


def own_wwise_guids(root):
    """The Wwise integration's .meta files (the wwise stage's, which this checkout does not track) get GUIDs of this project's own in the product project -
    the MD5 of "lustre-product:<path>", the rule the wwise stage gives a new setup's (so there this changes nothing) - and the
    project's text assets that name an old one are pointed at the new one. A setup made before that rule keeps uDPR's GUIDs in its
    development project; the product project does not."""
    import hashlib
    import re
    tracked = set(subprocess.run(["git", "-C", paths.PROJECT, "ls-files", "Assets/Wwise"], capture_output=True, text=True,
                                 check=True).stdout.split("\n"))
    files = []
    for top, _, names in os.walk(os.path.join(root, "Assets", "Wwise")):
        for n in names:
            rel = os.path.relpath(os.path.join(top, n), root).replace(os.sep, "/")
            # (not the settings assets wwise_settings creates in ScriptableObjects/: they keep their identities)
            if n.endswith(".meta") and rel not in tracked and not rel.startswith("Assets/Wwise/ScriptableObjects/"):
                files.append(rel)
    remap = {}
    changed = 0
    for rel in sorted(files):
        p = os.path.join(root, rel)
        text = open(p, encoding="utf-8").read()
        m = re.search(r"^guid: ([0-9a-f]{32})$", text, re.M)
        if not m:
            continue
        new = hashlib.md5(("lustre-product:" + rel).encode("utf-8")).hexdigest()
        if m.group(1) != new:
            remap[m.group(1)] = new
            open(p, "w", encoding="utf-8", newline="").write(text[:m.start(1)] + new + text[m.end(1):])
            changed += 1
    if remap:
        pattern = re.compile("|".join(remap))
        for top, _, names in os.walk(os.path.join(root, "Assets")):
            for n in names:
                if not n.endswith(TEXT_ASSETS):
                    continue
                p = os.path.join(top, n)
                text = open(p, encoding="utf-8", errors="surrogateescape").read()
                new_text = pattern.sub(lambda m: remap[m.group(0)], text)
                if new_text != text:
                    open(p, "w", encoding="utf-8", errors="surrogateescape", newline="").write(new_text)
                    changed += 1
    if changed:
        print("product: %d Wwise .meta GUIDs replaced by the project's own (+ the assets naming them)" % len(remap), flush=True)
    return changed


def write_folder_meta(dst, rel):
    """A folder's .meta with this project's GUID for <rel> (md5 of "lustre-product:<rel>"), written when its text differs."""
    text = ("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n"
            "  assetBundleName: \n  assetBundleVariant: \n") % hashlib.md5(("lustre-product:" + rel).encode("utf-8")).hexdigest()
    if os.path.isfile(dst) and open(dst, encoding="utf-8", newline="").read() == text:
        return 0
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8", newline="") as f:
        f.write(text)
    return 1


CONVERTER = "Assets/Plugins/LustreShaderConvert"


def converter_state(project):
    """Whether a project's converter install is the one this checkout pins (setup/data/shader_converter.json)."""
    import importlib.util
    spec = importlib.util.spec_from_file_location("shader_convert", os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                                                                  "shader_convert.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    try:
        diff = module.stale(module.Path(project))
    except SystemExit as e:
        return "not checked: %s" % e
    return "the pinned one" if not diff else "NOT the pinned one: %d files differ, e.g. %s" % (len(diff), diff[0])


PINNED = "the pinned one"
# what a converter install needs to work in a player of this target: the translator, the target's native compiler and the
# writer's registration (without it the player has no shader writer, and a desktop package carries no shaders.pack)
CONVERTER_NEEDS = ["Lustre.ShaderXlate.dll", "Sources/Registration.cs"] + {
    "win64": ["Windows/x86_64/lustre_shader_compiler.dll"], "linux64": ["Linux/x86_64/liblustre_shader_compiler.so"],
    "macos": ["macOS/arm64/liblustre_shader_compiler.dylib", "macOS/arm64/liblustre_shader_msl.dylib"],
    "android": ["Android/arm64-v8a/liblustre_shader_compiler.so"],
    "ios": ["iOS/arm64/liblustre_shader_compiler.a", "iOS/arm64/liblustre_shader_msl.a"]}.get(TARGET, [])


def converter_problems(project, custom=False):
    """Why a project's converter install cannot go into this target's player ([] = it can): a missing part, or (without
    --custom-converter) not this checkout's pinned build."""
    root = os.path.join(project, CONVERTER)
    missing = ["no " + n for n in CONVERTER_NEEDS if not os.path.isfile(os.path.join(root, n))]
    if missing:
        return missing
    state = converter_state(project)
    return [] if state == PINNED or custom else [state]


def pick_converter(installed, custom):
    """The project whose converter install the product copies: the first one (this checkout, then --installed-from) that is
    complete for this target and this checkout's pinned build; with --custom-converter, else the first complete one."""
    bases = list(dict.fromkeys((paths.PROJECT, installed)))
    tried = {b: converter_problems(b) for b in bases}
    for b in bases:
        if not tried[b]:
            return b
    for b in bases:
        if custom and not converter_problems(b, custom=True):
            return b
    sys.exit("product: no usable shader converter for a %s player:\n%s\nrun setup stage converter (setup/setup.py --only "
             "converter); a converter build of your own needs --custom-converter" % (
                 TARGET, "\n".join("  %s: %s" % (b, "; ".join(tried[b])) for b in bases)))


MAC_SOUND = "Assets/Plugins/macOS/libAkSoundEngine.dylib"
WWISE_MAC = "Assets/Wwise/Deployment/Plugins/Mac"


def mac_sound(root, silent):
    """A Mac player's sound library. Unity's Mac players are Apple silicon only: a Wwise integration whose Mac library has no arm64
    code (2019.2.5: Intel only) cannot be loaded, so it is left out, and the player gets the libraries given with --mac-sound: the folder
    native/ios_sound_on_mac/build.py wrote (Wwise's iOS engine), or the one library of native/silent_sound (plays nothing)."""
    import macsign  # noqa: E402
    own = os.path.join(root, WWISE_MAC, "Release", "AkSoundEngine.bundle", "Contents", "MacOS", "AkSoundEngine")
    if os.path.isfile(own) and not silent:
        with open(own, "rb") as f:
            if macsign.arm64_slice(f.read()):
                return
    for name in (WWISE_MAC, WWISE_MAC + ".meta"):
        path = os.path.join(root, name)
        shutil.rmtree(path, ignore_errors=True) if os.path.isdir(path) else os.path.exists(path) and os.remove(path)
    if not silent:
        sys.exit("product: this Wwise integration has no Apple silicon library (Wwise 2019.2.8 is the first with one); give --mac-sound "
                 "<folder made by native/ios_sound_on_mac/build.py, or for silence the library made by native/silent_sound/build.py>")
    folder = os.path.dirname(MAC_SOUND)
    libraries = [os.path.join(silent, n) for n in ("libAkSoundEngine.dylib", "libLustreSound.dylib")] if os.path.isdir(silent) else [silent]
    os.makedirs(os.path.join(root, folder), exist_ok=True)
    for old in os.listdir(os.path.join(root, folder)):               # (an earlier run's other kind of sound)
        if old.split(".")[0] in ("libAkSoundEngine", "libLustreSound"):
            os.remove(os.path.join(root, folder, old))
    for library in libraries:
        rel = folder + "/" + ("libLustreSound.dylib" if library.endswith("libLustreSound.dylib") else os.path.basename(MAC_SOUND))
        shutil.copyfile(library, os.path.join(root, rel))
        with open(os.path.join(root, rel + ".meta"), "w", encoding="utf-8", newline="\n") as f:
            f.write(MAC_PLUGIN_META % hashlib.md5(("lustre-product:" + rel + ".meta").encode("utf-8")).hexdigest())
    print("product: Mac sound from %s%s" % (silent, "" if len(libraries) > 1 else " (SILENT: no sound)"), flush=True)


IOS_SOUND = "Assets/Plugins/iOS/libAkSoundEngine.a"
IOS_LOG = "Assets/Plugins/iOS/LustrePhone.m"          # (native/ios_app: the log and what a crash leaves in it)
IOS_CHOOSER = "Assets/Plugins/iOS/LustreChooser.m"    # (native/ios_app: the system's file and folder chooser)
IOS_SOUND_API = "Assets/Wwise/Deployment/API/Generated/iOS"


def phone_kraken(root):
    """The National Dex import's decoder in a phone's project, with its committed import settings. (Assets/Plugins/iOS and /Android are not on the roster:
    they also hold what this file writes itself)"""
    rel = kraken.pin(TARGET)["path"]
    for name in (rel, rel + ".meta"):
        to = os.path.join(root, *name.split("/"))
        os.makedirs(os.path.dirname(to), exist_ok=True)
        shutil.copyfile(os.path.join(paths.PROJECT, *name.split("/")), to)


def ios_sound(root, folder):
    """An iOS player's sound: the static library and the C# files native/ios_sound/build.py made from the user's own Wwise."""
    if not folder or not os.path.isfile(os.path.join(folder, "libAkSoundEngine.a")):
        sys.exit("product: an iOS build needs --ios-sound <folder made by native/ios_sound/build.py>")
    def own_meta(rel, text):
        with open(os.path.join(root, rel + ".meta"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text % hashlib.md5(("lustre-product:" + rel + ".meta").encode("utf-8")).hexdigest())
    os.makedirs(os.path.join(root, os.path.dirname(IOS_SOUND)), exist_ok=True)
    shutil.copyfile(os.path.join(folder, "libAkSoundEngine.a"), os.path.join(root, IOS_SOUND))
    with open(os.path.join(folder, "frameworks.txt"), encoding="utf-8") as f:
        frameworks = "".join(name + ";" for name in f.read().split())
    own_meta(IOS_SOUND, IOS_PLUGIN_META.replace("FRAMEWORKS", frameworks))
    shutil.copyfile(os.path.join(paths.PROJECT, "native", "ios_app", "LustrePhone.m"), os.path.join(root, IOS_LOG))
    own_meta(IOS_LOG, IOS_PLUGIN_META.replace("FRAMEWORKS", ""))
    shutil.copyfile(os.path.join(paths.PROJECT, "native", "ios_app", "LustreChooser.m"), os.path.join(root, IOS_CHOOSER))
    own_meta(IOS_CHOOSER, IOS_PLUGIN_META.replace("FRAMEWORKS", "UniformTypeIdentifiers;").replace("CompileFlags: ", "CompileFlags: -fobjc-arc"))
    shutil.rmtree(os.path.join(root, IOS_SOUND_API), ignore_errors=True)
    os.makedirs(os.path.join(root, IOS_SOUND_API))
    for name in sorted(os.listdir(os.path.join(folder, "API", "iOS"))):
        rel = IOS_SOUND_API + "/" + name
        shutil.copyfile(os.path.join(folder, "API", "iOS", name), os.path.join(root, rel))
        own_meta(rel, "fileFormatVersion: 2\nguid: %s\n")
    print("product: iOS sound from " + folder, flush=True)


ANDROID_LIBS = "Assets/Plugins/Android/libs/arm64-v8a"


def product_notice(player, target):
    """The free DOTween's notice in a player built with it, from the project that supplied its library."""
    data = os.path.join(player, targets.DATA[target])
    location = {"android": "Lustre", "ios": "Raw/Lustre"}.get(target, "StreamingAssets/Lustre")
    return os.path.join(data, location, "licenses", "DOTween", "readme.txt")


def keep_product_notice(project, player, target):
    """Only for the free DOTween: its terms ask for the notice to come along."""
    if tween_route.of_project(project) != tween_route.FREE:
        return
    source = os.path.join(project, "Assets", "Plugins", "Demigiant", "DOTween", "readme.txt")
    if not os.path.isfile(source):
        sys.exit("product: the free DOTween has no readme.txt in the project: run the stage dotween_standard again")
    notice = product_notice(player, target)
    os.makedirs(os.path.dirname(notice), exist_ok=True)
    shutil.copyfile(source, notice)


def phone_licences(folder, route=tween_route.PRO):
    """The licence texts of what the app contains, into its own files (folder: the Lustre folder of them), as a computer's package has them."""
    sys.path.insert(0, HERE)
    import release  # noqa: E402
    for name in ("LICENSE", "THIRD_PARTY.md"):
        shutil.copyfile(os.path.join(paths.PROJECT, name), os.path.join(folder, name))
    licences = os.path.join(folder, "licenses")
    release.add_licences(licences, TARGET, os.path.join(licences, "DOTween", "readme.txt") if route == tween_route.FREE else None)
    if TARGET == "android":                                  # (C++'s runtime in our libraries, from Android's NDK)
        shutil.copyfile(os.path.join(paths.PROJECT, "native", "shader_compiler", "notices", "llvm-mingw", "LICENSE.llvm.txt"),
                        os.path.join(folder, "licenses", "LLVM-LICENSE.txt"))


def android_sound(root):
    """An Android player's sound: Wwise's own Android libraries and C# files, from the user's integration (the setup's config "wwise"). Release, never
    Profile: that one opens a port for Wwise's profiler."""
    base = os.path.join(paths.CFG.get("wwise") or "", "Assets", "Wwise", "Deployment")
    libs = [os.path.join(base, "Plugins", "Android", "arm64-v8a", *n) for n in (("Release", "libAkSoundEngine.so"), ("DSP", "libAkFlanger.so"))]
    if not all(os.path.isfile(p) for p in libs):
        sys.exit("product: no Wwise libraries for Android in %s: add the platform Android to the integration (Wwise Launcher) and name it as "
                 "\"wwise\" in the setup's config" % (base or "the config"))
    def own(rel, text):
        with open(os.path.join(root, rel + ".meta"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text % hashlib.md5(("lustre-product:" + rel + ".meta").encode("utf-8")).hexdigest())
    os.makedirs(os.path.join(root, ANDROID_LIBS), exist_ok=True)
    for p in libs:
        rel = ANDROID_LIBS + "/" + os.path.basename(p)
        shutil.copyfile(p, os.path.join(root, rel))
        own(rel, ANDROID_PLUGIN_META)
    for part in ("Generated", "Handwritten"):
        to = "Assets/Wwise/Deployment/API/%s/Android" % part
        shutil.rmtree(os.path.join(root, to), ignore_errors=True)
        os.makedirs(os.path.join(root, to))
        for name in sorted(os.listdir(os.path.join(base, "API", part, "Android"))):
            if name.endswith(".cs"):
                shutil.copyfile(os.path.join(base, "API", part, "Android", name), os.path.join(root, to, name))
                own(to + "/" + name, "fileFormatVersion: 2\nguid: %s\n")
    print("product: Android sound from " + base, flush=True)


def finish_android(project, desktop, package, apk, key, debuggable, password_file=None, free_dotween=False):
    import android_app  # noqa: E402
    route = phone_converter(os.path.join(targets.data(project), "Lustre"), desktop, package, android=True, free_dotween=free_dotween)
    phone_licences(os.path.join(targets.data(project), "Lustre"), route)
    android_app.finish(project, paths.unity(), "org.lustre.lustre", debuggable)
    check_native_calls(project)
    if not apk:
        return
    android_app.build(project, paths.unity(), apk, key or paths.work("android", "test.keystore"), password_file)
    import release  # noqa: E402
    problems = android_app.check(apk, paths.unity(), debuggable)
    if problems:
        sys.exit("product: %s:\n  %s" % (apk, "\n  ".join(problems[:40])))
    print("product: %s, sha256 %s" % (apk, android_app.sha256(apk)), flush=True)


def player_route(player):
    """Which DOTween a desktop player was built with (setup/lib/tween_route.py); stops at one with parts of both."""
    try:
        return tween_route.of_player(managed_dir(player), os.path.join(targets.data(player), "StreamingAssets", "Lustre", "editlayer"))
    except ValueError as error:
        sys.exit("product: %s" % error)


def phone_converter(folder, desktop, package, *, android=False, free_dotween=False):
    """Use a same-source product player's edit layer and references, and a finished package's script layouts. Returns the DOTween
    they were built with; the free one only with --free-dotween."""
    platform = player_target(desktop)
    if platform != "linux64" and not (android and platform == "win64"):
        sys.exit("product: the phone converter needs a " + ("Linux or Windows" if android else "Linux") + " product player")
    source = os.path.join(targets.data(desktop), "StreamingAssets", "Lustre", "editlayer")
    if not os.path.isfile(os.path.join(source, "manifest.tsv")):
        sys.exit("product: %s has no edit layer" % desktop)
    packs = os.path.join(targets.data(package), "StreamingAssets", "Lustre", "converter")
    if not os.path.isfile(os.path.join(packs, "scripts.pack")):
        sys.exit("product: %s has no converter/scripts.pack: supply a finished desktop package" % package)
    route = player_route(desktop)
    try:
        tween_route.same(route, tween_route.pack_route(os.path.join(packs, "scripts.pack")), "%s and %s" % (desktop, package))
    except ValueError as error:
        sys.exit("product: %s" % error)
    if route == tween_route.FREE and not free_dotween:
        sys.exit("product: %s: %s" % (desktop, tween_route.NOT_RELEASED))
    mirror(packs, os.path.join(folder, "converter"))
    mirror(source, os.path.join(folder, "editlayer"))
    references.make(managed_dir(desktop), os.path.join(folder, "references"))
    return route


def check_native_calls(project):
    """Every native library and function the app calls is in its project (setup/lib/native_calls.py): on Android a missing one would show only when it is called."""
    problems = native_calls.problems(project, TARGET)
    if problems:
        sys.exit("product: %s calls what it does not hold:\n  %s" % (project, "\n  ".join(problems[:40])))


def finish_ios(project, linux, package, more_memory=False, free_dotween=False):
    """The exported Xcode project's last steps: what it converts the game with, and what Xcode would complain about."""
    route = phone_converter(os.path.join(targets.data(project), "Raw", "Lustre"), linux, package, free_dotween=free_dotween)
    phone_licences(os.path.join(targets.data(project), "Raw", "Lustre"), route)
    check_kraken(project, "ios")
    check_native_calls(project)
    if subprocess.run([sys.executable, "-I", os.path.join(HERE, "..", "lib", "xcode_fix.py"), project, "--icon",
                       os.path.join(paths.PROJECT, "native", "ios_app", "icon_1024.png")] + (["--more-memory"] if more_memory else [])).returncode:
        sys.exit("product: the Xcode project could not be finished")
    shutil.copy(os.path.join(paths.PROJECT, "native", "ios_app", "make_ipa.command"), project)      # (copies its mode too: it is started with a double-click)


IOS_PLUGIN_META = """fileFormatVersion: 2
guid: %s
PluginImporter:
  externalObjects: {}
  serializedVersion: 3
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
    Any:
      enabled: 0
      settings: {}
    Editor:
      enabled: 0
      settings:
        DefaultValueInitialized: true
    iOS:
      enabled: 1
      settings:
        AddToEmbeddedBinaries: false
        CPU: ARM64
        CompileFlags: 
        FrameworkDependencies: FRAMEWORKS
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


ANDROID_PLUGIN_META = IOS_PLUGIN_META.replace("""    iOS:
      enabled: 1
      settings:
        AddToEmbeddedBinaries: false
        CPU: ARM64
        CompileFlags: 
        FrameworkDependencies: FRAMEWORKS
""", """    Android:
      enabled: 1
      settings:
        AndroidSharedLibraryType: Executable
        CPU: ARM64
""")


MAC_PLUGIN_META = """fileFormatVersion: 2
guid: %s
PluginImporter:
  externalObjects: {}
  serializedVersion: 3
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
    Any:
      enabled: 0
      settings: {}
    Editor:
      enabled: 0
      settings:
        DefaultValueInitialized: true
    OSXUniversal:
      enabled: 1
      settings:
        CPU: AnyCPU
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def make_project(installed, custom_converter=False, silent_sound=None, phone_sound=None):
    root = product_root()
    route = tween_route.of_project(installed)
    if route == tween_route.FREE:
        try:
            reject_legacy_tween_inputs(os.path.join(installed, "Assets", "Plugins"))
        except ValueError as error:
            sys.exit("product: %s" % error)
    print("product: with %s, as %s" % (tween_route.NAMES[route], installed), flush=True)
    conv_base = pick_converter(installed, custom_converter)
    os.makedirs(root, exist_ok=True)
    total_c = total_r = 0
    skip = {skip_key(os.path.join(base, f)) for base in {paths.PROJECT, installed} for f in editor_mode_files()}
    for rel, which in ROSTER:
        base = paths.PROJECT if which == "own" else installed
        if which == "optional" and not os.path.exists(os.path.join(base, rel)):
            base = paths.PROJECT
        if which == "converter":
            base = conv_base
            if rel == CONVERTER:
                print("product: shader converter from %s (%s)" % (base, converter_state(base)), flush=True)
        src = os.path.join(base, rel)
        if not os.path.exists(src) and rel.endswith(".meta") and os.path.isdir(src[:-5]):
            # an installed folder no Unity import has given its .meta yet (a new setup's gamecode stage runs before the
            # project's first import): this project's own, by the md5 rule own_wwise_guids applies
            total_c += write_folder_meta(os.path.join(root, rel), rel)
            continue
        if not os.path.exists(src):
            if which == "optional":                       # (an earlier copy must not be built)
                stale = os.path.join(root, rel)
                if os.path.isdir(stale):
                    shutil.rmtree(stale)
                elif os.path.exists(stale):
                    os.remove(stale)
                continue
            if which in ("installed", "local-first") or rel.startswith(("Assets/Scripts", "ProjectSettings", "Assets/Editor/LustreProduct")):
                sys.exit("product: %s is missing in %s%s" % (rel, base, " (run the setup stages that install it)"
                                                             if which != "own" else ""))
            continue
        c, r = mirror(src, os.path.join(root, rel), skip_files=skip)
        local = os.path.join(paths.PROJECT, rel)
        if which == "local-first" and base != paths.PROJECT and os.path.exists(local):
            if os.path.isfile(local):
                c += mirror_file(local, os.path.join(root, rel))
            else:
                for dp, _dn, fn in os.walk(local):
                    for f in fn:
                        if f not in SKIP_NAMES and skip_key(os.path.join(dp, f)) not in skip:
                            r_ = os.path.relpath(os.path.join(dp, f), local)
                            c += mirror_file(os.path.join(dp, f), os.path.join(root, rel, r_))
            print("product: %s from this checkout's install" % rel, flush=True)
        total_c += c
        total_r += r
    total_c += own_wwise_guids(root)
    # the approval goes with what was copied: the product project's own converter must pass the same check as its source
    copied = converter_problems(root, custom_converter)
    if copied:
        sys.exit("product: the converter copied into %s is not usable: %s" % (root, "; ".join(copied)))
    # Assets: remove what is no longer on the roster (a stale copy must never be built)
    tops = {rel.split("/")[1] for rel, _ in ROSTER if rel.startswith("Assets/") and rel.count("/") >= 1}
    for name in os.listdir(os.path.join(root, "Assets")):
        if name not in tops and name not in KEEP_ASSETS:
            p = os.path.join(root, "Assets", name)
            shutil.rmtree(p) if os.path.isdir(p) else os.remove(p)
            total_r += 1
    # Packages: the checkout's manifest (minus IDE integration), its embedded packages, the registry ones as embedded copies
    pk = os.path.join(root, "Packages")
    os.makedirs(pk, exist_ok=True)
    manifest = json.load(open(os.path.join(paths.PROJECT, "Packages", "manifest.json"), encoding="utf-8"))
    manifest["dependencies"].pop("com.unity.ide.visualstudio", None)
    want = {"manifest.json"}
    for name in sorted(os.listdir(os.path.join(paths.PROJECT, "Packages"))):
        src = os.path.join(paths.PROJECT, "Packages", name)
        if os.path.isdir(src):
            want.add(name)
            c, r = mirror(src, os.path.join(pk, name))
            total_c += c
            total_r += r
    registry = lock_packages(installed)
    if registry is None:
        print("product: %s has no Library/PackageCache yet - the product project resolves the registry packages from its "
              "packages-lock.json" % installed, flush=True)
        lock = json.load(open(os.path.join(paths.PROJECT, "Packages", "packages-lock.json"), encoding="utf-8"))
        lock["dependencies"].pop("com.unity.ide.visualstudio", None)
        text = json.dumps(lock, indent=2) + "\n"
        lp = os.path.join(pk, "packages-lock.json")
        if not os.path.exists(lp) or open(lp, encoding="utf-8").read() != text:
            open(lp, "w", encoding="utf-8", newline="\n").write(text)
    for name, src in (registry or {}).items():
        if name == "com.unity.ide.visualstudio" or name in want:
            continue
        want.add(name)
        c, r = mirror(src, os.path.join(pk, name))
        total_c += c
        total_r += r
    total_c += fix_packages(pk)
    text = json.dumps(manifest, indent=2) + "\n"
    mp = os.path.join(pk, "manifest.json")
    if not os.path.exists(mp) or open(mp, encoding="utf-8").read() != text:
        open(mp, "w", encoding="utf-8", newline="\n").write(text)
    for name in os.listdir(pk):
        if name not in want and name != "packages-lock.json":
            p = os.path.join(pk, name)
            shutil.rmtree(p) if os.path.isdir(p) else os.remove(p)
    head = subprocess.run(["git", "-C", paths.PROJECT, "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
    json.dump({"source": paths.PROJECT, "installed_from": installed, "commit": head,
               "made": datetime.datetime.now().isoformat(timespec="seconds"),
               # (the fixes this setup handles: the setup test checks a product project for those, not for newer ones)
               "package_fixes": [package + "/" + rel.replace(os.sep, "/") for package, rel, _, _ in PACKAGE_FIXES]},
              open(os.path.join(root, MARKER), "w", encoding="utf-8"), indent=1)
    if TARGET == "macos":
        mac_sound(root, silent_sound)
    if TARGET == "ios":
        ios_sound(root, phone_sound)
    if TARGET == "android":
        android_sound(root)
    if TARGET in ("ios", "android"):
        phone_kraken(root)
    write_pathmap(root)
    print("product: project %s (%d files copied, %d removed)" % (root, total_c, total_r), flush=True)
    return root


def pathmap_props(root):
    """The MSBuild props that map the project folder and the home folder to neutral prefixes (PATHMAP_FILES)."""
    def esc(path):
        return path.replace("%", "%25").replace(";", "%3B").replace("$", "%24").replace("@", "%40").replace("'", "%27")
    pairs = [(os.path.realpath(root), "/_/"), (os.path.realpath(os.path.expanduser("~")), "/_home/")]
    if os.path.abspath(root) != os.path.realpath(root):
        pairs.insert(1, (os.path.abspath(root), "/_/"))
    value = ",".join("%s=%s" % (esc(os.path.join(src, "")), dst) for src, dst in pairs)     # (most specific first)
    return ("<Project>\n  <!-- written by setup/stages/product.py: no build machine paths in the player's DLLs -->\n"
            "  <PropertyGroup Condition=\"'$(_LustrePathMap)' != 'true'\">\n"
            "    <_LustrePathMap>true</_LustrePathMap>\n"
            "    <PathMap Condition=\"'$(PathMap)' == ''\">%s</PathMap>\n"
            "    <PathMap Condition=\"'$(PathMap)' != '' and !$(PathMap.Contains('%s'))\">$(PathMap),%s</PathMap>\n"
            "  </PropertyGroup>\n</Project>\n") % (value, esc(os.path.join(os.path.realpath(root), "")), value)


def write_pathmap(root):
    text = pathmap_props(root)
    for rel in PATHMAP_FILES:
        p = os.path.join(root, rel)
        os.makedirs(os.path.dirname(p), exist_ok=True)
        if not os.path.exists(p) or open(p, encoding="utf-8").read() != text:
            with open(p, "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
    # Unity's up-to-date check does not see a changed map: an assembly whose sources did not change keeps its old player build
    # (and the paths in it). When the map changes, the player builds' outputs go once, so every assembly is compiled with it.
    stamp = os.path.join(root, "Library", "MSBuild", "lustre_pathmap.txt")
    if not os.path.exists(stamp) or open(stamp, encoding="utf-8").read() != text:
        gone = 0
        for kind in ("obj", "bin"):
            for d in glob.glob(os.path.join(root, "Library", "MSBuild", kind, "*", "Standalone*")):
                shutil.rmtree(d, ignore_errors=True)
                gone += 1
        with open(stamp, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        print("product: path map changed - %d player build outputs cleared (compiled again with it)" % gone, flush=True)


def build_player(root):
    write_pathmap(root)                    # (again here: Unity may have regenerated Library/MSBuild since make_project)
    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    out = os.path.join(paths.PROJECT, "Builds", "product_%s_%s" % (TARGET, stamp))
    log = paths.work("logs", "unity_product_%s.log" % stamp)
    cmd = [paths.unity(), "-projectPath", root, "-logFile", log, "-buildTarget", UNITY_TARGET,
           "-executeMethod", "LustreProduct.LustreProductBuild.Build", "-batchmode", "-nographics"]
    with open(os.path.join(os.path.dirname(WINDOWS_LAUNCHER), "VERSION"), encoding="utf-8") as f:
        version = re.search(r"^version=(\d+\.\d+\.\d+)$", f.read(), re.M).group(1)
    env = dict(os.environ, LUSTRE_PRODUCT_OUT=out, LUSTRE_PRODUCT_VERSION=version)
    print(">> " + " ".join(cmd), flush=True)
    t0 = time.time()
    rc = subprocess.run(cmd, env=env, stdin=subprocess.DEVNULL).returncode
    txt = open(log, encoding="utf-8", errors="replace").read() if os.path.exists(log) else ""
    ok = rc == 0 and ("LUSTRE_PRODUCT_BUILD OK " + out) in txt and "Scripts have compiler errors" not in txt
    # a build callback that throws while Unity sets them up (URP's shader preprocessor on a renderer feature it cannot
    # load) still gives a player - one without URP's runtime settings, whose render pipeline never starts
    if "BuildPipelineInterfaces.InitializeBuildCallbacks" in txt:
        print("product: a build callback failed to initialise (see 'InitializeBuildCallbacks' in the log)", flush=True)
        ok = False
    print("product: Unity exit %d after %.1f min -> %s (log %s)" % (rc, (time.time() - t0) / 60, "OK" if ok else "FAILED", log),
          flush=True)
    if not ok:
        for line in txt.splitlines():
            if "error CS" in line or "LUSTRE_PRODUCT_BUILD FAILED" in line:
                print("  " + line[:300])
        sys.exit("product: the player build failed - " + log)
    keep_product_notice(root, out, TARGET)
    return out


WINDOWS_LAUNCHER = os.path.join(paths.PROJECT, "native", "windows_launcher", "bin")


def sha256_file(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def launcher_sha256():
    """The SHA-256 native/windows_launcher/bin/SHA256SUMS records for Lustre.exe."""
    with open(os.path.join(WINDOWS_LAUNCHER, "SHA256SUMS"), encoding="utf-8") as f:
        for line in f:
            parts = line.split()
            if len(parts) == 2 and parts[1].endswith("Lustre.exe"):
                return parts[0]
    sys.exit("product: native/windows_launcher/bin/SHA256SUMS names no Lustre.exe")


def launcher_exports(path):
    try:
        return pe_exports.exports(path)
    except (OSError, ValueError) as e:
        sys.exit("product: %s cannot be read: %s" % (path, e))


def check_launcher_exports(exe, unitys):
    """Our Lustre.exe exports all that the one Unity built for this player does, with the same values. They change with the Unity
    version, and nothing says so when one is wrong: Lustre 1 named the Direct3D 12 of an older Unity (619 for 620), and on an AMD
    card under Windows no Vulkan swapchain could be made: a black or white window, without an error."""
    ours, theirs = launcher_exports(exe), launcher_exports(unitys)
    if not theirs:
        sys.exit("product: %s exports nothing - not the executable Unity builds" % unitys)
    wrong = ["%s is %r there, %s here" % (name, value, repr(ours[name]) if name in ours else "missing")
             for name, value in sorted(theirs.items()) if name not in ours or ours[name] != value]
    if wrong:
        sys.exit("product: native/windows_launcher does not export what this Unity's own executable does: %s - correct launcher.c "
                 "and rebuild it with build.sh" % "; ".join(wrong))


def check_direct3d(player):
    """The Direct3D 12 a Windows player brings (D3D12/D3D12Core.dll) is the one its Lustre.exe names."""
    core = os.path.join(player, "D3D12", "D3D12Core.dll")
    named = launcher_exports(os.path.join(player, "Lustre.exe")).get("D3D12SDKVersion")
    brought = launcher_exports(core).get("D3D12SDKVersion")
    if named is None or named != brought:
        sys.exit("product: Lustre.exe names Direct3D 12 version %s, but %s is %s" % (named, core, brought))


def install_windows_launcher(player):
    """Windows players: Lustre's own Lustre.exe (native/windows_launcher: Unity's executable plus the user folder for Unity's log,
    temporary cache and crash reports, and no engine prefs left in the registry) in place of the one Unity built, which it is
    compared with first."""
    src = os.path.join(WINDOWS_LAUNCHER, "Lustre.exe")
    if sha256_file(src) != launcher_sha256():
        sys.exit("product: native/windows_launcher/bin/Lustre.exe does not match its SHA256SUMS (rebuild it with build.sh)")
    dst = os.path.join(player, "Lustre.exe")
    check_launcher_exports(src, dst)
    os.unlink(dst)
    shutil.copy2(src, dst)
    check_direct3d(player)
    print("product: our Lustre.exe installed (native/windows_launcher)", flush=True)


def seal_mac(player):
    """A Mac player's last step: the app sealed and signed over the files it holds now (setup/lib/macsign.py)."""
    if player_target(player) != "macos":
        return
    import macsign  # noqa: E402
    app = os.path.join(player, targets.APP)
    # Unity makes the app's icon from the free drop; a Mac's stands on the rounded square (tools/icon)
    icon = os.path.join(app, "Contents", "Resources", "PlayerIcon.icns")
    if not os.path.isfile(icon):
        sys.exit("product: the app has no PlayerIcon.icns to replace")
    shutil.copyfile(os.path.join(paths.PROJECT, "native", "mac_app", "Lustre.icns"), icon)
    files = macsign.sign_app(app)
    problems = macsign.check_app(app)
    if problems:
        sys.exit("product: the app's signature does not hold: " + "; ".join(problems[:5]))
    print("product: %s sealed (%d files) and signed ad hoc" % (app, files), flush=True)


def check_launcher(player):
    """Unity's own files beside the game too: a Windows player starts through our Lustre.exe, a Linux one through a Lustre.sh
    that gives Unity the user folder's log and temporary cache (LustreProductBuild.LinuxLauncher). Refuse the player otherwise
    (one built before ship/portable)."""
    if player_target(player) == "macos":
        return                      # (no launcher of ours yet: Unity's log and preferences stay in the user's Library folder)
    exe = os.path.join(player, "Lustre.exe")
    if os.path.exists(exe):
        if sha256_file(exe) != launcher_sha256():
            sys.exit("product: %s is not our Lustre.exe (native/windows_launcher) - Unity's own would keep its log, cache and "
                     "prefs in the user's profile" % exe)
        check_direct3d(player)
        return
    sh = os.path.join(player, "Lustre.sh")
    text = ""
    if os.path.isfile(sh):
        with open(sh, encoding="utf-8") as f:
            text = f.read()
    if 'export TMPDIR="$user/cache"' not in text or '-logFile "$user/logs/Lustre.log"' not in text:
        sys.exit("product: %s does not keep Unity's log and cache in the Lustre folder (a player built before the launcher did)" % sh)


def check_pads(player, licence=False):
    """The controller library (setup/lib/sdl3.py): a Windows player without the pinned SDL3 is refused - its controllers would fall
    back to XInput, and PlayStation and Nintendo ones would not work at all."""
    problem = sdl3.problem(player, player_target(player), licence)
    if problem:
        sys.exit("product: %s" % problem)


def check_kraken(player, target=None):
    """The decoder the National Dex import calls (setup/lib/kraken.py): exactly the committed build."""
    problem = kraken.problem(player, target or player_target(player))
    if problem:
        sys.exit("product: %s" % problem)


# What only Wwise's Debug and Profile engines hold: the part that listens on the network for the authoring tool (UDP 24024 and two TCP
# ports), on Windows, Linux and macOS alike.
SOUND_LISTENS = (b"DiscoveryChannel", b"Comm@AK@@", b"AK4Comm")
# (macOS: one library with the effects in it, Wwise's own or the one of --mac-sound with its engine beside it, libLustreSound)
SOUND_LIBS = {"win64": ("AkSoundEngine.dll", "AkFlanger.dll"), "linux64": ("libAkSoundEngine.so", "libAkFlanger.so"), "macos": ()}


def sound_problem(player, target):
    """Why the player's Wwise libraries are not the ones to ship; None when they are."""
    found = set()
    for root, _, files in os.walk(player):
        for f in files:
            if any(n in f.lower() for n in ("aksoundengine", "akflanger", "lustresound")):
                path = os.path.join(root, f)
                with open(path, "rb") as h:
                    data = h.read()
                if any(m in data for m in SOUND_LISTENS):
                    return "%s is a Debug or Profile build of Wwise: it opens network ports. Ship the Release one" % os.path.relpath(path, player)
                found.add(f)
    if not found:
        return "the player has no sound library"
    missing = [f for f in SOUND_LIBS[target] if f not in found]
    return "the player has no " + " and no ".join(missing) if missing else None


def check_sound(player):
    problem = sound_problem(player, player_target(player))
    if problem:
        sys.exit("product: %s" % problem)


# Unity's own platform modules: in one platform's Managed/ only (release.py's list check); every other file is in both
PLATFORM_MODULES = {
    "win64": {"UnityEngine.AMDModule.dll", "UnityEngine.InsightsModule.dll", "UnityEngine.IntelXeSSModule.dll",
              "UnityEngine.NVIDIAModule.dll", "UnityEngine.WindowingModule.dll", "UnityEngine.WindowsWindowingModule.dll"},
    "linux64": set(),
    "macos": {"UnityEngine.GameCenterModule.dll", "UnityEngine.InsightsModule.dll", "UnityEngine.MetalFXModule.dll"},
}


def managed_dir(player):
    return targets.managed(player) or sys.exit("product: %s has no Managed/ folder" % player)


player_target = targets.of


def managed_differences(a, b):
    """The Managed/ files one player has and the other has not, besides each platform's own Unity modules:
    [(file, the player that has it)]."""
    ta, tb = player_target(a), player_target(b)
    fa, fb = set(os.listdir(managed_dir(a))), set(os.listdir(managed_dir(b)))
    return sorted([(f, a) for f in fa - fb - PLATFORM_MODULES[ta]] + [(f, b) for f in fb - fa - PLATFORM_MODULES[tb]])


def editlayer_from(player, linux):
    """A Windows or Mac player cannot run its own --build-editlayer here: it takes the edit layer of a Linux product player built
    from the same commit - the bundle (StreamingAssets/Lustre/editlayer) and the files that step added to Managed/ (the BCL
    facades a Unity player leaves out, System.Core, ..., and the Switch facade UnityEngine.SwitchModule): every Managed/ file
    the Linux player has and this one has not, besides Linux's own Unity modules."""
    if player_target(linux) != "linux64":
        sys.exit("product: --editlayer-from must be a Linux product player, not " + linux)
    # (the bundle is made for the generator's profiles: both players must carry the same ones)
    gens = [os.path.join(targets.data(p), "StreamingAssets", "Lustre", "generator") for p in (player, linux)]
    files = [sorted(os.path.relpath(os.path.join(r, f), g) for r, _, fs in os.walk(g) for f in fs) for g in gens]
    if files[0] != files[1] or any(open(os.path.join(gens[0], f), "rb").read() != open(os.path.join(gens[1], f), "rb").read()
                                   for f in files[0]):
        sys.exit("product: %s carries other generator profiles than this player - build both from the same commit" % linux)
    sa_src = os.path.join(targets.data(linux), "StreamingAssets", "Lustre", "editlayer")
    if not os.path.isfile(os.path.join(sa_src, "manifest.tsv")):
        sys.exit("product: %s has no edit layer (run its edit layer step first)" % linux)
    try:                                                     # (this player's own edit layer, if any, is an earlier one)
        tween_route.same(tween_route.of_player(managed_dir(player)), player_route(linux), "%s and %s" % (player, linux))
    except ValueError as error:
        sys.exit("product: %s" % error)
    mirror(sa_src, os.path.join(targets.data(player), "StreamingAssets", "Lustre", "editlayer"))
    src, dst = managed_dir(linux), managed_dir(player)
    # the target's own CoreCLR's copy where Unity ships one (the rest of its Managed/ BCL comes from there too)
    system, support, cpu = (("Mac", "MacStandaloneSupport", "arm64") if player_target(player) == "macos"
                            else ("Windows", "WindowsStandaloneSupport", "x64"))
    win_lib = os.path.join(os.path.dirname(paths.CFG.get("unity") or ""), "Data", "PlaybackEngines", support,
                           "Variations", "CoreCLRShared", cpu, "CoreCLR", "lib")
    added = []
    for f, who in managed_differences(player, linux):
        if who != linux:
            continue
        own = os.path.join(win_lib, f)
        shutil.copy2(own if os.path.isfile(own) else os.path.join(src, f), os.path.join(dst, f))
        added.append(f + (" (%s CoreCLR)" % system if os.path.isfile(own) else " (from the Linux player)"))
    print("product: edit layer from %s; Managed/ files added: %s" % (linux, ", ".join(added) or "none"), flush=True)
    left = managed_differences(player, linux)
    if left:
        sys.exit("product: Managed/ still differs from the Linux player's: " + ", ".join("%s (only in %s)" % (f, w) for f, w in left))


DEFAULT_PROFILE = "bd130"     # EditLayer.Bundle.DefaultProfile: the edition the edit layer bundle is built from


# The upscaler libraries a player may hold: those PcUpscaling offers there. Unity's render pipeline starts every upscaler whose module is in
# the project, whatever the graphics card and the settings. Unity's AMD module (com.unity.modules.amd: AMDUnityPlugin.dll and FSR for
# Direct3D 12) was in Lustre 1 without being used - Lustre's FSR is lustre_fsr4 - and closed the game at the first garbage collection on
# Windows: its plugin does not start on Lustre's Vulkan 1.3 instance, and the finalizer of the device that was not made calls a function it
# never found. (Managed/UnityEngine.<name>Module.dll says nothing: Unity puts its modules' managed halves into every player, used or not.)
UPSCALER_WORDS = ("amdunityplugin", "fidelityfx", "ffx_", "fsr", "nvunityplugin", "nvngx", "dlss", "xess", "metalfx")
UPSCALERS = {
    "win64": {"nvunityplugin.dll", "nvngx_dlss.dll", "xessunityplugin.dll", "libxess.dll", "libxess_dx11.dll", "lustre_fsr4.dll",
              "amd_fidelityfx_loader_vk.dll", "amd_fidelityfx_upscaler_vk.dll"},
    "linux64": {"liblustre_fsr4.so", "libffx_vk_linux.so", "amd_fidelityfx_loader_vk.dll", "amd_fidelityfx_upscaler_vk.dll",
                "liblustre_dlss.so"},
    "macos": set(),
}
LIBRARIES = (".dll", ".so", ".dylib", ".bundle")


def unused_upscalers(player):
    """The upscaler libraries in a player that Lustre does not use there (see UPSCALERS), as paths in the player."""
    allowed = UPSCALERS.get(player_target(player))
    if allowed is None:
        return []                                                # (a system without a list)
    return sorted(os.path.relpath(os.path.join(root, f), player) for root, _, files in os.walk(player) for f in files
                  if f.lower().endswith(LIBRARIES) and any(w in f.lower() for w in UPSCALER_WORDS) and f.lower() not in allowed
                  and not f.startswith("UnityEngine."))


def check_player(player):
    """No compiled game code, no game start-up, no game Resources: refuse the player otherwise."""
    data = targets.data(player)
    problems = []
    for name in GAME_ASSEMBLIES:
        # (Managed/ is under Lustre_Data on Linux, beside Lustre.exe in Windows CoreCLR players)
        for p in (glob.glob(os.path.join(data, "Managed", name + ".*")) + glob.glob(os.path.join(player, "Managed", name + ".*"))
                  + glob.glob(os.path.join(data, "StreamingAssets", "Lustre", "code", name + ".*"))):
            problems.append("game assembly file " + os.path.relpath(p, player))
    index = json.load(open(os.path.join(data, "ScriptingAssemblies.json"), encoding="utf-8"))
    problems += ["native script index names " + n for n in index.get("names", []) if n[:-4] in GAME_ASSEMBLIES]
    registry = json.load(open(os.path.join(data, "RuntimeInitializeOnLoads.json"), encoding="utf-8"))
    problems += ["start-up callback of %s" % e["assemblyName"] for e in registry.get("root", [])
                 if e.get("assemblyName") in GAME_ASSEMBLIES]
    for f in ("level0", "resources.assets", "globalgamemanagers.assets"):
        p = os.path.join(data, f)
        if os.path.exists(p):
            blob = open(p, "rb").read()
            for h in game_words(blob):
                problems.append("%s contains a game script name (sha256 %s...)" % (f, h))
    if not os.path.isfile(os.path.join(data, "StreamingAssets", "Lustre", "bootstrap.txt")):
        problems.append("no first-run marker StreamingAssets/Lustre/bootstrap.txt")
    if not os.path.isfile(os.path.join(data, "StreamingAssets", "Lustre", "colours", "home-fits.tsv")):
        problems.append("no HOME colour fits StreamingAssets/Lustre/colours/home-fits.tsv")
    for p in problems:
        print("PROBLEM product player: " + p, flush=True)
    if problems:
        sys.exit("product: the player is not game-free")
    unused = unused_upscalers(player)
    if unused:
        sys.exit("product: the player has upscaler libraries Lustre does not use (take their module out of Packages/manifest.json): "
                 + ", ".join(unused))
    print("product: %s is game-free (%d script assemblies, %d start-up callbacks)" %
          (player, len(index.get("names", [])), len(registry.get("root", []))), flush=True)


def check_profiles(player, without=()):
    """Every edition the player's generator knows (StreamingAssets/Lustre/generator/profiles.tsv) has the hash its game assembly
    must have in the edit layer manifest: sha256:Assembly-CSharp.dll@<id>, or the plain key for the edition the bundle was
    built from (EditLayer.Bundle.DefaultProfile, bd130). An edit layer rebuilt after --record drops the recorded ones.
    without: editions a release leaves out (release.py --without-edition), not checked."""
    sa = os.path.join(targets.data(player), "StreamingAssets", "Lustre")
    manifest = os.path.join(sa, "editlayer", "manifest.tsv")
    if not os.path.isfile(manifest):
        sys.exit("product: " + player + " has no edit layer bundle")
    keys = dict(l.split("\t", 1) for l in open(manifest, encoding="utf-8").read().splitlines() if "\t" in l)
    profiles = [l.split("\t", 1)[0] for l in open(os.path.join(sa, "generator", "profiles.tsv"), encoding="utf-8").read().splitlines()
                if l.strip() and not l.startswith("#") and l.split("\t", 1)[0] not in without]
    key = "sha256:Assembly-CSharp.dll"
    missing = [p for p in profiles if key + "@" + p not in keys and not (p == DEFAULT_PROFILE and key in keys)]
    if missing:
        sys.exit("product: the edit layer records no game assembly for %s - run product.py --player %s --only-record --record "
                 "<profile>=<that edition's dump>" % (", ".join(missing), player))
    print("product: game assembly hashes recorded for %s" % ", ".join(profiles), flush=True)


def record(player, spec):
    """--record <profile>=<dump>: another edition's game assembly, built by the player itself from that dump (generate, then the
    edit layer, as a first start does) - its SHA-256 goes into the edit layer manifest as sha256:Assembly-CSharp.dll@<profile>,
    which a first start of that edition must then match (EditLayer.Bundle.ExpectedGameHash). The generated DLLs must match the
    profile's outputs.sha256 first."""
    profile, _, dump = spec.partition("=")
    if not profile or not dump or not os.path.isdir(dump):
        sys.exit("product: --record wants <profile>=<dump folder>, got " + spec)
    manifest = os.path.join(targets.data(player), "StreamingAssets", "Lustre", "editlayer", "manifest.tsv")
    if not os.path.isfile(manifest):
        sys.exit("product: " + player + " has no edit layer bundle to record into")
    out = paths.work("record_" + profile)
    if os.path.isdir(out):
        shutil.rmtree(out)
    os.makedirs(out)
    log = os.path.join(out, "player.log")
    cmd = [os.path.join(player, PLAYER), "-batchmode", "-nographics", "-logFile", log, "--generate-only", "--dump", dump,
           "--out", out, "--graft", "--record"]
    print(">> " + " ".join(cmd), flush=True)
    rc = subprocess.run(cmd, stdin=subprocess.DEVNULL).returncode
    txt = open(log, encoding="utf-8", errors="replace").read() if os.path.exists(log) else ""
    tag = "edit layer: game assembly sha256 "
    # a desktop player's log can carry each line twice (the player's own logger and Unity's console capture): the same hash
    # twice is one run, two different hashes are not
    found = sorted({l.split(tag, 1)[1].split()[0] for l in txt.splitlines() if tag in l and "(" + profile + ")" in l})
    if rc != 0 or len(found) != 1 or len(found[0]) != 64:
        sys.exit("product: recording %s failed (exit %d, %d distinct hashes found) - %s" % (profile, rc, len(found), log))
    key = "sha256:Assembly-CSharp.dll@" + profile
    lines = [l for l in open(manifest, encoding="utf-8").read().splitlines() if not l.startswith(key + "\t")]
    lines.append(key + "\t" + found[0])
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("product: recorded %s game assembly %s in %s" % (profile, found[0], manifest), flush=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--installed-from", default=paths.PROJECT)
    ap.add_argument("--until", choices=["project", "player", "editlayer"])
    ap.add_argument("--custom-converter", action="store_true",
                    help="build with a shader converter that is not this checkout's pinned one (a test build)")
    ap.add_argument("--player", help="an existing product player: only its edit layer and the check")
    ap.add_argument("--record", action="append", default=[], metavar="PROFILE=DUMP",
                    help="after the edit layer: record another edition's game assembly (e.g. sp130=<Shining Pearl dump>)")
    ap.add_argument("--only-record", action="store_true", help="with --player: only the --record steps")
    ap.add_argument("--converter-from", metavar="DESKTOP_PACKAGE",
                    help="phones: the same-source desktop package supplying the converter's script layouts")
    ap.add_argument("--editlayer-from", metavar="DESKTOP_PLAYER",
                    help="the same-source Linux product player, or a Windows product player when finishing Android")
    ap.add_argument("--native-editlayer", action="store_true",
                    help="Windows: generate this player's edit layer on the current Windows host")
    ap.add_argument("--mac-sound", "--silent-sound", dest="mac_sound", metavar="FOLDER",
                    help="a Mac player's sound: the folder native/ios_sound_on_mac/build.py made (or a silent library)")
    ap.add_argument("--ios-sound", metavar="FOLDER", help="an iOS player's sound: the folder native/ios_sound/build.py made")
    ap.add_argument("--apk", metavar="FILE", help="Android: make this APK of the exported project (else only the Gradle project)")
    ap.add_argument("--android-key", metavar="KEYSTORE", help="Android: the test key that signs it (made when it is not there; default: in the work folder)")
    ap.add_argument("--android-key-password", metavar="FILE", help="Android: --android-key is a release key and this file holds its password (only the file's name is passed on)")
    ap.add_argument("--ios-more-memory", action="store_true", help="iOS: the project asks for the entitlement increased-memory-limit (docs/PORTING_IOS.md; not every Apple ID may sign it)")
    ap.add_argument("--free-dotween", action="store_true", help="phones: make the app although it is built with the free DOTween; for your own tests, never for a release")
    ap.add_argument("--debuggable", action="store_true", help="Android: a test build whose folder and log adb can read (run-as); never for a release")
    a = ap.parse_args()
    # (a new project can be left at its first two stops without them; one that is there already is only finished)
    if TARGET in ("ios", "android") and (a.player or a.until not in ("project", "player")) and not (a.editlayer_from and a.converter_from):
        sys.exit("product: use --editlayer-from with a same-source " + ("Linux or Windows" if TARGET == "android" else "Linux") +
                 " product player and --converter-from with its finished desktop package")
    if a.native_editlayer and (TARGET != "win64" or os.name != "nt" or a.editlayer_from or paths.CFG.get("editlayer") is False):
        sys.exit("product: --native-editlayer is for a Windows player on Windows with editlayer enabled and no --editlayer-from")
    if a.android_key_password and (a.debuggable or not a.android_key):
        sys.exit("product: --android-key-password goes with --android-key, and a release key never signs a --debuggable build")
    installed = os.path.abspath(a.installed_from)
    if TARGET in ("ios", "android") and not a.player and not a.free_dotween and tween_route.of_project(installed) == tween_route.FREE:
        sys.exit("product: %s: %s" % (installed, tween_route.NOT_RELEASED))
    if a.player:
        player = os.path.abspath(a.player)
        root = paths.product_project()
        if TARGET == "android":
            finish_android(player, os.path.abspath(a.editlayer_from), os.path.abspath(a.converter_from), a.apk and os.path.abspath(a.apk), a.android_key, a.debuggable, a.android_key_password, a.free_dotween)
            return
        if TARGET == "ios":
            finish_ios(player, os.path.abspath(a.editlayer_from), os.path.abspath(a.converter_from), a.ios_more_memory, a.free_dotween)
            return
    else:
        root = make_project(installed, a.custom_converter, a.mac_sound, a.ios_sound)
        if a.until == "project":
            return
        player = build_player(root)
        if TARGET == "android":      # (a Gradle project)
            if a.until != "player":
                finish_android(player, os.path.abspath(a.editlayer_from), os.path.abspath(a.converter_from), a.apk and os.path.abspath(a.apk), a.android_key, a.debuggable, a.android_key_password, a.free_dotween)
            print("product OK: %s" % player, flush=True)
            return
        if TARGET == "ios":          # (an Xcode project: the desktop steps below are about players that run here)
            if a.until != "player":
                finish_ios(player, os.path.abspath(a.editlayer_from), os.path.abspath(a.converter_from), a.ios_more_memory, a.free_dotween)
            print("product OK: %s" % player, flush=True)
            return
        if TARGET == "win64":
            install_windows_launcher(player)
    if not a.only_record:
        if player_target(player) != "macos":     # (no plugin of ours has to load before a Mac's graphics device)
            sys.path.insert(0, HERE)
            import build  # noqa: E402  (preload list of the native plugins; a name already listed is kept once)
            build.preload_plugins(player, root)
        check_player(player)
        check_pads(player)
        check_kraken(player)
        check_sound(player)
        if a.until == "player":
            seal_mac(player)
            return
    if a.only_record:
        for spec in a.record:
            record(player, spec)
        return
    if a.editlayer_from:
        editlayer_from(player, os.path.abspath(a.editlayer_from))
    elif TARGET != "linux64" and not a.native_editlayer and paths.CFG.get("editlayer") is not False:
        sys.exit("product: a Windows or Mac player takes its edit layer from a Linux product player: --editlayer-from <Builds/product_linux64_...>")
    elif paths.CFG.get("editlayer") is not False:
        # the edit layer is built from a checkout that has the setup-installed parts (DOTween's sources): --installed-from's
        # own stage, so its --project is that checkout
        stage = os.path.join(installed, "setup", "stages", "editlayer.py")
        if subprocess.run([sys.executable, "-I", stage, "--player", player]).returncode:
            sys.exit("product: the edit layer step failed for " + player)
    for spec in a.record:
        record(player, spec)
    check_player(player)
    seal_mac(player)
    if TARGET == "linux64" and not a.player:
        # (beside the player: a Windows product build reuses this edit layer only from the checkout as it is now)
        import source_state  # noqa: E402
        source_state.record(player, installed)
    print("product OK: %s" % os.path.join(player, PLAYER), flush=True)


if __name__ == "__main__":
    main()
