"""The four bytes of a Pokemon's record that hold its Tera type (Species/TeraTypeRecord.cs) are used by nothing else in our code. That the game's own
code does not use them was searched in the generated assemblies of both games; it only changes with their checksums (generator/*/outputs.sha256)."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


class RecordBytes(unittest.TestCase):
    def test_nobody_else_takes_them(self):
        files = [p for folder in ("Assets/Scripts/_Ours", "tools/editlayer") for p in (ROOT / folder).rglob("*.cs")]
        self.assertGreater(len(files), 500)
        for path in files:
            self.assertNotRegex(path.read_text(encoding="utf-8", errors="replace"), r"\bcamp_reserved\b", str(path))

    def test_the_place_is_written_down(self):
        code = (ROOT / "Assets/Scripts/_Ours/Species/TeraTypeRecord.cs").read_text(encoding="utf-8")
        offset, version = (re.search(p, code)[1] for p in (r"Offset = (0x\w+)", r"Version = (\d+)"))
        row = next(line for line in (ROOT / "docs/DEVELOPMENT.md").read_text(encoding="utf-8").splitlines() if "camp_reserved" in line)
        self.assertIn("4 bytes at " + offset, row)
        self.assertIn("layout version " + version, row)


if __name__ == "__main__":
    unittest.main()
