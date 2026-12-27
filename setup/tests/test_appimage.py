"""The AppImage (setup/stages/appimage.py): it puts the package's program into the folder "Lustre" beside itself, starts it there, and a
newer one replaces the program only. The package here is a small stand-in."""
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup" / "stages"))
import appimage  # noqa: E402

START = '#!/bin/sh\necho "started %s in $(cd "$(dirname "$0")" && pwd) with $*"\n[ "$1" != wait ] || { touch "$2"; sleep 30; }\nexit 7\n'


@unittest.skipUnless(sys.platform.startswith("linux") and shutil.which("mksquashfs"), "Linux with squashfs-tools")
class AppImageTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.place = self.root / "my games"
        self.place.mkdir()

    def image(self, version):
        name = "Lustre-linux64-" + version
        package = self.root / (name + ".tar.gz")
        with tarfile.open(package, "w:gz") as t:
            for path, text, mode in (("Lustre", START % version, 0o755), ("Read me.txt", version, 0o644), ("program/Lustre.x86_64", version, 0o755),
                                     ("program/only in " + version, "", 0o644), ("recomplauncher.json", "{}", 0o644)):
                entry = tarfile.TarInfo(name + "/" + path)
                entry.size, entry.mode = len(text), mode
                t.addfile(entry, io.BytesIO(text.encode()))
        made = appimage.make(package)
        return Path(shutil.move(made, self.place / made.name))

    def run_image(self, image, *args, **more):
        env = {k: v for k, v in os.environ.items() if k not in ("DISPLAY", "WAYLAND_DISPLAY")}
        return subprocess.run([str(image), *args], env=dict(env, APPIMAGE_EXTRACT_AND_RUN="1", TMPDIR=str(self.root), HOME=str(self.root / "home"), **more),
                              capture_output=True, text=True, timeout=60)

    def test_first_start_second_start_and_update(self):
        one, folder = self.image("1"), self.place / "Lustre"
        for _ in range(2):
            result = self.run_image(one, "--game", "a b")
            self.assertEqual((result.returncode, result.stdout), (7, "started 1 in %s with --game a b\n" % folder), result.stderr)
        (folder / "saves").mkdir()
        (folder / "saves" / "Lustre.ini").write_text("mine")
        (folder / "program" / "made at the first start").touch()
        self.run_image(one)
        self.assertTrue((folder / "program" / "made at the first start").exists(), "the same version leaves its program alone")
        result = self.run_image(self.image("2"))
        self.assertEqual(result.stdout, "started 2 in %s with \n" % folder, result.stderr)
        self.assertEqual((folder / "saves" / "Lustre.ini").read_text(), "mine")
        self.assertEqual(sorted(p.name for p in (folder / "program").iterdir()), ["Lustre.x86_64", "appimage.version", "only in 2"])
        self.assertEqual(sorted(p.name for p in folder.iterdir()), [".appimage", "Lustre", "Read me.txt", "program", "saves"])

    def test_unpacked_by_recomplauncher(self):
        image = self.image("1")
        subprocess.run([str(image), "--appimage-extract"], cwd=self.root, stdout=subprocess.DEVNULL, check=True, timeout=60)
        place, data = self.root / "library" / "lustre", self.root / "library" / "lustre" / "recompdata"
        place.parent.mkdir()
        (self.root / "squashfs-root").rename(place)
        data.mkdir()
        self.assertTrue((place / "recomplauncher.json").is_file())
        before = sorted(p.relative_to(place) for p in place.rglob("*"))
        env = {k: v for k, v in os.environ.items() if k not in ("APPIMAGE", "DISPLAY", "WAYLAND_DISPLAY")}
        start = lambda **more: subprocess.run([str(place / "AppRun"), "--game=x"], cwd=place, capture_output=True, text=True, timeout=60,
                                              env=dict(env, APPDIR=str(place), OWD=str(place), ARGV0="AppRun", HOME=str(self.root / "home"), **more))
        result = start(RECOMPLAUNCHER="1", RECOMPLAUNCHER_DATA=str(data))
        self.assertEqual((result.returncode, result.stdout), (7, "started 1 in %s with --game=x\n" % (place / "package")), result.stderr)
        self.assertEqual(sorted(p.relative_to(place) for p in place.rglob("*")), before, "it starts where it is")
        result = start()
        self.assertEqual((result.returncode, result.stdout), (4, ""), "without the launcher as before")
        self.assertIn("Start the AppImage itself", result.stderr)

    def test_somebody_elses_folder_is_left_alone(self):
        (self.place / "Lustre").mkdir()
        (self.place / "Lustre" / "letter.txt").write_text("mine")
        image = self.image("1")
        result = self.run_image(image)
        self.assertEqual(result.returncode, 4)
        self.assertIn("holds something else", result.stderr)
        self.assertEqual([p.name for p in (self.place / "Lustre").iterdir()], ["letter.txt"])
        self.assertEqual(self.run_image(image, LUSTRE_FOLDER=str(self.root / "other")).returncode, 7)
        self.assertTrue((self.root / "other" / "Lustre").is_file())

    @unittest.skipIf(hasattr(os, "geteuid") and os.geteuid() == 0, "root can write everywhere")
    def test_where_it_cannot_write_beside_itself(self):
        image = self.image("1")
        self.place.chmod(0o555)
        self.addCleanup(self.place.chmod, 0o755)
        result = self.run_image(image)
        self.assertEqual((result.returncode, result.stdout), (4, ""))
        self.assertIn("cannot write to", result.stderr)
        self.assertFalse((self.root / "home").exists(), "nothing goes anywhere else by itself")

    @unittest.skipUnless(shutil.which("flock"), "flock")
    def test_a_running_game_keeps_its_program(self):
        one, two, there = self.image("1"), self.image("2"), self.root / "running"
        env = dict(os.environ, APPIMAGE_EXTRACT_AND_RUN="1", TMPDIR=str(self.root))
        game = subprocess.Popen([str(one), "wait", str(there)], env=env, stdout=subprocess.DEVNULL, start_new_session=True)
        try:
            end = time.monotonic() + 20
            while not there.exists() and time.monotonic() < end:
                time.sleep(0.05)
            result = self.run_image(two)
            self.assertEqual(result.returncode, 4)
            self.assertIn("still running", result.stderr)
            self.assertEqual((self.place / "Lustre/program/Lustre.x86_64").read_text(), "1")
            self.assertEqual(self.run_image(one).returncode, 7, "the same version may start twice")
        finally:
            os.killpg(game.pid, 15)
            game.wait()

    def test_only_a_linux_package(self):
        for name in ("Lustre-win64-1.zip", "Lustre-linux64-1.zip"):
            with self.assertRaises(ValueError):
                appimage.make(self.root / name)


if __name__ == "__main__":
    unittest.main()
