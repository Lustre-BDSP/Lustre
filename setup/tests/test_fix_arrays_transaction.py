"""Authored array-repair, raw-export deferral and real identity-transaction controls."""
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
STAGE = LIB.parent / "stages/fix_arrays.py"
sys.path.insert(0, str(LIB))
import asset_identity
import identity_transaction as transaction


def load_stage():
    spec = importlib.util.spec_from_file_location("authored_fix_arrays_transaction", STAGE)
    module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
    return module


class FixArraysTransactionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.raw = self.base / "export/ExportedProject/Assets"
        self.merged = self.base / "project/Assets"
        self.work = self.base / "work"
        self.raw.mkdir(parents=True); self.merged.mkdir(parents=True); self.work.mkdir()
        self.stage = load_stage()

    @staticmethod
    def write(path, data):
        path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(data)

    def process(self, root=None, dry=False):
        with contextlib.redirect_stdout(io.StringIO()):
            return self.stage.process(self.raw if root is None else root, dry=dry)

    def cli(self, arguments, state=None):
        if state is not None: self.write(self.work / "state.json", json.dumps(state).encode())
        paths = SimpleNamespace(ASSETS=str(self.merged), EXPORT_ASSETS=str(self.raw),
                                work=lambda *parts: str(self.work.joinpath(*parts)))
        output = io.StringIO()
        with mock.patch.object(self.stage, "paths", paths), mock.patch.object(sys, "argv", [str(STAGE), *arguments]), contextlib.redirect_stdout(output):
            self.stage.main()
        return output.getvalue()

    def test_all_negative_nibble_glyphs_repair_4_2_and_8_byte_arrays(self):
        for width in (4, 2, 8):
            with self.subTest(width=width):
                raw_lines, expected_lines = [], []
                for number, (damaged, wanted) in enumerate(zip("()*+,-./", "89abcdef")):
                    prefix = "f" * (width * 2 - 2)
                    raw = prefix + damaged + "f"
                    fixed = prefix + wanted + "f"
                    self.assertLess(int.from_bytes(bytes.fromhex(fixed), "little", signed=True), 0)
                    raw_lines.append(("  Values%d: %s\r\n" % (number, raw)).encode())
                    expected_lines.append(("  Values%d: %s\r\n" % (number, fixed)).encode())
                file = self.raw / ("Data/width%d.asset" % width)
                original = b"%YAML 1.1\r\n" + b"".join(raw_lines)
                expected = b"%YAML 1.1\r\n" + b"".join(expected_lines)
                self.write(file, original)
                report = self.process()
                self.assertEqual(file.read_bytes(), expected)
                self.assertEqual(report["values"], 8)
                file.unlink()

    def test_repair_multiple_elements_list_field_and_preserve_ordinary_numbers(self):
        file = self.raw / "Data/Toy.asset"
        original = (b"%YAML 1.1\n  - TrainerID: ffffff/f00000000ffffff/f\n"
                    b"  m_InnerSpotAngle: 21.80208\n  ScalarLookalike: 123456.7\n"
                    b"  NegativeScalar: -1.0\n  Exponent: 1.2345e-6\n  AlreadyHex: 0a000000ffffffff\n")
        self.write(file, original)
        report = self.process()
        self.assertEqual(file.read_bytes(), original.replace(b"ffffff/f", b"ffffffff"))
        self.assertEqual(report["by_field"], {"TrainerID": 1})
        self.assertEqual(report["values"], 1)

    def test_decimal_lookalike_uses_later_same_field_hex_evidence_only(self):
        ambiguous = self.raw / "Data/Ambiguous.asset"
        evidence = self.raw / "Data/ZLaterEvidence.asset"
        original = b"%YAML 1.1\n  Numbers: 058989.6\n  ScalarLookalike: 123456.7\n  m_InnerSpotAngle: 21.80208\n"
        self.write(ambiguous, original)
        self.write(evidence, b"%YAML 1.1\n  Numbers: 0a000000ffffffff\n")
        walk = os.walk
        def ordered(root):
            for current, names, files in walk(root):
                yield current, sorted(names), sorted(files)
        with mock.patch.object(self.stage.os, "walk", side_effect=ordered): report = self.process()
        self.assertEqual(ambiguous.read_bytes(), original.replace(b"058989.6", b"058989e6"))
        self.assertEqual(report["values"], 1)
        self.assertEqual(report["by_field"], {"Numbers": 1})
        self.assertEqual(evidence.read_bytes(), b"%YAML 1.1\n  Numbers: 0a000000ffffffff\n")

    def test_decimal_lookalike_without_hex_field_evidence_is_preserved(self):
        path = self.raw / "Data/Numeric.asset"
        original = b"%YAML 1.1\n  ScalarLookalike: 058989.6\n  OtherNumber: 722275.5\n"
        self.write(path, original)
        report = self.process()
        self.assertEqual(path.read_bytes(), original)
        self.assertEqual(report["values"], 0)

    def test_unambiguous_repair_is_hex_evidence_for_the_same_field_only(self):
        ambiguous = self.raw / "Data/Ambiguous.asset"
        original = b"%YAML 1.1\n  TrainerID: 058989.6\n  OtherNumber: 722275.5\n"
        self.write(ambiguous, original)
        # The only TrainerID hex array is itself damaged; once repaired it is a plain hex array like any other.
        self.write(self.raw / "Data/Repaired.asset", b"%YAML 1.1\n  TrainerID: ffffff/f\n  Words: ffffff/f\n")
        report = self.process()
        self.assertEqual(ambiguous.read_bytes(), original.replace(b"058989.6", b"058989e6"))
        self.assertEqual(report["by_field"], {"TrainerID": 2, "Words": 1})

    def test_code_plugin_metadata_and_non_yaml_inputs_are_skipped(self):
        content = b"%YAML 1.1\n  TrainerID: ffffff/f\n"
        skipped = [self.raw / directory / "Nested/Toy.asset" for directory in ("Scripts", "Plugins", "Editor", "Wwise")]
        skipped += [self.raw / "Data/Toy.asset.meta", self.raw / "Data/Blob.bin", self.raw / "Data/NoHeader.asset"]
        for path in skipped: self.write(path, content if path.suffix != ".bin" and path.name != "NoHeader.asset" else b"Binary: ffffff/f\n")
        target = self.raw / "Data/Toy.asset"; self.write(target, content)
        documents = [self.raw / "Data/Document.asset", self.raw / "Data/BomDocument.asset"]
        self.write(documents[0], b"--- !u!114 &1\n  TrainerID: ffffff/f\n")
        self.write(documents[1], b"\xef\xbb\xbf--- !u!114 &1\n  TrainerID: ffffff/f\n")
        before = {str(path): path.read_bytes() for path in skipped}
        report = self.process()
        self.assertEqual(target.read_bytes(), content.replace(b"ffffff/f", b"ffffffff"))
        for document in documents:
            self.assertNotIn(b"ffffff/f", document.read_bytes())
        self.assertEqual(report["yaml_files"], 3)
        # The repairable .asset with no YAML header stays unchanged: the header test, not the extension, decides.
        self.assertEqual({str(path): path.read_bytes() for path in skipped}, before)

    def test_dry_run_is_byte_identical_and_repair_is_idempotent(self):
        self.write(self.raw / "Data/Toy.asset", b"%YAML 1.1\n  Words: ffffff/f\n")
        self.write(self.raw / "Data/Ambiguous.asset", b"%YAML 1.1\n  Numbers: 722275.5\n")
        self.write(self.raw / "Data/Evidence.asset", b"%YAML 1.1\n  Numbers: 0a000000\n")
        before = transaction.snapshot(self.raw)
        dry = self.process(dry=True)
        self.assertEqual(transaction.snapshot(self.raw), before)
        self.assertEqual(dry["values"], 2)
        changed = self.process()
        self.assertEqual(changed["values"], 2)
        after = transaction.snapshot(self.raw)
        repeated = self.process()
        self.assertEqual(repeated["values"], 0)
        self.assertEqual(repeated["files"], 0)
        self.assertEqual(transaction.snapshot(self.raw), after)

    def test_dry_run_counts_a_file_both_passes_repair_as_the_apply_does(self):
        # The first pass's repair is the second pass's evidence; the dry run must not count it twice
        self.write(self.raw / "Data/Both.asset",
                   b"%YAML 1.1\n--- !u!114 &1\n  TrainerID: ffffff/f\n--- !u!114 &2\n  TrainerID: 058989.6\n")
        dry = self.process(dry=True)
        applied = self.process()
        self.assertEqual((dry["values"], dry["files"], dry["by_field"]), (2, 1, {"TrainerID": 2}))
        self.assertEqual((applied["values"], applied["files"], applied["by_field"]), (2, 1, {"TrainerID": 2}))
        self.assertEqual((self.raw / "Data/Both.asset").read_bytes(),
                         b"%YAML 1.1\n--- !u!114 &1\n  TrainerID: ffffffff\n--- !u!114 &2\n  TrainerID: 058989e6\n")

    def test_receipt_bearing_raw_cli_defers_without_mutation_but_dry_can_inspect(self):
        file = self.raw / "Data/Toy.asset"; self.write(file, b"%YAML 1.1\n  Words: ffffff/f\n")
        self.write(self.raw.parent.parent / "EXPORT_PROVENANCE.json", b"{}\n")
        before = transaction.snapshot(self.raw)
        text = self.cli(["--root", str(self.raw)])
        self.assertIn("atomically", text)
        self.assertEqual(transaction.snapshot(self.raw), before)
        text = self.cli(["--root", str(self.raw), "--dry"])
        self.assertIn("would repair", text)
        self.assertEqual(transaction.snapshot(self.raw), before)

    def test_standalone_legacy_and_default_merged_cli_routes_remain_available(self):
        content = b"%YAML 1.1\n  Words: ffffff/f\n"
        standalone = self.raw / "Data/Legacy.asset"; self.write(standalone, content)
        self.cli(["--root", str(self.raw)])
        self.assertEqual(standalone.read_bytes(), content.replace(b"ffffff/f", b"ffffffff"))
        # The raw export remains available but contains a receipt. The explicit merge state must route the default command
        # to project Assets rather than defer on, or rewrite, that old export.
        self.write(self.raw.parent.parent / "EXPORT_PROVENANCE.json", b"{}\n")
        self.write(self.raw / "Data/StillRaw.asset", content)
        merged = self.merged / "Data/Merged.asset"; self.write(merged, content)
        raw_before = transaction.snapshot(self.raw)
        self.cli([], state={"merge": {"done": True}})
        self.assertEqual(merged.read_bytes(), content.replace(b"ffffff/f", b"ffffffff"))
        self.assertEqual(transaction.snapshot(self.raw), raw_before)

    def test_default_raw_cli_defers_when_merge_is_not_finished(self):
        file = self.raw / "Data/Toy.asset"; content = b"%YAML 1.1\n  Words: ffffff/f\n"; self.write(file, content)
        receipt = self.raw.parent.parent / "EXPORT_PROVENANCE.json"; self.write(receipt, b"{}\n")
        merged = self.merged / "Data/Merged.asset"; self.write(merged, content)
        raw_before, merged_before = transaction.snapshot(self.raw), transaction.snapshot(self.merged)
        text = self.cli([], state={"merge": {"done": False}})
        self.assertIn("atomically", text)
        self.assertEqual(file.read_bytes(), content)
        self.assertEqual(receipt.read_bytes(), b"{}\n")
        self.assertEqual(transaction.snapshot(self.raw), raw_before)
        self.assertEqual(transaction.snapshot(self.merged), merged_before)

    def test_real_process_crash_recovers_array_repair_and_identity_map_together(self):
        old = "a" * 32
        file = self.raw / "Data/Choice.asset"
        raw = ("%YAML 1.1\n  Words: ffffff/f\n  texture: {fileID: 2800000, guid: " + old + ", type: 3}\n").encode()
        self.write(file, raw)
        self.write(Path(str(file) + ".meta"), b"guid: " + b"e" * 32 + b"\n")
        binary = self.raw / "Data/Texture.bin"; self.write(binary, b"authored texture bytes")
        self.write(Path(str(binary) + ".meta"), ("guid: " + old + "\n").encode())
        before = transaction.snapshot(self.raw)
        journal, marker = self.base / "export/identity-journal", self.base / "export/NORMALISED"
        child = r'''
import importlib.util,os,sys
from pathlib import Path
sys.path.insert(0,sys.argv[1]);import asset_identity,identity_transaction
spec=importlib.util.spec_from_file_location("child_fix_arrays",sys.argv[2]);fix=importlib.util.module_from_spec(spec);spec.loader.exec_module(fix)
def prepare(stage):
    arrays=fix.process(stage)
    identities=asset_identity.plan(stage)
    asset_identity.apply(stage,identities)
    return {"arrays":arrays,"identity":identities}
def fault(event):
    if event=="root:saved":os._exit(78)
identity_transaction.TreeTransaction(Path(sys.argv[3]),Path(sys.argv[4]),Path(sys.argv[5]),{"authored":"array-identity"},fault=fault).run(prepare)
'''
        result = subprocess.run([sys.executable, "-I", "-c", child, str(LIB), str(STAGE), str(self.raw), str(journal), str(marker)],
                                capture_output=True, text=True, timeout=10)
        self.assertEqual(result.returncode, 78, result.stderr[:2000])
        self.assertFalse(self.raw.exists())
        self.assertEqual(transaction.snapshot(journal / "original"), before)
        record = json.loads((journal / "manifest.json").read_text())
        self.assertEqual(record["state"], "prepared")
        mapping = {row["before"]: row["after"] for row in record["result"]["identity"]["guid_map"]}
        self.assertIn(old, mapping)
        self.assertNotEqual(mapping[old], old)
        self.assertEqual(record["result"]["arrays"]["values"], 1)
        engine = transaction.TreeTransaction(self.raw, journal, marker, {"authored": "array-identity"})
        recovered = engine.run(lambda _stage: self.fail("recovery rebuilt after raw metadata was displaced"))
        self.assertEqual(recovered["identity"]["guid_map"], record["result"]["identity"]["guid_map"])
        self.assertEqual(file.read_bytes(), raw.replace(b"ffffff/f", b"ffffffff").replace(old.encode(), mapping[old].encode()))
        self.assertIn(mapping[old].encode(), Path(str(binary) + ".meta").read_bytes())
        self.assertEqual(binary.read_bytes(), b"authored texture bytes")
        self.assertTrue(marker.is_file())
        self.assertFalse((journal / "original").exists())
        self.assertEqual(transaction.snapshot(self.raw), json.loads((journal / "manifest.json").read_text())["after"])


if __name__ == "__main__":
    unittest.main()
