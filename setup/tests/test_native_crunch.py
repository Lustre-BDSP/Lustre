"""The local decoder build is cached by source content and preserves a working binary on failure."""
import importlib.util
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location("native_crunch_fixture", Path(__file__).resolve().parents[1] / "lib/native_crunch.py")
crunch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(crunch)


class NativeCrunchTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.source = self.root / "source"
        self.source.mkdir()
        for name in crunch.FILES:
            (self.source / name).write_text("authored fixture " + name)
        self.output = self.root / "bin/crn_levels"
        patch = mock.patch.object(crunch, "SOURCE", self.source)
        patch.start()
        self.addCleanup(patch.stop)
        # the compiler tests are about the Linux build path on any host; the Windows test sets its own platform
        platform = mock.patch.object(crunch.sys, "platform", "linux")
        platform.start()
        self.addCleanup(platform.stop)

    def compile_fixture(self, command, **kwargs):
        Path(command[-1]).write_bytes(b"\x7fELFauthored fixture, never executed")

    def test_build_reuses_matching_sources_and_rebuilds_changed_header(self):
        with mock.patch.object(crunch.shutil, "which", return_value="/authored/compiler"), \
                mock.patch.object(crunch.subprocess, "run", side_effect=self.compile_fixture) as run:
            crunch.ensure(self.output)
            self.assertTrue(crunch.ready(self.output))
            crunch.ensure(self.output)
            self.assertEqual(run.call_count, 1)
            (self.source / "crn_defs.h").write_text("changed authored header")
            self.assertFalse(crunch.ready(self.output))
            crunch.ensure(self.output)
            self.assertEqual(run.call_count, 2)

    def test_failed_compile_preserves_old_binary_and_stamp(self):
        with mock.patch.object(crunch.shutil, "which", return_value="/authored/compiler"), \
                mock.patch.object(crunch.subprocess, "run", side_effect=self.compile_fixture):
            crunch.ensure(self.output)
        before = self.output.read_bytes(), self.output.with_suffix(".sha256").read_bytes()
        (self.source / "crn_defs.h").write_text("changed authored header")
        with mock.patch.object(crunch.shutil, "which", return_value="/authored/compiler"), \
                mock.patch.object(crunch.subprocess, "run", side_effect=subprocess.CalledProcessError(1, "authored compiler")):
            with self.assertRaises(subprocess.CalledProcessError): crunch.ensure(self.output)
        self.assertEqual(before, (self.output.read_bytes(), self.output.with_suffix(".sha256").read_bytes()))

    def test_missing_compiler_fails_without_writing_work_files(self):
        with mock.patch.object(crunch.shutil, "which", return_value=None):
            with self.assertRaisesRegex(RuntimeError, "local C\\+\\+ compiler"): crunch.requirements(self.output)
        self.assertFalse(self.output.parent.exists())

    def test_compiler_output_must_be_a_linux_executable(self):
        def invalid(command, **kwargs): Path(command[-1]).write_bytes(b"authored invalid output")
        with mock.patch.object(crunch.shutil, "which", return_value="/authored/compiler"), \
                mock.patch.object(crunch.subprocess, "run", side_effect=invalid):
            with self.assertRaisesRegex(RuntimeError, "did not produce"): crunch.ensure(self.output)
        self.assertFalse(self.output.exists())

    def test_windows_uses_bundled_decoder_without_a_compiler(self):
        self.output.parent.mkdir()
        self.output.write_bytes(b"MZ authored fixture, never executed")
        with mock.patch.object(crunch.sys, "platform", "win32"), mock.patch.object(crunch.shutil, "which") as which, \
                mock.patch.object(crunch.subprocess, "run") as run:
            self.assertEqual(crunch.ensure(self.output), str(self.output))
            which.assert_not_called()
            run.assert_not_called()


if __name__ == "__main__": unittest.main()
