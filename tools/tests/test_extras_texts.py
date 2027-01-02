"""The Extras rows (PcGameOptions): each has a name and a help text in the game's nine languages. English is the key, the other eight
stand in PcStartMenuWords. Whether each fits the box's two lines the test step `setui texts` measures in the player."""
from pathlib import Path
import re
import unittest

CODE = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/PcPlatform"
TEXT = r'"((?:[^"\\]|\\.)*)"'


class ExtrasTextTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.options = (CODE / "PcGameOptions.cs").read_text(encoding="utf-8")
        words = (CODE / "PcStartMenuWords.cs").read_text(encoding="utf-8")
        cls.rows = {m[1]: re.findall(TEXT, m[2]) for m in re.finditer(r"\{ " + TEXT + r", new\[\] \{((?:\s*" + TEXT + r",?)+)\s*\} \}", words)}

    def missing(self, texts):
        return [t for t in texts if len(self.rows.get(t, [])) != 8 or not all(x.strip() for x in self.rows[t])]

    def test_help(self):
        texts = re.findall(r"\bHelp = " + TEXT, self.options)
        self.assertGreater(len(texts), 60)
        self.assertEqual(len(re.findall(r"\bnew Def\b(?! *\[)", self.options)), len(texts), "a row without a help text")
        self.assertEqual(self.missing(texts), [])

    def test_names_and_values(self):
        texts = re.findall(r"\bLabel = " + TEXT, self.options)
        moments = (CODE.parent / "Player/Music/MusicLibrary.cs").read_text(encoding="utf-8").split("MomentFolders =", 1)[1].split("};", 1)[0]
        music = [t.replace("Pokemon", "Pokémon") for t in re.findall(r"\(MusicMoment\.\w+, " + TEXT + r"\)", moments)]            # (as WithMusic names them)
        self.assertEqual(len(music), moments.count("MusicMoment."))
        self.assertGreater(len(music), 10)
        texts += music
        for values in re.findall(r"\b(?:Values = new\[\]|Rarity =) \{((?:[^{}])*)\}", self.options):
            texts += [t for t in re.findall(r"\(" + TEXT + ",", values) if re.search(r"[A-Za-z]", t)]
        self.assertEqual(self.missing(texts), [])

    def test_children(self):
        """An option shown with one other stands behind it, or behind another one of its, in the same group: the pages set it in there."""
        above = []                                                          # (the option before, the one that belongs to, and so on)
        seen = 0
        for line in re.split(r"\bnew Def \{", self.options.split("Defs = WithMusic(", 1)[1])[1:]:
            line = line.split("\n        });")[0]
            key, group = re.search(r"\bKey = ([^,]+),", line)[1], re.search(r"\bGroup = (\w+)", line)[1]
            parent = re.search(r"\bShownWith = ([^,]+?)(?:,| \})", line)
            parent = parent[1].split(' + "="')[0].strip() if parent else None
            if parent and "AnyGimmick" not in parent and "|" not in parent:
                names = [k for k, _ in above]
                self.assertIn(parent, names, f"{key} is not below {parent}")
                del above[names.index(parent) + 1:]
                self.assertEqual(above[-1][1], group, key)
                seen += 1
            else:
                above = []
            above.append((key, group))
        self.assertGreater(seen, 20)

    def test_older_copies(self):
        """What a copy of a game lacks without its update, on the National Dex pages."""
        code = (CODE.parent / "Player/Converter/NatDexContents.cs").read_text(encoding="utf-8")
        texts = re.findall(r"\b(?:Said|Later) = " + TEXT, code)
        texts += re.findall(r'"((?:[^"]*Pokémon|\{0\} |Gen 9)[^"]*)"', code)
        self.assertGreater(len(set(texts)), 9)
        self.assertEqual(self.missing(texts), [])


if __name__ == "__main__":
    unittest.main()
