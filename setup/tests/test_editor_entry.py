"""Authored setup-editor input boundary/cache controls; no Unity, game data or dependency installation."""
import importlib.util
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch

PROJECT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("editor_entry", PROJECT / "setup/editor.py")
entry = importlib.util.module_from_spec(spec)
spec.loader.exec_module(entry)


class EditorEntryTests(unittest.TestCase):
    def setUp(self):
        scratch = PROJECT / "SetupWork/editor-entry-tests"
        scratch.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.project = self.root / "checkout with spaces"
        for relative in [*entry.SOURCES, "ProjectSettings/ProjectVersion.txt"]:
            target = self.project / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(PROJECT / relative, target)
        (self.project / "setup").mkdir()
        (self.project / "setup/setup.py").write_text("# Authored setup stub, never executed\n")
        (self.project / "Assets/Scripts/Game").mkdir(parents=True)
        (self.project / "Assets/Scripts/Game/Broken.cs").write_text("#error The main project must not be imported\n")
        self.work = self.root / "private work"

    def prepare(self, python=None):
        return entry.prepare(self.project, self.work, python or sys.executable)

    def test_tiny_input_boundary_and_read_only_cache_reuse(self):
        project = self.prepare()
        marker = json.loads((project / entry.MARKER).read_text())
        self.assertEqual(marker["ProjectRoot"], str(self.project))
        self.assertEqual(json.loads((project / "Packages/manifest.json").read_text()), {"dependencies": {}})
        self.assertEqual(sorted(p.name for p in (project / "Assets").rglob("*.cs")), ["LustreSetupWindow.cs", "SetupConfiguration.cs"])
        self.assertFalse((project / "Assets/Scripts").exists())
        before = {str(p): (p.read_bytes(), p.stat().st_mtime_ns) for p in project.rglob("*") if p.is_file()}
        self.assertEqual(self.prepare(), project)
        self.assertEqual(before, {str(p): (p.read_bytes(), p.stat().st_mtime_ns) for p in project.rglob("*") if p.is_file()})

    def test_source_change_creates_new_snapshot_preserving_previous_project(self):
        old = self.prepare()
        path = self.project / entry.SOURCES[0]
        before = (old / "Assets/Editor/SetupConfiguration.cs").read_bytes()
        path.write_bytes(path.read_bytes() + b"// Authored source revision\n")
        new = self.prepare()
        self.assertNotEqual(new, old)
        self.assertEqual((old / "Assets/Editor/SetupConfiguration.cs").read_bytes(), before)
        self.assertEqual((new / "Assets/Editor/SetupConfiguration.cs").read_bytes(), path.read_bytes())

    def test_corrupt_or_extra_inputs_refuse_without_overwrite(self):
        project = self.prepare()
        source = project / "Assets/Editor/SetupConfiguration.cs"
        original = source.read_bytes()
        source.write_bytes(b"corrupt")
        with self.assertRaisesRegex(ValueError, "input changed"):
            self.prepare()
        self.assertEqual(source.read_bytes(), b"corrupt")
        source.write_bytes(original)
        extra = project / "Assets/Game.cs"
        extra.write_text("#error Unreviewed input\n")
        with self.assertRaisesRegex(ValueError, "unexpected source"):
            self.prepare()
        extra.unlink()
        extra = project / "Assets/csc.RSP"
        extra.write_text("-r:Unreviewed.dll\n")
        with self.assertRaisesRegex(ValueError, "unexpected source"):
            self.prepare()
        extra.unlink()
        (project / "Packages/manifest.json").write_text('{"dependencies":{"unrequested":"1.0"}}')
        with self.assertRaisesRegex(ValueError, "package dependencies"):
            self.prepare()

    def test_unsafe_work_or_unrecognized_marker_refuses(self):
        with self.assertRaisesRegex(ValueError, "outside.*Assets"):
            entry.prepare(self.project, self.project / "Assets/Bad", sys.executable)
        self.work.symlink_to(self.project, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symlink"):
            self.prepare()
        self.work.unlink()
        project = self.prepare()
        (project / entry.MARKER).write_text('{"Format":999}')
        with self.assertRaisesRegex(ValueError, "Unrecognized"):
            self.prepare()

    def test_virtual_environment_executable_path_is_preserved(self):
        executable = self.root / "authored-venv/bin/python"
        executable.parent.mkdir(parents=True)
        executable.symlink_to(sys.executable)
        project = self.prepare(executable)
        marker = json.loads((project / entry.MARKER).read_text())
        self.assertEqual(marker["Python"], str(executable))
        self.assertNotEqual(marker["Python"], str(executable.resolve()))

    def test_nested_cache_and_asset_directory_symlinks_refuse(self):
        self.work.mkdir()
        (self.work / "editor-start").symlink_to(self.project, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symlink"):
            self.prepare()
        (self.work / "editor-start").unlink()
        project = self.prepare()
        (project / "Assets/Other").symlink_to(self.project / "Assets", target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symlink"):
            self.prepare()

    def handoff(self, request, session):
        inputs = self.root / "local inputs with 'quotes' $(literal)"
        inputs.mkdir(exist_ok=True)
        tool = inputs / "local executable"
        tool.touch()
        values = {key: "" for key in entry.CONFIG_KEYS}
        values.update(dump=str(inputs), wwise=str(inputs), unity=str(tool), assetripper=str(tool), work=str(self.work))
        config = self.root / "local config.json"
        config.write_text(json.dumps(values))
        record = dict(Format=1, Session=session, ProjectRoot=str(self.project), ConfigPath=str(config),
                      Values=values, PythonEnvironment="", Wheelhouse="", WindowsPython="")
        request.write_text(json.dumps(record))
        return record

    @unittest.skipIf(sys.platform == "win32", "setup.sh's arguments")
    def test_setup_runs_only_after_editor_returns_with_explicit_request(self):
        starter = self.prepare()
        calls = []

        def run(command, **options):
            calls.append(command)
            if len(calls) == 1:
                self.assertEqual(command[0], "authored-editor")
                self.handoff(Path(options["env"]["LUSTRE_SETUP_HANDOFF_PATH"]), options["env"]["LUSTRE_SETUP_HANDOFF_SESSION"])
                self.assertEqual(len(calls), 1, "No setup while the Editor is running")
            else:
                self.assertEqual(command[0], str(self.project / "setup.sh"))
                self.assertEqual(command[command.index("--dump") + 1], str(self.root / "local inputs with 'quotes' $(literal)"))
                self.assertEqual(options["env"]["LUSTRE_PYTHON"], sys.executable)
                self.assertNotIn("shell", options)
            return entry.subprocess.CompletedProcess(command, 0)

        with patch.object(entry.subprocess, "run", side_effect=run):
            self.assertEqual(entry.run_editor("authored-editor", starter, self.project, sys.executable), 0)
        self.assertEqual(len(calls), 2)

    def test_normal_close_and_editor_failure_never_start_setup(self):
        starter = self.prepare()
        with patch.object(entry.subprocess, "run", return_value=entry.subprocess.CompletedProcess([], 0)) as run:
            self.assertEqual(entry.run_editor("authored-editor", starter, self.project, sys.executable), 0)
            self.assertEqual(run.call_count, 1)

        def fail(command, **options):
            self.handoff(Path(options["env"]["LUSTRE_SETUP_HANDOFF_PATH"]), options["env"]["LUSTRE_SETUP_HANDOFF_SESSION"])
            return entry.subprocess.CompletedProcess(command, 3)
        with patch.object(entry.subprocess, "run", side_effect=fail) as run:
            self.assertEqual(entry.run_editor("authored-editor", starter, self.project, sys.executable), 3)
            self.assertEqual(run.call_count, 1)

    def test_wrong_session_or_changed_saved_settings_refuse_before_setup(self):
        request = self.root / "request.json"
        record = self.handoff(request, "owned")
        with patch.object(entry.subprocess, "run") as run:
            with self.assertRaisesRegex(ValueError, "does not match"):
                entry.finish_handoff(self.project, request, "other", sys.executable)
            Path(record["ConfigPath"]).write_text('{"dump":"changed"}')
            with self.assertRaisesRegex(ValueError, "settings changed"):
                entry.finish_handoff(self.project, request, "owned", sys.executable)
            run.assert_not_called()

    def test_setup_failure_is_returned_and_recorded(self):
        request = self.root / "request.json"
        self.handoff(request, "owned")
        with patch.object(entry.subprocess, "run", return_value=entry.subprocess.CompletedProcess([], 17)):
            self.assertEqual(entry.finish_handoff(self.project, request, "owned", sys.executable, windows=False), 17)
        self.assertEqual(json.loads((self.root / "result.json").read_text())["ExitCode"], 17)

    def test_windows_uses_existing_python_with_argument_list(self):
        request = self.root / "request.json"
        record = self.handoff(request, "owned")
        record["WindowsPython"] = sys.executable
        request.write_text(json.dumps(record))
        with patch.object(entry.subprocess, "run", return_value=entry.subprocess.CompletedProcess([], 0)) as run:
            self.assertEqual(entry.finish_handoff(self.project, request, "owned", sys.executable, windows=True), 0)
            command = run.call_args.args[0]
            self.assertEqual(command[:3], [sys.executable, "-I", str(self.project / "setup/setup.py")])
            self.assertEqual(command[command.index("--dump") + 1], record["Values"]["dump"])
            self.assertNotIn("shell", run.call_args.kwargs)


if __name__ == "__main__":
    unittest.main()
