"""The shader translator writes "\\r\\n" line ends on Windows and the converter's GLSL edits match "\\n": StageTranslator must pass the
translator's text through GlslRewriter.Lines (a Windows first start failed every program with "support buffer declaration").
run_glsl_newlines.py compiles and runs the rewriter checks where Unity's .NET SDK is installed."""
from pathlib import Path
import re
import unittest

CONVERT = Path(__file__).resolve().parents[2] / "setup/runtime_shader_sources/convert"


class GlslNewlinesTest(unittest.TestCase):
    def test_translator_text_goes_through_lines(self):
        text = (CONVERT / "StageTranslator.cs").read_text(encoding="utf-8")
        self.assertRegex(text, r"Glsl\s*=\s*GlslRewriter\.Lines\(\s*result\.Code\s*\)")
        uses = [f.name for f in sorted(CONVERT.glob("*.cs")) if re.search(r"\.Code\b(?!\s*\))", f.read_text(encoding="utf-8"))
                and "Translate()" in f.read_text(encoding="utf-8")]
        self.assertEqual(uses, [], "the translator's result.Code reaches the converter only through GlslRewriter.Lines")

    def test_lines_normalises_carriage_returns(self):
        text = (CONVERT / "GlslRewriter.cs").read_text(encoding="utf-8")
        self.assertRegex(text, r'public static string Lines\(string glsl\).*Replace\("\\r\\n", "\\n"\)')


if __name__ == "__main__":
    unittest.main()
