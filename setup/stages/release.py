#!/usr/bin/env python3
"""Optional stage release: the player packaged as players get it (docs/PLAYER_PACKAGING.md).

Default - the product: the newest product player (build step `product`, Builds/product_<target>_<time>): no compiled game
code and no game data; its first start generates the game's code from the player's own dump, installs it, converts the game's
data and restarts into the game. Added here: the converter's packs, made from the development build's bundles (the newest
Builds/<target>_<time> player, or --packs-from):
   Lustre_Data/StreamingAssets/Lustre/converter/scripts.pack   the package/engine script layouts (scripts.py make, + the dump); the
                                                          game scripts' entries are dropped (generated types have the game's layout),
                                                          then put in the product's own Unity layouts (scripts.py relayout, from the
                                                          product build's converter_layouts/layouts: the development build may be
                                                          an older Unity)
(no bundles.txt: the player converts every bundle of the player's own dump; no shaders.pack: a desktop player converts the game's
shaders itself with the in-player converter, shaders-7 - phone builds keep the pack), plus the licences and a short README for players,
arranged as the player sees them (Lustre, Read me.txt, program/: arrange), then an archive: a .tar.gz for Linux (the main download), a .zip for Windows.

--dev: the old development package instead - a development player (default the newest Builds/<target>_<time>) without the
  game's bundles, banks and movies, with bundles.txt. It still contains compiled base game code: keep it local.

  python -I setup/stages/release.py [--player <folder>] [--packs-from <development player>] [--no-archive] [--dev]
Output: Builds/release/Lustre-<target>-[dev-]<yyyymmdd_hhmm>/ (+ .tar.gz / .zip). Files are taken from the player as copies of
their own (reflinks where the file system has them), never hard links: a player rebuilt in place never changes a package. A
package without an archive is published under a name of its own, so it never replaces a release's folder or archive:
...-folder/ (--no-archive) or ...-test/ (marked NOT FOR RELEASE). Each attempt builds in its own folder under
Builds/release/.staging/ and publishes under a lock for the name (.locks/): two runs of one minute (a manual one and a build's
--release) do not mix their files.
"""
import argparse
import contextlib
import datetime
import filecmp
import glob
import hashlib
import io
import os
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile
import zlib
import json

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import macsign  # noqa: E402
import paths  # noqa: E402
import targets  # noqa: E402

TARGET = (paths.CFG.get("build_target") or "win64").lower()
targets.need(TARGET, targets.UNITY, "release")
EXE = "Lustre.x86_64" if TARGET == "linux64" else "Lustre.exe"
LAUNCH = "Lustre" if TARGET == "linux64" else "Lustre.exe"          # (Linux: the launcher script, Lustre.sh in a player)
README_NAME, PROGRAM = "Read me.txt", "program"
LAUNCHER_INPUTS = {"bd130": "diamond", "sp130": "pearl"}    # (which copy in it is which edition's)
LAUNCHER_FILE = "recomplauncher.json"               # (how RecompLauncher sets Lustre up: docs/RECOMPLAUNCHER.md; it looks for it at the top)
# not shipped: Unity's debug symbols folder, anything a run left beside the game, the content of the developer's dump
SKIP_TOP = {"Lustre_BackUpThisFolder_ButDontShipItWithYourGame", "data", "mods", "saves", "gifts", "screenshots", "logs", "cache",
            "converter_layouts", "settings.ini", "settings.ini.new"}
SKIP_SA = {"AssetAssistant", "Movie"}
DEV_NOTE = """Developer validation package: the current build still contains compiled base game code until first-start replacement.
Keep this package local.

"""
GAME_SCRIPT_ASSEMBLIES = ("Assembly-CSharp", "AssetAssistant", "nn", "DebugLog")
# {titles}/{editions}: the editions the package's generator profiles keep (--without-edition); {launch}: LAUNCH
README = """Lustre - a native PC reconstruction of Pokemon {titles} (v1.3.0)

Lustre plays YOUR copy of {editions}: on the first
start it asks for the ExeFS (the game's code) and RomFS (its data) you extracted from your own game, decrypted and with the
v1.3.0 update applied (as a folder with both, or as one .nup file), prepares them once as one file in data/, and starts. To play it does not need them any
more; a new version of Lustre may, to bring the prepared game up to date.
Lustre decrypts nothing and needs no keys: an .nsp / .xci is refused.

Start: {launch}. Everything Lustre writes stays in this folder. A folder appears when there is something to put in it:
  data/          your prepared game, and one file for each big import (Luminescent Platinum, National Dex). Delete a file to
                 remove it. On another computer with the same system, the setup page takes it with "I have a prepared
                 file...". It is made from your own copy of the game: keep it to yourself.
  mods/          one folder for each other mod. A mod you downloaded can lie here as well: the Mods page offers it.
  saves/         one folder for each game, with its backups. To bring a save, use the start menu, or put it in there.
  gifts/  screenshots/  settings.ini  logs/
  cache/         working files. It can be deleted at any time while Lustre is closed.
Put the folder somewhere you can write to: Lustre does not start from a folder it cannot write to (a system folder such as
Program Files, a read-only mount), and says so. The disk cannot be FAT32, as many USB sticks are: it holds no file over 4 GB. exFAT and
NTFS are fine. To update Lustre, close it, delete its program/ folder, if it has one, and copy everything that lies in the new
version's folder into your Lustre folder, replacing the files there. Your saves, settings, mods and prepared games stay.

Mods: the start menu's Mods page adds a Switch mod as you downloaded it (.zip, .7z, .rar, .tar.*), e.g. Luminescent
Platinum 2.2F, which then shows up as a game of its own with its own saves.

Command line ({launch} --help lists all):
  --prepare --dump <folder with exefs/ + romfs/, or .nup file> [--mod <archive>] [--data <folder>]   generate the code + convert without a window
                              (launchers; exit 0/1/2/3/4/5)
  --game vanilla|<mod id>     start a game without the start menu
  --user-dir <folder>, --fullscreen, --borderless, --windowed, --width, --height, --set key=value

Shaders: the first start converts the game's shaders with Lustre's shader converter, which this package carries:
{converter}
A copy of Lustre without these files cannot convert the game.

Licences and credits: {licences} (including the credited uDPR contributions).
"""

