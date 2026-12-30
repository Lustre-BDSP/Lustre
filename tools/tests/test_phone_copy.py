"""The player's own copy of the game in a phone's folder (PcPhoneCopy): when it is there and whole, and what is said about a conversion that the phone ended.
Needs a .NET SDK; downloads nothing."""
import sys
import tempfile
import unittest

from test_updates import DOTNET, build


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class PhoneCopyTests(unittest.TestCase):
    def test_phone_copy(self):
        with tempfile.TemporaryDirectory() as temp, tempfile.TemporaryDirectory() as folder:
            result = build(self, temp, "PhoneCopyChecks.cs", ["Player/PcPlatform/PcPhoneCopy"])(folder)
            self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
