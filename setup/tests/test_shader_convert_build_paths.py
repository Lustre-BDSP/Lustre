"""shader_convert.py refuses a translator or compiler library that names its build machine (release.py would refuse it)."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "stages"))
import shader_convert  # noqa: E402


HOME = "/" + "home/"          # (built from parts: the repo's private-path check reads test sources too)
MEDIA = "/" + "run/media/"


class ShaderConvertBuildPathsTest(unittest.TestCase):
    def test_pdb_path_found(self):
        self.assertIn(MEDIA, shader_convert.build_paths(b"MZ\0\0" + (MEDIA + "x/disk/obj/Release/a.pdb").encode() + b"\0"))
        self.assertIn(HOME, shader_convert.build_paths((HOME + "x/src/a.cs").encode("utf-16-le")))

    def test_mapped_paths_pass(self):
        self.assertEqual(shader_convert.build_paths(b"MZ\0\0/_/obj/Release/netstandard2.1/Lustre.ShaderXlate.pdb\0"), [])


if __name__ == "__main__":
    unittest.main()
