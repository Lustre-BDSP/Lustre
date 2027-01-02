"""Authored exporter path safety fixtures; no exporter process or actual input is used."""
import contextlib
import importlib.util
import io
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock
import warnings

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
from identity_transaction import snapshot


class ExportPathTests(unittest.TestCase):
    def fixture(self, temporary):
        root = Path(temporary)
        case = root / "case"
        dump, tool, project = case / "dump", case / "exporter/Exporter", case / "project"
        for path in [dump / "exefs/main", tool, tool.parent / "Exporter.dll", project / "Assets/Owned.asset",
                     project / "setup/owned.py", project / "SetupWork/config.json"]:
            path.parent.mkdir(parents=True, exist_ok=True); path.write_text("authored input\n")
        spec = importlib.util.spec_from_file_location("authored_export_paths", LIB.parent / "stages/ar_export.py")
        stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
        config = SimpleNamespace(PROJECT=str(project), CFG={}, DUMP=str(dump), EXPORT=str(case / "export"),
                                 CONFIG_PATH=str(project / "SetupWork/config.json"))
        return SimpleNamespace(root=root, case=case, dump=dump, tool=tool, project=project, stage=stage, config=config)

    def run_stage(self, f, output, exe=None, game=None):
        args = [str(f.stage.__file__), "--exe", str(exe or f.tool), "--game", str(game or f.dump),
                "--out", str(output), "--status", str(f.root / "status.txt")]
        with contextlib.ExitStack() as stack:
            stack.enter_context(mock.patch.object(f.stage, "paths", f.config))
            stack.enter_context(mock.patch.object(sys, "argv", args))
            launched = stack.enter_context(mock.patch.object(f.stage.subprocess, "Popen",
                side_effect=AssertionError("exporter launched before path refusal")))
            stack.enter_context(contextlib.redirect_stdout(io.StringIO()))
            stack.enter_context(warnings.catch_warnings())
            warnings.simplefilter("ignore", ResourceWarning)
            f.stage.main()
            return launched

    def assert_refuses_unchanged(self, f, output, **kwargs):
        before = snapshot(f.root)
        with self.assertRaisesRegex(SystemExit, "overlap"):
            self.run_stage(f, output, **kwargs)
        self.assertEqual(snapshot(f.root), before)
        self.assertFalse((f.root / "status.txt").exists())

    def test_dump_tool_and_source_project_equal_parent_or_child_refuse_before_any_write(self):
        choices = [lambda f: f.dump, lambda f: f.dump / "new/export", lambda f: f.case,
                   lambda f: f.tool.parent, lambda f: f.tool.parent / "new/export", lambda f: f.project,
                   lambda f: f.project / "Assets", lambda f: f.project / "Assets/new/export",
                   lambda f: f.project / "setup/new/export", lambda f: f.project / "tools/new/export"]
        for choose in choices:
            with self.subTest(case=choices.index(choose)), tempfile.TemporaryDirectory() as temporary:
                f = self.fixture(temporary)
                self.assert_refuses_unchanged(f, choose(f))

    def test_source_done_marker_does_not_bypass_path_refusal(self):
        with tempfile.TemporaryDirectory() as temporary:
            f = self.fixture(temporary); (f.dump / "EXPORT_DONE").write_text("authored marker\n")
            self.assert_refuses_unchanged(f, f.dump)

    def test_symlink_ancestors_of_output_or_inputs_are_resolved_before_refusal(self):
        with tempfile.TemporaryDirectory() as temporary:
            f = self.fixture(temporary); alias = f.root / "alias"
            try: alias.symlink_to(f.case, target_is_directory=True)
            except OSError as error: self.skipTest("directory symlinks unavailable: " + str(error))
            # snapshot intentionally refuses symlinks; compare the target case and link identity instead.
            before = snapshot(f.case)
            for output, kwargs in [(alias / "dump", {}), (alias / "dump/new/export", {}),
                                   (f.dump, {"game": alias / "dump"}),
                                   (f.tool.parent / "new/export", {"exe": alias / "exporter/Exporter"}),
                                   (alias / "project/Assets/new/export", {})]:
                with self.subTest(output=str(output)), self.assertRaisesRegex(SystemExit, "overlap"):
                    self.run_stage(f, output, **kwargs)
                self.assertEqual(snapshot(f.case), before)
                self.assertTrue(alias.is_symlink()); self.assertFalse((f.root / "status.txt").exists())

    def test_configured_provider_purchase_archive_layer_list_and_config_cannot_be_deleted(self):
        for kind in ["wwise", "purchase", "dotween", "layer", "config"]:
            with self.subTest(kind=kind), tempfile.TemporaryDirectory() as temporary:
                f = self.fixture(temporary); output = f.case / "private-output"
                protected = output / ("Assets/Wwise/Deployment/AkToy.cs" if kind == "wwise" else "input.data")
                protected.parent.mkdir(parents=True); protected.write_text("authored provider\n")
                if kind == "wwise": f.config.CFG["wwise"] = str(output)
                elif kind == "purchase": f.config.CFG["dotween_pro"] = str(protected)
                elif kind == "dotween": f.config.CFG["dotween"] = str(protected)
                elif kind == "layer": f.config.CFG["dump_layers"] = [{"list": str(protected), "root": "romfs/Data/"}]
                else: f.config.CONFIG_PATH = str(protected)
                self.assert_refuses_unchanged(f, output)

    def test_normal_project_work_export_and_separate_sibling_completed_output_are_allowed(self):
        for in_project in [False, True]:
            with self.subTest(in_project=in_project), tempfile.TemporaryDirectory() as temporary:
                f = self.fixture(temporary)
                output = f.project / "SetupWork/export" if in_project else f.case / "private/export"
                output.mkdir(parents=True); marker = output / "EXPORT_DONE"; marker.write_text("authored completed export\n")
                protected = [f.dump / "exefs/main", f.tool, f.project / "Assets/Owned.asset", Path(f.config.CONFIG_PATH)]
                before = {str(p): p.read_bytes() for p in protected}
                launched = self.run_stage(f, output)
                launched.assert_not_called()
                self.assertEqual(marker.read_text(), "authored completed export\n")
                self.assertEqual({str(p): p.read_bytes() for p in protected}, before)


if __name__ == "__main__":
    unittest.main()
