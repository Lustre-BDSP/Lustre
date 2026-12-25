"""setup/stages/wwise.py: a Wwise copy patched before the comment-tag rename still counts as patched."""
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "stages"))
import wwise  # noqa: E402


class WwiseMarkerTests(unittest.TestCase):
    def test_tagged_patch_is_recognised_with_either_tag(self):
        tagged = [new for _, _, new in wwise.PATCHES if wwise.TAG in new]
        self.assertTrue(tagged)
        for new in tagged:
            for text in (new, new.replace(wwise.TAG, wwise.OLD_TAG)):
                self.assertTrue(wwise.applied("before\r\n" + text + "after\r\n", new))
            self.assertFalse(wwise.applied("before\r\n", new))

    def test_old_entity_mark_is_not_wrapped_again(self):
        old = wwise.ENTITY_MARK.replace(wwise.TAG, wwise.OLD_TAG)
        for mark in (wwise.ENTITY_MARK, old):
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder, "Ak.cs")
                body = "#else " + mark + "\nvar id = GetInstanceID();\n#endif\n"
                path.write_text(body, encoding="utf-8")
                self.assertEqual(wwise.entity_id_versions(folder), 0)
                self.assertEqual(path.read_text(encoding="utf-8"), body)

    def test_unpatched_file_gets_the_new_mark_once(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder, "Ak.cs")
            path.write_text("var id = GetInstanceID();\n", encoding="utf-8")
            self.assertEqual(wwise.entity_id_versions(folder), 1)
            self.assertEqual(wwise.entity_id_versions(folder), 0)
            self.assertEqual(path.read_text(encoding="utf-8").count(wwise.ENTITY_MARK), 1)


if __name__ == "__main__":
    unittest.main()
