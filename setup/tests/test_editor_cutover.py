"""Authored cutover transactions: the scoped sources' own rows, retained scopes, interruption and later-edit protection."""
import base64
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
spec = importlib.util.spec_from_file_location("editor_cutover", PROJECT / "setup/lib/editor_cutover.py")
cutover = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cutover)


class EditorCutoverTests(unittest.TestCase):
    def setUp(self):
        scratch = PROJECT / "SetupWork/editor-cutover-tests"
        scratch.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=scratch)
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.project = self.root / "project"
        self.files = {}

        def put(relative, raw):
            path = self.project / relative
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(raw)
            self.files[relative] = raw
            return path

        self.put = put
        put("ProjectSettings/ProjectVersion.txt", b"m_EditorVersion: 7000.0.0a23\n")
        paths = ["Assets/Scripts/Main.cs", "Assets/ExternalVendor/Tween.cs", "Assets/Plugins/Modules/Module.cs"]
        self.rows = []
        for i, relative in enumerate(paths):
            guid = str(i + 1) * 32
            name = Path(relative).stem
            raw = ("// Authored fixture source " + str(i) + "\nnamespace Authored { class " + name + " { } }\n").encode()
            put(relative, raw)
            put(relative + ".meta", ("fileFormatVersion: 2\nguid: " + guid + "\n").encode())
            self.rows.append({"Path": relative, "Guid": guid, "Targets": ["Authored." + name]})
        put("Assets/Scripts/Kept/Player.asmdef", b'{"name":"Lustre.Player"}')
        put("Assets/Scripts/Kept/Player.cs", b"// Authored retained source\n")
        put("Assets/Scripts/Wwise/Keep.asmref", b'{"reference":"Lustre.Player"}')
        put("Assets/Scripts/Wwise/Keep.cs", b"// Authored retained asmref source\n")
        self.table = []
        self.profile = {"Scopes": [{"Root": root, "Name": name} for root, name in
                                   [("Assets/Scripts", "Lustre.RestoredSources"),
                                    ("Assets/ExternalVendor", "Lustre.VendorSources"),
                                    ("Assets/Plugins/Modules", "Lustre.ModuleSources")]],
                        "EditorDefinitions": [{"Path": "Assets/Editor/Lustre.Game.Editor.asmdef",
                                               "Document": {"name": "Lustre.Game.Editor", "includePlatforms": ["Editor"]}}]}
        self.source, self.meta = self.root / "Authored.dll", self.root / "Authored.dll.meta"
        self.source.write_bytes(b"MZ authored SDK fixture")
        self.meta.write_bytes(b"fileFormatVersion: 2\nguid: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\nPluginImporter:\n  isExplicitlyReferenced: 1\n")
        self.profile["Plugins"] = [{"Path": "Assets/Generated/Authored.dll", "Source": str(self.source), "Meta": str(self.meta),
                                     "Sha256": cutover.sha(self.source.read_bytes()), "MetaSha256": cutover.sha(self.meta.read_bytes())}]
        self.backup = self.project / "SetupWork/cutover-backup"

    def plan(self):
        return cutover.plan(self.project, self.profile, self.table)

    def assert_originals(self):
        for relative, raw in self.files.items():
            self.assertEqual((self.project / relative).read_bytes(), raw)

    def test_full_transaction_preserves_external_roots_and_children(self):
        record = self.plan()
        self.assert_originals()
        cutover.apply(record, self.project, self.backup)
        self.assert_originals()                                     # the cutover only adds files
        for relative in ["Assets/Scripts/Kept/Player.cs", "Assets/Scripts/Wwise/Keep.cs"]:
            self.assertEqual((self.project / relative).read_bytes(), self.files[relative])
        cutover.rollback(self.backup, self.project)
        cutover.rollback(self.backup, self.project)
        self.assert_originals()
        self.assertFalse((self.project / "Assets/Editor").exists())

    def test_rows_are_the_scoped_sources_outside_nested_scopes(self):
        record = self.plan()
        self.assertEqual(record["BindingSources"], self.rows)
        for relative in ["Assets/Scripts/Kept/Player.cs", "Assets/Scripts/Wwise/Keep.cs", "Assets/Scripts/Kept/Player.asmdef"]:
            self.assertIn(relative, record["Guards"])

    def test_scoped_sources_without_a_meta_or_in_an_editor_folder_refuse_and_a_missing_root_is_skipped(self):
        self.put("Assets/Scripts/NoMeta.cs", b"class NoMeta { }\n")
        with self.assertRaisesRegex(ValueError, "without a .meta"):
            self.plan()
        (self.project / "Assets/Scripts/NoMeta.cs").unlink()
        self.put("Assets/Scripts/Tools/Editor/Inspector.cs", b"class Inspector { }\n")
        with self.assertRaisesRegex(ValueError, "Editor source inside"):
            self.plan()
        (self.project / "Assets/Scripts/Tools/Editor/Inspector.cs").unlink()
        self.profile["Scopes"].append({"Root": "Assets/NotInstalled", "Name": "Lustre.NotInstalled"})
        self.profile["EditorDefinitions"].append({"Path": "Assets/NotInstalled/Editor/Lustre.NotInstalled.Editor.asmdef",
                                                  "Document": {"name": "Lustre.NotInstalled.Editor", "includePlatforms": ["Editor"]}})
        record = self.plan()
        self.assertFalse(any("NotInstalled" in row["Path"] for row in record["Operations"]))   # (its Editor assembly neither)

    def test_a_source_without_a_type_named_like_the_file_binds_nothing(self):
        self.put("Assets/Scripts/Helpers.cs", b"static class Extensions { }\n")
        self.put("Assets/Scripts/Helpers.cs.meta", b"fileFormatVersion: 2\nguid: " + b"7" * 32 + b"\n")
        row = next(r for r in self.plan()["BindingSources"] if r["Path"] == "Assets/Scripts/Helpers.cs")
        self.assertEqual(row["Targets"], [])

    def test_a_scoped_source_changed_after_planning_refuses_apply(self):
        record = self.plan()
        self.put(self.rows[0]["Path"], b"// changed\n")
        with self.assertRaisesRegex(ValueError, "changed since planning"):
            cutover.apply(record, self.project, self.backup)
        self.assertFalse(self.backup.exists())

    def test_retained_source_change_refuses_apply_before_backup(self):
        record = self.plan()
        self.put("Assets/Scripts/Kept/Player.cs", b"// User changed retained player\n")
        with self.assertRaisesRegex(ValueError, "changed since planning"):
            cutover.apply(record, self.project, self.backup)
        self.assertFalse(self.backup.exists())

    def test_active_editor_conflicting_scope_and_define_refuse(self):
        self.put("Temp/UnityLockfile", b"active")
        with self.assertRaisesRegex(ValueError, "Close this project's"):
            self.plan()
        (self.project / "Temp/UnityLockfile").unlink()
        self.put("Assets/Scripts/User.asmdef", b'{"name":"User"}')
        with self.assertRaisesRegex(ValueError, "already has"):
            self.plan()

    def test_bad_roster_scope_overlap_moves_paths_and_payload_refuse(self):
        self.profile["Scopes"].append({"Root": "Assets/Scripts/Kept", "Name": "Lustre.Overlap"})
        with self.assertRaisesRegex(ValueError, "Overlapping"):
            self.plan()
        self.profile["Scopes"].pop()
        for relative in ["Assets/../outside", "Assets//bad", "Assets\\bad", "Library/../../outside"]:
            with self.assertRaises(ValueError):
                cutover.path_at(self.project, relative)
        record = self.plan()
        record["Operations"][0]["Payload"] = base64.b64encode(b"tampered").decode()
        with self.assertRaisesRegex(ValueError, "payload changed"):
            cutover.apply(record, self.project, self.backup)
        self.assertFalse(self.backup.exists())

    def test_failed_write_recovers_created_files(self):
        atomic = cutover.bindings._atomic
        writes = 0

        def fail_once(path, raw, mode=0o600):
            nonlocal writes
            if path.is_relative_to(self.project / "Assets"):
                writes += 1
                if writes == 4:
                    raise OSError("authored interrupted cutover")
            return atomic(path, raw, mode)

        with patch.object(cutover.bindings, "_atomic", side_effect=fail_once):
            with self.assertRaisesRegex(OSError, "interrupted cutover"):
                cutover.apply(self.plan(), self.project, self.backup)
        self.assert_originals()
        self.assertTrue((self.backup / "ROLLED_BACK").is_file())

    def test_interrupted_operation_set_recovers_and_later_edits_refuse_all_writes(self):
        record = self.plan()
        cutover.apply(record, self.project, self.backup)
        (self.backup / "COMPLETE").unlink()
        destination = self.project / "Assets/Editor/Lustre.Game.Editor.asmdef"
        planned = destination.read_bytes()
        destination.write_bytes(b"user changes after cutover")
        before = {r["Path"]: cutover.current(self.project / r["Path"]) for r in record["Operations"]}
        with self.assertRaisesRegex(ValueError, "Preserving later edits"):
            cutover.rollback(self.backup, self.project)
        self.assertEqual(before, {r["Path"]: cutover.current(self.project / r["Path"]) for r in record["Operations"]})
        destination.write_bytes(planned)
        cutover.rollback(self.backup, self.project)
        self.assert_originals()

    def test_composes_actual_catalog_binding_and_full_rollback(self):
        relative = "Assets/authored.prefab"
        self.put(relative, ("m_Script: {fileID: 11500000, guid: " + self.rows[1]["Guid"] + ", type: 3}\n").encode())
        cutover.apply(self.plan(), self.project, self.backup)
        catalog = {"Errors": [], "ProjectRoot": str(self.project),
                   "Plugins": [{"Path": "Assets/Generated/Authored.dll", "Guid": "b" * 32, "Assembly": "Authored",
                                "Sha256": cutover.sha(self.source.read_bytes())}],
                   "Scripts": [{"Type": self.rows[1]["Targets"][0], "Guid": "b" * 32, "FileId": -732192}]}
        result = cutover.bind(self.backup, self.project, catalog, [relative])
        self.assertEqual(result["References"], 1)
        self.assertIn(b"-732192", (self.project / relative).read_bytes())
        cutover.rollback(self.backup, self.project)
        self.assert_originals()

    def test_export_type_table_binds_game_scripts_without_their_source(self):
        # a game script the project has no source for (the export's per-type table knows it), and a source row the table
        # overrides: both bind through the table's type
        relative = "Assets/authored.prefab"
        self.put(relative, ("a: {fileID: 11500000, guid: " + "9" * 32 + ", type: 3}\n" +
                            "b: {fileID: 11500000, guid: " + self.rows[0]["Guid"] + ", type: 3}\n").encode())
        table = [{"Guid": "9" * 32, "Assembly": "Assembly-CSharp", "Targets": ["Game.NoSource"]},
                 {"Guid": self.rows[0]["Guid"], "Assembly": "Assembly-CSharp", "Targets": ["Game.FromExport"]}]
        record = cutover.plan(self.project, self.profile, table)
        self.assertEqual(record["BindingSources"][:2], table)
        self.assertNotIn(self.rows[0], record["BindingSources"])
        cutover.apply(record, self.project, self.backup)
        catalog = {"Errors": [], "ProjectRoot": str(self.project),
                   "Plugins": [{"Path": "Assets/Generated/Authored.dll", "Guid": "b" * 32, "Assembly": "Authored",
                                "Sha256": cutover.sha(self.source.read_bytes())}],
                   "Scripts": [{"Type": "Game.NoSource", "Guid": "b" * 32, "FileId": 111},
                               {"Type": "Game.FromExport", "Guid": "b" * 32, "FileId": 222}]}
        result = cutover.bind(self.backup, self.project, catalog, [relative])
        self.assertEqual(result["References"], 2)
        self.assertEqual((self.project / relative).read_bytes(),
                         b"a: {fileID: 111, guid: " + b"b" * 32 + b", type: 3}\nb: {fileID: 222, guid: " + b"b" * 32 + b", type: 3}\n")
        cutover.rollback(self.backup, self.project)
        self.assert_originals()

    def test_plugin_payload_is_pinned_explicit_and_external_inputs_stay_untouched(self):
        source, meta = self.root / "Authored.dll", self.root / "Authored.dll.meta"
        source.write_bytes(b"MZ authored SDK fixture")
        meta.write_bytes(b"fileFormatVersion: 2\nguid: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\nPluginImporter:\n  isExplicitlyReferenced: 1\n")
        self.profile["Plugins"] = [{"Path": "Assets/Generated/Authored.dll", "Source": str(source), "Meta": str(meta),
                                     "Sha256": cutover.sha(source.read_bytes()), "MetaSha256": cutover.sha(meta.read_bytes())}]
        record = self.plan()
        source.write_bytes(b"later external replacement")
        cutover.apply(record, self.project, self.backup)
        self.assertEqual((self.project / "Assets/Generated/Authored.dll").read_bytes(), b"MZ authored SDK fixture")
        self.assertEqual(source.read_bytes(), b"later external replacement")
        cutover.rollback(self.backup, self.project)
        self.assertFalse((self.project / "Assets/Generated").exists())
        with self.assertRaisesRegex(ValueError, "Plugin provenance"):
            self.plan()

    def test_different_project_refuses_restore(self):
        cutover.apply(self.plan(), self.project, self.backup)
        with self.assertRaisesRegex(ValueError, "different project"):
            cutover.rollback(self.backup, self.root)

    def test_planned_editor_child_is_retained(self):
        self.put("Assets/Plugins/Modules/Editor/Inspector.cs", b"// Authored retained vendor inspector\n")
        self.profile["EditorDefinitions"].append({"Path": "Assets/Plugins/Modules/Editor/Lustre.Modules.Editor.asmdef",
                                                 "Document": {"name": "Lustre.Modules.Editor", "includePlatforms": ["Editor"]}})
        cutover.apply(self.plan(), self.project, self.backup)
        self.assertTrue((self.project / "Assets/Plugins/Modules/Editor/Lustre.Modules.Editor.asmdef").is_file())
        cutover.rollback(self.backup, self.project)
        self.assert_originals()

    def test_catalog_project_or_payload_hash_mismatch_refuses_binding(self):
        cutover.apply(self.plan(), self.project, self.backup)
        for catalog in [{"Errors": [], "Scripts": []},
                        {"Errors": [], "ProjectRoot": str(self.root), "Plugins": [{}], "Scripts": []},
                        {"Errors": [], "ProjectRoot": str(self.project), "Scripts": [],
                         "Plugins": [{"Path": "Assets/Generated/Authored.dll", "Sha256": "0" * 64}]}]:
            with self.assertRaises(ValueError):
                cutover.bind(self.backup, self.project, catalog, [])
        self.assertFalse((self.backup / "bindings").exists())

    def test_cli_plan_apply_rollback_and_guid_collision_refusal(self):
        types, profile, output = self.root / "types.json", self.root / "profile.json", self.root / "plan.json"
        types.write_text(json.dumps({"Format": 1, "Rows": self.table}))
        profile.write_text(json.dumps(self.profile))
        command = [sys.executable, "-I", str(PROJECT / "setup/lib/editor_cutover.py")]

        def run(action, *args):
            return subprocess.run([*command, action, "--project", str(self.project), *map(str, args)], capture_output=True, text=True)

        result = run("plan", "--types", types, "--profile", profile, "--out", output)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotEqual(run("plan", "--types", types, "--profile", profile, "--out", output).returncode, 0)
        result = run("apply", "--plan", output, "--backup", self.backup)
        self.assertEqual(result.returncode, 0, result.stderr)
        result = run("rollback", "--backup", self.backup)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assert_originals()
        self.put("Assets/User.asset.meta", b"fileFormatVersion: 2\nguid: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\n")
        with self.assertRaisesRegex(ValueError, "GUID already belongs"):
            self.plan()



if __name__ == "__main__":
    unittest.main()
