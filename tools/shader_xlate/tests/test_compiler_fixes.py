"""The owned compiler fixes are selected into the shipping sources and the test fixtures are not; no SDK needed."""
import importlib.util
from pathlib import Path
import shutil
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1]


def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(value)
    return value


prepare = module("generic_compiler_prepare", TOOL / "prepare.py")
regressions = module("generic_compiler_regressions", TOOL / "tests/run_compiler_regressions.py")


class GenericCompilerPackageTests(unittest.TestCase):
    def test_real_preparation_selects_owned_helper_without_test_sources(self):
        before = prepare.source_package_hashes(TOOL)
        with tempfile.TemporaryDirectory() as name:
            work = Path(name) / "prepared"
            record = prepare.prepare(work, TOOL)
            regressions.assert_shipping_sources(work, record["InputHashes"])
            target = "source/Ryujinx.Graphics.Shader/Translation/RawCallSummaries.cs"
            self.assertIn(target, record["InputHashes"])
            self.assertEqual((work / target).read_bytes(), (TOOL / "owned/RawCallSummaries.cs").read_bytes())
            self.assertEqual(prepare.verify_work(work, TOOL), record)
            self.assertFalse(any("CpuTests" in path for path in record["InputHashes"]))
            self.assertEqual(before, prepare.source_package_hashes(TOOL))

    def test_changed_owned_helper_refuses_before_preparation_output(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            copy = root / "package"
            shutil.copytree(TOOL, copy, ignore=shutil.ignore_patterns("__pycache__", "*.pyc"))
            helper = copy / "owned/RawCallSummaries.cs"
            helper.write_bytes(helper.read_bytes() + b"\n// changed owned input\n")
            work = root / "must-not-exist"
            with self.assertRaisesRegex(ValueError, "hash mismatch"):
                prepare.prepare(work, copy)
            self.assertFalse(work.exists())

    def test_test_or_research_source_in_shipping_sources_refuses(self):
        with tempfile.TemporaryDirectory() as name:
            work = Path(name)
            source = work / "source/Unexpected.cs"
            source.parent.mkdir()
            for token in ("AstSnapshotCpuTests", "DeclaredC2PhiRetry", "CpuMemoryObserver"):
                source.write_text("class " + token + " {}\n")
                hashes = {"source/Unexpected.cs": regressions.sha(source)}
                with self.assertRaisesRegex(ValueError, "test/research source in the shipping sources"):
                    regressions.assert_shipping_sources(work, hashes)


if __name__ == "__main__":
    unittest.main()
