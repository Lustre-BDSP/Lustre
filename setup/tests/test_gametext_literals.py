"""tools/editlayer/gametext/literals.py: the game's texts in the edit layer's code become lookups by index, and the check finds
any that are left."""
import hashlib
import os
import struct
import sys
import tempfile
from pathlib import Path
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools", "editlayer", "gametext"))
import literals  # noqa: E402

TEXTS = ["AB_menu_12", "試験語", "D2", "Hello \"there\"", "line\nbreak", "member", "xy/zone/", "Int32"]


def metadata(path, texts):
    """A minimal IL2CPP v24 global-metadata.dat holding only a string literal table."""
    data = b"".join(t.encode("utf-8") for t in texts)
    table, at = [], 0
    for t in texts:
        n = len(t.encode("utf-8"))
        table.append(struct.pack("<Ii", n, at))
        at += n
    head = 6 * 4
    raw = struct.pack("<IiIIII", 0xFAB11BAF, 24, head, 8 * len(texts), head + 8 * len(texts), len(data)) + b"".join(table) + data
    with open(path, "wb") as stream:
        stream.write(raw)
    return hashlib.sha256(raw).hexdigest()


class GameTextLiterals(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.md = os.path.join(self.dir.name, "global-metadata.dat")
        self.sha = metadata(self.md, TEXTS)
        self.table, sha = literals.table(self.md)
        self.assertEqual(sha, self.sha)

    def tearDown(self):
        self.dir.cleanup()

    def lit(self, text):
        return literals.LOOKUP % TEXTS.index(text)

    def test_regular_literals_become_lookups(self):
        used = set()
        src = 'Load("AB_menu_12", "試験語", "D2", "Hello \\"there\\"", "line\\nbreak", "ours");'
        out = literals.to_lookups(src, self.table, used)
        self.assertEqual(out, 'Load(%s, %s, "D2", %s, %s, "ours");' % (
            self.lit("AB_menu_12"), self.lit("試験語"), self.lit("Hello \"there\""), self.lit("line\nbreak")))
        self.assertEqual(used, {0, 1, 3, 4})
        self.assertEqual(literals.find(out, self.table), [])

    def test_constants_lose_const(self):
        out = literals.to_lookups('    private const string Key = "AB_menu_12";\n    const string p = "xy/zone/";',
                                  self.table, set())
        self.assertEqual(out, "    private static readonly string Key = %s;\n    string p = %s;" % (
            self.lit("AB_menu_12"), self.lit("xy/zone/")))

    def test_field_constants_stay_static(self):
        src = 'class A\n{\n    const string Key = "AB_menu_12";\n    void M() { const string k = "xy/zone/"; }\n}'
        out = literals.to_lookups(src, self.table, set())
        self.assertEqual(out, 'class A\n{\n    static readonly string Key = %s;\n    void M() { string k = %s; }\n}' % (
            self.lit("AB_menu_12"), self.lit("xy/zone/")))

    def test_literals_in_interpolation_holes(self):
        src = 'a = $"{(c ? "AB_menu_12" : "")} {x:D2}"; b = "AB_menu_12";'
        self.assertEqual(literals.find(src, self.table), [(1, "AB_menu_12"), (1, "AB_menu_12")])
        out = literals.to_lookups(src, self.table, set())
        lit = self.lit("AB_menu_12")
        self.assertEqual(out, 'a = $"{(c ? %s : "")} {x:D2}"; b = %s;' % (lit, lit))
        self.assertEqual(literals.find(out, self.table), [])

    def test_char_brace_does_not_end_the_method(self):
        src = "class A\n{\n    void M()\n    {\n        char end = '}';\n        const string key = \"AB_menu_12\";\n    }\n}"
        self.assertIn("        string key = %s;" % self.lit("AB_menu_12"), literals.to_lookups(src, self.table, set()))

    def test_literals_in_nested_interpolations(self):
        out = literals.to_lookups('var s = $"{F($"{G("AB_menu_12")}")}";', self.table, set())
        self.assertEqual(out, 'var s = $"{F($"{G(%s)}")}";' % self.lit("AB_menu_12"))
        self.assertEqual(literals.find(out, self.table), [])

    def test_multi_line_verbatim_whole_value(self):
        src = 'a = @"line\nbreak"; b = 1;'
        self.assertEqual(literals.find(src, self.table), [(1, "line\nbreak")])

    def test_comments(self):
        out = literals.to_lookups('x = 1; // the plan\'s "member" rows, "xy/zone/" and "D2"', self.table, set())
        self.assertEqual(out, 'x = 1; // the plan\'s member rows, "<a game text>" and "D2"')
        self.assertEqual(literals.find(out, self.table), [])

    def test_verbatim_interpolated_and_chars_are_found_not_converted(self):
        src = "a = @\"AB_menu_12\"; b = $\"xy/zone/\"; c = '\"'; d = \"ok\";"
        self.assertEqual(literals.to_lookups(src, self.table, set()), src)
        self.assertEqual([v for _, v in literals.find(src, self.table)], ["AB_menu_12", "xy/zone/"])

    def test_block_comments_and_multi_line_verbatim(self):
        src = 'a = /* the game\'s */ "AB_menu_12"; /* "xy/zone/"\n still "AB_menu_12" */ b = "AB_menu_12";\n' \
              'c = @"one\nAB_menu_12"; d = "\\U00008A66\\U00009A13\\U00008A9E";'
        out = literals.to_lookups(src, self.table, set())
        lit = self.lit("AB_menu_12")
        self.assertEqual(out, 'a = /* the game\'s */ %s; /* "<a game text>"\n still <a game text> */ b = %s;\n' % (lit, lit) +
                         'c = @"one\nAB_menu_12"; d = %s;' % self.lit("試験語"))
        self.assertEqual(literals.find(out, self.table), [(4, "AB_menu_12")])      # the verbatim string's second line

    def test_bare_keys_in_comments(self):
        src = "x = 1; // styled like AB_menu_12. Int32 and member are prose, \"xy/zone/\" is quoted"
        self.assertEqual(literals.find(src, self.table), [(1, "xy/zone/"), (1, "AB_menu_12")])
        self.assertEqual(literals.to_lookups(src, self.table, set()),
                         "x = 1; // styled like <a game text>. Int32 and member are prose, \"<a game text>\" is quoted")

    def test_other_files(self):
        text = "# 'utf-8' and 'member' are the script's own; AB_menu_12 is a key\nx = '試験語'  # unity_GUIZTestMode\n"
        table = dict(self.table, unity_GUIZTestMode=99, **{"utf-8": 98})
        self.assertEqual(literals.find_any(text, table), [(1, "AB_menu_12"), (2, "試験語")])
        self.assertEqual(literals.scrub_text(text, table),
                         "# 'utf-8' and 'member' are the script's own; <a game text> is a key\nx = '<a game text>'  # unity_GUIZTestMode\n")

    def test_write_texts_round_trip(self):
        listed = os.path.join(self.dir.name, "game_literals.txt")
        with open(listed, "w", encoding="utf-8") as stream:
            stream.write("metadata %s\n0\n1\n4\n" % self.sha)
        out = os.path.join(self.dir.name, "Library", "Lustre", "game_texts.txt")
        self.assertEqual(literals.write_texts(self.md, listed, out), (3, 0))
        self.assertEqual(Path(out).read_text(encoding="utf-8"), "0\tAB_menu_12\n1\t試験語\n4\tline\\nbreak\n")
        # another edition: the same texts at other indices, found through their SHA-256
        other = os.path.join(self.dir.name, "other-metadata.dat")
        metadata(other, ["x", "line\nbreak", "AB_menu_12", "y"])
        with open(os.path.join(self.dir.name, literals.HASHES), "w", encoding="utf-8") as stream:
            stream.write("".join("%d\t%s\n" % (i, literals.text_hash(TEXTS[i])) for i in (0, 1, 4)))
        self.assertEqual(literals.write_texts(other, listed, out), (2, 1))
        self.assertEqual(Path(out).read_text(encoding="utf-8"), "0\tAB_menu_12\n4\tline\\nbreak\n")

    def test_committed_list_matches_the_code(self):
        used = set()
        for path in literals.code_files():
            used.update(int(i) for i in literals.LIT_CALL.findall(Path(path).read_text(encoding="utf-8")))
        rows = Path(literals.LIST).read_text(encoding="utf-8").split()
        self.assertEqual(rows[0], "metadata")
        self.assertEqual(sorted(map(int, rows[2:])), sorted(used))


if __name__ == "__main__":
    unittest.main()
