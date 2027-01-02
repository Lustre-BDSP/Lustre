#!/usr/bin/env python3
"""The generated-DLL Editor (setup stages gamecode + editor_mode): the project opens on the game DLL the player generates from
the developer's own dump, with the edit layer flattened in. The project never holds game source.

  gamecode     the product player (setup/stages/product.py: built from this checkout's own files) and its edit-layer step
               (setup/stages/editlayer.py): <setup work>/editlayer/check/{Assembly-CSharp,DebugLog}.dll and the Switch facade
  editor-mode  install those DLLs (and the product project's firstpass compiles) into Assets/LustreGenerated, disable this
               project's own game-side sources (the edit layer compiled them into the DLL), then bind every asset's script
               reference to the DLL's MonoScripts (in a checkout with the free DOTween the game's animations become
               Lustre's own components: setup/lib/tween_route.py). The first Unity import of the project happens here, with the DLLs in place:
               it creates the Wwise settings (setup/stages/wwise_settings.py). A newer DLL later replaces the installed ones
               in place (the same GUIDs; the references must all still resolve).
  play-check   the newest Editor Play report (setup/stages/verify.py) is from this run, advanced and had zero errors.
"""
import argparse
import datetime
import glob
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

SETUP = Path(__file__).resolve().parent
sys.path.insert(0, str(SETUP / "lib"))
import editor_cutover as cutover
from lustre_editor_profile import FIRSTPASS, PLAYER_FIRSTPASS
import opaque_audit
from paths import CFG, DEFAULTS, product_project
import script_bindings as bindings
import script_types
from scene_tween_yaml import SOURCE_SCRIPTS
import tween_route

MARKER = ".lustre-generated-editor-workflow.json"
EXPORTER = "Assets/Editor/LustreSetup/GeneratedScriptInventory.cs"
INPUTS = ("plan.json", "profile.json", "script_types.json")
SERIALIZED = {".prefab", ".unity", ".asset", ".controller", ".anim", ".mat", ".overridecontroller", ".playable", ".mask",
              ".guiskin", ".rendertexture", ".physicmaterial", ".physicsmaterial2d", ".terrainlayer", ".flare"}


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write(path, data):
    with path.open("x") as stream:
        json.dump(data, stream, indent=2)
        stream.write("\n")


def yaml_asset(path):
    """A Unity YAML asset by its header, whatever its suffix (the same test as the native-asset audit's)."""
    with path.open("rb") as stream:
        return opaque_audit.text_asset(stream.read(16))


def private_work(project, work):
    project, work = Path(project).resolve(), Path(work).absolute()
    if any(p.is_symlink() for p in [work, *work.parents]):
        raise ValueError("Workflow path contains a symlink")
    work = work.resolve()
    if work == project / "SetupWork" or not work.is_relative_to(project / "SetupWork"):
        raise ValueError("Use a fresh subdirectory of this project's private SetupWork")
    if not (project / EXPORTER).is_file():
        raise ValueError("Project lacks the owned script inventory exporter")
    return project, work


class Editor:
    """Run the catalogs with the installed Unity Editor executable instead of the Unity CLI (`--editor`)."""

    def __init__(self, path, timeout=4 * 3600):
        self.path, self.timeout = Path(path).absolute(), timeout


TARGETS = ("linux64", "win64")             # setup config build_target


def capture(cli, project, work, phase, plugins):
    """Unity's catalog of the installed DLLs' MonoScripts (GeneratedScriptInventory.ExportCatalog), in a batch Editor run."""
    cutover.closed(project)
    if not plugins or any(not isinstance(s, str) or not s or ";" in s for s in plugins):
        raise ValueError("Catalog selections must be nonempty semicolon-free paths")
    output, log = work / (phase + ".json"), work / (phase + ".log")
    if output.exists():
        raise FileExistsError("Refusing an earlier catalog: " + str(output))
    sources = SOURCE_SCRIPTS.values() if tween_route.of_project(project) == tween_route.FREE else ()
    env = dict(os.environ, DO_NOT_TRACK="1", LUSTRE_SCRIPT_INVENTORY=str(output),
               LUSTRE_PLUGIN_PATHS=";".join(plugins), LUSTRE_SOURCE_SCRIPT_PATHS=";".join(sources))
    method = ["-executeMethod", "Lustre.Editor.Setup.GeneratedScriptInventory.ExportCatalog",
              "-job-worker-count", "2", "-logFile", str(log)]
    if isinstance(cli, Editor):
        # the Unity Editor itself (the setup's configured `unity`): batch mode, no window, quits when the method returns
        command, timeout = [str(cli.path), "-batchmode", "-nographics", "-quit", "-projectPath", str(project), *method], cli.timeout
    else:
        command, timeout = [str(cli), "run", str(project), "--timeout", "900", "--", "-nographics", *method], None
    with log.with_suffix(".stdout").open("x") as stream:
        result = subprocess.run(command, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=timeout)
    if result.returncode or not output.is_file():
        raise RuntimeError("Unity " + phase + " failed; inspect bounded log " + str(log))
    with log.open(errors="replace") as stream:
        if not any("LUSTRE_SCRIPT_INVENTORY_WRITTEN " + str(output) in line for line in stream):
            raise RuntimeError("Missing actual Unity catalog marker: " + str(log))
    print("Unity " + phase + " catalog complete", flush=True)
    return json.loads(output.read_text())


