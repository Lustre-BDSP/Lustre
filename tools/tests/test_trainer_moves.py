"""Exercise the trainer creation hook with game-free rows."""
import tempfile
import unittest

from test_updates import DOTNET, build


@unittest.skipUnless(DOTNET, "Needs an installed .NET SDK")
class TrainerMovesTests(unittest.TestCase):
    def test_randomized_rows(self):
        with tempfile.TemporaryDirectory() as temp:
            run = build(self, temp, "TrainerMovesChecks.cs",
                        ["../../../tools/editlayer/manual/src/m075_TrainerSystem_createPokemon"])
            result = run()
        self.assertEqual((result.returncode, result.stdout), (0, "ok"), result.stderr[:2500])


if __name__ == "__main__":
    unittest.main()
