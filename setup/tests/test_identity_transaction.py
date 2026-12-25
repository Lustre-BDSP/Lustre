"""Authored filesystem/recovery controls for export identity publication; no Unity or game input."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import identity_transaction as transaction


class Interrupted(BaseException):
    """A crash-shaped exit: recovery must not rely on ordinary exception cleanup."""


class Fixture:
    OLD, NEW, SCRIPT, SDK = "a" * 32, "c" * 32, "d" * 32, "b" * 32

    def __init__(self, base):
        self.base = Path(base)
        self.root = self.base / "export/ExportedProject/Assets"
        self.journal = self.base / "export/identity-journal"
        self.marker = self.base / "export/NORMALISED"
        self.provider = self.base / "sdk/Provider.dll.meta"
        self.context = {"namespace": "authored-test-v1", "sdk": str(self.provider)}
        self.calls = 0
        self.write(self.root / "raw/Blob.bin", bytes(range(64)) * 4)
        self.write(self.root / "raw/Blob.bin.meta", ("fileFormatVersion: 2\nguid: " + self.OLD + "\n").encode())
        self.write(self.root / "raw/Fixture.prefab", ("%YAML 1.1\n  texture: {fileID: 2800000, guid: " + self.OLD +
                   ", type: 3}\n  script: {fileID: 11500000, guid: " + self.SCRIPT + ", type: 3}\n").encode())
        self.write(self.root / "raw/Fixture.prefab.meta", b"guid: " + b"e" * 32 + b"\n")
        (self.root / "raw/Empty").mkdir()
        self.write(self.provider, ("guid: " + self.SDK + "\n").encode())
        self.before = transaction.snapshot(self.root)
        self.result = {"guid_map": {self.OLD: self.NEW},
                       "script_map": {self.SCRIPT + ":11500000": [self.SDK, "16995157"]},
                       "renames": {"raw": "Canonical"}}

    @staticmethod
    def write(path, value):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(value)

    def prepare(self, staged, fault=None):
        self.calls += 1
        # Capture the original identity before modifying any copied metadata. A recovery after publication must use this
        # persisted mapping, because the same lookup on the new metadata would instead see NEW.
        metadata = staged / "raw/Blob.bin.meta"
        old = metadata.read_text().split("guid: ", 1)[1].splitlines()[0]
        if old != self.OLD:
            raise AssertionError("builder was rerun on already rewritten input")
        transaction.atomic_bytes(metadata, metadata.read_bytes().replace(old.encode(), self.NEW.encode()))
        if fault:
            fault("builder:metadata")
        asset = staged / "raw/Fixture.prefab"
        raw = asset.read_bytes().replace(self.OLD.encode(), self.NEW.encode())
        raw = raw.replace(("fileID: 11500000, guid: " + self.SCRIPT).encode(),
                          ("fileID: 16995157, guid: " + self.SDK).encode())
        transaction.atomic_bytes(asset, raw)
        (staged / "raw").rename(staged / "Canonical")
        return self.result

    def engine(self, **kwargs):
        values = dict(root=self.root, journal=self.journal, marker=self.marker, context=self.context,
                      input_files=[self.provider])
        values.update(kwargs)
        return transaction.TreeTransaction(**values)

    def record(self):
        return json.loads((self.journal / "manifest.json").read_text())

    def assert_published(self, test):
        test.assertFalse((self.root / "raw").exists())
        test.assertTrue((self.root / "Canonical/Empty").is_dir())
        test.assertEqual((self.root / "Canonical/Blob.bin").read_bytes(), bytes(range(64)) * 4)
        test.assertIn(("guid: " + self.NEW).encode(), (self.root / "Canonical/Blob.bin.meta").read_bytes())
        yaml = (self.root / "Canonical/Fixture.prefab").read_bytes()
        test.assertNotIn(self.OLD.encode(), yaml)
        test.assertNotIn(self.SCRIPT.encode(), yaml)
        test.assertIn(("fileID: 2800000, guid: " + self.NEW).encode(), yaml)
        test.assertIn(("fileID: 16995157, guid: " + self.SDK).encode(), yaml)
        record = self.record()
        test.assertEqual(record["result"], self.result)
        test.assertEqual(record["state"], "complete")
        test.assertEqual(transaction.snapshot(self.root), record["after"])
        test.assertTrue(self.marker.is_file())
        test.assertIn(transaction.digest(self.journal / "manifest.json").encode(), self.marker.read_bytes())


CHILD = r'''
import json, os, sys
from pathlib import Path
sys.path.insert(0, sys.argv[1])
import identity_transaction as t
root,journal,marker,provider=map(Path,sys.argv[2:6]); event=sys.argv[6]
old,new,script,sdk="a"*32,"c"*32,"d"*32,"b"*32
result={"guid_map":{old:new},"script_map":{script+":11500000":[sdk,"16995157"]},"renames":{"raw":"Canonical"}}
def fault(name):
    if name==event: os._exit(77)
def prepare(stage):
    meta=stage/"raw/Blob.bin.meta"
    if old.encode() not in meta.read_bytes(): raise RuntimeError("original mapping lost")
    t.atomic_bytes(meta,meta.read_bytes().replace(old.encode(),new.encode()));fault("builder:metadata")
    path=stage/"raw/Fixture.prefab"
    data=path.read_bytes().replace(old.encode(),new.encode()).replace(("fileID: 11500000, guid: "+script).encode(),("fileID: 16995157, guid: "+sdk).encode())
    t.atomic_bytes(path,data);(stage/"raw").rename(stage/"Canonical");return result
t.TreeTransaction(root,journal,marker,{"namespace":"authored-test-v1","sdk":str(provider)},[provider],fault=fault).run(prepare)
'''


class IdentityTransactionTests(unittest.TestCase):
    def fixture(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        return Fixture(temp.name)

    def crash(self, fixture, event, keep_backup=False):
        def fault(current):
            if current == event:
                raise Interrupted(event)
        with self.assertRaises(Interrupted):
            fixture.engine(fault=fault, keep_backup=keep_backup).run(lambda path: fixture.prepare(path, fault))

    def test_independent_preparation_and_complete_identity_receipt(self):
        f = self.fixture()
        def prepare(stage):
            self.assertNotEqual((stage / "raw/Blob.bin").stat().st_ino, (f.root / "raw/Blob.bin").stat().st_ino)
            result = f.prepare(stage)
            self.assertEqual(transaction.snapshot(f.root), f.before)
            self.assertFalse(f.marker.exists())
            return result
        self.assertEqual(f.engine(keep_backup=True).run(prepare), f.result)
        f.assert_published(self)
        self.assertEqual(transaction.snapshot(f.journal / "original"), f.before)

    def test_failed_builder_keeps_all_original_bytes_and_can_restart(self):
        f = self.fixture()
        def broken(stage):
            f.prepare(stage)
            raise OSError("authored preparation error")
        with self.assertRaisesRegex(OSError, "authored preparation"):
            f.engine().run(broken)
        self.assertEqual(transaction.snapshot(f.root), f.before)
        self.assertFalse(f.marker.exists())
        self.assertEqual(f.record()["state"], "preparing")
        f.engine().run(f.prepare)
        f.assert_published(self)

    def test_fault_boundaries_recover_without_losing_original_map(self):
        events = ["manifest:preparing", "clone:complete", "builder:metadata", "build:complete", "tree:flushed",
                  "manifest:prepared", "root:saved", "tree:activated", "manifest:complete", "marker:written",
                  "cleanup:started", "cleanup:complete"]
        for event in events:
            with self.subTest(event=event):
                f = self.fixture()
                self.crash(f, event)
                prepared = f.record()["state"] in ("prepared", "complete")
                if prepared:
                    self.assertEqual(f.record()["result"], f.result)
                def no_rebuild(_stage):
                    self.fail("prepared recovery recomputed the already persisted identity map")
                f.engine().run(no_rebuild if prepared else f.prepare)
                f.assert_published(self)
                self.assertFalse((f.journal / "original").exists())

    def test_real_process_exit_releases_lock_and_recovers(self):
        for event in ("builder:metadata", "root:saved", "marker:written"):
            with self.subTest(event=event):
                f = self.fixture()
                result = subprocess.run([sys.executable, "-I", "-c", CHILD, str(LIB), str(f.root), str(f.journal),
                                         str(f.marker), str(f.provider), event], capture_output=True, text=True, timeout=10)
                self.assertEqual(result.returncode, 77, result.stderr[:1500])
                prepared = f.record()["state"] in ("prepared", "complete")
                def no_rebuild(_stage):
                    self.fail("actual crashed process recovery recomputed a persisted map")
                f.engine().run(no_rebuild if prepared else f.prepare)
                f.assert_published(self)

    def test_source_bytes_roster_and_mode_changes_refuse_before_publication(self):
        for kind in ("bytes", "add", "delete", "mode"):
            with self.subTest(kind=kind):
                f = self.fixture(); self.crash(f, "manifest:prepared")
                path = f.root / "raw/Blob.bin"
                if kind == "bytes": path.write_bytes(b"user change")
                elif kind == "add": (f.root / "new.bin").write_bytes(b"user new file")
                elif kind == "delete": path.unlink()
                else: path.chmod(0o400)
                changed = transaction.snapshot(f.root)
                with self.assertRaisesRegex(ValueError, "changed"):
                    f.engine().run(f.prepare)
                self.assertEqual(transaction.snapshot(f.root), changed)
                self.assertFalse(f.marker.exists())
                self.assertFalse((f.journal / "original").exists())

    def test_prepared_tree_and_activated_tree_tamper_are_preserved_and_refused(self):
        for phase, tree in (("manifest:prepared", "prepared"), ("tree:activated", "active")):
            with self.subTest(phase=phase):
                f = self.fixture(); self.crash(f, phase)
                target = (f.journal / "prepared") if tree == "prepared" else f.root
                (target / "Canonical/Blob.bin").write_bytes(b"unrelated edited output")
                altered = transaction.snapshot(target)
                with self.assertRaisesRegex(ValueError, "changed"):
                    f.engine().run(f.prepare)
                self.assertEqual(transaction.snapshot(target), altered)
                self.assertFalse(f.marker.exists())
                before = (f.journal / "original") if tree == "active" else f.root
                self.assertEqual(transaction.snapshot(before), f.before)

    def test_sdk_context_and_input_roster_changes_refuse_recovery(self):
        for kind in ("provider", "missing-provider", "context", "input-roster"):
            with self.subTest(kind=kind):
                f = self.fixture(); self.crash(f, "manifest:prepared")
                kwargs = {}
                if kind == "provider": f.provider.write_bytes(b"new sdk metadata")
                elif kind == "missing-provider": f.provider.unlink()
                elif kind == "context": kwargs["context"] = {"namespace": "changed"}
                else:
                    extra = f.base / "extra.sdk"; extra.write_bytes(b"x")
                    kwargs["input_files"] = [f.provider, extra]
                with self.assertRaisesRegex(ValueError, "changed"):
                    f.engine(**kwargs).run(f.prepare)
                self.assertEqual(transaction.snapshot(f.root), f.before)
                self.assertFalse(f.marker.exists())

    def test_input_change_after_flush_or_activation_leaves_the_original_export_active(self):
        for event in ("tree:flushed", "tree:activated"):
            with self.subTest(event=event):
                f = self.fixture(); original = f.provider.read_bytes()
                def change(current):
                    if current == event: f.provider.write_bytes(b"sdk metadata changed during publication")
                with self.assertRaisesRegex(ValueError, "input changed"):
                    f.engine(fault=change).run(f.prepare)
                self.assertEqual(transaction.snapshot(f.root), f.before)
                self.assertEqual(transaction.snapshot(f.journal / "prepared"), f.record()["after"])
                self.assertFalse((f.journal / "original").exists())
                self.assertEqual(f.record()["state"], "prepared")
                self.assertFalse(f.marker.exists())
                with self.assertRaisesRegex(ValueError, "input changed"):
                    f.engine().run(lambda _stage: self.fail("persisted map was rebuilt"))
                self.assertEqual(transaction.snapshot(f.root), f.before)
                f.provider.write_bytes(original)
                f.engine().run(lambda _stage: self.fail("persisted map was rebuilt"))
                f.assert_published(self)

    def test_backup_edits_after_root_move_or_before_cleanup_refuse(self):
        for phase in ("root:saved", "marker:written", "cleanup:started"):
            with self.subTest(phase=phase):
                f = self.fixture(); self.crash(f, phase)
                backup = f.journal / "original"
                (backup / "raw/Blob.bin").write_bytes(b"preserve this user edit")
                altered = transaction.snapshot(backup)
                with self.assertRaisesRegex(ValueError, "changed"):
                    f.engine().run(f.prepare)
                self.assertEqual(transaction.snapshot(backup), altered)

    def test_partial_cleanup_only_removes_known_remaining_before_images(self):
        f = self.fixture()
        original_remove = shutil.rmtree
        def partial(path, *args, **kwargs):
            if Path(path) == f.journal / "original":
                (Path(path) / "raw/Blob.bin").unlink()
                raise Interrupted("mid cleanup")
            return original_remove(path, *args, **kwargs)
        with mock.patch.object(transaction.shutil, "rmtree", side_effect=partial):
            with self.assertRaises(Interrupted): f.engine().run(f.prepare)
        self.assertTrue((f.journal / "cleanup-started").is_file())
        self.assertTrue(f.marker.is_file())
        f.engine().run(lambda _stage: self.fail("cleanup repeated preparation"))
        f.assert_published(self)
        self.assertFalse((f.journal / "original").exists())

    def test_marker_tamper_and_foreign_cleanup_receipt_are_not_overwritten(self):
        for kind in ("marker", "cleanup"):
            with self.subTest(kind=kind):
                f = self.fixture(); self.crash(f, "cleanup:started" if kind == "cleanup" else "manifest:complete")
                path = f.marker if kind == "marker" else f.journal / "cleanup-started"
                path.write_bytes(b"foreign receipt")
                with self.assertRaisesRegex(ValueError, "marker differs|foreign cleanup"):
                    f.engine().run(f.prepare)
                self.assertEqual(path.read_bytes(), b"foreign receipt")
                self.assertEqual(transaction.snapshot(f.journal / "original"), f.before)

    def test_consumed_finished_export_and_legacy_completed_setup_are_preserved(self):
        f = self.fixture(); f.engine().run(f.prepare)
        shutil.rmtree(f.root / "Canonical")
        f.provider.write_bytes(b"SDK installed after normalisation")
        consumed = transaction.snapshot(f.root)
        self.assertEqual(f.engine(context={"new": "setup phase"}).run(lambda _stage: self.fail("completed run rebuilt")), f.result)
        self.assertEqual(transaction.snapshot(f.root), consumed)
        legacy = self.fixture(); legacy.marker.write_bytes(b"old normalised receipt\n")
        self.assertEqual(legacy.engine().run(lambda _stage: self.fail("legacy setup rebuilt")), {"legacy_completed": True})
        self.assertEqual(transaction.snapshot(legacy.root), legacy.before)
        self.assertFalse(legacy.journal.exists())

    def test_foreign_or_malformed_journal_and_nested_paths_refuse(self):
        for kind in ("foreign-file", "root", "format", "state"):
            with self.subTest(kind=kind):
                f = self.fixture()
                if kind == "foreign-file":
                    f.journal.mkdir(); (f.journal / "foreign.bin").write_bytes(b"preserve")
                else:
                    self.crash(f, "manifest:prepared"); record = f.record()
                    record[{"root": "root", "format": "format", "state": "state"}[kind]] = "foreign"
                    (f.journal / "manifest.json").write_text(json.dumps(record))
                with self.assertRaisesRegex(ValueError, "foreign|unrecognised|unknown"):
                    f.engine().run(f.prepare)
                self.assertEqual(transaction.snapshot(f.root), f.before)
        f = self.fixture()
        for journal, marker in ((f.root / "journal", f.marker), (f.root.parent, f.marker),
                                (f.journal, f.root / "DONE"), (f.journal, f.journal / "DONE")):
            with self.subTest(journal=journal, marker=marker):
                with self.assertRaises(ValueError): f.engine(journal=journal, marker=marker)

    @unittest.skipUnless(hasattr(os, "symlink"), "host has no symbolic-link API")
    def test_symlinks_and_special_export_nodes_refuse(self):
        for kind in ("source-file", "source-directory", "journal", "prepared", "manifest", "marker"):
            with self.subTest(kind=kind):
                f = self.fixture(); foreign = f.base / "foreign"; foreign.mkdir()
                if kind.startswith("source"):
                    link = f.root / "alias"; target = foreign if kind == "source-directory" else f.provider
                elif kind == "journal": link, target = f.journal, foreign
                elif kind == "marker": link, target = f.marker, f.provider
                else:
                    self.crash(f, "manifest:prepared")
                    link = f.journal / ("prepared" if kind == "prepared" else "manifest.json")
                    if link.is_dir(): shutil.rmtree(link)
                    else: link.unlink()
                    target = foreign if kind == "prepared" else f.provider
                try: link.symlink_to(target, target_is_directory=target.is_dir())
                except OSError as error: self.skipTest("symbolic links unavailable: " + str(error))
                with self.assertRaisesRegex(ValueError, "symbolic|non-regular"):
                    f.engine().run(f.prepare)
                self.assertTrue(link.is_symlink())
        if hasattr(os, "mkfifo"):
            f = self.fixture(); os.mkfifo(f.root / "pipe")
            with self.assertRaisesRegex(ValueError, "non-regular"):
                f.engine().run(f.prepare)

    @unittest.skipUnless(hasattr(os, "symlink"), "host has no symbolic-link API")
    def test_symlink_ancestor_cannot_place_journal_inside_export(self):
        f = self.fixture(); alias = f.base / "alias"
        try: alias.symlink_to(f.root, target_is_directory=True)
        except OSError as error: self.skipTest("symbolic links unavailable: " + str(error))
        # Refuse before cloning even if a buggy path guard would otherwise recurse into its own journal. The mock bounds
        # that failure safely and preserves this as a small authored fixture, not an accidental recursive disk workload.
        with mock.patch.object(transaction.shutil, "copytree", side_effect=AssertionError("unsafe clone reached")):
            with self.assertRaisesRegex(ValueError, "symbolic|outside|ancestor"):
                f.engine(journal=alias / "journal").run(f.prepare)
        self.assertEqual(transaction.snapshot(f.root), f.before)

    @unittest.skipUnless(hasattr(os, "symlink"), "host has no symbolic-link API")
    def test_symlink_ancestor_cannot_place_marker_inside_export(self):
        f = self.fixture(); alias = f.base / "alias"
        try: alias.symlink_to(f.root, target_is_directory=True)
        except OSError as error: self.skipTest("symbolic links unavailable: " + str(error))
        with self.assertRaisesRegex(ValueError, "symbolic|outside|ancestor"):
            f.engine(marker=alias / "NORMALISED").run(f.prepare)
        self.assertEqual(transaction.snapshot(f.root), f.before)
        self.assertFalse(f.journal.exists())

    def test_sdk_source_roster_changes_refuse_pending_recovery(self):
        for kind in ("added", "removed", "changed", "spec", "resume-without-spec"):
            with self.subTest(kind=kind):
                f = self.fixture(); sdk = f.base / "sdk"
                source = sdk / "Runtime/Provider.cs"
                f.write(source, b"namespace Authored { public sealed class Provider {} }\n")
                f.write(Path(str(source) + ".meta"), ("guid: " + f.SDK + "\n").encode())
                specs = [(sdk, ("**/*.cs", "**/*.cs.meta"))]
                def fault(event):
                    if event == "manifest:prepared": raise Interrupted(event)
                with self.assertRaises(Interrupted):
                    f.engine(input_rosters=specs, fault=fault).run(f.prepare)
                if kind in ("added", "resume-without-spec"):
                    f.write(sdk / "Duplicate/Provider.cs", source.read_bytes())
                    f.write(sdk / "Duplicate/Provider.cs.meta", ("guid: " + "f" * 32 + "\n").encode())
                elif kind == "removed": source.unlink()
                elif kind == "changed": source.write_bytes(b"namespace Authored { public sealed class Different {} }\n")
                else: specs = [(sdk, ("**/*.cs",))]
                args = {} if kind == "resume-without-spec" else {"input_rosters": specs}
                with self.assertRaisesRegex(ValueError, "roster|input|changed"):
                    f.engine(**args).run(f.prepare)
                self.assertEqual(transaction.snapshot(f.root), f.before)
                self.assertFalse(f.marker.exists())

    def test_nonmatching_sdk_file_does_not_invalidate_selected_roster(self):
        f = self.fixture(); sdk = f.base / "sdk"
        f.write(sdk / "Provider.cs", b"public class Provider {}\n")
        specs = [(sdk, ("**/*.cs", "**/*.cs.meta"))]
        def fault(event):
            if event == "manifest:prepared": raise Interrupted(event)
        with self.assertRaises(Interrupted): f.engine(input_rosters=specs, fault=fault).run(f.prepare)
        f.write(sdk / "Notes.txt", b"unrelated SDK release notes")
        f.engine(input_rosters=specs).run(lambda _stage: self.fail("known preparation was discarded"))
        f.assert_published(self)

    def test_missing_sdk_roster_root_becoming_present_invalidates_pending_map(self):
        f = self.fixture(); missing = f.base / "later-sdk"
        specs = [(missing, ("**/*.cs.meta",))]
        def fault(event):
            if event == "manifest:prepared": raise Interrupted(event)
        with self.assertRaises(Interrupted): f.engine(input_rosters=specs, fault=fault).run(f.prepare)
        missing.mkdir()
        f.write(missing / "New.cs.meta", ("guid: " + "f" * 32 + "\n").encode())
        with self.assertRaisesRegex(ValueError, "roster|input|changed"):
            f.engine().run(f.prepare)
        self.assertEqual(transaction.snapshot(f.root), f.before)
        self.assertFalse(f.marker.exists())

    def test_rename_and_directory_sync_failures_resume_without_rebuilding(self):
        for cut in ("save-original", "activate", "sync-saved", "sync-activated"):
            with self.subTest(cut=cut):
                f = self.fixture(); replace = os.replace; sync = transaction.sync_directory; fired = False
                def replace_once(source, target):
                    nonlocal fired
                    matched = ((cut == "save-original" and Path(target) == f.journal / "original") or
                               (cut == "activate" and Path(target) == f.root))
                    if matched and not fired:
                        fired = True; raise OSError("authored rename failure")
                    return replace(source, target)
                def sync_once(path):
                    nonlocal fired
                    saved = (f.journal / "original").exists()
                    active = f.root.exists() and not (f.journal / "prepared").exists()
                    matched = Path(path) == f.root.parent and saved and ((cut == "sync-saved" and not active) or
                                                                 (cut == "sync-activated" and active))
                    if matched and not fired:
                        fired = True; raise OSError("authored directory flush failure")
                    return sync(path)
                with mock.patch.object(transaction.os, "replace", side_effect=replace_once), mock.patch.object(transaction, "sync_directory", side_effect=sync_once):
                    with self.assertRaisesRegex(OSError, "authored"):
                        f.engine().run(f.prepare)
                self.assertTrue(fired)
                self.assertEqual(f.record()["state"], "prepared")
                self.assertFalse(f.marker.exists())
                f.engine().run(lambda _stage: self.fail("persisted map was rebuilt after failed publication"))
                f.assert_published(self)

    def test_pending_manifest_payload_corruption_refuses_before_publication(self):
        for field in ("result", "before", "after", "missing-checksum", "bad-checksum", "missing-inputs"):
            with self.subTest(field=field):
                f = self.fixture(); self.crash(f, "manifest:prepared")
                staged = transaction.snapshot(f.journal / "prepared")
                record = f.record()
                if field == "result": record["result"]["guid_map"][f.OLD] = "f" * 32
                elif field == "before": record["before"]["files"]["raw/Blob.bin"]["sha256"] = "0" * 64
                elif field == "after": record["after"]["files"]["Canonical/Blob.bin"]["sha256"] = "0" * 64
                elif field == "missing-checksum": record.pop("_checksum", None)
                elif field == "bad-checksum": record["_checksum"] = "invalid checksum"
                else: del record["inputs"]
                (f.journal / "manifest.json").write_text(json.dumps(record))
                with self.assertRaisesRegex(ValueError, "checksum|corrupt|receipt"):
                    f.engine().run(lambda _stage: self.fail("corrupt receipt was rebuilt"))
                self.assertEqual(transaction.snapshot(f.root), f.before)
                self.assertEqual(transaction.snapshot(f.journal / "prepared"), staged)
                self.assertFalse((f.journal / "original").exists())
                self.assertFalse(f.marker.exists())

    def test_activated_pending_manifest_map_corruption_preserves_both_images(self):
        f = self.fixture(); self.crash(f, "tree:activated")
        active = transaction.snapshot(f.root); record = f.record()
        record["result"]["guid_map"][f.OLD] = "f" * 32
        (f.journal / "manifest.json").write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "checksum|corrupt|receipt"):
            f.engine().run(lambda _stage: self.fail("corrupt published receipt rebuilt"))
        self.assertEqual(transaction.snapshot(f.root), active)
        self.assertEqual(transaction.snapshot(f.journal / "original"), f.before)
        self.assertFalse(f.marker.exists())

    def test_manifest_formatting_changes_keep_canonical_payload_valid(self):
        f = self.fixture(); self.crash(f, "manifest:prepared")
        record = f.record()
        (f.journal / "manifest.json").write_text(json.dumps(dict(reversed(list(record.items()))), indent=5))
        f.engine().run(lambda _stage: self.fail("unchanged payload was rebuilt"))
        f.assert_published(self)

    def test_atomic_output_preserves_unrelated_next_filename_and_existing_mode(self):
        f = self.fixture(); path = f.base / "output.bin"; path.write_bytes(b"old"); path.chmod(0o600)
        mode = path.stat().st_mode & 0o777          # Windows keeps only the read-only bit, so compare with what chmod gave
        if os.name != "nt": self.assertEqual(mode, 0o600)
        neighbor = path.with_name(path.name + ".next"); neighbor.write_bytes(b"user neighbor")
        transaction.atomic_bytes(path, b"new")
        self.assertEqual(path.read_bytes(), b"new")
        self.assertEqual(neighbor.read_bytes(), b"user neighbor")
        self.assertEqual(path.stat().st_mode & 0o777, mode)

    def test_windows_flush_uses_a_writable_handle_and_keeps_read_only_mode(self):
        f = self.fixture(); path = f.base / "read-only.bin"; path.write_bytes(b"authored bytes"); path.chmod(0o444)
        self.addCleanup(path.chmod, 0o644)
        mode = path.stat().st_mode & 0o777; flushed = []
        real_nt = os.name == "nt"
        def fsync(descriptor):
            if real_nt: flushed.append(True); return
            import fcntl  # the access mode of the handle Windows' _commit would get
            flushed.append(fcntl.fcntl(descriptor, fcntl.F_GETFL) & os.O_ACCMODE == os.O_RDWR)
        # Runs the Windows branch on any platform: os.name is read at call time, and the branch uses plain os calls.
        with mock.patch.object(transaction.os, "fsync", side_effect=fsync), mock.patch.object(transaction.os, "name", "nt"):
            transaction.sync_file(str(path))
        self.assertEqual(flushed, [True])
        self.assertEqual(path.read_bytes(), b"authored bytes")
        self.assertEqual(path.stat().st_mode & 0o777, mode)

    def test_interrupted_manifest_and_marker_replacements_resume(self):
        for cut in ("preparing-manifest", "prepared-manifest", "complete-manifest", "marker"):
            with self.subTest(cut=cut):
                f = self.fixture(); replace = os.replace; fired = False
                def fail_once(source, target):
                    nonlocal fired
                    target = Path(target)
                    state = None
                    if target == f.journal / "manifest.json":
                        state = json.loads(Path(source).read_text()).get("state")
                    matched = ((cut == "preparing-manifest" and state == "preparing") or
                               (cut == "prepared-manifest" and state == "prepared") or
                               (cut == "complete-manifest" and state == "complete") or
                               (cut == "marker" and target == f.marker))
                    if matched and not fired:
                        fired = True; raise OSError("authored atomic replacement failure")
                    return replace(source, target)
                with mock.patch.object(transaction.os, "replace", side_effect=fail_once):
                    with self.assertRaisesRegex(OSError, "authored atomic"):
                        f.engine().run(f.prepare)
                self.assertTrue(fired)
                if cut in ("preparing-manifest", "prepared-manifest"): self.assertEqual(transaction.snapshot(f.root), f.before)
                else: self.assertEqual(transaction.snapshot(f.journal / "original"), f.before)
                f.engine().run(f.prepare)
                f.assert_published(self)

    def test_live_publisher_lock_refuses_second_writer(self):
        f = self.fixture(); ready = f.base / "ready"
        holder = r'''
import sys
from pathlib import Path
sys.path.insert(0,sys.argv[1]);import identity_transaction as t
with t.exclusive(Path(sys.argv[2])):
    Path(sys.argv[3]).write_text("ready");sys.stdin.read(1)
'''
        process = subprocess.Popen([sys.executable, "-I", "-c", holder, str(LIB),
                                    str(f.journal.with_name(f.journal.name + ".lock")), str(ready)],
                                   stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        try:
            deadline = time.monotonic() + 5
            while not ready.exists() and process.poll() is None and time.monotonic() < deadline: time.sleep(.01)
            self.assertTrue(ready.exists(), "lock holder did not become ready")
            with self.assertRaisesRegex(ValueError, "another identity transaction"):
                f.engine().run(f.prepare)
            self.assertEqual(transaction.snapshot(f.root), f.before)
            process.communicate("x", timeout=5)
            self.assertEqual(process.returncode, 0)
        finally:
            if process.poll() is None: process.kill(); process.communicate(timeout=5)
        f.engine().run(f.prepare)
        f.assert_published(self)


if __name__ == "__main__":
    unittest.main()