def asset_inputs(project, reviewed_opaque):
    """All YAML inputs; known native serialized extensions need a matching no-script audit (setup/lib/opaque_audit.py)."""
    text, opaque = [], {}
    for path in (project / "Assets").rglob("*"):
        if path.is_symlink():
            raise ValueError("Asset inventory contains a symlink: " + str(path))
        if not path.is_file():
            continue
        relative = path.relative_to(project).as_posix()
        if yaml_asset(path):
            text.append(relative)
        elif path.suffix.lower() in SERIALIZED:
            audit = reviewed_opaque.get(relative)
            if not isinstance(audit, dict) or audit.get("NoScriptReferences") is not True or audit.get("Sha256") != digest(path):
                raise ValueError("Native asset lacks a matching reviewed no-script audit: " + relative)
            opaque[relative] = audit["Sha256"]
    if set(opaque) != set(reviewed_opaque):
        raise ValueError("Reviewed opaque asset roster differs from the project")
    return {"Files": sorted(text), "Opaque": opaque}


def prepare(project, work, game, switch, firstpass, player_firstpass, scripts):
    """Plan the cutover into a new private workflow folder; nothing in Assets changes."""
    import lustre_editor_profile
    project, work = private_work(project, work)
    cutover.closed(project)
    if work.exists():
        raise FileExistsError("Refusing existing workflow; keep its recovery data and use a new folder")
    work.mkdir(parents=True)
    types = script_types.read(scripts, tween_route.of_project(project) == tween_route.FREE)      # the game's per-type table from the export
    write(work / "script_types.json", {"Format": 1, "Export": str(scripts), "Rows": types})
    profile = lustre_editor_profile.create(project, firstpass, player_firstpass, game, switch, work / "profile-inputs")
    write(work / "profile.json", profile)
    record = cutover.plan(project, profile, types)
    write(work / "plan.json", record)
    tools = [Path(__file__).resolve(), SETUP / "lib/editor_cutover.py", SETUP / "lib/script_bindings.py", SETUP / "lib/script_types.py",
             SETUP / "lib/scene_tween_yaml.py", SETUP / "lib/tween_route.py", project / EXPORTER, Path(lustre_editor_profile.__file__).resolve(),
             lustre_editor_profile.POLICY]
    state = {"Format": 2, "ProjectRoot": str(project), "Tools": {str(p): digest(p) for p in tools},
             "Inputs": {name: digest(work / name) for name in INPUTS}}
    write(work / MARKER, state)
    print("Prepared " + str(len(record["Operations"])) + " cutover operations; no source exclusion or reference changes applied", flush=True)


def load(project, work):
    """The workflow's records, checked: applying needs the tools that made the plan."""
    project, work = private_work(project, work)
    state = json.loads((work / MARKER).read_text())
    if state.get("Format") != 2 or state.get("ProjectRoot") != str(project):
        raise ValueError("Unrecognized workflow or different project")
    if any(digest(Path(p)) != value for p, value in state["Tools"].items()):
        raise ValueError("Workflow tooling changed since prepare; prepare a new workflow")
    for name, value in state["Inputs"].items():
        if name not in INPUTS or digest(work / name) != value:
            raise ValueError("Workflow input changed: " + name)
    return project, work, json.loads((work / "plan.json").read_text()), json.loads((work / "profile.json").read_text())


