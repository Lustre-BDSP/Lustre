"""Is the player's copy of the game whole (Player/Converter/GameFiles.cs)? The real code on made-up copies: files left out, and files that a folder's
list leaves out although they open by name. Needs Linux and a .NET SDK; downloads nothing.

LUSTRE_TEST_GAMES=<folder>:<folder> (each with exefs and romfs of a whole copy) tries the same with the real games: their files are only read."""
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
import unittest.mock

from test_nup import package
from test_updates import DOTNET, build

SOURCES = ["Player/PcPlatform/PcCopyWords"] + ["Player/Converter/" + n for n in
           ("GameFiles", "BundleCatalog", "NupFile", "DataPlaces", "PackFile", "PackFiles", "MountedCopy", "PackUpdate", "HeldFiles", "InPlace", "SetupLock")]
BUNDLES, SOUNDS = "StreamingAssets/AssetAssistant/", "StreamingAssets/Audio/GeneratedSoundBanks/Switch/"
MAIN = "StreamingAssets/Audio/GeneratedSoundBanks/Switch/Delphis_Main.bnk"          # (the one bank whose file is spelled differently from its name in Wwise_IDs.h)
MOVIES = ["%s/Ending/movie_%s_ed_%s_0%d.webm" % (e, e, w, i) for e in ("dia", "pea") for w in ("male", "female") for i in range(4)] + [
    "%s/Opening/movie_%s_%s.webm" % (e, e, n) for e in ("dia", "pea") for n in ["op_loop"] + [c + "_op" for c in "en fr ge it jp ko si sp tr".split()]]
OTHERS = ["globalgamemanagers", "globalgamemanagers.assets", "resources.assets", "resources.assets.resS"]


def text(s):
    data, n, out = s.encode(), len(s.encode()), b""
    while n > 127:
        out, n = out + bytes([n & 127 | 128]), n >> 7
    return out + bytes([n]) + data


def catalog(records):
    """A catalog as the game's is written (.NET's binary formatter): an array of records with a project, a name and the paths in the bundle."""
    members = ["projectName", "assetBundleName", "size", "assetPaths"]
    out, ids, seen = b"\0" + struct.pack("<iiii", 1, -1, 1, 0) + b"\x0c" + struct.pack("<i", 2) + text("Assembly"), iter(range(10, 10 ** 9)), {}
    def string(s):
        if s in seen:
            return b"\x09" + struct.pack("<i", seen[s])
        seen[s] = next(ids)
        return b"\x06" + struct.pack("<i", seen[s]) + text(s)
    out += b"\x07" + struct.pack("<iBii", 1, 0, 1, len(records) + 3) + b"\x04" + text("AssetBundleRecord") + struct.pack("<i", 2)
    first = None
    for project, name in records:
        me = next(ids)
        if first is None:
            first = me
            out += b"\x05" + struct.pack("<i", me) + text("Some.AssetBundleRecord") + struct.pack("<i", 4) + b"".join(map(text, members)) + bytes([1, 1, 0, 6, 9]) + struct.pack("<i", 2)
        else:
            out += b"\x01" + struct.pack("<ii", me, first)
        out += string(project) + string(name) + struct.pack("<q", 5) + b"\x11" + struct.pack("<ii", next(ids), 1) + string("assets/" + name + ".prefab")
    return out + b"\x0d\x03\x0b"


def bank(streamed):
    items = [struct.pack("<BI", 2, 13) + struct.pack("<IIBI", 7, 0x00040001, 1, s) for s in streamed]
    items.append(struct.pack("<BI", 2, 13) + struct.pack("<IIBI", 8, 0x00040001, 0, 999))                  # (one that lies in the bank: no file)
    music = struct.pack("<IBI", 9, 0, 2) + struct.pack("<IBIIB", 0x00650002, 0, 5, 0, 0) + struct.pack("<I", 3) + b"abc" + struct.pack("<IBIIB", 0x00040001, 2, 4000, 0, 0)
    items.append(struct.pack("<BI", 11, len(music)) + music)
    body = struct.pack("<I", len(items)) + b"".join(items)
    return b"BKHD" + struct.pack("<III", 8, 135, 1) + b"HIRC" + struct.pack("<I", len(body)) + body


