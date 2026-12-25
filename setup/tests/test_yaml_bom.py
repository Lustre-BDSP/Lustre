"""Authored optional UTF-8 BOM fixtures spanning script discovery, repairs and atomic publication."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import export_provenance
import script_identity
import test_normalise_guids as integration
import test_script_identity as fixtures

BOM = b"\xef\xbb\xbf"


class YamlBomTests(unittest.TestCase):
    def test_sdk_script_reference_in_bom_only_yaml_is_discovered(self):
        fixture = fixtures.ScriptIdentityTests("runTest"); fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        fixture.asset.write_bytes(BOM + fixture.asset.read_bytes())
        mapping, report = fixture.plan()
        self.assertEqual(mapping, {(b"a" * 32, b"11500000"): (b"b" * 32, b"11500000")})
        self.assertEqual(report["yaml_files"], 1)

    def test_bom_array_repairs_preserve_prefix_line_endings_and_dry_run(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            path = root / "Fixture.asset"
            raw = BOM + b"%YAML 1.1\r\nFixture:\r\n  TrainerID: ffffff/f\r\n"
            path.write_bytes(raw)
            skipped = root / "Scripts/Keep.asset"; skipped.parent.mkdir()
            skipped.write_bytes(raw)
            spec = importlib.util.spec_from_file_location("authored_bom_array_stage", LIB.parent / "stages/fix_arrays.py")
            stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
            with contextlib.redirect_stdout(io.StringIO()):
                dry = stage.process(root, dry=True)
                self.assertEqual(path.read_bytes(), raw)
                self.assertEqual((dry["yaml_files"], dry["values"]), (1, 1))
                actual = stage.process(root)
                again = stage.process(root)
            self.assertEqual(path.read_bytes(), raw.replace(b"ffffff/f", b"ffffffff"))
            self.assertEqual(skipped.read_bytes(), raw)
            self.assertEqual((actual["yaml_files"], actual["values"]), (1, 1))
            self.assertEqual(again["values"], 0)

    def test_full_publication_resolves_bom_sdk_reference_and_repairs_its_array(self):
        fixture = integration.NormaliseIntegrationTests("runTest"); fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        asset = fixture.fixture.asset
        asset.write_bytes(BOM + asset.read_bytes())
        fixture.fixture.write(fixture.root / "Prefabs/Unrelated.prefab", "%YAML 1.1\nGameObject:\n  m_Name: NoScript\n")
        fixture.provenance["output"] = export_provenance.output_state(fixture.root)
        fixture.provenance_path.write_text(json.dumps(fixture.provenance))
        fixture.stage()
        raw = asset.read_bytes()
        record = json.loads((fixture.journal / "manifest.json").read_text())
        self.assertTrue(fixture.marker.is_file())
        self.assertTrue(raw.startswith(BOM + b"%YAML"))
        self.assertNotIn(b"fileID: 11500000, guid: " + b"a" * 32, raw)
        self.assertIn(b"fileID: 11500000, guid: " + b"b" * 32, raw)
        self.assertNotIn(b"ffffff/f", raw)
        self.assertIn(b"TrainerID: ffffffff", raw)
        self.assertEqual(len(record["result"]["script_identities"]["types"]), 1)
        self.assertEqual(record["result"]["array_repairs"]["values"], 1)


if __name__ == "__main__":
    unittest.main()