MAC_README = """Lustre for Macs with Apple silicon (macOS 12 or later) - a native reconstruction of Pokemon {titles} (v1.3.0)

1. Put "Lustre" wherever you like, for example into Applications.
2. Open it. macOS does not know who made Lustre and stops it the first time: open System Settings, Privacy & Security, and choose
   "Open Anyway" at the bottom.
3. Lustre asks for YOUR copy of {editions}, as two decrypted folders (ExeFS and RomFS, with the v1.3.0 update), and prepares it once;
   that takes a while and needs about 10 GB of free room. Or choose a game file that Lustre made for a Mac on another computer:
   {files}.
4. Mods and the National Dex (from your own copies of other games) are on the start screen, as on a PC. Their files are read where they
   lie, an external disk will do; only the result goes to your Library folder.

Saves, settings, the prepared game and the log are in your Library folder under Application Support, Lustre. (In the Finder: the menu
Go, hold the Option key, Library.) The prepared game is made from your own copy of the game: keep it to yourself.

Licences and credits: inside the app (right-click, Show Package Contents), Contents/Resources: LICENSE, THIRD_PARTY.md and licenses/.
"""

MAC_HELPER = os.path.join("Contents", "Helpers", "ooz")           # (DesktopKraken looks for it there)
CONVERTER_LIBS = ("lustre_shader_compiler.dll", "liblustre_shader_compiler.so", "liblustre_shader_compiler.dylib")
TARGET_LIB = {"win64": CONVERTER_LIBS[0], "linux64": CONVERTER_LIBS[1], "macos": CONVERTER_LIBS[2]}       # (the one the target's player loads)


def converter_files(out, target=None):
    """The shader converter's files in a package (out): the translator assembly and the target's native compiler library (the
    other platform's library is not what the player loads), as package paths with '/'. A desktop product package needs both (it
    carries no shaders.pack, shaders-7); two copies of either are refused (which one loads would be a guess)."""
    lib = TARGET_LIB[target or TARGET]
    found = {"translator": [], "library": []}
    for root, _, files in os.walk(out):
        for f in sorted(files):
            rel = os.path.relpath(os.path.join(root, f), out).replace(os.sep, "/")
            if f == "Lustre.ShaderXlate.dll":
                found["translator"].append(rel)
            elif f == lib:
                found["library"].append(rel)
    missing = [k for k, v in found.items() if not v]
    if missing:
        raise SystemExit("release: the package has no shader converter %s (Lustre.ShaderXlate.dll / %s) - run setup/stages/"
                         "shader_convert.py before the player build" % (" or ".join(missing), lib))
    twice = ["%s (%s)" % (k, ", ".join(sorted(v))) for k, v in found.items() if len(v) > 1]
    if twice:
        raise SystemExit("release: the package has more than one shader converter %s" % "; ".join(twice))
    return [found["translator"][0], found["library"][0]]


def shader_convert_stage():
    import importlib.util
    spec = importlib.util.spec_from_file_location("shader_convert", os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                                                                  "shader_convert.py"))
    sc = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(sc)
    return sc


def add_licences(folder, target=None):
    """The licence texts of everything a package contains, into its licenses folder: docs/licenses and the shader converter's notices."""
    shutil.copytree(os.path.join(paths.PROJECT, "docs", "licenses"), folder, dirs_exist_ok=True, copy_function=copy_replacing)
    for name, f in shader_convert_stage().notices((target or TARGET) == "win64").items():
        copy_replacing(str(f), os.path.join(folder, name))


def converter_provenance(out, files, custom=False, target=None):
    """The package's shader converter checked against this checkout's pin (setup/data/shader_converter.json): the translator and
    the target's native library (files, from converter_files) by SHA-256 against the pinned file of that kind, and the writer's
    registration in Lustre.Player by its identity, a digest of the converter sources and binaries it was installed with
    (shader_convert.converter_identity). This is the build's provenance: that the writer then starts is what the first start shows
    (setup/stages/first_start.sh). A player whose converter is not this checkout's build - or has no writer - is refused;
    --custom-converter only reports what it carries, and returns the differences (main marks such a package NOT FOR RELEASE)."""
    import hashlib
    sc = shader_convert_stage()
    pinned = sc.pinned()
    target = target or TARGET
    lib = {"linux64": pinned[1], "macos": sc.pinned(keys=("mac_lib",))[0]}.get(target, pinned[2])
    # (the Metal shader writer: the game loads it for a Mac's or an iPhone's shaders, a desktop package carries it beside the compiler)
    metal = sc.pinned(keys=({"linux64": "linux_metal", "macos": "mac_metal"}.get(target, "windows_metal"),))[0]
    def read(path):
        with open(path, "rb") as f:
            return f.read()
    def forms(f):
        """The digests under which a finished package may carry the pinned file: as it is, on a Mac also with a library's signature."""
        data = f.read_bytes()
        made = [data]
        if target == "macos" and f.suffix == ".dylib":
            import macsign
            made.append(macsign.signed_library(data, f.name))
        return [hashlib.sha256(d).hexdigest() for d in made]
    problems, have = [], {}
    metals = [os.path.relpath(os.path.join(r, f), out).replace(os.sep, "/") for r, _, fs in os.walk(out) for f in fs if f == metal.name]
    if len(metals) != 1:
        problems.append("%d %s in the package" % (len(metals), metal.name))
    for rel, pin in list(zip(files, (pinned[0], lib))) + [(rel, metal) for rel in metals]:
        digest = hashlib.sha256(read(os.path.join(out, rel))).hexdigest()
        have[rel] = digest[:8]
        want = forms(pin)
        if digest not in want:
            problems.append("%s is %s, the pin %s" % (rel, digest[:16], want[0][:16]))
    players = [os.path.join(r, f) for r, _, fs in os.walk(out) for f in fs if f == "Lustre.Player.dll"]
    blob = read(players[0]) if len(players) == 1 else b""
    if len(players) != 1:
        problems.append("%d Lustre.Player.dll in the package" % len(players))
    prefix = "Lustre.ShaderConvert:"
    identity = prefix + sc.converter_identity(*pinned)
    found = identity
    if identity.encode("utf-16-le") not in blob:
        at = blob.find(prefix.encode("utf-16-le"))
        found = blob[at:at + 2 * (len(identity))].decode("utf-16-le", "replace") if at >= 0 else None
        problems.append("Lustre.Player's shader writer is %s, the pin's %s" % (found or "missing (no registration)", identity))
    # (what the package carries: for a --custom-converter package that is not the pin's)
    report = "translator %s, library %s, writer %s" % (have.get(files[0]), have.get(files[1]),
                                                     found[len(prefix):][:16] if found else "missing")
    if problems and not custom:
        raise SystemExit("release: the shader converter is not this checkout's pinned build (setup/data/shader_converter.json):"
                         "\n  " + "\n  ".join(problems) + "\nrebuild the player after setup stage converter, or package a test "
                         "build with --custom-converter")
    print("release: shader converter %s (%s)" % ("NOT the pinned build, allowed (--custom-converter): " + "; ".join(problems)
                                                 if problems else "the pinned build", report), flush=True)
    return problems