def copy(bundles=300):
    """The files of a whole copy, below its Data folder."""
    records = [("Dpr", "group%d/bundle%d" % (i % 7, i)) for i in range(bundles)] + [("Battle", "fx/one")]
    tools = [("Dpr", "debug/scenes/boot"), ("Dpr", "scenes/messageviewer")]
    files = {BUNDLES + p + "/" + n: b"UnityFS" for p, n in records}
    files.update({BUNDLES + "Dpr.bin": catalog(records + tools), BUNDLES + "Dpr/Dpr": b"list", BUNDLES + "Dpr/not/named": b"UnityFS", BUNDLES + "Other/fx/one": b"UnityFS"})
    files.update({"StreamingAssets/Movie/" + m: b"movie" for m in MOVIES})
    files.update({o: b"assets" for o in OTHERS})
    names = ["INIT", "DELPHIS_MAIN", "EW001", "EW568", "EW569", "EG743", "EE031_G"]
    files[SOUNDS + "Wwise_IDs.h"] = ("namespace AK { namespace EVENTS { static const AkUniqueID PLAY = 1U; } namespace BANKS\n{\n" +
                                     "".join("static const AkUniqueID %s = %dU;\n" % (n, i) for i, n in enumerate(names)) + "} // namespace BANKS\n}").encode()
    files.update({SOUNDS + n: b"" for n in ("4000.wem", "11.wem", "12.wem", "77.wem")})                   # (77: named by nothing)
    files.update({SOUNDS + "Init.bnk": bank([]), MAIN: bank([11, 12]), SOUNDS + "EW001.bnk": bank([]), SOUNDS + "EW568.bnk": bank([])})
    return files


def put(folder, files):
    for name, data in files.items():
        path = folder / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)


