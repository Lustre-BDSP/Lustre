"""URP records each custom pass inside its injection point's half-open interval.
AfterRenderingTransparents - 1 executes before the transparent draw, cancelling
the linear decode that the Violet rim and move particles rely on.
"""
from pathlib import Path
import re
import unittest

PLATFORM = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player/PcPlatform"


class BattleRenderOrderTests(unittest.TestCase):
    def test_violet_camera_samples_once_per_cut(self):
        source = (PLATFORM / "PcMovePlayback.cs").read_text(encoding="utf-8")
        dispatch = source.split("void AdvanceMove()", 1)[1].split('case "Title/Battle/ResetBattleCamera":', 1)[1].split("break;", 1)[0]
        self.assertRegex(dispatch, r"compositionEnd\s*=\s*Composition\(cue\)\s*\?\s*ComposeShot\(cue\)\s*:\s*null")
        # Camera stack passes share this endpoint. A live lookup here would
        # follow the jaw or a recalled actor after an instantaneous cut.
        render = source.split("void MoveViewPose(Camera camera)", 1)[1].split("\n        }", 1)[0]
        self.assertIn("compositionEnd", render)
        self.assertNotIn("ViewAnchor(", render)
        self.assertNotIn("ComposeShot(", render)

    def test_decode_draw_encode_then_refraction(self):
        post = (PLATFORM / "PcZaPost.cs").read_text(encoding="utf-8")
        camera = (PLATFORM / "PcMegaCamera.cs").read_text(encoding="utf-8")
        # Unity 7 UniversalRenderer records transparents between these two ranges.
        events = {"BeforeRenderingTransparents": 450, "AfterRenderingTransparents": 500}

        def times(source, constructor):
            matches = re.findall(
                r"new\s+" + constructor + r"\s*\{[^}]*?renderPassEvent\s*=\s*RenderPassEvent\.(\w+)"
                r"\s*([+-]\s*\d+)?\s*[,}]", source)
            self.assertTrue(matches, f"No injection point for {constructor}")
            return [events[name] + int(offset.replace(" ", "") or 0) for name, offset in matches]

        decode = times(post, r"PcMegaLinearPass\(false\)")
        encode = times(post, r"PcMegaLinearPass\(true\)")
        refraction = times(camera, r"MoveBackdrop")
        self.assertTrue(all(450 <= event < 500 for event in decode))
        self.assertTrue(all(500 <= event < 550 for event in encode + refraction))
        self.assertLess(max(encode), min(refraction))


if __name__ == "__main__":
    unittest.main()
