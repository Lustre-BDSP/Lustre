"""tools/editlayer/private_refs.py: the edit layer's comments cite no private paths, worktrees or commits."""
import os
import sys
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools", "editlayer"))
import private_refs  # noqa: E402


class PrivateRefs(unittest.TestCase):
    def test_committed_edit_layer_is_clean(self):
        self.assertEqual(private_refs.find(), [])

    def test_scrub_removes_citations_from_comments_and_keeps_lines(self):
        cases = [
            ("cleanroom_shipped.tsv",
             "# batch 9 (verified 2026-12-05, work/cleanroom/batch9/feedback/r1.md + batch9_round2.md: 75/75 EQUAL, clean 4f2c258):"
             " rows b9/<file> = work/cleanroom/batch9/clean as written\n",
             "# batch 9 (verified 2026-12-05, 75/75 EQUAL): rows b9/<file> = the batch9 clean sources as written\n"),
            ("Port.cs", "// Lustre.Porter: Port.cs = the harness's classify/Port.cs at 65ebdc3 (the porter)\n",
             "// Lustre.Porter: Port.cs = the harness's classify/Port.cs (the porter)\n"),
            ("m1.cs", "    x = 1; // as uDPR-urp-0 has no edit there (graft InsertYield, work/notes/EXAMPLE.md) at the\n",
             "    x = 1; // as our uDPR port has no edit there (graft InsertYield) at the\n"),
            ("closed_edits.tsv", "BattleMatchingManager::NextState()\tsee (pilot-4 spec agent, work/cleanroom/pilot4/dropped/NOTE.md)\n",
             "BattleMatchingManager::NextState()\tsee (pilot-4 spec agent)\n"),
        ]
        cases += [
            ("A.cs", "// Clean-room implementation of A.B(), written only from\n// batch10/specs/A.B.spec.md and batch10/interface/A.interface.md.\n",
             "// Clean-room implementation of A.B(), written only from\n// the clean-room batch 10 spec and its interface.\n"),
            ("B.cs", "\t// PC (an import, analysis/notes/EXAMPLE.md; user 2026-11-25)\n", "\t// PC (an import, user 2026-11-25)\n"),
        ]
        for name, text, want in cases:
            out = private_refs.scrub(text, name)
            self.assertEqual(out, want, name)
            self.assertFalse(private_refs.FIND.search(out), name)

    def test_code_and_data_are_never_changed(self):
        for name, line in (("a.cs", 'Path.Combine(root, "work/cleanroom"); Load("UI/feedback/icon", x);\n'),
                           ("a.cs", 'Debug.Log("commit abcdef0 // done");\n'),
                           ("descriptors.tsv", "replace\tA::B()\tat deadbeef0\n"),
                           ("game_literals.txt", "metadata 0123abcd\n"),
                           ("dvt_runs.json", '{"path": "work/x"}\n')):
            self.assertEqual(private_refs.scrub(line, name), line)
        self.assertTrue(private_refs.FIND.search('Path.Combine(root, "work/cleanroom");'))   # find() still reports them

    def test_strings_that_look_like_comments_stay(self):
        for name, text in (("a.cs", 'var v = @"\n// work/private/note\n";\n'),
                           ("a.cs", 'var v = $@"{x}\n// work/private/note\n";\n'),
                           ("a.py", 'payload = """\n# work/private/note\n"""\n'),
                           ("a.sh", "cat <<'EOF'\n# work/private/note\nEOF\n")):
            self.assertEqual(private_refs.scrub(text, name), text, name)
        self.assertEqual(private_refs.scrub("x = 1  # from work/a/b.md\n# see work/a/b.md\n", "a.py"), "x = 1  # from work/a/b.md\n#\n")
        self.assertEqual(private_refs.scrub("x = 1; /* see work/a/b.md */\n", "a.cs"), "x = 1; /* */\n")

    def test_block_comment_delimiters_and_shell_heredoc_edges(self):
        self.assertEqual(private_refs.scrub("x = 1; /* see work/a/b.md*/ y = 2;\n", "a.cs"), "x = 1; /* */ y = 2;\n")
        text = 'var v = $@"{string.Join(",", values)}\n/* see work/a/b.md */\n";\n'
        self.assertEqual(private_refs.scrub(text, "a.cs"), text)              # a multi-line $@ string's line
        self.assertEqual(private_refs.scrub("cat <<<word\n# see work/a/b.md\n", "a.sh"), "cat <<<word\n#\n")
        text = "cat <<'EOF'\n  EOF\ncat <<'NEXT'\nEOF\n# see work/a/b.md\n"
        self.assertEqual(private_refs.scrub(text, "a.sh"), text.replace("# see work/a/b.md", "#"))
        text = "cat <<-EOF\n# work/a/b.md\n\tEOF\n# see work/a/b.md\n"
        self.assertEqual(private_refs.scrub(text, "a.sh"), text.replace("# see work/a/b.md", "#"))

    def test_placeholders_and_plain_lines_stay(self):
        for line in ("# --cleanroom <clean-room tree> --rev <commit>\n", "// the uDPR-free player's boot blocker\n",
                     "static void PcFontTime() { }\n", "// rows f2/<file> = AddCapture(Int32)\n"):
            self.assertEqual(private_refs.scrub(line, "x.cs" if line.startswith(("//", "static")) else "x.tsv"), line)

    def test_leaks_are_found_in_every_root(self):
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            os.makedirs(os.path.join(d, "edit"))
            with open(os.path.join(d, "edit", "a.cs"), "w", encoding="utf-8") as f:
                f.write("// built in " + "/home/someone/x" + " from cpp2il" + "_harness\n// " + private_refs.LOGIN + " ran it\n"
                        "var p = work / \"x\";\n")
            with open(os.path.join(d, "other.py"), "w", encoding="utf-8") as f:
                f.write("p = work / 'x'  # under " + "/run/media/disk/x" + "\n")
            found = sorted((os.path.basename(p), n, m) for p, n, m in private_refs.find(os.path.join(d, "edit"), roots=()))
            want = [("a.cs", 1, "/home/someone/x"), ("a.cs", 1, "cpp2il_harness")]
            if private_refs.LOGIN_PATTERN:                         # a distinctive login (a common word is not looked for)
                want.append(("a.cs", 2, private_refs.LOGIN))
            self.assertEqual(found, want)
            other = os.path.relpath(os.path.join(d, "other.py"), private_refs.REPO_ROOT)
            hits = private_refs.find(os.path.join(d, "edit"), roots=(other,))
            self.assertEqual([m for p, _, m in hits if p.endswith("other.py")], ["/run/media/disk/x"])


if __name__ == "__main__":
    unittest.main()