def newest_player(prefix=TARGET + "_", what="development"):
    players = sorted(glob.glob(os.path.join(paths.PROJECT, "Builds", prefix + "*", EXE)), key=os.path.getmtime)
    if not players:
        sys.exit("release: no %s %s player under Builds (run the build stage first)" % (what, TARGET))
    return os.path.dirname(players[-1])


FICLONE = 0x40049409                                             # (Linux ioctl: a copy-on-write clone of a whole file)


def copy_file(src, dst):
    """A package file of its own: never a hard link to the player's (a player rewritten in place would change a published
    package). A reflink where the file system has them (btrfs, XFS: no extra space until either side is written, and a write to
    the player gives the player new blocks), else a full copy."""
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    if os.name != "nt":
        import fcntl
        try:
            with open(src, "rb") as fi, open(dst, "xb") as fo:
                fcntl.ioctl(fo.fileno(), FICLONE, fi.fileno())
            shutil.copystat(src, dst)
            return
        except OSError:
            if os.path.lexists(dst):
                os.unlink(dst)                                    # (no reflink here: a plain copy below)
    shutil.copy2(src, dst)


def copy_replacing(src, dst):
    # (a package file is its own copy, copy_file; replacing the entry still never writes through to an input file)
    if os.path.lexists(dst):
        os.unlink(dst)
    return shutil.copy2(src, dst)


def private_markers():
    """What must not be in a shipped file: this checkout's folder, the drive it is on (its mount folder, and the id that folder
    is named after), the home folder and the user name (as the compiler, the linker or a tool would write them: UTF-8 and
    UTF-16)."""
    import getpass
    words = {os.path.realpath(paths.PROJECT), os.path.abspath(paths.PROJECT), os.path.realpath(os.path.expanduser("~"))}
    mount = os.path.realpath(paths.PROJECT)
    while not os.path.ismount(mount):
        mount = os.path.dirname(mount)
    words.update(drive_words(mount))
    try:
        user = getpass.getuser()
    except Exception:                                    # (no user name to look for)
        user = ""
    if len(user) >= 3:
        words.add(user)
    return sorted({m for w in words if w and w != "/" for m in (w.encode("utf-8"), w.encode("utf-16-le"))}, key=len)


def drive_words(mount):
    """The words that name a drive by its mount folder: the folder itself when it is somewhere of its own (/run/media/<user>/<id>;
    not /home or /mnt/x, which are other machines' folders as well), and its last part when that is a drive id."""
    last = os.path.basename(mount)
    words = {mount} if len([x for x in mount.split(os.sep) if x]) >= 3 else set()
    if re.fullmatch(r"[0-9A-Fa-f-]{8,}", last):
        words.add(last)
    return words


def readable_contents(name, data):
    """(name, bytes) of a file and of what is packed in it: a gzip or zlib stream, a zip's files."""
    yield name, data
    try:
        if data[:2] in (b"\x1f\x8b", b"\x78\x01", b"\x78\x5e", b"\x78\x9c", b"\x78\xda"):
            yield name, zlib.decompressobj(47).decompress(data)
        elif data[:4] == b"PK\3\4":
            with zipfile.ZipFile(io.BytesIO(data)) as z:
                for i in z.infolist():
                    yield name, i.filename.encode("utf-8") + b"\0" + z.read(i)
    except (zlib.error, zipfile.BadZipFile, RuntimeError, NotImplementedError):    # (not packed after all, or not readable by us)
        pass


def find_private_paths(out, markers=None):
    """What a package says about this machine (private_markers): [(relative path, what), ...]. Every file and folder: its name, a
    link's target, the contents, and what is packed in it (readable_contents)."""
    markers = private_markers() if markers is None else markers
    found = []

    def look(rel, data):
        hit = next((m for m in markers if m in data), None)
        if hit is not None:
            found.append((rel, hit.decode("utf-16-le" if b"\0" in hit else "utf-8")))
        return hit is not None

    for root, folders, files in os.walk(out):
        for f in folders + files:
            p = os.path.join(root, f)
            rel = os.path.relpath(p, out).replace(os.sep, "/")
            if look(rel, os.fsencode(f)):
                continue
            if os.path.islink(p):
                look(rel, os.fsencode(os.readlink(p)))
            elif os.path.isfile(p):
                with open(p, "rb") as h:
                    data = h.read()
                any(look(n, d) for n, d in readable_contents(rel, data))
    return sorted(found)


def check_archive(archive, markers=None):
    """Stops when the archive's own entries (names, link targets, owner and group) name this machine: the packed tree was checked
    before, but tar also writes who owns each file."""
    markers = private_markers() if markers is None else markers
    if archive.endswith(".zip"):
        with zipfile.ZipFile(archive) as z:
            words = {w for i in z.infolist() for w in (i.filename.encode("utf-8"), i.comment, i.extra)} | {z.comment}
    else:
        with tarfile.open(archive) as t:
            words = {w.encode("utf-8", "surrogateescape") for i in t for w in (i.name, i.linkname, i.uname, i.gname)}
    named = sorted({w.decode("utf-8", "replace") for w in words if any(m in w for m in markers)})
    if named:
        sys.exit("release: the archive's own entries name this machine: %s" % ", ".join(named[:5]))


def nobody(entry):
    """A tar entry without this machine's user (tar writes the owner's name and number with each file)."""
    entry.uid = entry.gid = 0
    entry.uname = entry.gname = ""
    return entry


