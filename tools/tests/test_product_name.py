"""The app and its folders are called Lustre. A branch from before the rename must not bring the old names back.

The game's own name stays where the game uses it: the namespace Dpr, its shaders and AssetAssistant/Dpr.bin.
"""
import re
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OLD = re.compile(r'\bDpr\.(x86_64|exe|sh|app)\b|\bDpr_Data\b|"uDPR["/]|StreamingAssets/uDPR\b|\bLustre[/\\]+Dpr\b')
# records of past work; tools/water starts players of another checkout
SKIP = ("docs/cleanroom/", "tools/water/", "tools/tests/test_product_name.py")


class ProductNameTest(unittest.TestCase):
    def test_old_names_are_gone(self):
        listed = subprocess.run(["git", "ls-files"], cwd=ROOT, capture_output=True, text=True)
        if listed.returncode:
            self.skipTest("not a git checkout")
        files = listed.stdout.splitlines()
        found = []
        for name in files:
            if name.startswith(SKIP) or not (ROOT / name).is_file():
                continue
            if OLD.search(name):
                found.append(name)
            data = (ROOT / name).read_bytes()
            if b"\0" in data[:4096]:
                continue
            for n, line in enumerate(data.decode("utf-8", "replace").splitlines(), 1):
                if OLD.search(line):
                    found.append(f"{name}:{n}: {line.strip()[:120]}")
        self.assertEqual(found, [], "old names of the app or its folders")

    def test_unity_builds_it_as_lustre(self):
        settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
        self.assertRegex(settings, r"(?m)^  productName: Lustre$")


if __name__ == "__main__":
    unittest.main()
