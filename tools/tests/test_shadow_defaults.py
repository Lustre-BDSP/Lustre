"""PcShadowSettings' starting values are the project's quality level (ProjectSettings/QualitySettings.asset): the game read
QualitySettings.shadowDistance / shadowResolution before setting them, and since Unity 7 made those obsolete the player keeps the
asset's values as constants (2026-12-19). This keeps the constants and the asset in step."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


class ShadowDefaultsTests(unittest.TestCase):
    def test_constants_match_the_quality_level(self):
        asset = (ROOT / "ProjectSettings/QualitySettings.asset").read_text(encoding="utf-8")
        levels = re.findall(r"^  - serializedVersion: \d+\n    name: (\S+)\n(.*?)(?=^  - serializedVersion|^  m_PerPlatformDefaultQuality)",
                            asset, re.M | re.S)
        self.assertEqual(len(levels), 1, "one quality level expected (PcShadowSettings keeps one set of values)")
        body = levels[0][1]
        distance = float(re.search(r"^    shadowDistance: ([\d.]+)$", body, re.M).group(1))
        resolution = int(re.search(r"^    shadowResolution: (\d+)$", body, re.M).group(1))
        src = (ROOT / "Assets/Scripts/_Ours/PcPlatform/PcShadowSettings.cs").read_text(encoding="utf-8")
        self.assertEqual(float(re.search(r"const float ProjectShadowDistance = ([\d.]+)f;", src).group(1)), distance)
        self.assertEqual(int(re.search(r"const int ProjectShadowResolution = (\d+);", src).group(1)), resolution)


if __name__ == "__main__":
    unittest.main()