def catalog_identity(catalog):
    if catalog.get("Errors") != []:
        raise ValueError("Importer reported binding errors")
    return {"ProjectRoot": catalog["ProjectRoot"], "TypeCount": catalog["TypeCount"],
            "Plugins": sorted(catalog["Plugins"], key=lambda row: row["Path"]),
            "Scripts": sorted(catalog["Scripts"], key=lambda row: (row["Type"], row["Guid"], row["FileId"])),
            "SourceScripts": sorted(catalog.get("SourceScripts", []), key=lambda row: row["Type"]),
            "UnboundScripts": sorted(catalog.get("UnboundScripts", []), key=lambda row: (row["Path"], row["FileId"]))}


def verify_assets(project, assets):
    audit = {path: {"NoScriptReferences": True, "Sha256": value} for path, value in assets["Opaque"].items()}
    if asset_inputs(project, audit) != assets:
        raise ValueError("Serialized asset roster changed; preserve the new inputs and review a fresh workflow")


def native_audit(project):
    return opaque_audit.audit(project)[0]


def apply(project, work, cli, first_import=None, audit=native_audit):
    """Apply the plan, let `first_import` (the Wwise settings) open the project once, audit the native assets (`audit`: the
    project -> its no-script audit, setup/lib/opaque_audit.py), then catalog the DLLs, bind the asset references and
    check a second catalog finds the same identities. Any failure rolls the files back."""
    project, work, record, _ = load(project, work)
    backup = work / "backup"
    cutover.apply(record, project, backup)
    try:
        if first_import is not None:
            first_import()
        # after the first import: Unity and the Wwise settings may add serialized assets, and Unity writes some (the scenes'
        # LightingData) in its binary format
        assets = asset_inputs(project, audit(project))
        write(work / "assets.json", assets)
        catalog = capture(cli, project, work, "catalog", record["Plugins"])
        verify_assets(project, assets)
        migration = cutover.bind(backup, project, catalog, assets["Files"])
        verified = capture(cli, project, work, "verified", record["Plugins"])
        if catalog_identity(catalog) != catalog_identity(verified):
            raise ValueError("Imported DLL identities changed after reference migration")
        for row in migration["Changes"]:
            if digest(cutover.path_at(project, row["Path"])) != row["After"]:
                raise ValueError("Migrated asset changed during final import: " + row["Path"])
        verify_assets(project, assets)
        write(work / "bound.json", {"References": migration["References"], "Files": len(migration["Changes"]),
                                    "TypeCount": catalog["TypeCount"], "ScriptCount": len(catalog["Scripts"])})
    except BaseException as error:
        try:
            cutover.rollback(backup, project)
        except Exception as recovery:
            raise RuntimeError("Cutover failed; preserve " + str(backup) + "; recovery also refused: " + str(recovery)) from error
        raise
    print("GENERATED_EDITOR_BOUND_AND_IMPORTED; backup: " + str(backup), flush=True)


def references(project, plugin_guids):
    """(guid, fileID) of every MonoScript reference to the installed DLLs in the project's serialized assets: every file the
    cutover can bind (a YAML asset by its header, as asset_inputs selects them) and the native serialized suffixes."""
    found = set()
    pattern = re.compile(rb"fileID:\s*(-?\d+),\s*guid:\s*(" + b"|".join(g.encode() for g in plugin_guids) + rb")\b")
    for path in (project / "Assets").rglob("*"):
        if path.is_file() and not path.is_symlink() and (path.suffix.lower() in SERIALIZED or yaml_asset(path)):
            for m in pattern.finditer(path.read_bytes()):
                found.add((m[2].decode(), int(m[1])))
    return found


def installed(project, name):
    return cutover.path_at(Path(project).resolve(), "Assets/LustreGenerated/" + name)


def restore_previous(project, work):
    """An update killed before it finished: the DLLs it saved (the last ones whose references resolved) go back in place. The
    saved set must be the one the update recorded (previous.json) before it replaced anything; otherwise nothing is written and
    the record keeps "Updating"."""
    project, saved = Path(project).resolve(), Path(work) / "previous"
    files = [p for p in saved.rglob("*") if p.is_file()] if saved.is_dir() else []
    manifest = Path(work) / "previous.json"
    if manifest.is_file():
        complete = json.loads(manifest.read_text()) == {p.relative_to(saved).as_posix(): digest(p) for p in files}
    else:                                # (an update from before the manifest)
        complete = bool(files)
    if not complete:
        raise ValueError("The unfinished DLL update's saved DLLs (" + str(saved) + ") are missing or changed, so Assets/"
                         "LustreGenerated may hold a mix of two versions: put the earlier DLLs back from there or set up a new "
                         "clone")
    for path in files:
        target = cutover.path_at(project, path.relative_to(saved).as_posix())
        bindings._atomic(target, path.read_bytes(), target.stat().st_mode if target.exists() else 0o644)
    print("An unfinished DLL update: %d earlier DLLs restored from %s" % (len(files), saved), flush=True)