def drop_game_layouts(pack):
    """scripts.pack without the game scripts' entries: those layouts came from the development build's compiled base game code;
    the product's game types are generated from the user's own metadata and already have the game's layout."""
    doc = json.loads(zlib.decompress(open(pack, "rb").read()))
    before = len(doc["scripts"])
    doc["scripts"] = {k: v for k, v in doc["scripts"].items() if k.split("|", 1)[0] not in GAME_SCRIPT_ASSEMBLIES}
    with open(pack + ".new", "wb") as f:
        f.write(zlib.compress(json.dumps(doc, separators=(",", ":")).encode("utf-8"), 9))
    os.replace(pack + ".new", pack)
    print("release: scripts.pack: %d of %d script layouts kept (game scripts dropped)" % (len(doc["scripts"]), before), flush=True)


def relayout(pack, player):
    """The pack in the product player's own Unity layouts: the development build it was made from may be another Unity version
    (2026-12-19: a23 development build, Unity 7000.0.0b2 product). The product build writes those layouts beside the player
    (converter_layouts/layouts, Assets/Editor/LustreProduct/ConverterLayouts.cs; never part of a package)."""
    bundle = os.path.join(player, "converter_layouts", "layouts")
    if not os.path.isfile(bundle):
        sys.exit("release: %s has no converter_layouts/layouts (made by the product build since 2026-12-19): build the product "
                 "again" % player)
    print(">> udpr_convert.scripts relayout", flush=True)
    if subprocess.run([sys.executable, "-m", "udpr_convert.scripts", "relayout", pack, bundle],
                      cwd=os.path.join(paths.PROJECT, "converter")).returncode:
        sys.exit("release: udpr_convert.scripts relayout failed")


