"""Every tracked file can be checked out on Windows and on a Mac: no character Windows refuses, no names that differ in case only."""
from pathlib import Path
import re
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]
DEVICE = re.compile(r"(?i)(con|prn|aux|nul|com\d|lpt\d)(\..*)?")


class FileNameTests(unittest.TestCase):
    def test_names(self):
        run = subprocess.run(["git", "ls-files", "-z"], cwd=ROOT, capture_output=True)
        if run.returncode:
            self.skipTest("not a git checkout")
        names = [n for n in run.stdout.decode("utf-8").split("\0") if n]
        self.assertTrue(names)
        refused = [n for n in names if re.search(r'[<>:"|?*\\\x00-\x1f]', n)
                   or any(part.endswith((".", " ")) or DEVICE.fullmatch(part) for part in n.split("/"))]
        self.assertEqual(refused, [], "Windows cannot hold these names")
        seen, twice = {}, []
        for n in names:
            other = seen.setdefault(n.lower(), n)
            if other != n:
                twice.append((other, n))
        self.assertEqual(twice, [], "the same name on Windows and on a Mac")
        self.assertEqual([n for n in names if len(n) > 200], [], "too long for a Windows checkout in an ordinary folder")


if __name__ == "__main__":
    unittest.main()
