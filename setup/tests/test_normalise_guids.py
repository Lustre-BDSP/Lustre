"""Authored CLI integration boundaries; only the game-origin provenance gate is replaced by a fixture receipt."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import shutil
import sys
from types import SimpleNamespace
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import asset_identity
import export_provenance
import identity_transaction as transaction
import script_identity
import test_script_identity as fixtures


class Crash(BaseException):
    pass


class NormaliseIntegrationTests(unittest.TestCase):
    def setUp(self):
        # Reuse only the authored filesystem fixture; no resolver or transaction behavior is mocked.
        self.fixture = fixtures.ScriptIdentityTests("runTest"); self.fixture.setUp()
        self.addCleanup(self.fixture.doCleanups)
        f = self.fixture; self.root = f.export; self.export = self.root.parent.parent
        f.write(Path(str(f.asset) + ".meta"), "guid: " + "e" * 32 + "\n")
        f.write(f.asset, f.asset.read_text() + "  self: {fileID: 100100000, guid: " + "e" * 32 + ", type: 3}\n  TrainerID: ffffff/f\n")
        self.origin = f.root / "authored-dump/origin.bin"; f.write(self.origin, "authored game-origin fixture\n")
        self.tool = f.root / "authored-tool/AssetRipper.bin"; f.write(self.tool, "authored exporter fixture\n")
        self.provenance_path = self.export / export_provenance.RECEIPT
        self.provenance = {"source": {"inputs": {str(self.origin): transaction.digest(self.origin), str(self.tool): transaction.digest(self.tool)},
                                      "tool": str(self.tool), "tool_files": [str(self.tool)],
                                      "dump": str(self.origin.parent), "dump_tree": transaction.snapshot(self.origin.parent)},
                           "output": export_provenance.output_state(self.root)}
        self.provenance_path.write_text(json.dumps(self.provenance))
        self.marker = self.export / "NORMALISED"; self.journal = self.export / "normalise-identity"
        self.config = SimpleNamespace(PROJECT=str(f.project), CFG={}, EXPORT_ASSETS=str(self.root),
                                      KEEP_BACKUPS=False, unity=lambda: str(f.editor))

    def stage(self, dry=False, fault=None, provenance=None):
        spec = importlib.util.spec_from_file_location("normalise_integration", LIB.parent / "stages/normalise_guids.py")
        stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
        args = [str(stage.__file__)] + (["--dry"] if dry else [])
        original_transaction = transaction.TreeTransaction
        with contextlib.ExitStack() as stack:
            stack.enter_context(mock.patch.object(stage, "paths", self.config))
            stack.enter_context(mock.patch.object(sys, "argv", args))
            gate = stack.enter_context(mock.patch.object(export_provenance, "validate", return_value=self.provenance))
            if provenance is not None:gate.side_effect = provenance
            if fault is not None:
                def create(*args, **kwargs):
                    return original_transaction(*args, **dict(kwargs, fault=fault))
                # The real engine runs; this merely supplies its deliberate failure-injection seam.
                stack.enter_context(mock.patch.object(transaction, "TreeTransaction", side_effect=create))
            output = stack.enter_context(contextlib.redirect_stdout(io.StringIO()))
            stage.main()
            return output.getvalue(), gate.call_count

    def test_fresh_stage_repairs_arrays_and_references_in_one_publication_without_table(self):
        before = transaction.snapshot(self.root)
        output, calls = self.stage()
        self.assertEqual(calls, 1); self.assertIn("normalised:", output)
        data = self.fixture.asset.read_bytes()
        self.assertIn(b"TrainerID: ffffffff", data); self.assertNotIn(b"ffffff/f", data)
        self.assertIn(asset_identity.stable_guid("Prefabs/Fixture.prefab").encode(), data)
        self.assertIn(b"fileID: 11500000, guid: " + b"b" * 32, data)
        self.assertTrue(self.marker.is_file())
        record = json.loads((self.journal / "manifest.json").read_text())
        self.assertEqual(record["before"], before)
        self.assertEqual(record["after"], transaction.snapshot(self.root))
        self.assertTrue(record["result"]["guid_map"])
        self.assertNotIn("before", record["result"])  # no duplicate full rosters in the trimmed receipt
        self.assertFalse((self.fixture.root / "setup-data/guid_table.tsv.gz").exists())

    def test_fresh_dry_run_does_not_create_journal_lock_or_rewrite_arrays_or_case_twins(self):
        (self.root / "SharedAssets").mkdir(); (self.root / "sharedassets").mkdir(exist_ok=True)
        self.provenance["output"] = export_provenance.output_state(self.root)
        self.provenance_path.write_text(json.dumps(self.provenance))
        before = transaction.snapshot(self.root)
        output, calls = self.stage(dry=True)
        self.assertIn("DRY RUN", output); self.assertEqual(calls, 1)
        self.assertEqual(transaction.snapshot(self.root), before)
        self.assertFalse(self.journal.exists()); self.assertFalse(self.marker.exists())
        self.assertFalse(self.journal.with_name(self.journal.name + ".lock").exists())

    def test_prepared_recovery_happens_before_script_resolution_with_original_root_absent(self):
        def crash(event):
            if event == "root:saved":raise Crash()
        with self.assertRaises(Crash):self.stage(fault=crash)
        self.assertFalse(self.root.exists()); self.assertFalse(self.marker.exists())
        old_map = json.loads((self.journal / "manifest.json").read_text())["result"]["guid_map"]
        output, calls = self.stage()
        self.assertEqual(calls, 0); self.assertIn("normalised:", output)
        self.assertEqual(json.loads((self.journal / "manifest.json").read_text())["result"]["guid_map"], old_map)
        self.assertIn(b"b" * 32, self.fixture.asset.read_bytes())
        self.assertTrue(self.marker.is_file())

    def test_pending_dry_run_validates_dependencies_but_does_not_recover_root_or_write_marker(self):
        def crash(event):
            if event == "root:saved":raise Crash()
        with self.assertRaises(Crash):self.stage(fault=crash)
        before = transaction.snapshot(self.journal)
        output, calls = self.stage(dry=True)
        self.assertEqual(calls, 0); self.assertIn("did not recover or write", output)
        self.assertEqual(transaction.snapshot(self.journal), before)
        self.assertFalse(self.root.exists()); self.assertFalse(self.marker.exists())
        # A changed recorded provider makes the same pending dry run refuse, still without touching anything.
        meta = Path(str(self.fixture.target) + ".meta"); meta.write_bytes(meta.read_bytes().replace(b"b" * 32, b"c" * 32))
        with self.assertRaisesRegex(SystemExit, "input changed"):
            self.stage(dry=True)
        self.assertEqual(transaction.snapshot(self.journal), before)
        self.assertFalse(self.root.exists()); self.assertFalse(self.marker.exists())

    def test_changed_used_sdk_metadata_refuses_pending_recovery_then_accepts_original_bytes(self):
        def crash(event):
            if event == "root:saved":raise Crash()
        with self.assertRaises(Crash):self.stage(fault=crash)
        before = transaction.snapshot(self.journal / "original")
        meta = Path(str(self.fixture.target) + ".meta"); original = meta.read_bytes()
        meta.write_bytes(original.replace(b"b" * 32, b"c" * 32))
        with self.assertRaisesRegex(SystemExit, "input changed"):
            self.stage()
        self.assertEqual(transaction.snapshot(self.journal / "original"), before)
        self.assertFalse(self.marker.exists()); self.assertFalse(self.root.exists())
        meta.write_bytes(original); self.stage(); self.assertTrue(self.marker.is_file())

    def test_sdk_addition_after_resolution_is_rejected_before_source_publication(self):
        before = transaction.snapshot(self.root); added = self.fixture.package / "Runtime/Added/Toy.cs"
        def add_provider(event):
            if event == "clone:complete":self.fixture.cs(added, "UnityEngine.UI", "c")
        with self.assertRaisesRegex(SystemExit, "roster changed"):
            self.stage(fault=add_provider)
        self.assertEqual(transaction.snapshot(self.root), before); self.assertFalse(self.marker.exists())
        added.unlink(); Path(str(added) + ".meta").unlink()
        # The empty Added directory is not a metadata candidate; removing the source restores the exact input roster.
        self.stage(); self.assertTrue(self.marker.is_file())

    def test_added_exporter_native_companion_blocks_pending_recovery_without_raw_root(self):
        def crash(event):
            if event == "root:saved":raise Crash()
        with self.assertRaises(Crash):self.stage(fault=crash)
        before = transaction.snapshot(self.journal / "original")
        companion = self.tool.parent / "native/decoder.so"
        self.fixture.write(companion, "authored late native exporter companion\n")
        with self.assertRaisesRegex(SystemExit, "tool assembly/configuration roster changed"):
            self.stage()
        self.assertFalse(self.root.exists()); self.assertFalse(self.marker.exists())
        self.assertEqual(transaction.snapshot(self.journal / "original"), before)
        companion.unlink(); self.stage(); self.assertTrue(self.marker.is_file())

    def test_unlisted_dump_bytes_and_membership_remain_bound_during_pending_recovery(self):
        path = self.origin.parent / "nested/base-bundle.arbitrary"
        self.fixture.write(path, "unlisted original dump bytes\n")
        self.provenance["source"]["dump_tree"] = transaction.snapshot(self.origin.parent)
        self.provenance_path.write_text(json.dumps(self.provenance))
        self.assertNotIn(str(path), self.provenance["source"]["inputs"])
        def crash(event):
            if event == "root:saved":raise Crash()
        with self.assertRaises(Crash):self.stage(fault=crash)
        before = transaction.snapshot(self.journal / "original")
        extra = path.parent / "added.unknown"
        for operation in ("content", "addition", "deletion"):
            with self.subTest(operation=operation):
                if operation == "content":path.write_text("changed unlisted dump bytes\n")
                elif operation == "addition":extra.write_text("late added dump bytes\n")
                else:path.unlink()
                with self.assertRaisesRegex(SystemExit, "dump input tree"):
                    self.stage()
                self.assertFalse(self.root.exists()); self.assertFalse(self.marker.exists())
                self.assertEqual(transaction.snapshot(self.journal / "original"), before)
                path.write_text("unlisted original dump bytes\n"); extra.unlink(missing_ok=True)
        self.stage(); self.assertTrue(self.marker.is_file())

    def test_completed_receipt_skips_consumed_export_and_missing_sdks(self):
        self.stage(); saved = self.marker.read_bytes()
        shutil.rmtree(self.root / "Prefabs"); shutil.rmtree(self.fixture.package)
        shutil.rmtree(self.tool.parent); self.origin.unlink()
        self.config.unity = lambda: (_ for _ in ()).throw(AssertionError("completed run must not query Unity"))
        output, calls = self.stage()
        self.assertEqual(calls, 0); self.assertIn("completed identities kept", output)
        self.assertEqual(self.marker.read_bytes(), saved)

    def test_legacy_marker_preserves_existing_setup_without_any_new_metadata_or_sdk_requirement(self):
        self.marker.write_text("legacy completed setup\n"); before = transaction.snapshot(self.root)
        self.config.unity = lambda: (_ for _ in ()).throw(AssertionError("legacy skip must not query Unity"))
        output, calls = self.stage()
        self.assertEqual(calls, 0); self.assertIn("existing identities kept", output)
        self.assertEqual(transaction.snapshot(self.root), before); self.assertFalse(self.journal.exists())

    def test_unused_absent_sdks_and_invalid_unused_package_lock_do_not_block_game_only_references(self):
        shutil.rmtree(self.fixture.package)
        self.fixture.lock.write_text("unused SDK lock intentionally not parsed\n")
        replacement = self.root / "Scripts/Assembly-CSharp/Toy.cs"
        replacement.parent.mkdir(parents=True)
        shutil.move(str(self.fixture.source), replacement)
        shutil.move(str(self.fixture.source) + ".meta", str(replacement) + ".meta")
        self.provenance["output"] = export_provenance.output_state(self.root)
        self.provenance_path.write_text(json.dumps(self.provenance))
        output, _calls = self.stage()
        self.assertIn("0 used external script identities", output)
        self.assertIn(b"guid: " + b"a" * 32, self.fixture.asset.read_bytes())

    def test_raw_change_between_provenance_and_transaction_snapshot_cannot_publish(self):
        def changed(*_args, **_kwargs):
            self.fixture.asset.write_bytes(self.fixture.asset.read_bytes() + b"  late_change: 1\n")
            return self.provenance
        with self.assertRaisesRegex(SystemExit, "raw export changed after provenance"):
            self.stage(provenance=changed)
        self.assertFalse(self.marker.exists()); self.assertFalse((self.journal / "original").exists())
        self.assertIn(b"TrainerID: ffffff/f", self.fixture.asset.read_bytes())
        self.assertIn(b"late_change: 1", self.fixture.asset.read_bytes())

    def test_dump_change_between_provenance_and_fingerprint_cannot_become_new_expected_input(self):
        before = transaction.snapshot(self.root)
        def changed(*_args, **_kwargs):
            self.origin.write_text("late changed authored origin\n")
            return self.provenance
        with self.assertRaisesRegex(SystemExit, "producer input changed after provenance"):
            self.stage(provenance=changed)
        self.assertEqual(transaction.snapshot(self.root), before)
        self.assertFalse(self.journal.exists()); self.assertFalse(self.marker.exists())

    def test_changed_receipt_after_validation_cannot_become_expected_for_preparing_recovery(self):
        before = transaction.snapshot(self.root)
        def changed(*_args, **_kwargs):
            replacement = json.loads(json.dumps(self.provenance))
            replacement["output"]["sha256"] = "0" * 64
            self.provenance_path.write_text(json.dumps(replacement))
            return self.provenance
        with self.assertRaisesRegex(SystemExit, "receipt changed after provenance"):
            self.stage(provenance=changed)
        self.assertEqual(transaction.snapshot(self.root), before)
        self.assertFalse(self.journal.exists()); self.assertFalse(self.marker.exists())

    def test_failed_game_origin_gate_leaves_original_and_no_transaction(self):
        before = transaction.snapshot(self.root)
        with self.assertRaisesRegex(SystemExit, "wrong game-origin fixture"):
            self.stage(provenance=ValueError("wrong game-origin fixture"))
        self.assertEqual(transaction.snapshot(self.root), before)
        self.assertFalse(self.journal.exists()); self.assertFalse(self.marker.exists())


if __name__ == "__main__":
    unittest.main()