def update(project, inputs, cli, started=lambda work: None):
    """A newer generated DLL (or firstpass): the installed DLLs are replaced in place - their .meta files, and so their GUIDs,
    stay; Unity's fileIDs come from the type names - and Unity's catalog must still resolve every asset reference to them.
    Anything else restores the earlier DLLs. `started(work)` runs once the earlier DLLs are saved and before any is replaced
    (the caller records the update there, so a run killed meanwhile is undone by restore_previous)."""
    project = Path(project).resolve()
    cutover.closed(project)
    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    work = next(w for w in (project / MODE_ROOT / ("update_" + stamp + ("_%d" % n if n else "")) for n in range(100))
                if not w.exists())
    work.mkdir(parents=True)
    saved = work / "previous"
    plugins = {}
    for name, source in inputs.items():
        relative = "Assets/LustreGenerated/" + name
        dll = cutover.path_at(project, relative)
        if not dll.is_file() or not cutover.path_at(project, relative + ".meta").is_file():
            raise ValueError("The installed generated DLL is missing: " + relative + " (set up a new clone)")
        raw = Path(source).read_bytes()
        # the player-only variant is never in the Editor's catalog: the same check as the first install's
        # (lustre_editor_profile.create)
        if name == PLAYER_FIRSTPASS and re.search(rb"\0UnityEditor[.\0]", raw):
            raise ValueError("The player firstpass references UnityEditor; it would fail the player build: " + str(source))
        plugins[relative] = (dll, raw)
    for relative, (dll, _raw) in plugins.items():
        (saved / relative).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(dll, saved / relative)
    write(work / "previous.json", {relative: digest(saved / relative) for relative in plugins})
    guids = {re.search(r"(?m)^guid: ([0-9a-f]{32})$", (dll.parent / (dll.name + ".meta")).read_text())[1]
             for dll, _raw in plugins.values()}
    started(work)
    try:
        for relative, (dll, raw) in plugins.items():
            bindings._atomic(dll, raw, dll.stat().st_mode)
        catalog = capture(cli, project, work, "catalog", [r for r in plugins if not r.endswith("/Player/Assembly-CSharp-firstpass.dll")])
        if catalog.get("Errors") != []:
            raise ValueError("Importer reported binding errors")
        known = {(row["Guid"], row["FileId"]) for row in catalog["Scripts"]}
        missing = sorted(references(project, guids) - known)
        if missing:
            raise ValueError("%d asset references no longer resolve in the newer DLL, e.g. %s" % (len(missing), missing[:3]))
    except BaseException:
        for relative, (dll, _raw) in plugins.items():
            bindings._atomic(dll, (saved / relative).read_bytes(), dll.stat().st_mode)
        raise
    print("GENERATED_EDITOR_UPDATED %d DLLs replaced; %d script types, every asset reference resolves" % (len(plugins), len(known)),
          flush=True)
    return work


# ---- the setup's stages ---------------------------------------------------------------------------------------------------
MODE_ROOT = bindings.MODE_ROOT


def mode_inputs(setup_work):
    editlayer = Path(setup_work).absolute() / "editlayer"
    game, switch = editlayer / "check", editlayer / "out/build/final/UnityEngine.SwitchModule.dll"
    for path in (game / "Assembly-CSharp.dll", game / "DebugLog.dll", switch):
        if not path.is_file():
            raise ValueError("No generated game code yet (" + str(path) + "): run the setup's gamecode stage first")
    return game, switch


def gamecode_record(setup_work):
    return Path(setup_work).absolute() / "gamecode.json"