def make_packs(aa, out, shaders=False):
    """The converter's packs from a player's own bundles (aa): scripts.pack and bundles.txt, and shaders.pack only with shaders=True
    (phone players, which have no in-player shader converter yet; desktop players convert the shaders themselves, shaders-7)."""
    os.makedirs(out, exist_ok=True)
    conv = os.path.join(paths.PROJECT, "converter")
    dump_aa = paths.need(paths.AA, "dump")
    py = sys.executable
    stale = os.path.join(out, "shaders.pack")
    if not shaders and os.path.exists(stale):
        os.remove(stale)                                          # (an earlier run's, in a reused folder)
    for args in ([["shaderpack", "make", aa, stale]] if shaders else []) + [
                 ["scripts", "make", aa, dump_aa, os.path.join(out, "scripts.pack")]]:
        print(">> udpr_convert.%s %s" % (args[0], args[1]), flush=True)
        if subprocess.run([py, "-m", "udpr_convert." + args[0]] + args[1:], cwd=conv).returncode:
            sys.exit("release: udpr_convert.%s failed" % args[0])
    names = []
    for root, _, files in os.walk(aa):
        for f in files:
            rel = os.path.relpath(os.path.join(root, f), aa).replace(os.sep, "/")
            if rel != "Dpr.bin":
                names.append(rel)
    names.sort()
    with open(os.path.join(out, "bundles.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(names) + "\n")
    print("release: packs made (%d bundles listed)" % len(names), flush=True)


def editions(generator):
    """The edition names the package's generator profiles keep, in profiles.tsv order ("Brilliant Diamond", ...)."""
    table = os.path.join(generator, "profiles.tsv")
    names = []
    for line in open(table, encoding="utf-8").read().splitlines():
        if line.strip() and not line.startswith("#"):
            name = line.split("\t")[1].rsplit(" ", 1)[0]          # ("Brilliant Diamond 1.3.0")
            if name not in names:
                names.append(name)
    if not names:
        sys.exit("release: the package's generator profiles name no edition")
    return names


def leave_out_editions(generator, ids):
    """Drops the editions from the package's generator profiles (profiles.tsv rows and their folders)."""
    table = os.path.join(generator, "profiles.tsv")
    lines = open(table, encoding="utf-8").read().splitlines()
    known = {l.split("\t", 1)[0] for l in lines if l.strip() and not l.startswith("#")}
    unknown = sorted(set(ids) - known)
    if unknown:
        sys.exit("release: --without-edition names no edition of this player: " + ", ".join(unknown))
    keep = [l for l in lines if not l.strip() or l.startswith("#") or l.split("\t", 1)[0] not in ids]
    # (a new file, never a write into the existing one: whatever it shares, the input player is never written to)
    with open(table + ".new", "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(keep) + "\n")
    os.replace(table + ".new", table)
    for i in ids:
        shutil.rmtree(os.path.join(generator, i), ignore_errors=True)
        print("release: leaves out the %s edition (no recorded game assembly): the player refuses its dump" % i, flush=True)


def launcher_file(ids):
    """recomplauncher.json for a package without these editions: it offers no game the player would refuse."""
    with open(os.path.join(paths.PROJECT, LAUNCHER_FILE), encoding="utf-8") as f:
        text = f.read()
    gone = {LAUNCHER_INPUTS[i] for i in ids if i in LAUNCHER_INPUTS}
    if not gone:
        return text
    file = json.loads(text)
    file["inputs"] = [i for i in file["inputs"] if i["id"] not in gone]
    file["games"] = [g for g in file["games"] if not gone & set(g["inputs"])]
    file["prepare"]["args"] = [a for a in file["prepare"]["args"] if not any("{input:%s}" % g in a for g in gone)]
    return json.dumps(file, ensure_ascii=False, indent=2) + "\n"


def write_launcher_file(out, ids):
    with open(os.path.join(out, LAUNCHER_FILE), "w", encoding="utf-8", newline="\n") as f:
        f.write(launcher_file(ids))


def arrange(out, program, target=None):
    """The folder as the player sees it: Lustre and the read-me, and with program=True everything else in program/. Windows: the
    executable stays at the top as well, where it only starts the one in program/ (native/windows_launcher); without a program/
    folder the DLLs lie beside it. Linux: the launcher script goes by the name Lustre."""
    linux = (target or TARGET) == "linux64"
    top = {README_NAME, "NOT_FOR_RELEASE.txt", LAUNCHER_FILE} | ({"Lustre.sh"} if linux else set())
    if program:
        names = [n for n in os.listdir(out) if n not in top]
        os.makedirs(os.path.join(out, PROGRAM))
        for n in names:
            os.rename(os.path.join(out, n), os.path.join(out, PROGRAM, n))
        if not linux:
            copy_file(os.path.join(out, PROGRAM, "Lustre.exe"), os.path.join(out, "Lustre.exe"))
            if not filecmp.cmp(os.path.join(out, PROGRAM, "Lustre.exe"), os.path.join(out, "Lustre.exe"), shallow=False):
                sys.exit("release: Lustre.exe at the top of the package is not the checked one in %s/" % PROGRAM)
    if linux and os.path.exists(os.path.join(out, "Lustre.sh")):
        os.rename(os.path.join(out, "Lustre.sh"), os.path.join(out, "Lustre"))


def program_of(folder):
    """Where the program's own files are in a player or a package."""
    inner = os.path.join(folder, PROGRAM)
    return inner if os.path.isdir(os.path.join(inner, "Lustre_Data")) else folder


PUBLISHED_SUFFIX = {"release": "", "folder": "-folder", "test": "-test"}


def published_name(name, kind):
    """The published name of a package: a release (folder + archive) takes the name; a folder-only (--no-archive) or test (NOT FOR
    RELEASE) package gets a name of its own, so it never replaces a release's folder or its archive (a download)."""
    return name + PUBLISHED_SUFFIX[kind]


def new_staging(release_dir, name):
    """This attempt's own staging folder: release_dir/.staging/<name>.<pid>.<random> (on the release folder's disk, so that
    publishing is a rename). Created here and never reused: two attempts for one name and minute - a manual run and a build's
    --release - each build, check and archive their own tree."""
    import uuid
    path = os.path.join(release_dir, ".staging", "%s.%d.%s" % (name, os.getpid(), uuid.uuid4().hex))
    os.makedirs(path)                                         # (exists already: refused, never shared)
    return path


@contextlib.contextmanager
def release_lock(release_dir, name):
    """One publisher at a time for a release name (release_dir/.locks/<name>.lock): waits for the other attempt's publication.
    The OS drops the lock when the process ends."""
    path = os.path.join(release_dir, ".locks", name + ".lock")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "a+b") as handle:
        if os.name == "nt":
            import msvcrt
            if os.path.getsize(path) == 0:
                handle.write(b"\0")
                handle.flush()
            while True:
                handle.seek(0)
                try:
                    msvcrt.locking(handle.fileno(), msvcrt.LK_LOCK, 1)   # (gives up after ~10 s: wait again)
                    break
                except OSError:
                    continue
            try:
                yield
            finally:
                handle.seek(0)
                msvcrt.locking(handle.fileno(), msvcrt.LK_UNLCK, 1)
        else:
            import fcntl
            fcntl.flock(handle.fileno(), fcntl.LOCK_EX)
            try:
                yield
            finally:
                fcntl.flock(handle.fileno(), fcntl.LOCK_UN)


def make_archive(tree, staging, name, target=None):
    """The archive of a staged, checked tree, written in the staging folder: a .tar.gz for Linux, a .zip for Windows and the Mac
    (made on Linux it says which files are programs)."""
    if (target or TARGET) == "linux64":
        arc = os.path.join(staging, name + ".tar.gz")
        with tarfile.open(arc, "w:gz", compresslevel=6) as t:
            t.add(tree, arcname=name, filter=nobody)
    else:
        arc = os.path.join(staging, name + ".zip")
        with zipfile.ZipFile(arc, "w", zipfile.ZIP_DEFLATED) as z:
            for root, _, files in os.walk(tree):
                for f in sorted(files):
                    p = os.path.join(root, f)
                    z.write(p, os.path.join(name, os.path.relpath(p, tree)))
        if (target or TARGET) == "macos":
            check_mac_programs(arc)
    check_archive(arc)
    return arc


def check_mac_programs(archive):
    """The Finder makes a program only of a file whose mark says so in the .zip."""
    with zipfile.ZipFile(archive) as z:
        for i in z.infolist():
            if "/Contents/MacOS/" in i.filename or "/Contents/Helpers/" in i.filename:
                if i.create_system != 3 or i.external_attr >> 16 & 0o111 != 0o111:
                    sys.exit("release: %s would not be a program after unpacking" % i.filename)


def publish(release_dir, name, kind, tree, archive=None):
    """Publishes a staged tree (and, for a release, its archive) under the name's lock: the earlier package of that published
    name moves out (into the staging folder, removed with it), then the new folder and archive are renamed in. A release replaces
    the earlier release folder and its archive together; a folder-only or test package (published_name) touches only its own
    folder, never an archive. Returns (published folder, published archive or None)."""
    if (kind == "release") != (archive is not None):
        raise ValueError("release: a release is published with its archive, a %s package without one" % kind)
    final = os.path.join(release_dir, published_name(name, kind))
    exts = (".tar.gz", ".zip") if kind == "release" else ()
    replaced = os.path.join(os.path.dirname(tree), "replaced")
    published = final + (".tar.gz" if archive.endswith(".tar.gz") else ".zip") if archive else None
    with release_lock(release_dir, name):
        os.makedirs(replaced)
        moved, placed = [], []
        try:
            for old in [final] + [final + e for e in exts]:
                if os.path.lexists(old):
                    os.rename(old, os.path.join(replaced, os.path.basename(old)))
                    moved.append(old)
            for src, dst in ((tree, final), (archive, published)):
                if src:
                    os.rename(src, dst)
                    placed.append((src, dst))
        except BaseException:
            # (cut short: the new files go back to staging and the earlier package back in place - never neither)
            for src, dst in reversed(placed):
                os.rename(dst, src)
            for old in moved:
                os.rename(os.path.join(replaced, os.path.basename(old)), old)
            raise
    return final, published


def release_number():
    """PcFolder.Release: the number in every folder and data file, by which an older Lustre knows that a newer one was there."""
    source = os.path.join(paths.PROJECT, "Assets", "Scripts", "_Ours", "Player", "PcPlatform", "PcFolder.cs")
    with open(source, encoding="utf-8") as f:
        return int(re.search(r"public const int Release = (\d+);", f.read()).group(1))


def release_tags():
    """{release number: commit} of the releases that are out: each has the tag release-<number>."""
    r = subprocess.run(["git", "-C", paths.PROJECT, "for-each-ref", "refs/tags/release-*", "--format=%(refname:strip=2) %(if)%(*objectname)%(then)%(*objectname)%(else)%(objectname)%(end)"],
                       capture_output=True, text=True)
    tags = (line.split() for line in r.stdout.splitlines())
    return {int(name[8:]): commit for name, commit in tags if name[8:].isdigit()}


def release_problem(number, commit, tags):
    """Why a package with this release number must not be made, or None: a number stands for one release only."""
    taken = [n for n, c in tags.items() if n >= number and c != commit]
    if taken:
        return ("release %d is out already (tag release-%d): raise PcFolder.Release to %d. An older Lustre knows a newer folder and newer data "
                "files by it." % (max(taken), max(taken), max(taken) + 1))
    return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--player", help="the player folder (default: the newest product player; --dev: development)")
    ap.add_argument("--packs-from", help="the development player whose bundles make the converter's packs (default: the newest)")
    ap.add_argument("--ooz", metavar="FOLDER", help="offline desktop helper built with native/ooz/build.py (Resources/ooz of a "
                    "build made outside the checkout); a product package needs it or --without-ooz")
    ap.add_argument("--without-ooz", action="store_true",
                    help="a product package without the desktop Kraken helper: its National Dex import then stops at once for "
                         "Scarlet/Violet, Sword/Shield and the Legends dumps, naming the missing helper")
    ap.add_argument("--no-archive", action="store_true")
    ap.add_argument("--dev", action="store_true", help="development package (contains compiled base game code; keep local)")
    ap.add_argument("--without-edition", action="append", default=[], metavar="ID",
                    help="leave an edition out of a product package (its generator profile: the player then refuses that dump), "
                         "for one whose game assembly is not recorded yet; never the edit layer's own edition")
    ap.add_argument("--allow-path-leak", action="append", default=[], metavar="REL",
                    help="(testing only) accept this shipped file naming the build machine; the package is marked NOT FOR "
                         "RELEASE (NOT_FOR_RELEASE.txt) and gets no archive")
    ap.add_argument("--custom-converter", action="store_true",
                    help="package a player whose shader converter is not this checkout's pinned build (report it, do not refuse)")
    ap.add_argument("--managed-like", metavar="PLAYER",
                    help="the other platform's product player or package: Managed/ must hold the same files, besides each "
                         "platform's own Unity modules (so no facade is missing). Required for a Windows product package")
    ap.add_argument("--program-folder", action=argparse.BooleanOptionalAction, default=TARGET == "linux64",
                    help="the program's own files in program/, only Lustre and the read-me beside it (default on Linux; on Windows "
                         "off until it has passed a test on Windows)")
    a = ap.parse_args()
    product = not a.dev
    mac = TARGET == "macos"
    if mac and not product:
        sys.exit("release: --dev is not for a Mac")
    problem = ooz_problem(a, product)
    if problem:
        sys.exit("release: " + problem)
    number = release_number()
    if product:
        head = subprocess.run(["git", "-C", paths.PROJECT, "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
        problem = release_problem(number, head, release_tags())
        if problem:
            sys.exit("release: " + problem)
        print("release: number %d; when this package goes out, tag its commit release-%d" % (number, number), flush=True)
        player = os.path.abspath(a.player) if a.player else newest_player("product_" + TARGET + "_", "product")
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import product as product_stage  # noqa: E402
        product_stage.check_player(player)
        if product_stage.DEFAULT_PROFILE in a.without_edition:
            sys.exit("release: the edit layer is built from %s; it cannot be left out" % product_stage.DEFAULT_PROFILE)
        product_stage.check_profiles(player, a.without_edition)
        if a.managed_like:
            differ = product_stage.managed_differences(player, program_of(os.path.abspath(a.managed_like)))
            for f, who in differ:
                print("release: Managed/%s only in %s" % (f, who), flush=True)
            if differ:
                sys.exit("release: Managed/ differs from %s's (a missing facade fails the game at boot; product.py "
                         "--editlayer-from adds the edit layer's)" % a.managed_like)
            print("release: Managed/ matches %s's (besides each platform's Unity modules)" % a.managed_like, flush=True)
        elif TARGET != "linux64":
            sys.exit("release: a Windows or Mac product package is checked against a Linux one: --managed-like <Linux product player>")
        packs_from = os.path.abspath(a.packs_from) if a.packs_from else newest_player()
    else:
        player = os.path.abspath(a.player) if a.player else newest_player()
        packs_from = os.path.abspath(a.packs_from) if a.packs_from else player
    aa = os.path.join(packs_from, "Lustre_Data", "StreamingAssets", "AssetAssistant")
    if not os.path.isfile(os.path.join(aa, "Dpr.bin")):
        sys.exit("release: %s carries no bundles - the converter's packs are made from a full development player build" % packs_from)

    stamp = datetime.datetime.now().strftime("%Y%m%d_%H%M")
    name = "Lustre-%s-%s%s" % (TARGET, "" if product else "dev-", stamp)
    # Built in this attempt's own staging folder (new_staging) and published (publish) only when every check passed, under a
    # lock for the name: an attempt never reads or removes another one's files, a refused attempt leaves the published package of
    # its name as it was, and a published folder and its archive always come from one attempt. Checks and the archive are made on
    # the staged tree that is then renamed into place, never on a published path.
    release_dir = os.path.join(paths.PROJECT, "Builds", "release")
    staging = new_staging(release_dir, name)
    out = os.path.join(staging, name)
    try:
        print("release: %s -> %s (staged in %s)" % (player, os.path.join(release_dir, name), staging), flush=True)
        kind = make_mac_package(a, player, aa, out, staging, name) if mac else make_package(a, product, player, aa, out, staging, name)
        archive = make_archive(out, staging, name) if kind == "release" else None
        final, archive = publish(release_dir, name, kind, out, archive)
    finally:
        shutil.rmtree(staging, ignore_errors=True)               # (only this attempt's own; .staging stays for the others)
    if archive:
        print("release OK: %s (%.0f MB)" % (archive, os.path.getsize(archive) / 1e6), flush=True)
    else:
        print("release: %s (%s, no archive)" % (final, "NOT FOR RELEASE" if kind == "test" else "--no-archive"), flush=True)


def ooz_pin():
    """The SHA-256 of the Kraken helper a package for this target may carry (None: no build of it is approved yet)."""
    with open(os.path.join(paths.PROJECT, "setup", "data", "ooz_helper.json"), encoding="utf-8") as f:
        return json.load(f)["sha256"].get(TARGET)


def ooz_digest(folder):
    """The SHA-256 of the helper's executable in this folder; None without one."""
    program = os.path.join(folder, "ooz.exe" if TARGET == "win64" else "ooz")
    if not os.path.isfile(program):
        return None
    with open(program, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


def check_helper(out):
    """The copy that ships, not only the folder it came from: that one can change in between."""
    digest = ooz_digest(os.path.join(out, "Resources", "ooz"))
    if digest is None or digest != ooz_pin():
        sys.exit("release: the Kraken helper in the package is not the build setup/data/ooz_helper.json names")


def stage_mac_helper(app, source):
    """The Kraken helper in an app: the program in Contents/Helpers, where macOS expects a program inside an app (signed with the app), its
    sources and licences in Contents/Resources/ooz."""
    import runpy
    texts = os.path.join(app, "Contents", "Resources", "ooz")
    runpy.run_path(os.path.join(paths.PROJECT, "native", "ooz", "build.py"))["stage"](source, texts, False, True)
    if ooz_digest(texts) != ooz_pin():
        sys.exit("release: the Kraken helper in the package is not the build setup/data/ooz_helper.json names")
    os.makedirs(os.path.join(app, "Contents", "Helpers"))
    program = os.path.join(app, MAC_HELPER)
    copy_file(os.path.join(texts, "ooz"), program)
    os.remove(os.path.join(texts, "ooz"))
    os.chmod(program, 0o755)


def mac_helper_problem(app, source):
    """What is wrong with the Kraken helper of a finished, signed app; None when nothing is. Apple silicon ends an unsigned program at once,
    and one that may not run cannot be started: both would only show on a Mac, in the middle of an import."""
    program = os.path.join(app, MAC_HELPER)
    if not os.path.isfile(program):
        return "it is missing"
    if os.name != "nt" and os.stat(program).st_mode & 0o111 != 0o111:
        return "it is not marked as a program"
    with open(program, "rb") as f:
        data = f.read()
    if data[:4] != macsign.MACHO or macsign.arm64_slice(data) is None:
        return "it is no program for Apple silicon"
    wrong = macsign.library_problems(data)
    if wrong:
        return "; ".join(wrong)
    if ooz_digest(source) != ooz_pin():
        return "the folder it came from holds another build now"
    with open(os.path.join(source, "ooz"), "rb") as f:
        if data != macsign.signed_library(f.read(), "ooz"):
            return "it is not the build setup/data/ooz_helper.json names"
    return None


def ooz_problem(a, product):
    """A product package carries the desktop Kraken helper (Resources/ooz, in a Mac's app Contents/Helpers/ooz, staged from --ooz) unless
    --without-ooz says it is left out on purpose: never left out by forgetting the option. None when the options are consistent."""
    if a.ooz and a.without_ooz:
        return "--ooz and --without-ooz together"
    if a.ooz:
        digest = ooz_digest(a.ooz)
        if digest is None:
            return "--ooz %s holds no helper executable (a Resources/ooz folder made with native/ooz/build.py)" % a.ooz
        # (stage() checks the archives and the build script beside it; neither says what this program was built from)
        if digest != ooz_pin():
            return ("--ooz %s: its executable (sha256 %s) is not the build setup/data/ooz_helper.json names for %s; after a build of "
                    "your own with native/ooz/build.py, put its hash there" % (a.ooz, digest, TARGET))
    if product and not a.ooz and not a.without_ooz:
        return ("a product package carries the desktop Kraken helper: --ooz <Resources/ooz built with native/ooz/build.py>, or "
                "--without-ooz to leave it out (the National Dex import then stops for the Switch dumps that need it)")
    return None


def add_packs(aa, packs, data, player, product):
    """The converter's packs into a package's data folder, made in packs (this attempt's own) from the development build's own bundles (aa)."""
    make_packs(aa, packs)
    conv_dir = os.path.join(data, "StreamingAssets", "Lustre", "converter")
    os.makedirs(conv_dir, exist_ok=True)
    for f in ("scripts.pack",) + (() if product else ("bundles.txt",)):
        copy_replacing(os.path.join(packs, f), os.path.join(conv_dir, f))
    old_pack = os.path.join(conv_dir, "shaders.pack")
    if os.path.exists(old_pack):                                  # (a player with an earlier build's packs)
        os.remove(old_pack)
        print("release: shaders.pack left out (desktop: the in-player converter)", flush=True)
    if product:
        drop_game_layouts(os.path.join(conv_dir, "scripts.pack"))
        relayout(os.path.join(conv_dir, "scripts.pack"), player)


def make_mac_package(a, player, aa, out, staging, name):
    """A Mac package's tree: the app, whole and signed, and the read-me. Everything else is inside the app, the licences too. Returns
    its kind, as make_package."""
    import product as product_stage  # noqa: E402
    source, app = os.path.join(player, targets.APP), os.path.join(out, targets.APP)
    n = 0
    for root, folders, files in os.walk(source):
        for f in folders + files:
            path = os.path.join(root, f)
            if os.path.islink(path):
                sys.exit("release: %s is a link: a .zip would hold its target instead" % path)
            if f in files:
                copy_file(path, os.path.join(app, os.path.relpath(path, source)))
                n += 1
    add_packs(aa, os.path.join(staging, "packs"), targets.data(out), player, True)
    conv = converter_files(out)
    waived = converter_provenance(out, conv, a.custom_converter)
    resources = os.path.join(app, "Contents", "Resources")
    for f in ("LICENSE", "THIRD_PARTY.md"):
        copy_replacing(os.path.join(paths.PROJECT, f), os.path.join(resources, f))
    add_licences(os.path.join(resources, "licenses"))
    write_launcher_file(out, a.without_edition)                   # (beside the app: outside its seal)
    if a.ooz:
        stage_mac_helper(app, a.ooz)
    generator = os.path.join(targets.data(out), "StreamingAssets", "Lustre", "generator")
    if a.without_edition:
        leave_out_editions(generator, a.without_edition)
    names = editions(generator)
    with open(os.path.join(out, README_NAME), "w", encoding="utf-8", newline="\n") as f:
        f.write(MAC_README.format(titles=" / ".join(names), editions=" or ".join(names), files=" or ".join('"%s.lustre"' % x for x in names)))
    product_stage.check_player(out)
    product_stage.check_profiles(out)
    product_stage.check_pads(out, licence=True)
    product_stage.seal_mac(out)                                   # (last: the seal lists every file)
    problem = mac_helper_problem(app, a.ooz) if a.ooz else None
    if problem:
        sys.exit("release: the Kraken helper in the app: " + problem)
    not_for_release = ["the shader converter is not this checkout's pinned build (accepted with --custom-converter):\n" + "".join("  %s\n" % p for p in waived)] if waived else []
    not_for_release += refuse_private_paths(a, out)
    mark_test(out, not_for_release, name)
    size = sum(os.path.getsize(os.path.join(r, f)) for r, _, fs in os.walk(out) for f in fs)
    print("release: %d files of the player, %.0f MB" % (n, size / 1e6), flush=True)
    return "test" if not_for_release else "folder" if a.no_archive else "release"


def refuse_private_paths(a, out):
    """Stops when the package names this machine (find_private_paths). Returns the notes for one whose leaks --allow-path-leak accepts."""
    leaks = find_private_paths(out)
    allowed = {r.replace("\\", "/") for r in a.allow_path_leak}
    for f, what in leaks:
        print("release: %s names this machine (%s)%s" % (f, what, " - allowed for testing" if f in allowed else ""), flush=True)
    refused = [f for f, _ in leaks if f not in allowed]
    if refused:
        sys.exit("release: %d shipped file(s) carry build-machine paths - build them with a path map (product.py writes it "
                 "for the player)" % len(refused))
    if not leaks:
        print("release: nothing in the package names the build machine", flush=True)
        return []
    print("release: %d accepted path leak(s)" % len(leaks), flush=True)
    return ["these files name the build machine (accepted with --allow-path-leak for testing):\n" + "".join("  %s\n" % f for f, _ in leaks)]


def mark_test(out, not_for_release, name):
    marker = os.path.join(out, "NOT_FOR_RELEASE.txt")
    if os.path.lexists(marker):
        os.unlink(marker)
    if not_for_release:
        with open(marker, "w", encoding="utf-8", newline="\n") as f:
            f.write("NOT FOR RELEASE (a test package):\n" + "".join(not_for_release))
        print("release: NOT FOR RELEASE (NOT_FOR_RELEASE.txt) - no archive made, published as %s" % published_name(name, "test"),
              flush=True)


def make_package(a, product, player, aa, out, staging, name):
    """The package's tree (out, in this attempt's staging folder): the player without the game's content, the converter's packs,
    the licences and the README, checked. Returns its kind: "release" (gets an archive), "folder" (--no-archive) or "test" (marked
    NOT FOR RELEASE: a --custom-converter or --allow-path-leak waiver)."""
    if product:
        import product as product_stage  # noqa: E402
    # the player without the game's content
    n = 0
    for root, dirs, files in os.walk(player):
        rel = os.path.relpath(root, player)
        parts = [] if rel == "." else rel.split(os.sep)
        if len(parts) == 0:
            dirs[:] = [d for d in dirs if d not in SKIP_TOP]
        if parts == ["Resources"] and "ooz" in dirs:
            dirs.remove("ooz")  # never pick up a stale helper without its matching sources
        if parts == ["Lustre_Data", "StreamingAssets"]:
            dirs[:] = [d for d in dirs if d not in SKIP_SA]
        banks = len(parts) >= 4 and parts[:4] == ["Lustre_Data", "StreamingAssets", "Audio", "GeneratedSoundBanks"]
        os.makedirs(os.path.join(out, rel), exist_ok=True)       # (Wwise's own bank folder stays, empty)
        for f in files:
            if not parts and f in SKIP_TOP:
                continue
            if banks or (parts == ["Lustre_Data", "StreamingAssets", "Lustre"] and f == "layers.txt"):
                continue
            copy_file(os.path.join(root, f), os.path.join(out, rel, f))
            n += 1
    if a.ooz:
        import runpy
        helper = runpy.run_path(os.path.join(paths.PROJECT, "native", "ooz", "build.py"))
        helper["stage"](a.ooz, os.path.join(out, "Resources", "ooz"), TARGET == "win64")
        check_helper(out)
    add_packs(aa, os.path.join(staging, "packs"), os.path.join(out, "Lustre_Data"), player, product)
    if product:
        if a.without_edition:
            leave_out_editions(os.path.join(out, "Lustre_Data", "StreamingAssets", "Lustre", "generator"), a.without_edition)
        product_stage.check_player(out)
        product_stage.check_profiles(out)
        product_stage.check_launcher(out)
    # licences and the README for players
    for f in ("LICENSE", "THIRD_PARTY.md"):
        src = os.path.join(paths.PROJECT, f)
        if os.path.exists(src):
            copy_replacing(src, os.path.join(out, f))
    add_licences(os.path.join(out, "licenses"))
    if product:
        write_launcher_file(out, a.without_edition)
        product_stage.check_pads(out, licence=True)
        product_stage.check_sound(out)
    readme = os.path.join(out, README_NAME)
    if os.path.lexists(readme):
        os.unlink(readme)
    with open(readme, "w", encoding="utf-8", newline="\n") as f:
        inside = PROGRAM + "/" if a.program_folder else ""
        names = editions(os.path.join(out, "Lustre_Data", "StreamingAssets", "Lustre", "generator"))
        conv = converter_files(out) if product else []
        waived = converter_provenance(out, conv, a.custom_converter) if conv else []
        text = README.format(titles=" / ".join(names), editions=" or ".join(names), launch=LAUNCH,
                             licences="%sLICENSE, %sTHIRD_PARTY.md and %slicenses/" % ((inside,) * 3),
                             converter="\n".join("  " + inside + c for c in conv) or "  (not in this development package)")
        head, rest = text.split("\n\n", 1)
        f.write(head + "\n\n" + ("" if product else DEV_NOTE) + rest)
    not_for_release = []
    if waived:
        not_for_release.append("the shader converter is not this checkout's pinned build (accepted with --custom-converter):\n" +
                               "".join("  %s\n" % p for p in waived))
    if product:
        not_for_release += refuse_private_paths(a, out)
    mark_test(out, not_for_release, name)
    size = sum(os.path.getsize(os.path.join(r, f)) for r, _, fs in os.walk(out) for f in fs)
    print("release: %d files of the player, %.0f MB" % (n, size / 1e6), flush=True)
    arrange(out, a.program_folder)
    if not_for_release:
        return "test"
    return "folder" if a.no_archive else "release"


if __name__ == "__main__":
    main()
