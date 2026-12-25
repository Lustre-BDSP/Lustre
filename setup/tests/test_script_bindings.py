"""Authored asset-reference fixtures: transactional migration, interruption recovery and user-edit preservation."""
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import subprocess
import sys
import unittest
from unittest.mock import patch

PROJECT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("script_bindings", PROJECT / "setup/lib/script_bindings.py")
bindings = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bindings)
SOURCE, PLUGIN, OTHER = "1" * 32, "2" * 32, "3" * 32


class ScriptReferenceTests(unittest.TestCase):
    """A stage that writes assets after editor_mode (atlas_index) names the DLL's MonoScript, never the switched-off source."""
    def test_the_source_without_editor_mode_and_the_dll_script_with_it(self):
        with tempfile.TemporaryDirectory() as t:
            project, source = Path(t), "58380710c37a4e259757d0c622ad5b69"
            self.assertEqual(bindings.script_reference(project, "PcPlatform.PcSpriteAtlasIndex", source), (11500000, source))
            work = project / "SetupWork/generated-editor/w"
            work.mkdir(parents=True)
            (work.parent / "active.json").write_text(json.dumps({"Workflow": str(work)}))
            rows = [{"Assembly": "Assembly-CSharp", "Type": "PcPlatform.PcSpriteAtlasIndex", "Guid": "0b7efa9976635e719f3938d043e613b1",
                     "FileId": 1304899117}]
            (work / "catalog.json").write_text(json.dumps({"Scripts": rows, "Errors": []}))
            self.assertEqual(bindings.script_reference(project, "PcPlatform.PcSpriteAtlasIndex", source),
                             (1304899117, "0b7efa9976635e719f3938d043e613b1"))
            with self.assertRaises(ValueError):
                bindings.script_reference(project, "PcPlatform.Missing", source)
            (work.parent / "active.json").write_text(json.dumps({"Workflow": str(work), "Pending": True}))
            with self.assertRaisesRegex(ValueError, "did not finish"):          # an apply that stopped half-way
                bindings.script_reference(project, "PcPlatform.PcSpriteAtlasIndex", source)

    def test_a_finished_dll_update_names_its_own_catalog_and_an_unfinished_one_refuses(self):
        with tempfile.TemporaryDirectory() as t:
            project, source = Path(t), "58380710c37a4e259757d0c622ad5b69"
            work, update = project / "SetupWork/generated-editor/w", project / "SetupWork/generated-editor/update_1"
            for folder, guid, file_id in ((work, "a" * 32, 11), (update, "b" * 32, 22)):
                folder.mkdir(parents=True)
                (folder / "catalog.json").write_text(json.dumps({"Errors": [], "Scripts": [
                    {"Type": "PcPlatform.PcSpriteAtlasIndex", "Guid": guid, "FileId": file_id}]}))
            active = work.parent / "active.json"
            active.write_text(json.dumps({"Workflow": str(work), "Update": str(update)}))
            self.assertEqual(bindings.script_reference(project, "PcPlatform.PcSpriteAtlasIndex", source), (22, "b" * 32))
            active.write_text(json.dumps({"Workflow": str(work), "Update": str(update), "Updating": str(update) + "x"}))
            with self.assertRaisesRegex(ValueError, "update did not finish"):
                bindings.script_reference(project, "PcPlatform.PcSpriteAtlasIndex", source)