def firstpass_inputs(setup_work):
    """The Editor and player compiles of Assembly-CSharp-firstpass from the product project and the player gamecode built."""
    path = gamecode_record(setup_work)
    if not path.is_file():
        raise ValueError("No product player recorded (" + str(path) + "): run the setup's gamecode stage first")
    done = json.loads(path.read_text())
    if "ProductProject" not in done:
        raise ValueError("The product player record names no product project (" + str(path) + "): run the setup's gamecode "
                         "stage again")
    player = Path(done["Player"])
    editor = Path(done["ProductProject"]) / "Library/ScriptAssemblies/Assembly-CSharp-firstpass.dll"
    managed = [m for m in (player / "Managed", *player.glob("*_Data/Managed")) if m.is_dir()]
    if len(managed) != 1 or not editor.is_file() or not (managed[0] / "Assembly-CSharp-firstpass.dll").is_file():
        raise ValueError("The product project's firstpass compiles are missing (" + str(editor) + ", " + str(player) + ")")
    return editor, managed[0] / "Assembly-CSharp-firstpass.dll"


def mode_wanted(setup_work, target):
    """The DLLs editor_mode installs (name under Assets/LustreGenerated -> source) and the record keys it compares."""
    game, switch = mode_inputs(setup_work)
    firstpass, player_firstpass = firstpass_inputs(setup_work)
    inputs = {"Assembly-CSharp.dll": game / "Assembly-CSharp.dll", "DebugLog.dll": game / "DebugLog.dll",
              "UnityEngine.SwitchModule.dll": switch, FIRSTPASS: firstpass, PLAYER_FIRSTPASS: player_firstpass}
    wanted = {"GameSha256": digest(inputs["Assembly-CSharp.dll"]), "DebugLogSha256": digest(inputs["DebugLog.dll"]),
              "SwitchSha256": digest(switch), "FirstpassSha256": digest(firstpass),
              "PlayerFirstpassSha256": digest(player_firstpass), "Target": target}
    return inputs, wanted


def stale(project, setup_work, target):
    """The project opens on generated DLLs other than the newest ones the gamecode stage made (setup.py reruns editor_mode)."""
    path, record = active_record(project)
    if record is not None and record.get("Updating"):
        return True                      # an update that did not finish: editor_mode restores the earlier DLLs first
    try:
        inputs, wanted = mode_wanted(setup_work, target)
    except ValueError:
        return False                     # no complete gamecode output: stage editor_mode says what is missing when it runs
    return record is not None and any(record.get(k) != v for k, v in wanted.items())


def active_record(project):
    path = Path(project).resolve() / MODE_ROOT / "active.json"
    return (path, json.loads(path.read_text())) if path.is_file() else (path, None)


GAME_TEXTS = MODE_ROOT + "/game_texts.txt"


def game_texts(project, metadata):
    """The game's texts the edit layer looks up by index (PcGameText.Lit), from the user's own metadata, where the Editor's
    PcGameText reads them (the player's first start writes its own copy). Every text must be found."""
    sys.path.insert(0, str(SETUP.parent / "tools" / "editlayer" / "gametext"))
    import literals
    count, missing = literals.write_texts(str(metadata), literals.LIST, str(Path(project) / GAME_TEXTS))
    if missing:
        raise ValueError("%d of the edit layer's game texts are not in %s" % (missing, metadata))
    print("game texts: %d from your metadata -> %s" % (count, GAME_TEXTS), flush=True)


def wwise_settings():
    """The first import's Unity run: the Wwise settings (they must be created by the first Editor that opens the project)."""
    print(">> setup/stages/wwise_settings.py", flush=True)
    if subprocess.run([sys.executable, "-I", str(SETUP / "stages/wwise_settings.py")], stdin=subprocess.DEVNULL).returncode:
        raise RuntimeError("the Wwise settings stage failed (setup/stages/wwise_settings.py)")


