"""Data of an earlier shader converter is used as it is only when that converter is on the list of those with the same output (docs/cleanroom/SHADER_CONVERTER.md),
and the converter's keyword unions follow their plain rule. The real code on made-up data; no Unity, no game. Needs a .NET SDK; downloads nothing."""
from pathlib import Path
import re
import shutil
import sys
import tempfile
import unittest

import test_updates

ROOT = Path(__file__).resolve().parents[2]
PLAYER = ROOT / "Assets/Scripts/_Ours/Player"


def part(path, start):
    """One class or method of a source file, by its first line up to the brace that closes it."""
    text = path.read_text(encoding="utf-8-sig")
    line = next(l for l in text.split("\n") if l.strip().startswith(start))
    at = text.index(line)
    end = "\n" + line[:len(line) - len(line.lstrip())] + "}"
    return text[at:text.index(end, at) + len(end)]


class SameOutputTests(unittest.TestCase):
    @unittest.skipUnless(shutil.which("dotnet") and sys.platform.startswith("linux"), "Needs Linux and an already installed .NET SDK")
    def test_only_a_listed_converter_counts_as_this_one(self):
        checks = Path(__file__).with_name("SameOutputChecks.cs").read_text(encoding="utf-8")
        checks = checks.replace("//SHADER_REWRITERS", part(PLAYER / "Converter/IShaderRewriter.cs", "public static class ShaderRewriters"))
        checks = checks.replace("//UNIONS", part(ROOT / "setup/runtime_shader_sources/convert/SwitchShaderRewriter.cs", "public static List<HashSet<string>> Unions("))
        with tempfile.TemporaryDirectory() as t:
            source = Path(t) / "SameOutputChecks.cs"
            source.write_text(checks, encoding="utf-8")
            ran = test_updates.build(self, t, source, [])()
        self.assertEqual((ran.returncode, ran.stdout.strip()), (0, "ok"), ran.stdout + ran.stderr[:1500])

    def test_nothing_compares_the_converter_by_hand(self):
        for path in PLAYER.rglob("*.cs"):
            if path.name != "IShaderRewriter.cs":
                self.assertFalse(re.search(r"[!=]=\s*(PcConvert\.)?ShaderRewriters\.Identity(?!\s*[!=]= null)", path.read_text(encoding="utf-8-sig")), path.name + ": ShaderRewriters.Current")


if __name__ == "__main__":
    unittest.main()
