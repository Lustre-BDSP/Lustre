"""Lustre's data files ("Brilliant Diamond.lustre": Player/Converter/PackFile.cs and PackFiles.cs) outside Unity, by PackChecks.cs: contents,
alignment, many threads, updates that reuse room, damage, folder-like paths, Wwise's table - and a writer killed at random moments, whose
file must open afterwards with everything it had announced. Needs a .NET SDK; downloads nothing."""
import json
import os
from pathlib import Path
import random
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")
KILLS = int(os.environ.get("LUSTRE_TEST_KILLS", "12"))


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK")
class DataFiles(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        run = lambda *a: subprocess.run([DOTNET, *a], env=cls.env, capture_output=True, text=True)
        sdks = re.findall(r"^(\S+) \[(.+)\]\s*$", run("--list-sdks").stdout, re.MULTILINE)
        if not sdks:
            raise unittest.SkipTest("No installed .NET SDK")
        version, folder = sdks[-1]
        major = version.split(".")[0]
        packs = sorted((Path(folder).parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", run("--list-runtimes").stdout, re.MULTILINE)
        if not packs or not runtimes:
            raise unittest.SkipTest("No installed SDK reference pack or runtime")
        converter = ROOT / "Assets/Scripts/_Ours/Player/Converter"
        sources = [Path(__file__).with_name("PackChecks.cs"), converter / "PackFile.cs", converter / "PackFiles.cs", converter / "MountedCopy.cs", converter / "DataPlaces.cs", converter / "DataDisk.cs", converter / "SetupLock.cs", converter / "KeptBundles.cs", converter / "MissingParts.cs", converter / "PackUpdate.cs", converter / "PackMend.cs", converter / "HeldFiles.cs", converter / "InPlace.cs", converter / "SoundPackage.cs", converter / "DataSource.cs"]
        cls.program = Path(cls.temp.name) / "PackChecks.dll"
        response = Path(cls.temp.name) / "compile.rsp"
        response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", "-langversion:latest", '-out:"%s"' % cls.program] +
                                      ['-r:"%s"' % p for p in packs[-1].glob("*.dll")] + ['"%s"' % p for p in sources]) + "\n")
        built = run(str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "@" + str(response))
        if built.returncode:
            raise AssertionError(built.stdout[:3000])
        cls.program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))

    def call(self, *args):
        return subprocess.run([DOTNET, str(self.program), *map(str, args)], env=self.env, capture_output=True, text=True)

    def test_checks(self):
        with tempfile.TemporaryDirectory() as folder:
            result = self.call("all", folder)
        self.assertEqual((result.returncode, result.stdout.strip()), (0, "OK"), result.stderr[:3000])

    def test_the_converter_asks_for_files_through_the_data_files(self):
        """A plain System.IO.File does not see what lies in a data file: an import would not find what it changed itself and go on with the
        original. These work on real files only."""
        own = {"PackFile.cs", "PackFiles.cs", "PackUpdate.cs", "DataPlaces.cs", "DataDisk.cs", "SetupLock.cs", "SevenZip.cs", "SoundPackage.cs", "InPlace.cs", "NupFile.cs", "KeptShaders.cs", "KeptBundles.cs"}
        uses = re.compile(r"(?<![\w.])(File|Directory)\.(?!SeparatorChar)\w+\(")
        folders = [ROOT / "Assets/Scripts/_Ours/Player/Converter", ROOT / "setup/runtime_shader_sources/convert"]
        for f in sorted(x for folder in folders for x in folder.glob("*.cs")):
            code = re.sub(r"//.*", "", f.read_text(encoding="utf-8-sig"))
            for kind, layer in (("File", "PackFiles"), ("Directory", "PackFolders")):
                if f.name not in own and any(m.group(1) == kind for m in uses.finditer(code)):
                    self.assertRegex(code, r"using %s *= *(PcConvert\.)?%s;" % (kind, layer), f.name)
            # written out in full it goes past the data files whatever the usings say: only for files that are really on the disk
            real = {}
            full = re.findall(r"System\.IO\.(?:File|Directory)\.\w+\(", code)
            if f.name not in own:
                self.assertEqual(len(full), real.get(f.name, 0), "%s: %s" % (f.name, full))

    def test_the_tool_and_the_player_read_each_other(self):
        tool = lambda *a: subprocess.run([sys.executable, str(ROOT / "tools/data_files.py"), *map(str, a)], capture_output=True, text=True)
        with tempfile.TemporaryDirectory() as folder:
            source, file = Path(folder) / "in", Path(folder) / "x.lustre"
            (source / "Audio/GeneratedSoundBanks/Mac").mkdir(parents=True)
            (source / "Audio/GeneratedSoundBanks/Mac/12.wem").write_bytes(b"sound" * 99)
            (source / "a bundle").write_bytes(b"UnityFS" + bytes(5000))
            (source / "empty").write_bytes(b"")
            self.assertEqual(tool("pack", source, file, "kind=game").returncode, 0)
            shown = self.call("dump", file)
            self.assertEqual((shown.returncode, shown.stdout.split("\n")), (0, ["Audio/GeneratedSoundBanks/Mac/12.wem 495 0", "a bundle 5007 0", "empty 0 0", "kind=game", ""]))
            self.assertEqual(self.call("add", file, "late/one", "from C#").returncode, 0)
            self.assertEqual((tool("read", file, "LATE/one").stdout, tool("fact", file, "by").stdout), ("from C#", "C#\n"))
            (Path(folder) / "new").write_text("from Python")
            self.assertEqual(tool("put", file, "late/one", Path(folder) / "new").returncode, 0)
            self.assertEqual(tool("remove", file, "empty").returncode, 0)
            self.assertEqual(self.call("add", file, "late/two", "again").returncode, 0)
            self.assertIn("4 entries, 0 damaged", tool("verify", file).stdout)
            self.assertEqual(tool("unpack", file, Path(folder) / "out").returncode, 0)
            self.assertEqual((Path(folder) / "out/late/one").read_text(), "from Python")

    def test_the_small_file(self):
        """A new version for a game prepared elsewhere: the small file goes over every older big one it was made for, and over no other."""
        tool = lambda *a: subprocess.run([sys.executable, str(ROOT / "tools/data_files.py"), *map(str, a)], capture_output=True, text=True)
        sound = "Audio/GeneratedSoundBanks/Mac/12.wem"
        versions = {
            1: {sound: "s", "code/a.dll": "1", "AssetAssistant/Dpr/shaders": "1", "AssetAssistant/map": "m", "AssetAssistant/gone/x": "x", "Lustre/resources.bundle": "r"},
            2: {sound: "s", "code/a.dll": "2", "AssetAssistant/Dpr/shaders": "1", "AssetAssistant/map": "m", "AssetAssistant/gone/x": "x", "Lustre/resources.bundle": "r"},
            3: {sound: "s", "code/a.dll": "3", "AssetAssistant/Dpr/shaders": "3", "AssetAssistant/map": "m", "AssetAssistant/new": "n", "Lustre/resources.bundle": "r"},
        }
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)

            def made(name, content, when, shaders):
                for path, text in content.items():
                    (folder / name / path).parent.mkdir(parents=True, exist_ok=True)
                    (folder / name / path).write_text(text)
                self.assertEqual(tool("pack", folder / name, folder / (name + ".lustre"), "kind=game", "ready=1", "title=G", "converted=" + when, "shaders=" + shaders,
                                      "shader bundles=Dpr/shaders").returncode, 0)
                return folder / (name + ".lustre")
            files = {n: made("v%d" % n, c, "2026-01-0%dT00:00:00Z" % n, "s%d" % n) for n, c in versions.items()}
            (folder / "v1.sums").write_text(tool("sums", files[1]).stdout)
            small = folder / "small.lustre"
            result = tool("split", files[3], small, folder / "v1.sums", files[2])
            self.assertIn("4 entries, 1 left out", result.stdout, result.stderr)
            self.assertIn("0 damaged", tool("verify", small).stdout)

            def seen(big, update):
                place = Path(tempfile.mkdtemp(dir=folder))
                shutil.copy(big, place / "G.lustre")
                if update is not None:
                    (place / "G update.lustre").write_bytes(update)
                result = self.call("laid", place / "G.lustre")
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr[:2000])
                return result.stdout.replace(" (small)", ""), result.stdout.count("(small)")
            whole = seen(files[3], None)[0]
            self.assertIn("shaders s3, kind game", whole)
            self.assertIn("sounds G.lustre", whole)
            for big in files.values():
                self.assertEqual(seen(big, small.read_bytes()), (whole, 4), big.name)
            # not this one: something else differs, the file is cut off, or the big one is newer
            other = made("other", dict(versions[2], **{"AssetAssistant/map": "another"}), "2026-01-02T00:00:00Z", "s2")
            self.assertEqual(self.call("match", other, small).stdout, "Strange\n")
            newer = made("newer", versions[3], "2026-01-09T00:00:00Z", "s9")
            self.assertEqual(self.call("match", newer, small).stdout, "Older\n")
            for big, update in ((other, small.read_bytes()), (newer, small.read_bytes()), (files[1], small.read_bytes()[:-20]), (files[1], small.read_bytes()[:1000]), (files[1], b"")):
                text, laid = seen(big, update)
                self.assertEqual((text.replace(text.split("\n")[0] + "\n", "", 1), laid, text[0]), (seen(big, None)[0], 0, "!"), big.name)
            # the player makes it itself, from what the device's big file held (written down before the first update), however many versions later
            home, record = Path(tempfile.mkdtemp(dir=folder)), folder / "home.entries"
            shutil.copy(files[1], home / "G.lustre")
            self.call("remember", home / "G.lustre", record)
            for n in (2, 3):
                shutil.copy(files[n], home / "G.lustre")
                self.call("remember", home / "G.lustre", record)                       # (known already: stays the device's)
                self.assertEqual(self.call("make", home / "G.lustre", record).stdout, "small\n")
                self.assertIn("0 damaged", tool("verify", home / "G update.lustre").stdout)
                for old in range(1, n + 1):
                    self.assertEqual(seen(files[old], (home / "G update.lustre").read_bytes())[0], seen(files[n], None)[0], (n, old))
            record.unlink()                                                            # (nothing known: both files go to the device)
            self.assertEqual(self.call("make", home / "G.lustre", record).stdout, "both\n")
            self.assertEqual(seen(files[3], (home / "G update.lustre").read_bytes())[0], whole)
            # a sound that differs needs the whole file
            (folder / "v3" / sound).write_text("another")
            louder = made("v3", {}, "2026-01-04T00:00:00Z", "s3") if not files[3].unlink() else None
            self.assertIn("a sound differs", tool("split", louder, folder / "no.lustre", files[1]).stderr)

    def test_the_small_file_of_a_mod(self):
        """A mod's file for a phone gets a small one too: only what differs, for that mod alone; none when most of it is new or a sound is."""
        tool = lambda *a: subprocess.run([sys.executable, str(ROOT / "tools/data_files.py"), *map(str, a)], capture_output=True, text=True)
        sound = "Audio/GeneratedSoundBanks/Mac/12.wem"
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)

            def made(name, content, when, mod="one"):
                for path, text in content.items():
                    (folder / name / path).parent.mkdir(parents=True, exist_ok=True)
                    (folder / name / path).write_text(text)
                self.assertEqual(tool("pack", folder / name, folder / (name + ".lustre"), "kind=mod", "id=" + mod, "ready=1", "title=M", "converted=" + when).returncode, 0)
                return folder / (name + ".lustre")
            first = {sound: "s", "mod.json": "1", "AssetAssistant/map": "m", "AssetAssistant/gone": "x"}
            second = {sound: "s", "mod.json": "2", "AssetAssistant/map": "m", "AssetAssistant/new": "n"}
            old, new = made("old", first, "2026-01-01T00:00:00Z"), made("new", second, "2026-01-02T00:00:00Z")
            other = made("other", first, "2026-01-01T00:00:00Z", mod="two")
            home, record = folder / "M.lustre", folder / "M.entries"
            small = folder / "M update.lustre"
            shutil.copy(old, home)
            self.assertEqual(self.call("make", home, record).stdout, "both\n")
            self.assertFalse(small.exists())                                           # (a mod's first file needs none)
            shutil.copy(new, home)
            self.assertEqual(self.call("make", home, record).stdout, "small\n")
            self.assertEqual(self.call("match", old, small).stdout, "Fits\n")
            self.assertEqual(self.call("match", other, small).stdout, "Strange\n")
            listed = tool("list", small).stdout
            self.assertTrue("mod.json" in listed and "AssetAssistant/new" in listed and "AssetAssistant/map" not in listed, listed)
            place = folder / "phone"
            place.mkdir()
            shutil.copy(old, place / "M.lustre")
            shutil.copy(small, place / "M update.lustre")
            laid = self.call("laid", place / "M.lustre").stdout
            self.assertTrue("AssetAssistant/new" in laid and "AssetAssistant/gone" not in laid, laid)
            shutil.copy(made("loud", dict(second, **{sound: "another"}), "2026-01-03T00:00:00Z"), home)
            self.assertEqual(self.call("make", home, record).stdout, "both\n")
            self.assertFalse(small.exists())

    def test_the_tool_keeps_to_its_places(self):
        sys.path.insert(0, str(ROOT / "tools"))
        import data_files
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)
            for bad in ("../outside.txt", "a/../../outside.txt", "/outside.txt", "C:/outside.txt", "a\\..\\outside.txt"):
                file = folder / "bad.lustre"
                d = data_files.DataFile(file, new=True)
                d.put("good", b"good")
                d.put("bad", b"bad")
                d.entries[bad] = d.entries.pop("bad")                  # (put refuses such a name; a file from somebody else can have it)
                d.commit()
                d.file.close()
                result = subprocess.run([sys.executable, str(ROOT / "tools/data_files.py"), "unpack", str(file), str(folder / "out")], capture_output=True, text=True)
                self.assertNotEqual(result.returncode, 0, bad)
                self.assertIn("outside its folder", result.stderr)
                self.assertEqual([p for p in folder.rglob("*") if p.is_file() and p != file], [], bad)
                file.unlink()
            # a link that is already there
            d = data_files.DataFile(folder / "link.lustre", new=True)
            d.put("there/file", b"x")
            d.commit()
            d.file.close()
            (folder / "elsewhere").mkdir()
            (folder / "out2").mkdir()
            try:
                (folder / "out2/there").symlink_to(folder / "elsewhere", target_is_directory=True)
            except OSError:
                self.skipTest("no links here")                         # (Windows without the right to make them)
            result = subprocess.run([sys.executable, str(ROOT / "tools/data_files.py"), "unpack", str(folder / "link.lustre"), str(folder / "out2")], capture_output=True, text=True)
            self.assertIn("leads elsewhere", result.stderr)
            self.assertEqual(list((folder / "elsewhere").iterdir()), [])

    def test_the_tool_refuses_more_sounds_than_there_is_room_for(self):
        sys.path.insert(0, str(ROOT / "tools"))
        import data_files
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "x.lustre"
            d = data_files.DataFile(file, new=True)
            d.put("Audio/GeneratedSoundBanks/Linux/1.wem", b"first sound")
            d.commit()
            before = file.read_bytes()
            for i in range(2, 14000):                                  # (the list alone; the sounds themselves do not matter)
                d.entries["Audio/GeneratedSoundBanks/Linux/%d.wem" % i] = d.entries["Audio/GeneratedSoundBanks/Linux/1.wem"]
            with self.assertRaises(SystemExit) as stopped:
                d.commit()
            self.assertIn("too many sounds", str(stopped.exception))
            d.file.close()
            self.assertEqual(file.read_bytes(), before)

    def test_a_list_of_entries_survives_every_kill(self):
        """The preparation's list of bundles with shaders: a run stopped after such a bundle was finished and continued had lost it, and the next
        shader converter would have left that bundle as it was."""
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "l.lustre"
            for kill in range(25):
                with subprocess.Popen([DOTNET, str(self.program), "lister", str(file)], env=self.env, stdout=subprocess.PIPE, text=True) as writer:
                    for _ in range(1 + kill % 3):                      # (stopped right behind an entry; "" when it had nothing left to do)
                        writer.stdout.readline()
                    writer.kill()
                    writer.stdout.read()
                result = self.call("listed", file)
                self.assertEqual(result.returncode, 0, "after kill %d: %s" % (kill, result.stdout))
            self.assertEqual(self.call("lister", file).returncode, 0)      # (then one run to its end, as a player lets it)
            self.assertEqual(self.call("listed", file).stdout.strip(), "entries 40 listed 8")

    def test_what_was_put_first_survives_first(self):
        """A model's HOME copy is put before the model, which then counts as done: a run killed and continued had the model and not the copy."""
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "o.lustre"
            taken = torn = 0
            for kill in range(24):
                with subprocess.Popen([DOTNET, str(self.program), "pairs", str(file), str(kill)], env=self.env, stdout=subprocess.PIPE, text=True) as writer:
                    for _ in range(1 + kill % 4):
                        writer.stdout.readline()
                    writer.kill()
                    writer.stdout.read()
                # (stopped by us, not by a fault of its own; Windows ends a process with the code 1)
                self.assertEqual(writer.returncode, 1 if os.name == "nt" else -9)
                if kill % 2:                                           # (every other time as after a power cut)
                    torn += int(self.call("tear", file, kill).stdout.split()[1])
                result = self.call("paired", file)
                self.assertEqual(result.returncode, 0, "after kill %d: %s" % (kill, result.stdout[:600]))
                taken += int(result.stdout.rsplit("taken over ", 1)[1])
            self.assertGreater(taken, 100)
            self.assertGreater(torn, 20)

    def test_a_second_window_keeps_its_files(self):
        """An import again while another window plays with the first one: it waits, and is in place when a start finds nobody else."""
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(self.call("windows", folder).stdout.strip(), "alone in place new new")
            with subprocess.Popen([DOTNET, str(self.program), "window", folder], env=self.env, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as other:
                self.assertEqual(other.stdout.readline().strip(), "open new")
                self.assertEqual(self.call("windows", folder).stdout.strip(), "beside waits new new")
                self.assertEqual(len(list((Path(folder) / "data").glob("*.lustre"))), 2)
                self.assertEqual(self.call("windows", folder).stdout.strip(), "beside waits new new")      # (its start settles nothing either)
                self.assertEqual(other.communicate("\n", timeout=60)[0].strip(), "still new")
            self.assertEqual(self.call("windows", folder).stdout.strip(), "alone in place new new")
            self.assertEqual([p.name for p in (Path(folder) / "data").iterdir() if p.name != ".locks"], ["A mod.lustre"])

    def test_killed_writer(self):
        chance = random.Random(7)
        with tempfile.TemporaryDirectory() as folder:
            file, last = Path(folder) / "k.lustre", "0"
            for i in range(KILLS):
                with subprocess.Popen([DOTNET, str(self.program), "writer", str(file), str(i)], env=self.env, stdout=subprocess.PIPE, text=True) as writer:
                    writer.stdout.readline()
                    time.sleep(chance.uniform(0.0, 0.5))
                    writer.kill()
                    rest = writer.stdout.read().split("round ")
                whole = [r for r in rest if r.endswith("\n")]
                last = str(max([int(last)] + [int(r) for r in whole]))
                result = self.call("after", file, last)
                self.assertEqual((result.returncode, result.stdout), (0, ""), "after kill %d: %s" % (i, result.stderr[:2000]))

    def test_a_writer_that_is_closed(self):
        """The game is closed while a preparation or an import writes, and closing has to end the process (PcClosing)."""
        chance = random.Random(11)
        with tempfile.TemporaryDirectory() as folder:
            file, last = Path(folder) / "c.lustre", "0"
            for i in range(KILLS):
                with subprocess.Popen([DOTNET, str(self.program), "writer", str(file), str(i), str(chance.randrange(150, 900))], env=self.env, stdout=subprocess.PIPE, text=True) as writer:
                    rest = writer.stdout.read().split("round ")
                whole = [r for r in rest if r.endswith("\n")]
                last = str(max([int(last)] + [int(r) for r in whole]))
                result = self.call("after", file, last)
                self.assertEqual((result.returncode, result.stdout), (0, ""), "after end %d: %s" % (i, result.stderr[:2000]))


if __name__ == "__main__":
    unittest.main()