def editor_mode(project, setup_work, cli, metadata, target=DEFAULTS["build_target"], first_import=wwise_settings):
    project = Path(project).resolve()
    inputs, wanted = mode_wanted(setup_work, target)
    game, switch = inputs["Assembly-CSharp.dll"].parent, inputs["UnityEngine.SwitchModule.dll"]
    firstpass, player_firstpass = inputs[FIRSTPASS], inputs[PLAYER_FIRSTPASS]
    game_texts(project, metadata)
    path, record = active_record(project)
    if record is not None and record.get("Updating"):
        cutover.closed(project)          # (an open Editor: nothing is written and the record keeps "Updating")
        restore_previous(project, record["Updating"])
        record.pop("Updating")
        store(path, record)
    if record is not None and record.get("Pending"):
        if not untouched(record["Workflow"]):
            print("An unfinished cutover: its files are rolled back first", flush=True)
            cutover.rollback(Path(record["Workflow"]) / "backup", project)
        path.unlink()
        record = None
    if record is not None:
        if (all(record.get(key) == value for key, value in wanted.items())
                and all(installed(project, n).is_file() and digest(installed(project, n)) == digest(s) for n, s in inputs.items())):
            print("GENERATED_EDITOR_MODE already active on this game DLL (" + record["Workflow"] + ")", flush=True)
            return

        def started(work):
            record["Updating"] = str(work)
            store(path, record)
        work = update(project, inputs, cli, started)
        record.pop("Updating", None)
        record.update(wanted, Updated=datetime.datetime.now().isoformat(timespec="seconds"), Update=str(work))
        store(path, record)
        return
    if (project / "Assets/Scripts/Game").exists():
        raise ValueError("This project holds restored game source (Assets/Scripts/Game, from an older setup's base stage): set "
                         "up a new clone of the repository, which opens on the generated game DLL from the start")
    summary = {}

    def audit(at):
        opaque, found = opaque_audit.audit(at)
        summary.update(found)
        print("native asset audit: %d files %s" % (found["Files"], found["Types"]), flush=True)
        return opaque
    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    work = next(w for w in (project / MODE_ROOT / (stamp + ("_%d" % n if n else "")) for n in range(100)) if not w.exists())
    prepare(project, work, game, switch, firstpass, player_firstpass, script_types.export_scripts(setup_work))
    # recorded before apply: a run killed during apply leaves a pending record, and the next run rolls it back
    record = dict(wanted, Format=2, Workflow=str(work), NativeAudit=summary, Pending=True)
    store(path, record)
    try:
        apply(project, work, cli, first_import, audit)
    except BaseException:
        if untouched(work):
            path.unlink()                # nothing changed, or apply rolled itself back
        else:                            # its own rollback failed: the pending record keeps the backup's place for the next run
            print("The cutover could not roll itself back; its backup stays in " + str(work / "backup") +
                  " - fix the cause and run the setup again (it rolls the cutover back first)", flush=True)
        raise
    record.pop("Pending")
    record["Applied"] = datetime.datetime.now().isoformat(timespec="seconds")
    store(path, record)
    print("GENERATED_EDITOR_MODE the project opens on the generated game DLL " + wanted["GameSha256"][:16], flush=True)


def store(path, record):
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + ".new")
    temporary.write_text(json.dumps(record, indent=2) + "\n")
    os.replace(temporary, path)


def untouched(work):
    """The project holds none of this cutover's changes: its backup was never complete (apply changes nothing before PREPARED)
    or it was rolled back."""
    backup = Path(work) / "backup"
    return not (backup / "PREPARED").is_file() or (backup / "ROLLED_BACK").exists()


def checkout_state(project):
    """The checkout's commit, plus a hash of its uncommitted changes and untracked files when there are any; None without git."""
    def git(*args):
        result = subprocess.run(["git", "-C", str(project), *args], capture_output=True)
        return result.stdout if result.returncode == 0 else None
    head, status = git("rev-parse", "HEAD"), git("status", "--porcelain", "-uall")
    if not head or status is None:
        return None
    head = head.decode().strip()
    if not status:
        return head
    changes = hashlib.sha256(status + (git("diff", "HEAD", "--binary") or b""))
    # the untracked files' contents, by their actual names (NUL-separated: status quotes names such as non-ASCII ones)
    for name in (git("ls-files", "-z", "--others", "--exclude-standard") or b"").split(b"\0"):
        path = Path(project) / os.fsdecode(name)
        if name and path.is_file():
            changes.update(path.read_bytes())
    return head + "+" + changes.hexdigest()[:16]


def gamecode(project, setup_work, target):
    """Setup stage gamecode: the product player (setup/stages/product.py: this checkout's own files, no game code), then its
    edit-layer step (setup/stages/editlayer.py), which generates the game assemblies from the dump and builds the game DLL.
    An earlier attempt's player is reused when the checkout is in the same state (commit and uncommitted changes)."""
    record = gamecode_record(setup_work)
    head = checkout_state(project)
    done = json.loads(record.read_text()) if record.is_file() else {}
    player = Path(done.get("Player", ""))
    product = product_project(project, setup_work)
    if (head is None or done.get("Commit") != head or done.get("Target") != target or not player.is_dir()
            or done.get("ProductProject") != product):
        started = datetime.datetime.now().timestamp()
        command = [sys.executable, "-I", str(SETUP / "stages/product.py"), "--until", "player"]
        print(">> " + " ".join(command[2:]), flush=True)
        if subprocess.run(command, stdin=subprocess.DEVNULL).returncode:
            return 1
        built = [Path(p) for p in glob.glob(str(Path(project) / "Builds" / ("product_%s_*" % target)))
                 if os.path.getmtime(p) >= started - 1]
        if len(built) != 1:
            raise RuntimeError("Cannot tell which product player this run built: %s" % built)
        player = built[0]
        store(record, {"Player": str(player), "Commit": head, "Target": target, "ProductProject": product})
    command = [sys.executable, "-I", str(SETUP / "stages/editlayer.py"), "--player", str(player)]
    print(">> " + " ".join(command[2:]), flush=True)
    return subprocess.run(command, stdin=subprocess.DEVNULL).returncode


