"""Fresh SDK settings transactions with authored objects; no SDK, game or Unity inputs."""
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "lib/wwise_settings.py"
spec = importlib.util.spec_from_file_location("lustre_wwise_settings_tests", SOURCE)
settings = importlib.util.module_from_spec(spec)
spec.loader.exec_module(settings)


class WwiseSettingsTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.project = self.root / "project"
        self.folder = self.project / settings.FOLDER
        self.folder.mkdir(parents=True)
        self.work = self.project / "SetupWork/settings"

    def sdk(self, report, identity="a"):
        request = json.loads((report.parent / "request.json").read_text())
        self.assertEqual(request["Project"], str(self.project))
        self.assertEqual(request["FreshAssets"], [p.relative_to(self.project).as_posix() for p in settings.settings_paths(self.project)])
        guids = [identity * 31 + str(i) for i in range(3)]
        paths = settings.settings_paths(self.project)
        for i, path in enumerate(paths):
            body = b"%YAML 1.1\n--- !u!114 &11400000\nMonoBehaviour:\n  m_Script: {fileID: 11500000, guid: " + b"4" * 32 + b", type: 3}\n"
            if i == 0:
                body += b"  Platforms:\n" + b"".join(b"  - {fileID: 11400000, guid: " + guid.encode() + b", type: 2}\n" for guid in guids[1:])
            path.write_bytes(body)
            path.with_suffix(".asset.meta").write_text("fileFormatVersion: 2\nguid: " + guids[i] + "\n")
        report.write_text(json.dumps({"UnityVersion": "7000.0.0a23", "Assets": [
            {"Path": p.relative_to(self.project).as_posix(), "Guid": guids[i]} for i, p in enumerate(paths)]}))

    def test_fresh_settings_have_stable_identities_and_internal_links(self):
        outside = self.project / "Assets/owned.asset"
        outside.write_text("authored unrelated content")
        result = settings.create(self.project, self.work, self.sdk)
        self.assertFalse(result["Preserved"])
        self.assertEqual(len(result["Outputs"]), 6)
        guids = [settings.GUID.search(p.with_suffix(".asset.meta").read_bytes())[1] for p in settings.settings_paths(self.project)]
        common = settings.settings_paths(self.project)[0].read_bytes()
        self.assertIn(guids[1], common)
        self.assertIn(guids[2], common)
        self.assertIn(b"4" * 32, common)
        self.assertEqual(outside.read_text(), "authored unrelated content")
        before = {p.name: p.read_bytes() for p in self.folder.iterdir()}
        for p in list(self.folder.iterdir()):
            p.unlink()
        settings.create(self.project, self.project / "SetupWork/second", lambda report: self.sdk(report, "b"))
        self.assertEqual({p.name: p.read_bytes() for p in self.folder.iterdir()}, before)

    def test_existing_settings_are_preserved_without_editor_or_work_writes(self):
        for path in settings.settings_paths(self.project):
            path.write_bytes(b"authored custom settings")
        result = settings.create(self.project, self.work, lambda _: self.fail("Editor must not start"))
        self.assertTrue(result["Preserved"])
        self.assertFalse(self.work.exists())
        self.assertTrue(all(p.read_bytes() == b"authored custom settings" for p in settings.settings_paths(self.project)))

    def test_partial_settings_refuse_before_mutation(self):
        path = settings.settings_paths(self.project)[0]
        path.write_bytes(b"preserve existing audio configuration")
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            settings.create(self.project, self.work, lambda _: self.fail("Editor must not start"))
        self.assertEqual(path.read_bytes(), b"preserve existing audio configuration")
        self.assertFalse(self.work.exists())

    def test_existing_orphan_identity_is_retained(self):
        path = settings.settings_paths(self.project)[1].with_suffix(".asset.meta")
        path.write_text("fileFormatVersion: 2\nguid: " + "c" * 32 + "\n")
        settings.create(self.project, self.work, self.sdk)
        self.assertIn(b"c" * 32, path.read_bytes())
        self.assertIn(b"c" * 32, settings.settings_paths(self.project)[0].read_bytes())

    def test_failed_editor_restores_only_the_new_set_and_orphan_metadata(self):
        meta = settings.settings_paths(self.project)[0].with_suffix(".asset.meta")
        original = b"fileFormatVersion: 2\nguid: " + b"c" * 32 + b"\n"
        meta.write_bytes(original)
        outside = self.folder / "Custom.asset"
        outside.write_bytes(b"preserve")

        def fail(report):
            self.sdk(report)
            raise RuntimeError("authored failed Editor")

        with self.assertRaisesRegex(RuntimeError, "authored failed"):
            settings.create(self.project, self.work, fail)
        self.assertTrue(all(not p.exists() for p in settings.settings_paths(self.project)))
        self.assertEqual(meta.read_bytes(), original)
        self.assertEqual(outside.read_bytes(), b"preserve")
        self.assertFalse((self.work / "complete.json").exists())

    def test_interrupted_creation_recovers_inside_a_moved_project(self):
        # A run killed between PENDING and its end leaves its files and record; after the (portable)
        # project moved, the next run puts them aside in the moved project's work folder, never at the old location.
        left = {}

        def killed(report):
            self.sdk(report)
            assets = settings.settings_paths(self.project)
            for path in [self.project / settings.PENDING, *assets, *(p.with_suffix(".asset.meta") for p in assets)]:
                left[path.relative_to(self.project)] = path.read_bytes()
            raise RuntimeError("authored kill")

        with self.assertRaisesRegex(RuntimeError, "authored kill"):
            settings.create(self.project, self.work, killed)
        for relative, raw in left.items():                    # what the killed run would have left behind
            (self.project / relative).write_bytes(raw)
        self.assertEqual(json.loads((self.project / settings.PENDING).read_text())["Work"], "SetupWork/settings")
        old = self.project
        self.project = self.root / "moved"
        os.rename(old, self.project)
        result = settings.create(self.project, self.project / "SetupWork/again", self.sdk)
        self.assertFalse(result["Preserved"])
        self.assertFalse(old.exists())
        aside = self.project / "SetupWork/settings/interrupted"
        self.assertEqual(sorted(p.name for p in aside.iterdir()),
                         sorted(n for p in settings.settings_paths(self.project) for n in (p.name, p.name + ".meta")))
        self.assertFalse((self.project / settings.PENDING).exists())

    def test_changed_identity_receipt_refuses_and_rolls_back(self):
        def mismatch(report):
            self.sdk(report)
            path = settings.settings_paths(self.project)[1].with_suffix(".asset.meta")
            path.write_text("guid: " + "c" * 32 + "\n")
        with self.assertRaisesRegex(ValueError, "identity"):
            settings.create(self.project, self.work, mismatch)
        self.assertTrue(all(not p.exists() for p in settings.settings_paths(self.project)))

    def test_unsafe_paths_refuse(self):
        with self.assertRaisesRegex(ValueError, "outside Assets"):
            settings.create(self.project, self.project / "Assets/work", self.sdk)
        link = self.folder / "Mac.asset"
        target = self.root / "outside"
        target.write_text("preserve")
        link.symlink_to(target)
        with self.assertRaisesRegex(ValueError, "regular"):
            settings.create(self.project, self.work, self.sdk)
        self.assertEqual(target.read_text(), "preserve")

    def test_invalid_or_colliding_orphan_identities_refuse_before_editor(self):
        metas = [p.with_suffix(".asset.meta") for p in settings.settings_paths(self.project)]
        for raw in (b"guid: malformed\n", b"guid: " + b"c" * 33 + b"\n"):
            metas[0].write_bytes(raw)
            with self.assertRaisesRegex(ValueError, "valid GUID"):
                settings.create(self.project, self.work, lambda _: self.fail("Editor must not start"))
            self.assertEqual(metas[0].read_bytes(), raw)
            self.assertFalse(self.work.exists())
        for meta in metas[:2]:
            meta.write_bytes(b"guid: " + b"c" * 32 + b"\n")
        with self.assertRaisesRegex(ValueError, "distinct"):
            settings.create(self.project, self.work, lambda _: self.fail("Editor must not start"))
        self.assertFalse(self.work.exists())

    def test_open_editor_refuses_and_unclosed_callback_preserves_outputs(self):
        lock = self.project / "Temp/UnityLockfile"
        lock.parent.mkdir()
        lock.touch()
        with self.assertRaisesRegex(ValueError, "Close"):
            settings.create(self.project, self.work, lambda _: self.fail("Editor must not start"))
        self.assertFalse(self.work.exists())
        lock.unlink()

        def unclosed(report):
            self.sdk(report)
            lock.touch()
        with self.assertRaisesRegex(RuntimeError, "still open"):
            settings.create(self.project, self.work, unclosed)
        self.assertTrue(all(p.is_file() for p in settings.settings_paths(self.project)))
        self.assertFalse((self.work / "complete.json").exists())

    def test_symlink_output_is_never_read_or_rewritten_and_target_is_preserved(self):
        outside = self.root / "outside.asset"
        outside.write_bytes(b"preserve external asset")

        def unsafe(report):
            self.sdk(report)
            path = settings.settings_paths(self.project)[1]
            path.unlink()
            path.symlink_to(outside)
        with self.assertRaisesRegex(ValueError, "regular"):
            settings.create(self.project, self.work, unsafe)
        self.assertEqual(outside.read_bytes(), b"preserve external asset")
        self.assertTrue(all(not p.exists() for p in settings.settings_paths(self.project)))

    def test_stage_accepts_valid_receipt_without_log_marker_and_restores_environment(self):
        def run(method, marker=None, **options):
            self.assertEqual(method, "Lustre.Editor.Setup.WwiseSettingsCreator.Create")
            self.assertIsNone(marker)
            self.assertTrue(options["quit_after"])
            self.sdk(Path(os.environ["LUSTRE_WWISE_SETTINGS_REPORT"]))
            return True

        fake_paths = SimpleNamespace(PROJECT=self.project, work=lambda *parts: str(self.work))
        spec = importlib.util.spec_from_file_location("wwise_stage_fixture", SOURCE.parents[1] / "stages/wwise_settings.py")
        stage = importlib.util.module_from_spec(spec)
        with mock.patch.dict(sys.modules, {"paths": fake_paths, "unity": SimpleNamespace(run=run), "wwise_settings": settings}), \
                mock.patch.object(sys, "path", list(sys.path)), \
                mock.patch.dict(os.environ, {"LUSTRE_WWISE_SETTINGS_REPORT": "preserve caller environment"}):
            spec.loader.exec_module(stage)
            self.assertEqual(stage.main(), 0)
            self.assertEqual(os.environ["LUSTRE_WWISE_SETTINGS_REPORT"], "preserve caller environment")
        self.assertTrue((self.work / "complete.json").is_file())


if __name__ == "__main__":
    unittest.main()
