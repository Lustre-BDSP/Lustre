"""What a player brings into Lustre - gift files, songs, a game's music - and the rules of wrapped texts and of two randomizers being the same,
by PlayerFilesChecks.cs: the real code on made-up files. Needs a .NET SDK; downloads nothing."""
import sys
import tempfile
import unittest

from test_updates import DOTNET, build


@unittest.skipUnless(DOTNET and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
class PlayerFileTests(unittest.TestCase):
    def test_player_files(self):
        with tempfile.TemporaryDirectory() as temp:
            run = build(self, temp, "PlayerFilesChecks.cs", ["PcPlatform/PcGiftFiles", "PcPlatform/PcMusicImport", "Player/PcPlatform/PcPickedCopy", "Player/Music/MusicTrack",
                                                              "Player/Music/MusicLibrary", "Nuzlocke/NzText", "Randomizer/PcRandomizer"])
            result = run(temp)
        self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