PLAY_ALLOWANCES = SETUP / "data/editor_play_allowances.json"
LOG_ENTRY = re.compile(r"^\[\s*([0-9]+[.,][0-9]+)\] (Log|Warning|Error|Exception): (.*)$")   # (BdspPlay: F2 in the Editor's culture)
FRAME_SOURCE = re.compile(r" in (?:[A-Za-z]:[\\/]|\.?[\\/]).*$")                          # " in <source path>:line n"


def play_log_entries(text):
    """BdspPlay's run log -> [(seconds, kind, message line, [stack frames])]; a frame is an indented line, `in <file>` cut."""
    entries = []
    for line in text.splitlines():
        match = LOG_ENTRY.match(line)
        if match:
            entries.append((float(match[1].replace(",", ".")), match[2], match[3].strip(), []))
        elif entries and line.startswith("    ") and line.strip():
            entries[-1][3].append(FRAME_SOURCE.sub("", line.strip()))
    return entries


def project_versions(project):
    """The project's Unity Editor version and its resolved packages' versions (Packages/packages-lock.json)."""
    project = Path(project)
    found = re.search(r"(?m)^m_EditorVersion: (\S+)", (project / "ProjectSettings/ProjectVersion.txt").read_text())
    lock = json.loads((project / "Packages/packages-lock.json").read_text())["dependencies"]
    return (found[1] if found else None), {name: row.get("version") for name, row in lock.items()}


def allowed_play_errors(entries, editor, packages, allowances):
    """The (kind, message) of Play errors whose every occurrence is a reviewed Unity-package message (editor_play_allowances.json):
    same kind and message, the originating frame within its first OriginDepth frames, in its phase (startup: before the second
    BdspPlay sample; exit: after the last sample, once the font bundles unload), seen with the recorded Editor and package
    versions. Returns (allowed set, notes for allowances whose versions differ: those need a new review). The phases go by the
    entries' order in the log, not their rounded times (two entries can share a time)."""
    samples = [i for i, (_t, kind, message, _) in enumerate(entries)
               if kind == "Log" and message.startswith("[BdspPlay] SAMPLE frame")]
    second, last = (samples[1] if len(samples) > 1 else 0), (samples[-1] if samples else len(entries))
    unloads = [i for i, (_t, kind, message, _) in enumerate(entries)
               if kind == "Log" and message.startswith("Unload asset-bundle: font/") and i > last]

    def matching(entry, allowance):
        t, kind, message, frames = entry
        return (kind == allowance["Kind"] and message.startswith(allowance["Message"])
                and allowance["Origin"] in frames[:allowance["OriginDepth"]])

    def in_phase(index, allowance):
        return index < second if allowance["Phase"] == "startup" else (bool(unloads) and index > min(unloads))

    groups = {}
    for index, entry in enumerate(entries):
        if entry[1] in ("Error", "Exception"):
            groups.setdefault((entry[1], entry[2]), []).append((index, entry))
    allowed, notes = set(), []
    for key, group in groups.items():
        for allowance in allowances:
            if not all(matching(e, allowance) for _i, e in group):
                continue
            seen = (allowance["Editor"], allowance.get("PackageVersion"))
            have = (editor, packages.get(allowance["Package"]) if "Package" in allowance else None)
            if seen != have:
                notes.append("%s was reviewed with Unity %s%s, the project has %s%s: review it again" % (
                    allowance["Name"], seen[0], " / %s %s" % (allowance["Package"], seen[1]) if seen[1] else "",
                    have[0], " / %s" % have[1] if have[1] else ""))
            elif all(in_phase(i, allowance) for i, _e in group):
                allowed.add(key)
    return allowed, notes


