"""tools/check_package.py: what it refuses in a package (starting one is for the release's own check on GitHub)."""
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

TOOL = Path(__file__).resolve().parents[1] / "check_package.py"


class CheckPackageTests(unittest.TestCase):
    def look(self, entries, sums=None):
        with tempfile.TemporaryDirectory() as temp:
            archive = Path(temp) / "Lustre-win64-1.zip"
            with zipfile.ZipFile(archive, "w") as z:
                for name in entries:
                    z.writestr(name, "x")
            command = [sys.executable, "-I", str(TOOL), str(archive), "--no-start"]
            if sums:
                (Path(temp) / "SHA256SUMS").write_text(sums, encoding="utf-8")
                command += ["--sums", str(Path(temp) / "SHA256SUMS")]
            return subprocess.run(command, capture_output=True, text=True, encoding="utf-8")

    def test_a_clean_package(self):
        run = self.look(["Lustre/Lustre.exe", "Lustre/recomplauncher.json", "Lustre/program/Lustre_Data/boot.config"])
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)

    def test_the_file_for_recomplauncher_lies_at_the_top(self):
        for more in ((), ("Lustre/program/recomplauncher.json",)):
            run = self.look(["Lustre/Lustre.exe", *more])
            self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
            self.assertIn("FAIL recomplauncher.json at the top", run.stdout)

    def test_the_top_is_the_package_s_own(self):
        for entries, right in ((["Lustre.exe", "recomplauncher.json"], True), (["Lustre.exe", "program/recomplauncher.json"], False),
                               (["Lustre/", "Lustre/Lustre.exe", "Lustre/recomplauncher.json"], True)):
            run = self.look(entries)
            self.assertEqual(run.returncode, 0 if right else 1, run.stdout + run.stderr)

    def test_what_does_not_belong_there(self):
        for name in ("Lustre/data/Brilliant Diamond.lustre", "Lustre/main.nso", "Lustre/game.nup", "../outside.txt", "/outside.txt", "Lustre/NOT_FOR_RELEASE.txt"):
            run = self.look(["Lustre/Lustre.exe", name])
            self.assertEqual(run.returncode, 1, name + "\n" + run.stdout + run.stderr)
            self.assertIn(name, run.stdout)

    def test_a_wrong_checksum(self):
        run = self.look(["Lustre/Lustre.exe"], "0" * 64 + "  Lustre-win64-1.zip\n")
        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("FAIL the checksum", run.stdout)


if __name__ == "__main__":
    unittest.main()
