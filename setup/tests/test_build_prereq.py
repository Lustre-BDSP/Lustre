"""Backend-specific module and native-toolchain requirements, using authored filesystem fixtures."""
import contextlib
import importlib.util
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/build.py"
spec = importlib.util.spec_from_file_location("lustre_build_prereq_tests", SOURCE)
build = importlib.util.module_from_spec(spec)
with mock.patch.dict(os.environ):
    spec.loader.exec_module(build)


class BuildPrerequisiteTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.editor = Path(self.temp.name) / "Editor/Unity"

    def module(self, target, backend):
        support, prefix = ("LinuxStandaloneSupport", "linux64_player_") if target == "linux64" else ("WindowsStandaloneSupport", "win64_player_")
        for mode in ("nondevelopment", "development"):
            (self.editor.parent / "Data/PlaybackEngines" / support / "Variations" / (prefix + mode + "_" + backend)).mkdir(parents=True)

    def check(self, target, hybrid=False, compiler=None):
        with mock.patch.object(build, "TARGET", target), mock.patch.object(build.paths, "unity", return_value=str(self.editor)), \
             mock.patch.dict(os.environ, {"BDSP_PLAYER_HYBRID": "1" if hybrid else "0"}), \
             mock.patch.object(build.shutil, "which", return_value=compiler) as which, \
             mock.patch.object(build.subprocess, "run") as run, contextlib.redirect_stdout(io.StringIO()) as output:
            build.prereq()
            run.assert_not_called()
            if not hybrid:
                which.assert_not_called()
            return output.getvalue()

    def test_linux_coreclr_needs_no_native_compiler_or_il2cpp(self):
        self.module("linux64", "coreclr")
        self.assertIn("coreclr", self.check("linux64"))

    def test_windows_coreclr_uses_current_case_and_variation_names(self):
        self.module("win64", "coreclr")
        self.assertIn("coreclr", self.check("win64"))

    def test_il2cpp_module_does_not_satisfy_coreclr(self):
        self.module("linux64", "il2cpp")
        with self.assertRaises(SystemExit) as error:
            self.check("linux64")
        self.assertEqual(error.exception.code, 1)

    def test_linux_hybrid_requires_il2cpp_and_native_compiler(self):
        self.module("linux64", "il2cpp")
        self.assertIn("il2cpp", self.check("linux64", hybrid=True, compiler="/authored/clang++"))
        with self.assertRaises(SystemExit):
            self.check("linux64", hybrid=True)

    def test_coreclr_module_does_not_satisfy_hybrid(self):
        self.module("linux64", "coreclr")
        with self.assertRaises(SystemExit):
            self.check("linux64", hybrid=True, compiler="/authored/clang++")

    def test_windows_hybrid_refuses_before_toolchain_probes(self):
        with self.assertRaisesRegex(SystemExit, "Linux IL2CPP test player"):
            self.check("win64", hybrid=True)


if __name__ == "__main__":
    unittest.main()
