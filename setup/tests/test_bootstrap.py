"""Run the launcher on authored setup/wheel fixtures: no downloads, Unity, vendor files, or game data."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile

PROJECT = Path(__file__).resolve().parents[2]


@unittest.skipUnless(sys.platform.startswith("linux"), "setup.sh is the Linux launcher")
class LinuxBootstrapTests(unittest.TestCase):
    def setUp(self):
        scratch = PROJECT / "SetupWork/bootstrap-tests"
        scratch.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.project = self.root / "project with spaces"
        (self.project / "setup/lib").mkdir(parents=True)
        for rel in ("setup.sh", "setup/bootstrap.py", "setup/lib/python_deps.py"):
            shutil.copy2(PROJECT / rel, self.project / rel)
        self.lock = self.project / "setup/requirements.lock"
        self.lock.write_text("# authored fixture\ntoy-setup-dep==1.0\n")
        self.capture = self.root / "capture.json"
        (self.project / "setup/setup.py").write_text(
            "import json, os, sys\nfrom pathlib import Path\n"
            "Path(os.environ['BOOTSTRAP_CAPTURE']).write_text(json.dumps("
            "{'args':sys.argv[1:], 'prefix':sys.prefix, 'python':sys.executable}))\n"
            "sys.exit(int(os.environ.get('BOOTSTRAP_EXIT', '0')))\n")
        self.work = self.root / "work with spaces"
        self.wheels = self.root / "wheel house"
        self.wheels.mkdir()
        with zipfile.ZipFile(self.wheels / "toy_setup_dep-1.0-py3-none-any.whl", "w") as wheel:
            base = "toy_setup_dep-1.0.dist-info/"
            wheel.writestr(base + "METADATA", "Metadata-Version: 2.1\nName: toy-setup-dep\nVersion: 1.0\n")
            wheel.writestr(base + "WHEEL", "Wheel-Version: 1.0\nGenerator: authored-fixture\nRoot-Is-Purelib: true\nTag: py3-none-any\n")
            wheel.writestr(base + "RECORD", "")

    def launch(self, *args, **env):
        return subprocess.run(
            [str(self.project / "setup.sh"), *map(str, args)], cwd=self.root,
            env={**os.environ, "LUSTRE_PYTHON": sys.executable, "BOOTSTRAP_CAPTURE": str(self.capture), **env},
            text=True, capture_output=True, timeout=60)

    def install(self):
        result = self.launch("--work", self.work, "--wheelhouse", self.wheels, "--only", "check")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_help_list_and_plan_do_not_create_environment(self):
        for option in ("--help", "--list", "--plan"):
            with self.subTest(option=option):
                result = self.launch(option, "--work", self.work)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertFalse((self.work / "venv").exists())

    def test_check_missing_environment_is_read_only(self):
        result = self.launch("--check-deps", "--work", self.work)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("environment is missing", result.stderr)
        self.assertFalse(self.work.exists())
        self.assertFalse(self.capture.exists())

    def test_offline_install_reuse_arguments_and_exit_status(self):
        self.install()
        result = self.launch("--work", self.work, "--dump", "a dump [literal] $value", BOOTSTRAP_EXIT="7")
        self.assertEqual(result.returncode, 7, result.stdout + result.stderr)
        got = json.loads(self.capture.read_text())
        self.assertEqual(got["prefix"], str(self.work / "venv"))
        self.assertEqual(got["args"], ["--dump", "a dump [literal] $value", "--work", str(self.work)])
        self.assertNotIn("installing locked", result.stdout)
        self.assertEqual(self.launch("--check-deps", "--work", self.work).returncode, 0)

    def test_changed_lock_is_checked_without_stamp_or_install(self):
        self.install()
        self.lock.write_text("toy-setup-dep==2.0\n")
        result = self.launch("--check-deps", "--work", self.work)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("installed 1.0, required 2.0", result.stderr)
        self.assertNotIn("installing locked", result.stdout)

    def test_unavailable_local_wheel_never_falls_back_to_index(self):
        self.lock.write_text("toy-setup-dep==2.0\n")
        result = self.launch("--work", self.work, "--wheelhouse", self.wheels)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("No matching distribution", result.stderr)
        self.assertNotIn("https://", result.stdout + result.stderr)
        self.assertFalse(self.capture.exists())

    def test_saved_work_and_explicit_override(self):
        self.install()
        config = self.root / "saved config.json"
        config.write_text(json.dumps({"work": str(self.work)}))
        self.assertEqual(self.launch("--check-deps", BDSP_SETUP_CONFIG=str(config)).returncode, 0)
        other = self.root / "different work"
        result = self.launch("--check-deps", "--work", other, BDSP_SETUP_CONFIG=str(config))
        self.assertNotEqual(result.returncode, 0)
        self.assertIn(str(other), result.stderr)

    def test_existing_python_env_does_not_change_work_folder(self):
        self.install()
        other = self.root / "other setup output"
        result = self.launch("--python-env", self.work / "venv", "--work", other, "--only", "check")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        got = json.loads(self.capture.read_text())
        self.assertEqual(got["prefix"], str(self.work / "venv"))
        self.assertEqual(got["args"], ["--only", "check", "--work", str(other)])
        self.assertFalse((other / "venv").exists())

    def test_explicit_missing_python_env_is_not_created(self):
        result = self.launch("--python-env", self.work / "absent")
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.work.exists())


if __name__ == "__main__":
    unittest.main()