class ScriptBindingTests(unittest.TestCase):
    def setUp(self):
        scratch = PROJECT / "SetupWork/script-binding-tests"
        scratch.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.project = self.root / "project"
        (self.project / "Assets").mkdir(parents=True)
        self.paths = ["Assets/authored.prefab", "Assets/authored.asset"]
        self.originals = {}
        for i, relative in enumerate(self.paths):
            raw = ("m_Script: {fileID: 11500000, guid: " + SOURCE + ", type: 3}\nvalue: " + str(73 + i)
                   + "\nother: {fileID: 11500000, guid: " + OTHER + ", type: 3}\n").encode()
            (self.project / relative).write_bytes(raw)
            self.originals[relative] = raw
        self.sources = [{"Guid": SOURCE, "Targets": ["LustreFixture.AuthoredBehaviour"]}]
        self.catalog = [{"Type": "LustreFixture.AuthoredBehaviour", "Guid": PLUGIN, "FileId": 220074216}]
        self.backup = self.project / "SetupWork/binding-backup"

    def plan(self):
        return bindings.plan(self.project, self.sources, self.catalog, self.paths)

    def assert_originals(self):
        for relative, raw in self.originals.items():
            self.assertEqual((self.project / relative).read_bytes(), raw)

    def test_plan_is_read_only_and_preserves_unrelated_values(self):
        record = self.plan()
        self.assertEqual(record["References"], 2)
        self.assertEqual(record["Missing"], [])
        self.assert_originals()
        bindings.apply(record, self.project, self.backup)
        for relative, raw in self.originals.items():
            want = raw.replace(("11500000, guid: " + SOURCE).encode(), ("220074216, guid: " + PLUGIN).encode())
            self.assertEqual((self.project / relative).read_bytes(), want)
        bindings.rollback(self.backup, self.project)
        bindings.rollback(self.backup, self.project)  # Recovery is repeatable.
        self.assert_originals()

    def test_apply_and_rollback_preserve_hardlinked_inputs_and_modes(self):
        path = self.project / self.paths[0]
        path.chmod(0o640)
        outside = self.root / "linked-input"
        os.link(path, outside)
        bindings.apply(self.plan(), self.project, self.backup)
        self.assertEqual(outside.read_bytes(), self.originals[self.paths[0]])
        if os.name == "posix":                  # (Windows keeps only the read-only flag of a mode)
            self.assertEqual(path.stat().st_mode & 0o777, 0o640)
        bindings.rollback(self.backup, self.project)
        if os.name == "posix":
            self.assertEqual(path.stat().st_mode & 0o777, 0o640)
        self.assert_originals()

    def test_stale_late_file_refuses_before_any_backup_or_asset_write(self):
        record = self.plan()
        changed = self.project / self.paths[-1]
        changed.write_bytes(changed.read_bytes() + b"user edit\n")
        with self.assertRaisesRegex(ValueError, "changed since planning"):
            bindings.apply(record, self.project, self.backup)
        self.assertFalse(self.backup.exists())
        self.assertEqual((self.project / self.paths[0]).read_bytes(), self.originals[self.paths[0]])

    def test_unresolved_or_ambiguous_identity_refuses_apply(self):
        for catalog in ([], self.catalog + [{**self.catalog[0], "FileId": -999}]):
            record = bindings.plan(self.project, self.sources, catalog, self.paths)
            self.assertEqual(len(record["Missing"]), 2)
            with self.assertRaisesRegex(ValueError, "Incomplete"):
                bindings.apply(record, self.project, self.backup)
        self.assert_originals()
        self.assertFalse(self.backup.exists())

    def test_invalid_inputs_and_duplicate_source_guids_refuse(self):
        for rows in (self.sources * 2, [{"Guid": "bad", "Targets": []}], [{"Guid": SOURCE, "Targets": "type"}]):
            with self.assertRaises(ValueError):
                bindings.plan(self.project, rows, self.catalog, self.paths)
        for relative in ("../outside", "/absolute", "Assets/../../outside", "Assets\\evil", "Assets/C:bad",
                         "Assets/./authored.asset", "Assets//authored.asset", None):
            with self.assertRaises(ValueError):
                bindings.asset_path(self.project, relative)

    def test_a_symlinked_asset_folder_refuses(self):
        try:
            (self.project / "Assets/alias").symlink_to(self.project / "Assets", target_is_directory=True)
        except (OSError, NotImplementedError) as error:     # (Windows without the symlink privilege)
            self.skipTest("cannot create a symlink here: " + str(error))
        with self.assertRaisesRegex(ValueError, "symlink"):
            bindings.asset_path(self.project, "Assets/alias/authored.asset")

    def test_backup_location_and_existing_backup_refuse(self):
        record = self.plan()
        for backup in (self.project / "Assets/backup", self.project, self.root):
            with self.assertRaises((ValueError, FileExistsError)):
                bindings.apply(record, self.project, backup)
        self.backup.mkdir(parents=True)
        with self.assertRaises(FileExistsError):
            bindings.apply(record, self.project, self.backup)
        self.assert_originals()

    def test_rollback_refuses_later_user_edits_before_any_restore(self):
        bindings.apply(self.plan(), self.project, self.backup)
        changed = self.project / self.paths[-1]
        changed.write_bytes(changed.read_bytes() + b"later user edit\n")
        current = {p: (self.project / p).read_bytes() for p in self.paths}
        with self.assertRaisesRegex(ValueError, "preserving user"):
            bindings.rollback(self.backup, self.project)
        self.assertEqual({p: (self.project / p).read_bytes() for p in self.paths}, current)

    def test_backup_integrity_and_project_identity_checked_before_restore(self):
        bindings.apply(self.plan(), self.project, self.backup)
        with self.assertRaisesRegex(ValueError, "different project"):
            bindings.rollback(self.backup, self.root)
        (self.backup / self.paths[-1]).write_bytes(b"corrupt")
        with self.assertRaisesRegex(ValueError, "Backup changed"):
            bindings.rollback(self.backup, self.project)
        self.assertNotEqual((self.project / self.paths[0]).read_bytes(), self.originals[self.paths[0]])

    def test_interrupted_migration_recovers_changed_and_unchanged_assets(self):
        bindings.apply(self.plan(), self.project, self.backup)
        (self.backup / "COMPLETE").unlink()
        (self.project / self.paths[-1]).write_bytes(self.originals[self.paths[-1]])
        bindings.rollback(self.backup, self.project)
        self.assert_originals()

    def test_failed_write_restores_already_replaced_files(self):
        record = self.plan()
        original = bindings._atomic
        writes = 0

        def fail_once(path, raw, mode=0o600):
            nonlocal writes
            if path.is_relative_to(self.project / "Assets"):
                writes += 1
                if writes == 2:
                    raise OSError("authored write failure")
            return original(path, raw, mode)

        with patch.object(bindings, "_atomic", side_effect=fail_once):
            with self.assertRaisesRegex(OSError, "authored write failure"):
                bindings.apply(record, self.project, self.backup)
        self.assert_originals()
        self.assertTrue((self.backup / "ROLLED_BACK").exists())

    def test_an_asset_edited_before_the_apply_reached_it_does_not_block_its_own_rollback(self):
        record = self.plan()
        original = bindings._atomic
        # (plan order is sorted: authored.asset, then authored.prefab)
        first, second = sorted(self.paths)
        edited = self.project / second

        def edit_after_first(path, raw, mode=0o600):
            original(path, raw, mode)
            if path == self.project / first:
                edited.write_bytes(edited.read_bytes() + b"user edit during the migration\n")
        with patch.object(bindings, "_atomic", side_effect=edit_after_first):
            with self.assertRaisesRegex(ValueError, "changed during migration"):
                bindings.apply(record, self.project, self.backup)
        self.assertEqual((self.project / first).read_bytes(), self.originals[first])      # the apply's own write undone
        self.assertTrue(edited.read_bytes().endswith(b"user edit during the migration\n"))  # the user's edit kept
        self.assertTrue((self.backup / "ROLLED_BACK").exists())
        with self.assertRaisesRegex(ValueError, "preserving user"):                       # a full rollback stays strict
            bindings.rollback(self.backup, self.project)

    def test_an_asset_deleted_before_the_apply_reached_it_does_not_block_its_own_rollback(self):
        # The failed apply's rollback checks existence only for the assets it wrote
        record = self.plan()
        original = bindings._atomic
        first, second = sorted(self.paths)

        def delete_after_first(path, raw, mode=0o600):
            original(path, raw, mode)
            if path == self.project / first:
                (self.project / second).unlink(missing_ok=True)     # (the rollback's own restore writes `first` again)
        with patch.object(bindings, "_atomic", side_effect=delete_after_first):
            with self.assertRaisesRegex(ValueError, "missing"):                    # (not "automatic rollback refused")
                bindings.apply(record, self.project, self.backup)
        self.assertEqual((self.project / first).read_bytes(), self.originals[first])
        self.assertFalse((self.project / second).exists())
        self.assertTrue((self.backup / "ROLLED_BACK").exists())
        with self.assertRaisesRegex(ValueError, "missing"):                               # a full rollback stays strict
            bindings.rollback(self.backup, self.project)

    def test_inventory_paths_reads_strings_and_rows(self):
        self.assertEqual(bindings.inventory_paths({"Files": ["Assets/a.prefab", {"Path": "Assets/b.asset"}]}),
                         ["Assets/a.prefab", "Assets/b.asset"])

    def test_cli_plan_apply_rollback_and_nonoverwriting_output(self):
        documents = {"sources": {"Rows": self.sources}, "catalog": {"Scripts": self.catalog, "Errors": []},
                     "assets": {"Files": [{"Path": p} for p in self.paths]}}
        for name, document in documents.items():
            (self.root / (name + ".json")).write_text(json.dumps(document))
        output = self.root / "plan.json"

        def run(action, *args):
            return subprocess.run([sys.executable, "-I", str(PROJECT / "setup/lib/script_bindings.py"), action,
                                   "--project", str(self.project), *map(str, args)], capture_output=True, text=True)

        args = [value for name in documents for value in ("--" + name, self.root / (name + ".json"))]
        result = run("plan", *args, "--out", output)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("2 references in 2 files", result.stdout)
        self.assert_originals()
        self.assertNotEqual(run("plan", *args, "--out", output).returncode, 0)
        result = run("apply", "--plan", output, "--backup", self.backup)
        self.assertEqual(result.returncode, 0, result.stderr)
        result = run("rollback", "--backup", self.backup)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_originals()


if __name__ == "__main__":
    unittest.main()
