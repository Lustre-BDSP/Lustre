"""docs/map says what each source file is for (tools/code_map.py) and is up to date."""
from pathlib import Path
import subprocess
import sys
import unittest

TOOL = Path(__file__).resolve().parents[1] / "code_map.py"


class CodeMapTests(unittest.TestCase):
    def test_the_map_is_up_to_date(self):
        result = subprocess.run([sys.executable, "-I", str(TOOL), "--check"], capture_output=True, text=True, encoding="utf-8")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
