"""Paths for every setup stage, from one config file.

The repository root (= the Unity project) is found from this file's location. Everything else comes from the setup config:
  <project>/SetupWork/config.json   (written by setup.py; another file can be named in the environment variable
                                     BDSP_SETUP_CONFIG)
Keys:
  dump        folder holding the user's game dump: exefs/main + romfs/Data
  unity       Unity.exe of the project's version (UNITY_VERSION, from ProjectSettings/ProjectVersion.txt)
  work        folder for intermediate files (default <project>/SetupWork - keep it on the project's drive: the export is MOVED
              into Assets/, never copied)
  assetripper AssetRipper.GUI.Free.exe 1.3.14
  wwise       a Unity project into which the Audiokinetic Launcher integrated Wwise 2019.2.5 (its Assets/Wwise is copied in)
  dotween_pro builder's local purchased DOTween Pro.unitypackage (default: existing Unity Asset Store cache; never downloaded)
  dotween     without a purchase: the free DOTween's ZIP (default: DOTween_1_3_055.zip in Downloads)
  dotween_route  pro | free: which of the two this checkout is built with. setup.py decides it and writes it (lib/tween_route.py)
  keep_backups  true = stages keep their before-images in the work folder (developer runs); default false
  build_target  win64 | linux64: the desktop player setup builds (default: this machine's - linux64 on Linux, else win64);
              macos: stages/product.py only, a test player (docs/PORTING_MACOS.md)
"""
import json
import os
import sys

PROJECT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ASSETS = os.path.join(PROJECT, "Assets")
SETUP = os.path.join(PROJECT, "setup")
SETUP_DATA = os.path.join(SETUP, "data")
DEFAULT_WORK = os.path.join(PROJECT, "SetupWork")
CONFIG_PATH = os.environ.get("BDSP_SETUP_CONFIG") or os.path.join(DEFAULT_WORK, "config.json")


def load_config():
    if os.path.exists(CONFIG_PATH):
        with open(CONFIG_PATH, encoding="utf-8-sig") as f:      # -sig: Windows PowerShell 5.1 writes UTF-8 with a BOM
            return json.load(f)
    return {}


CFG = load_config()
DEFAULTS = {"build_target": "linux64" if sys.platform.startswith("linux") else "win64"}   # this machine's; never written back
for _key, _value in DEFAULTS.items():
    CFG.setdefault(_key, _value)
WORK = os.path.abspath(CFG.get("work") or DEFAULT_WORK)
DUMP = os.path.abspath(CFG["dump"]) if CFG.get("dump") else None
ROMFS = os.path.join(DUMP, "romfs") if DUMP else None
DATA = os.path.join(ROMFS, "Data") if ROMFS else None                       # the game's Unity data folder (romfs/Data)
AA = os.path.join(DATA, "StreamingAssets", "AssetAssistant") if DATA else None
EXPORT = os.path.join(WORK, "export")                                      # AssetRipper output (ExportedProject/Assets inside)
EXPORT_ASSETS = os.path.join(EXPORT, "ExportedProject", "Assets")
BIN = os.path.join(WORK, "bin")                                            # downloaded / built helper programs
KEEP_BACKUPS = bool(CFG.get("keep_backups", False))
TSV = os.path.join(ASSETS, "Editor", "EditorAssetAssistant", "bundle_map.tsv")


def _project_unity():
    """The Unity version the project is on and its revision, from ProjectSettings/ProjectVersion.txt
    (m_EditorVersionWithRevision: 2022.3.62f3 (96770f904ca7)) - the one place that names it."""
    try:
        with open(os.path.join(PROJECT, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as f:
            for line in f:
                if line.startswith("m_EditorVersionWithRevision:"):
                    v, _, rev = line.split(":", 1)[1].strip().partition(" ")
                    return v, rev.strip("()")
    except OSError:
        pass
    return "", ""


UNITY_VERSION, UNITY_REVISION = _project_unity()


def need(value, what):
    if not value:
        raise SystemExit("setup config: '%s' is not set (%s)" % (what, CONFIG_PATH))
    return value


def unity():
    """The configured Unity editor - refused when its path does not name the project's version (2026-12-02: after the move to
    a23 the config still named the a22 editor; it opened the upgraded project and wrote it back to a22). setup.py --unity <path>
    sets it."""
    exe = need(CFG.get("unity"), "unity")
    if UNITY_VERSION and UNITY_VERSION not in exe:
        raise SystemExit("setup config: the Unity editor %s is not the project's version %s (ProjectSettings/ProjectVersion.txt); "
                         "run setup.py --unity <the %s editor> --plan" % (exe, UNITY_VERSION, UNITY_VERSION))
    return exe


def product_project(project=None, work=None):
    """The product build's own Unity project (setup/stages/product.py). Never inside the development project: Unity 7 gives the
    source generators every *.additionalfile under the project folder, so a nested project's package copies reach the
    development compile (NetCode's templates twice: "An item with the same key has already been added"). With the work folder
    inside the project (the default SetupWork) it is the folder <project>.product beside it, else <work>/product/project."""
    project = os.path.abspath(project or PROJECT)
    root = os.path.join(os.path.abspath(work or WORK), "product", "project")
    # compared as the folders they really are (a symlink or junction to SetupWork is still inside); Windows: letter case does
    # not make another folder
    key = os.path.normcase(os.path.realpath(project))
    try:
        inside = os.path.commonpath([os.path.normcase(os.path.realpath(root)), key]) == key
    except ValueError:                                  # (Windows: another drive)
        inside = False
    return project + ".product" if inside else root


def work(*parts):
    """A path under the work folder; its parent folder is created."""
    p = os.path.join(WORK, *parts)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    return p


def data_path():
    return need(DATA, "dump")