# A folder's list without some of its files, as the program that caused this gave it: every name in $HIDE (one per line) is left out by readdir.
HIDE = r"""
#define _GNU_SOURCE
#include <dirent.h>
#include <dlfcn.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
static char *list; static int asked;
static int hidden(const char *n) {
    if (!asked) { asked = 1; const char *p = getenv("HIDE"); FILE *f = p ? fopen(p, "r") : 0;
        if (f) { list = calloc(1, 1 << 22); list[0] = '\n'; fread(list + 1, 1, (1 << 22) - 2, f); fclose(f); } }
    if (!list) return 0;
    char want[512]; snprintf(want, sizeof want, "\n%s\n", n); return strstr(list, want) != 0;
}
struct dirent *readdir(DIR *d) { static struct dirent *(*real)(DIR *); if (!real) real = dlsym(RTLD_NEXT, "readdir");
    struct dirent *e; while ((e = real(d)) && hidden(e->d_name)) {} return e; }
struct dirent64 *readdir64(DIR *d) { static struct dirent64 *(*real)(DIR *); if (!real) real = dlsym(RTLD_NEXT, "readdir64");
    struct dirent64 *e; while ((e = real(d)) && hidden(e->d_name)) {} return e; }
"""


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class GameFilesTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        build(cls("test_a_whole_copy"), cls.temp.name, "GameFilesChecks.cs", SOURCES, ["Assets/Plugins/SharpCompress/SharpCompress.dll"])
        cls.files = copy()

    def look(self, data, edition="diamond", *more, hide=()):
        env = {}
        if hide:
            compiler, library, names = shutil.which("cc") or shutil.which("gcc"), Path(self.temp.name) / "hide.so", Path(self.temp.name) / "hide.txt"
            if not compiler:
                self.skipTest("No C compiler")
            if not library.exists():
                library.with_suffix(".c").write_text(HIDE)
                subprocess.run([compiler, "-shared", "-fPIC", "-w", "-o", library, library.with_suffix(".c"), "-ldl"], check=True)
            names.write_text("\n".join(hide) + "\n")
            env = {"LD_PRELOAD": str(library), "HIDE": str(names)}
        with unittest.mock.patch.dict(os.environ, env):
            result = subprocess.run([DOTNET, str(Path(self.temp.name) / "GameFilesChecks.dll"), str(data), edition, *more], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr[:3000] + result.stdout[-500:])
        said = {k: [] for k in ("needed", "hidden", "missing", "bundle", "copied", "words")}
        for line in result.stdout.splitlines():
            kind, rest = line.split("\t", 1)
            said[kind].append(rest)
        return said

    def folder(self, without=()):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        put(Path(temp.name), {n: d for n, d in self.files.items() if n not in without})
        return Path(temp.name)

    def test_a_whole_copy(self):
        for edition in ("diamond", "pearl"):
            said = self.look(self.folder(), edition)
            self.assertEqual((said["hidden"], said["missing"]), ([], []))
            named = sorted(n[len(BUNDLES):] for n in self.files if n.startswith(BUNDLES) and n[len(BUNDLES):] not in ("Dpr.bin", "Dpr/Dpr", "Dpr/not/named"))
            self.assertEqual(said["bundle"], named)                                      # (Other/fx/one too: its name is known from Battle)
            self.assertEqual([c.split("\t")[0] for c in said["copied"]], [n for top in (SOUNDS, "StreamingAssets/Movie/") for n in sorted(self.files) if n.startswith(top)])
            self.assertEqual(said["needed"], [str(len(named) - 1 + 1 + 4 + 3 + len(OTHERS) + len(MOVIES) // 2)])

    def test_files_left_out(self):
        needed = self.look(self.folder())["needed"]
        gone = [BUNDLES + "Battle/fx/one", SOUNDS + "EW568.bnk", SOUNDS + "12.wem", SOUNDS + "4000.wem", "StreamingAssets/Movie/dia/Opening/movie_dia_ko_op.webm", "resources.assets.resS"]
        for left in ([gone[0]], [gone[5]], gone, [n for n in self.files if n.startswith(BUNDLES + "Dpr/group")], gone + [n for n in self.files if n.startswith(BUNDLES + "Dpr/group")][:94]):
            said = self.look(self.folder(left))
            self.assertEqual((sorted(said["missing"]), said["hidden"], said["needed"]), (sorted(left), [], needed))
        # (files the game never opens, and the other edition's movies: nobody has to have them)
        self.assertEqual(self.look(self.folder([BUNDLES + "Dpr/not/named", SOUNDS + "77.wem"] + ["StreamingAssets/Movie/" + m for m in MOVIES if m.startswith("pea")]))["missing"], [])
        self.assertEqual(len(self.look(self.folder([n for n in self.files if "Movie/pea" in n]), "pearl", "movies")["missing"]), len(MOVIES) // 2)

    def test_files_the_list_leaves_out(self):
        whole = self.look(self.folder())
        names = ["StreamingAssets/Movie/dia/Ending/movie_dia_ed_male_00.webm", BUNDLES + "Dpr/group3/bundle3", MAIN, SOUNDS + "11.wem", SOUNDS + "Wwise_IDs.h", "globalgamemanagers.assets"]
        for hide in (names[1:2], names, names + [n for n in self.files if n.startswith(BUNDLES + "Dpr/group")]):
            said = self.look(self.folder(), hide=[n.split("/")[-1] for n in hide])
            self.assertEqual((sorted(said["hidden"]), said["missing"]), (sorted(set(hide)), []))
            self.assertEqual([said[k] for k in ("needed", "bundle", "copied")], [whole[k] for k in ("needed", "bundle", "copied")])

    def test_a_nup_file(self):
        nup = lambda files: package([(0, 0, {**{"romfs/Data/" + n: d for n, d in files.items()}, "exefs/main": b"code", "exefs/main.npdm": b"title"})])
        path = self.folder() / "game.nup"
        path.write_bytes(nup(self.files))
        whole, folder = self.look(path), self.look(self.folder())
        self.assertEqual(whole, folder)
        path.write_bytes(nup({n: d for n, d in self.files.items() if n != SOUNDS + "11.wem"}))
        self.assertEqual(self.look(path)["missing"], [SOUNDS + "11.wem"])

    def refused(self, data):
        """What the program says when it cannot go on with this copy."""
        result = subprocess.run([DOTNET, str(Path(self.temp.name) / "GameFilesChecks.dll"), str(data), "diamond"], capture_output=True, text=True)
        self.assertNotEqual(result.returncode, 0, result.stdout[:500])
        self.assertIn("InvalidDataException" if Path(data).is_dir() else "BadCopyException", result.stderr[:3000])
        return result.stderr

    def test_a_damaged_catalog(self):
        whole = self.files[BUNDLES + "Dpr.bin"]
        nested = whole[:17] + (b"\x10" + struct.pack("<ii", 1, 1)) * 300000 + b"\x0b"                       # (arrays in one another, without an end)
        members = whole[:17] + b"\x05" + struct.pack("<i", 1) + text("Name") + struct.pack("<i", 0x7FFFFFC0) + b"\x01a" * 50
        for data in (catalog([]), whole[:17] + b"\x0b", nested, members):
            folder = self.folder()
            (folder / BUNDLES / "Dpr.bin").write_bytes(data)
            self.assertIn("the game's catalog cannot be read", self.refused(folder))

    def test_damaged_lists_of_sounds(self):
        folder = self.folder()
        header, bank_file = folder / SOUNDS / "Wwise_IDs.h", folder / MAIN
        whole, sounds = header.read_bytes(), bank_file.read_bytes()
        for data in (b"", whole[:whole.index(b"BANKS") + 60]):
            header.write_bytes(data)
            self.assertEqual(self.look(folder)["missing"], [SOUNDS + "Wwise_IDs.h"])
        header.write_bytes(whole)
        for cut in (1, 20, len(sounds) - 40):                                        # (in the last part of it, in one before)
            bank_file.write_bytes(sounds[:-cut])
            self.assertEqual(self.look(folder)["missing"], [MAIN])
        # (the parts end where they should, and one thing in them does not)
        at = sounds.index(b"HIRC") + 12
        bank_file.write_bytes(sounds[:at + 1] + struct.pack("<I", 5000) + sounds[at + 5:])
        self.assertEqual(self.look(folder)["missing"], [MAIN])
        bank_file.write_bytes(b"another kind of bank" * 3)
        self.assertEqual(self.look(folder)["missing"], [])

    def test_a_nup_file_that_promises_too_much(self):
        name = "romfs/Data/" + BUNDLES + "Dpr.bin"
        with unittest.mock.patch("test_nup.frame", lambda data: b""):                 # (packed in no bytes at all)
            path = self.folder() / "game.nup"
            path.write_bytes(package([(0, 0, {name: self.files[BUNDLES + "Dpr.bin"], "exefs/main": b"code", "exefs/main.npdm": b"title"})], [name]))
        self.assertIn("table of contents", self.refused(path))

    def test_the_words(self):
        words = self.look(self.folder(), "diamond", "movies")["words"]
        self.assertEqual(len(set(words)), len(words))
        self.assertEqual(words[0], "Files of the game are missing (5,961 of 14,053). Copy the game's folder again, completely.")
        self.assertIn("(5.961 von 14.053)", words[4])
        self.assertFalse([w for w in words if "{" in w])

    @unittest.skipUnless(os.environ.get("LUSTRE_TEST_GAMES"), "Needs whole copies of the games (LUSTRE_TEST_GAMES)")
    def test_the_real_games(self):
        for game in os.environ["LUSTRE_TEST_GAMES"].split(":"):
            data = Path(game) / "romfs/Data"
            edition = "pearl" if (data / "StreamingAssets/Movie/pea").exists() else "diamond"
            whole = self.look(data, edition)
            self.assertEqual((whole["missing"], whole["hidden"], len(whole["bundle"])), ([], [], 13652))
            tree = [p.relative_to(data).as_posix() for p in data.rglob("*") if p.is_file()]
            self.assertEqual([c.split("\t")[0] for c in whole["copied"]], [n for top in (SOUNDS, "StreamingAssets/Movie/") for n in sorted(tree) if n.startswith(top)])
            of = [BUNDLES + b for b in whole["bundle"] if not b.endswith("sky/s037")]
            for count in (1, 100, 6000):
                # (a copy made of links, without every n-th of its bundles)
                gone = set(of[::len(of) // count][:count])
                with tempfile.TemporaryDirectory() as temp:
                    for name in tree:
                        if name not in gone:
                            path = Path(temp) / name
                            path.parent.mkdir(parents=True, exist_ok=True)
                            path.symlink_to(data / name)
                    said = self.look(temp, edition)
                self.assertEqual((sorted(said["missing"]), said["needed"]), (sorted(gone), whole["needed"]))


if __name__ == "__main__":
    unittest.main()
