"""Files that a computer made for a phone: chosen in any order, never a damaged one over a whole one, the note about a damaged game, and which system a run
prepares for (PcPhoneTaking, PcPreparedFile, PcBrokenGame, PcTarget). Needs a .NET SDK; downloads nothing."""
import sys
import tempfile
import unittest

from test_updates import DOTNET, build

SOURCES = ["Player/PcPlatform/" + n for n in ("PcPhoneTaking", "PcPreparedFile", "PcBrokenGame", "PcTarget", "PcSaid")] + ["Player/Converter/" + n for n in (
    "PackFile", "PackFiles", "MountedCopy", "DataPlaces", "DataDisk", "DataSource", "SetupLock", "PackUpdate", "HeldFiles", "InPlace", "BundleCatalog")]


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class PhoneFilesTests(unittest.TestCase):
    def test_phone_files(self):
        with tempfile.TemporaryDirectory() as temp, tempfile.TemporaryDirectory() as folder:
            result = build(self, temp, "PhoneFilesChecks.cs", SOURCES)(folder)
            self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