def play_check(play_dir, since, project=None):
    """The newest Play report (setup/stages/verify.py, BdspPlay) is newer than `since`, finished, has zero unique errors or
    exceptions and its frames advanced. With `project`, the reviewed Unity-package messages of editor_play_allowances.json
    (allowed_play_errors) do not count."""
    reports = sorted((p for p in Path(play_dir).glob("play_*.txt") if p.name != "play_seconds.txt" and not p.name.endswith("_log.txt")),
                     key=lambda p: p.stat().st_mtime)
    if not reports or reports[-1].stat().st_mtime < since:
        raise RuntimeError("No Play report from this run in " + str(play_dir))
    text = reports[-1].read_text(errors="replace")
    import re
    counts = re.search(r"unique errors/exceptions (\d+)", text)
    frames = [int(n) for n in re.findall(r"SAMPLE frame (\d+)", text)]
    if "BDSP_PLAY_DONE" not in text or not counts:
        raise RuntimeError("Play report did not finish: " + str(reports[-1]))
    unique, allowed, notes = int(counts[1]), set(), []
    log = reports[-1].with_name(reports[-1].stem + "_log.txt")
    if unique and project is not None and log.is_file():
        editor, packages = project_versions(project)
        allowed, notes = allowed_play_errors(play_log_entries(log.read_text(errors="replace")), editor, packages,
                                             json.loads(PLAY_ALLOWANCES.read_text())["Allowances"])
    for note in notes:
        print("play check: " + note, flush=True)
    if unique - len(allowed):
        raise RuntimeError("Editor Play had %d unique errors/exceptions: %s" % (unique - len(allowed), reports[-1]))
    for kind, message in sorted(allowed):
        print("play check: reviewed Unity-package %s allowed: %s" % (kind.lower(), message), flush=True)
    if len(set(frames)) < 3 or max(frames) - min(frames) < 30:
        raise RuntimeError("Editor Play frames did not advance: " + str(reports[-1]))
    print("GENERATED_EDITOR_PLAY_PASS %s: frames %d-%d, zero errors%s" % (
        reports[-1].name, min(frames), max(frames), " (%d reviewed Unity-package messages)" % len(allowed) if allowed else ""),
        flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("action", choices=("gamecode", "editor-mode", "play-check"))
    parser.add_argument("--target", choices=sorted(TARGETS), help="the setup's build_target (default: the setup config's)")
    parser.add_argument("--project", type=Path, help="gamecode, editor-mode, play-check: the project")
    parser.add_argument("--setup-work", type=Path, help="gamecode, editor-mode: the setup's work folder")
    parser.add_argument("--metadata", type=Path, help="editor-mode: your dump's global-metadata.dat (the game's texts)")
    parser.add_argument("--play-dir", type=Path, help="play-check: the setup's play report folder")
    parser.add_argument("--since", type=float, default=0, help="play-check: the report must be newer (epoch seconds)")
    parser.add_argument("--cli", type=Path, help="editor-mode: an already installed Unity CLI; nothing is installed")
    parser.add_argument("--editor", type=Path, help="editor-mode: or the installed Unity Editor executable (the setup's `unity`)")
    args = parser.parse_args()
    if args.action == "play-check":
        play_check(args.play_dir or parser.error("play-check needs --play-dir"), args.since, args.project)
        return
    if args.project is None or args.setup_work is None:
        parser.error(args.action + " needs --project and --setup-work")
    if args.action == "gamecode":
        # setup/stages/product.py builds the setup config's build_target: a different --target would build one player and
        # then look for another
        configured = (CFG.get("build_target") or "win64").lower()
        if args.target not in (None, configured):
            parser.error("--target %s differs from the setup config's build_target %s (the one product.py builds)"
                         % (args.target, configured))
        raise SystemExit(gamecode(args.project, args.setup_work, configured))
    if (args.cli is None) == (args.editor is None):
        parser.error("give exactly one of --cli (the Unity CLI) or --editor (the Unity Editor executable)")
    if not (args.cli or args.editor).is_file():
        parser.error("--cli / --editor must name an installed executable, not " + str(args.cli or args.editor))
    launcher = Editor(args.editor) if args.editor else args.cli.absolute()
    editor_mode(args.project, args.setup_work, launcher, args.metadata or parser.error("editor-mode needs --metadata"),
                args.target or DEFAULTS["build_target"])


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError) as error:
        print("[generated editor] " + str(error), file=sys.stderr)
        raise SystemExit(1)
