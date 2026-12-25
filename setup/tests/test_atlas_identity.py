"""Authored atlas identity transactions, without Unity or game data."""
import importlib.util
import json
import os
from pathlib import Path
import shutil
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "lib/atlas_identity.py"
sys.path.insert(0, str(SOURCE.parent))
import identity_transaction  # noqa: E402
spec = importlib.util.spec_from_file_location("atlas_identity_fixture", SOURCE)
identity = importlib.util.module_from_spec(spec)
spec.loader.exec_module(identity)


class AtlasIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name); self.project = self.root / "project"
        (self.project / "Assets/Atlases").mkdir(parents=True)
        self.targets = ["Assets/Atlases/Existing.spriteatlas", "Assets/Atlases/New.spriteatlas"]
        self.assets = [self.project / p for p in self.targets]
        self.spec = self.root / "spec.json"
        self.spec.write_text(json.dumps({"atlases": [{"target": p} for p in self.targets]}))
        self.work = self.root / "transaction"

    def seed_existing(self):
        self.assets[0].write_bytes(b"original generated atlas")
        self.assets[0].with_suffix(".spriteatlas.meta").write_bytes(b"fileFormatVersion: 2\nguid: " + b"c" * 32 + b"\nuserData: preserve\n")

    def sdk(self):
        guids = []
        for i, path in enumerate(self.assets):
            meta = path.with_suffix(".spriteatlas.meta")
            match = identity.GUID.search(meta.read_bytes()) if meta.exists() else None
            guid = match[1] if match else (str(i + 1) * 32).encode()
            if not meta.exists():meta.write_bytes(b"fileFormatVersion: 2\nguid: " + guid + b"\n")
            guids.append(guid)
        for path in self.assets:
            path.write_bytes(b"%YAML 1.1\n--- !u!687078895 &687078895\nSpriteAtlas:\n  test: {fileID: 687078895, guid: " + guids[1] + b", type: 2}\n")
        report = self.root / "native-report.txt"
        report.write_text("\n".join(["BDSP atlas build-all, authored fixture"] +
            ["CHECK " + p + ": packed metadata=1 expected=1 withTexture=1 valid=True sha1=authored" for p in self.targets] +
            ["BUILT 2 atlases, 2 valid sprite lists with textures", "BDSP_ATLAS_BUILD_DONE"]) + "\n")
        return report

    def test_new_ids_are_stable_and_existing_ids_and_new_links_are_preserved(self):
        self.seed_existing()
        meta = self.assets[0].with_suffix(".spriteatlas.meta"); before = meta.read_bytes()
        result = identity.build(self.project, self.spec, self.work, self.sdk)
        self.assertEqual(result["ExistingIdentitiesPreserved"], 1)
        self.assertEqual(result["NewIdentities"], 1)
        self.assertEqual(meta.read_bytes(), before)
        expected = identity.stable_guid(self.targets[1]).encode()
        self.assertEqual(identity.GUID.search(self.assets[1].with_suffix(".spriteatlas.meta").read_bytes())[1], expected)
        self.assertIn(expected, self.assets[0].read_bytes())
        self.assertEqual(identity.stable_guid(self.targets[1].upper()), expected.decode())

    def test_orphan_identity_survives_sdk_recreation(self):
        meta = self.assets[1].with_suffix(".spriteatlas.meta")
        meta.write_bytes(b"guid: " + b"d" * 32 + b"\n")
        def recreate():
            meta.unlink()
            return self.sdk()
        result = identity.build(self.project, self.spec, self.work, recreate)
        self.assertEqual(result["Guids"][self.targets[1]], "d" * 32)
        self.assertIn(b"d" * 32, self.assets[0].read_bytes())

    def test_failure_restores_only_owned_atlases(self):
        self.seed_existing()
        before = {p: p.read_bytes() for p in (self.assets[0], self.assets[0].with_suffix(".spriteatlas.meta"))}
        outside = self.project / "Assets/Keep.asset"; outside.write_bytes(b"keep")
        def failed():
            self.sdk()
            raise RuntimeError("authored SDK failure")
        with self.assertRaisesRegex(RuntimeError, "authored SDK"):
            identity.build(self.project, self.spec, self.work, failed)
        self.assertTrue(all(p.read_bytes() == raw for p, raw in before.items()))
        self.assertFalse(self.assets[1].exists()); self.assertFalse(self.assets[1].with_suffix(".spriteatlas.meta").exists())
        self.assertEqual(outside.read_bytes(), b"keep")

    def test_existing_guid_drift_rolls_back(self):
        self.seed_existing()
        original = self.assets[0].with_suffix(".spriteatlas.meta").read_bytes()
        def drift():
            report = self.sdk(); self.assets[0].with_suffix(".spriteatlas.meta").write_bytes(b"guid: " + b"e" * 32 + b"\n")
            return report
        with self.assertRaisesRegex(ValueError, "changed an existing"):
            identity.build(self.project, self.spec, self.work, drift)
        self.assertEqual(self.assets[0].with_suffix(".spriteatlas.meta").read_bytes(), original)

    def test_incomplete_or_filtered_native_report_rolls_back(self):
        for suffix in ("BDSP_ATLAS_BUILD_DONE", "CHECK " + self.targets[1]):
            def incomplete():
                report = self.sdk(); report.write_text("\n".join(line for line in report.read_text().splitlines() if not line.startswith(suffix)))
                return report
            with self.subTest(suffix=suffix), self.assertRaisesRegex(ValueError, "native atlas build report"):
                identity.build(self.project, self.spec, self.root / ("work" + str(len(suffix))), incomplete)
            self.assertTrue(all(not p.exists() and not p.with_suffix(".spriteatlas.meta").exists() for p in self.assets))

    def test_one_failed_restore_does_not_stop_the_others_and_is_reported(self):
        self.seed_existing()
        meta = self.assets[0].with_suffix(".spriteatlas.meta"); original = meta.read_bytes()
        def blocked():
            self.sdk(); self.assets[0].unlink(); self.assets[0].mkdir()   # a directory where a backup must go back
            raise RuntimeError("authored SDK failure")
        with self.assertRaisesRegex(RuntimeError, "could not restore") as caught:
            identity.build(self.project, self.spec, self.work, blocked)
        self.assertIn(str(self.assets[0]), str(caught.exception))
        self.assertRegex(str(caught.exception.__cause__), "authored SDK")
        self.assertTrue(self.assets[0].is_dir())                          # kept for manual recovery, not deleted
        self.assertEqual(meta.read_bytes(), original)
        self.assertFalse(self.assets[1].exists()); self.assertFalse(self.assets[1].with_suffix(".spriteatlas.meta").exists())
        self.assertTrue((self.work / "backup/0").is_file())

    def test_second_concurrent_atlas_build_refuses_before_its_snapshot(self):
        with identity_transaction.exclusive(self.project / "Library/LustreAtlasIdentity.lock"):
            with self.assertRaisesRegex(ValueError, "another identity transaction"):
                identity.build(self.project, self.spec, self.work, lambda: self.fail("must not start"))
        self.assertFalse(self.work.exists())
        identity.build(self.project, self.spec, self.work, self.sdk)

    def test_extra_atlas_requires_mod_layer_and_is_never_changed(self):
        extra = self.project / "Assets/Extra.spriteatlas"; extra.write_bytes(b"user extra")
        with self.assertRaisesRegex(ValueError, "differ from"):
            identity.build(self.project, self.spec, self.work, self.sdk)
        result = identity.build(self.project, self.spec, self.root / "modwork", self.sdk, allow_extra=True)
        self.assertEqual(result["Targets"], 2); self.assertEqual(extra.read_bytes(), b"user extra")

    def test_invalid_existing_meta_and_duplicate_or_unsafe_targets_refuse_before_editor(self):
        meta = self.assets[0].with_suffix(".spriteatlas.meta"); meta.write_bytes(b"guid: invalid\n")
        with self.assertRaisesRegex(ValueError, "valid GUID"):
            identity.build(self.project, self.spec, self.work, lambda: self.fail("must not start"))
        self.assertFalse(self.work.exists()); meta.unlink()
        for targets in ([self.targets[0], self.targets[0].upper()], ["Assets/../Escape.spriteatlas"]):
            self.spec.write_text(json.dumps({"atlases": [{"target": p} for p in targets]}))
            with self.subTest(targets=targets), self.assertRaises(ValueError):
                identity.build(self.project, self.spec, self.work, lambda: self.fail("must not start"))

    def test_open_or_unclosed_editor_refuses_identity_changes(self):
        lock = self.project / "Temp/UnityLockfile"; lock.parent.mkdir(); lock.touch()
        with self.assertRaisesRegex(ValueError, "Close"):
            identity.build(self.project, self.spec, self.work, lambda: self.fail("must not start"))
        lock.unlink()
        def unclosed():
            report = self.sdk(); lock.touch(); return report
        with self.assertRaisesRegex(RuntimeError, "preserved for review"):
            identity.build(self.project, self.spec, self.work, unclosed)
        self.assertTrue(self.assets[1].exists())
        self.assertEqual(identity.GUID.search(self.assets[1].with_suffix(".spriteatlas.meta").read_bytes())[1], b"2" * 32)

    def run_stage(self, stale=False):
        stage_work = self.root / "stage-work"
        atlas_folder = stage_work / "atlas"; atlas_folder.mkdir(parents=True)
        shutil.copy2(self.spec, atlas_folder / "spriteatlas_spec.json")
        report = atlas_folder / "atlas_probe_buildall_authored.txt"
        if stale:
            report.write_text("old receipt must not be reused")

        def run(method, marker=None, **options):
            self.assertEqual(method, "BdspAtlas.BuildAll")
            self.assertIsNone(marker)
            self.assertEqual(options, {"extra": ("-job-worker-count", "2")})
            created = self.sdk()
            if not stale:
                shutil.copy2(created, report)
            return True

        def work(*parts):
            path = os.path.join(str(stage_work), *parts)
            Path(os.path.dirname(path)).mkdir(parents=True, exist_ok=True)
            return path

        fake = SimpleNamespace(PROJECT=str(self.project), CFG={}, work=work)
        spec = importlib.util.spec_from_file_location("pin_stage_fixture", SOURCE.parents[1] / "stages/pin_atlases.py")
        stage = importlib.util.module_from_spec(spec)
        with mock.patch.dict(sys.modules, {"paths": fake, "unity": SimpleNamespace(run=run), "atlas_identity": identity}), \
                mock.patch.object(sys, "path", list(sys.path)):
            spec.loader.exec_module(stage)
            return stage.main()

    def test_stage_owns_build_and_accepts_complete_fresh_report_without_log_marker(self):
        self.assertEqual(self.run_stage(), 0)
        self.assertEqual(identity.GUID.search(self.assets[1].with_suffix(".spriteatlas.meta").read_bytes())[1].decode(),
                         identity.stable_guid(self.targets[1]))

    def test_stage_refuses_stale_report_and_rolls_back_new_outputs(self):
        with self.assertRaisesRegex(RuntimeError, "fresh report"):
            self.run_stage(stale=True)
        self.assertTrue(all(not p.exists() and not p.with_suffix(".spriteatlas.meta").exists() for p in self.assets))


if __name__ == "__main__":unittest.main()
