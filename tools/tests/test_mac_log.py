"""The Mac player's log (PcMacLog): a run without a window does all its work at the load type at which the log opens too, in no set order, and
ends the process there. It has to open the log itself, first, and only the log: the sound library would count a start that never settled."""
from pathlib import Path
import re
import unittest

PLAYER = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player/PcPlatform"


def body(text, head):
    start = text.index("{", text.index(head))
    depth = 0
    for i in range(start, len(text)):
        depth += {"{": 1, "}": -1}.get(text[i], 0)
        if depth == 0:
            return text[start:i]
    raise AssertionError(head + " does not end")


class MacLogTests(unittest.TestCase):
    def test_opened_before_the_work_of_a_run_without_a_window(self):
        for name, head, work in (("PcFirstRun.cs", "static void Headless()", "RunHeadless()"), ("PcDevCommands.cs", "static void Hook()", "RunSourceWorkspace()"),
                                 ("PcGenerate.cs", "static void GenerateOnlyHook()", "Log(")):
            method = body((PLAYER / name).read_text(encoding="utf-8"), head)
            self.assertIn("PcMacLog.Begin();", method, name)
            self.assertLess(method.index("PcMacLog.Begin();"), method.index(work), name)

    def test_such_a_run_gets_the_log_only(self):
        text = (PLAYER / "PcMacLog.cs").read_text(encoding="utf-8")
        begin, opened = body(text, "internal static void Begin()"), body(text, "static void Open()")
        for other in ("lustre_sound", "PcMacApp", "Marshal."):
            self.assertNotIn(other, begin)
        ends = opened.index("if (Headless) return;")
        self.assertLess(opened.index("Begin();"), ends)
        self.assertLess(ends, opened.index("lustre_sound_state"))
        self.assertLess(ends, opened.index("PcMacApp.GoOn"))
        flags = re.search(r"static bool Headless => (.*);", text).group(1)
        for flag in ("--prepare", "--generate-only", "--build-editlayer", "--source-workspace"):
            self.assertIn('"%s"' % flag, flags)


if __name__ == "__main__":
    unittest.main()
