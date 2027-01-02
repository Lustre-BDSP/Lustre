"""The mask rig can be at zero scale while OutDead still draws its return effects."""
from pathlib import Path
import re
import unittest


PLATFORM = Path(__file__).resolve().parents[2] / "Assets/Scripts/_Ours/Player/PcPlatform"


class TeraRecallTests(unittest.TestCase):
    def test_material_lighting_scoped_to_battle_camera(self):
        crown = (PLATFORM / "PcTeraCrown.cs").read_text()
        light = (PLATFORM / "PcTeraFaintLight.cs").read_text()
        self.assertRegex(crown, r"if \(camera!=battleCamera[^;]+\) return;\s+if \(!crystalAlone\)\s+\{\s+BeginFaintSurfaces\(\);")
        self.assertIn("RenderPipelineManager.endCameraRendering+=EndRenderCrown", crown)
        self.assertIn("RenderPipelineManager.endCameraRendering-=EndRenderCrown", crown)
        self.assertIn("host.EndFaintSurfaces(camera)", crown)
        self.assertIn("EndFaintSurfaces(battleCamera);", light)
        self.assertIn('SetVector("_LightRadiance",surface.radiance);', light)
        self.assertIn('SetVector("_ProbeGain",surface.probe);', light)
        self.assertNotIn("RenderSettings.", light)
        self.assertNotIn("Shader.SetGlobal", light)

    def test_return_outlives_actor_scale_and_stops_with_scene(self):
        def source(name):
            return re.sub(r"\s+", "", (PLATFORM / name).read_text(encoding="utf-8"))

        recall = source("PcTeraFaintRecall.cs")
        crown = source("PcTeraCrown.cs")
        # Ogerpon's crown is parented under the shrinking origin. Violet
        # keeps the return bullet alive to tick 317, past actor hide at 300.
        self.assertIn("stage.transform.SetParent(origin,false)", crown)
        self.assertIn("recallStage=Own(newGameObject(", recall)
        self.assertNotIn("recallStage.transform.SetParent", recall)
        self.assertIn("mount.SetParent(recallStage.transform,false)", recall)
        self.assertIn("mount.localScale=scale;", recall)
        self.assertIn("recallStage.SetActive(true)", recall)
        self.assertIn("if(recallStage)recallStage.SetActive(false)", recall)
        self.assertRegex(crown, r"if\(tick>=DownTicks\)\{[^}]*HideFaintRecall\(\);")
        self.assertRegex(crown, r"voidHideCrown\(\)\{[^}]*HideFaintRecall\(\);")


if __name__ == "__main__":
    unittest.main()
