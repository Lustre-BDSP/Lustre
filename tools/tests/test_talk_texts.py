"""What a session says to a player (the boxes between two players, the chat feed, the Multiplayer page, why a session ended): each of our
sentences stands in the game's nine languages, with the same places for a name. English is the key, the other eight stand in PcStartMenuWords."""
from pathlib import Path
import re
import unittest

CODE = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours"
TEXT = r'"((?:[^"\\]|\\.)*)"'
BOXES = ("MpTalk", "MpDeal", "MpBattle", "MpTrade", "MpTalkWords")
# the functions of the Multiplayer page that translate a text they are given, and which of their arguments it is
HANDED_ON = {"Next": (2,), "Half": (1,), "Reply": (2,), "Entry": (2,), "Two": (1, 3), "Row": (8,), "Written": (2,)}
TOKEN = re.compile(r'"(?:[^"\\]|\\.)*"|\'(?:[^\'\\]|\\.)+\'|//[^\n]*|=>|\?\?|\?\.|.', re.S)


def split(code, at=0, marks=","):
    """The parts of an expression between the marks that stand in none of its brackets, from `at` to its end or the bracket that closes around it."""
    parts, depth = [""], 0
    for m in TOKEN.finditer(code, at):
        token = m[0]
        if token.startswith("//"):
            continue
        if token in tuple("([{"):
            depth += 1
        elif token in tuple(")]}"):
            depth -= 1
            if depth < 0:
                break
        if depth == 0 and token in marks:
            parts.append("")
        else:
            parts[-1] += token
    return [p.strip() for p in parts]


def values(code):
    """The texts an expression can be: what stands behind a ? or :, on either side of a ??, in a pair, or behind the => of a switch."""
    found = []
    for part in split(code, 0, ("?", ":", "??")):
        text = re.fullmatch(TEXT, part)
        table = re.search(r"\bswitch\s*\{", part)
        if text:
            found.append(text[1])
        elif table:
            for arm in split(part, table.end()):
                found += values(arm.split("=>", 1)[1]) if "=>" in arm else []
        elif part.startswith("("):
            for item in split(part, 1):
                found += values(item)
    return found


def said(code, page):
    """Every text a file has translated: given to W itself, and on the page to a function that does it (HANDED_ON), or as a box's title and words and a key's word."""
    found = []
    for call in re.finditer(r"\bW\(", code):
        found += values(split(code, call.end())[0])
    if not page:
        return found
    for name, places in HANDED_ON.items():
        for call in re.finditer(r"(?<![\w.])" + name + r"\(", code):
            given = split(code, call.end())
            for n in places:
                found += values(given[n]) if n < len(given) else []
    for given in re.finditer(r"\(title, words\) = |\btitle = |\bSays = ", code):
        found += values(split(code, given.end(), (",", ";"))[0])
    return found


class TalkTextTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        words = (CODE / "PcPlatform/PcStartMenuWords.cs").read_text(encoding="utf-8")
        cls.rows = {m[1]: re.findall(TEXT, m[2]) for m in re.finditer(r"\{ " + TEXT + r", new\[\] \{((?:\s*" + TEXT + r",?)+)\s*\} \}", words)}
        cls.code = {n: (CODE / "Multiplayer" / (n + ".cs")).read_text(encoding="utf-8") for n in BOXES}

    def translated(self, key, where):
        row = self.rows.get(key, [])
        self.assertEqual(len(row), 8, where + ": " + key)
        for text in row:
            self.assertTrue(text.strip(), where + ": " + key)
            self.assertEqual(sorted(re.findall(r"\{\d\}", text)), sorted(re.findall(r"\{\d\}", key)), where + ": " + key + ": " + text)

    def test_nine_languages(self):
        used = set()
        for text in self.code.values():
            used.update(re.findall(r"\bW\(" + TEXT, text))
        self.assertGreater(len(used), 25)
        for key in sorted(used):
            self.translated(key, "a box")

    def test_the_whole_session(self):
        files = sorted((CODE / "Multiplayer").glob("Mp*.cs")) + sorted((CODE / "PcPlatform").glob("PcMultiplayerScreen*.cs")) + [CODE / "PcPlatform/PcTextInput.cs"]
        every = set()
        for path in files:
            code = path.read_text(encoding="utf-8")
            keys = said(code, path.name.startswith("PcMultiplayerScreen"))
            every.update(keys)
            for key in keys:
                self.translated(key, path.name)
            if path.name == "MpSelfTest.cs":
                continue
            # what is said without W: a notice, why a session ended, a line of the feed
            for line in re.findall(r"(?:MpChat\.Notice|\bNotice = |Text = |LastDetail = new List<string> \{|(?:Header|Guide|OkText) = )\s*\(?" + TEXT, code):
                if line:
                    self.fail(path.name + ": " + line)
        # (one of each kind: a third choice, a function's argument, a box's title and words, a pair to choose from, a key's word, why a session ended)
        for key in ("Leave the session first", "Block", "Boosts", "What players type or paste to join.", "Waiting to join", "Your game goes on by itself.", "Choose", "The host said no."):
            self.assertIn(key, every)
        screen = (CODE / "PcPlatform/PcMultiplayerScreen.cs").read_text(encoding="utf-8")
        for key in re.findall(r"=> " + TEXT + ",", screen.split("static string Reason", 1)[1].split("});", 1)[0]):
            self.translated(key, "a reason")
        for key in re.findall(r"Problem = " + TEXT, (CODE / "Multiplayer/MpSavedSessions.cs").read_text(encoding="utf-8")):
            self.translated(key, "saved sessions")

    def test_no_box_in_english_only(self):
        for name, text in self.code.items():
            for call in re.findall(r"(?:\bTell|\bFail|NzText\.Show|\blabels\.Add)\(\s*(?:[\w.]+ \+ )?" + TEXT, text):
                self.fail(name + ": " + call)
        reasons = self.code["MpDeal"].split("public static string ReasonText", 1)[1].split("public static string KindText", 1)[0]
        self.assertEqual(re.findall(r"return (?!MpTalkWords\.)[^;]*;", reasons), [])


if __name__ == "__main__":
    unittest.main()
