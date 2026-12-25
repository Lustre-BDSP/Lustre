"""Authored workflow orchestration/recovery controls; actual engine binding has a separate fixture."""
import copy
import importlib.util
import json
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import patch
import test_editor_cutover as fixture

PROJECT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("generated_editor", PROJECT / "setup/generated_editor.py")
workflow = importlib.util.module_from_spec(spec)
spec.loader.exec_module(workflow)
import lustre_editor_profile  # noqa: E402  (setup/lib, on the path generated_editor set)


class GeneratedEditorTests(unittest.TestCase):
    def setUp(self):
        self.fixture = fixture.EditorCutoverTests()
        self.addCleanup(self.fixture.doCleanups)
        self.fixture.setUp()
        self.project = self.fixture.project
        self.fixture.put(workflow.EXPORTER, b"// Authored exporter marker, never compiled in these unit checks\n")
        self.asset = "Assets/Authored.prefab"
        self.fixture.put(self.asset, ("%YAML 1.1\nm_Script: {fileID: 11500000, guid: " + self.fixture.rows[1]["Guid"] + ", type: 3}\n").encode())
        self.work = self.project / "SetupWork/generated-editor-check"
        self.catalog = {"Errors": [], "ProjectRoot": str(self.project), "TypeCount": 4,
                        "Plugins": [{"Path": "Assets/Generated/Authored.dll", "Guid": "b" * 32,
                                     "Assembly": "Authored", "Sha256": workflow.digest(self.fixture.source)}],
                        "Scripts": [{"Type": self.fixture.rows[1]["Targets"][0], "Guid": "b" * 32, "FileId": -732192}],
                        "UnboundScripts": []}

    def prepare(self, work=None):
        with patch.object(lustre_editor_profile, "create", return_value=copy.deepcopy(self.fixture.profile)), \
                patch.object(workflow.script_types, "read", return_value=[]):
            workflow.prepare(self.project, work or self.work, *[Path("authored")] * 5)

    def test_catalog_capture_runs_the_batch_editor_without_a_build_target(self):
        work = self.project / "SetupWork/capture-check"
        work.mkdir(parents=True)
        commands = []

        def run(command, env, **_):
            commands.append(command)
            output = Path(env["LUSTRE_SCRIPT_INVENTORY"])
            output.write_text("{}")
            (work / "catalog.log").write_text("LUSTRE_SCRIPT_INVENTORY_WRITTEN " + str(output) + "\n")
            self.assertEqual(env["LUSTRE_PLUGIN_PATHS"], "Assets/A.dll;Assets/B.dll")
            return SimpleNamespace(returncode=0)
        with patch.object(workflow.subprocess, "run", side_effect=run):
            workflow.capture(workflow.Editor(Path("Unity")), self.project, work, "catalog", ["Assets/A.dll", "Assets/B.dll"])
        self.assertNotIn("-buildTarget", commands[0])
        self.assertIn("Lustre.Editor.Setup.GeneratedScriptInventory.ExportCatalog", commands[0])

    def test_complete_plan_import_and_binding(self):
        self.prepare()
        self.fixture.assert_originals()
        with patch.object(workflow, "capture", return_value=self.catalog):
            workflow.apply(self.project, self.work, Path("authored-cli"))
        self.assertIn(b"-732192", (self.project / self.asset).read_bytes())
        self.assertEqual(json.loads((self.work / "bound.json").read_text())["References"], 1)

    def test_import_failure_rolls_back_before_rethrow(self):
        self.prepare()
        with patch.object(workflow, "capture", side_effect=RuntimeError("Authored failed import")):
            with self.assertRaisesRegex(RuntimeError, "failed import"):
                workflow.apply(self.project, self.work, Path("authored-cli"))
        self.fixture.assert_originals()
        self.assertTrue((self.work / "backup/ROLLED_BACK").is_file())

    def test_final_import_identity_drift_restores_assets_and_sources(self):
        self.prepare()
        drift = copy.deepcopy(self.catalog)
        drift["Scripts"][0]["FileId"] += 1
        with patch.object(workflow, "capture", side_effect=[self.catalog, drift]):
            with self.assertRaisesRegex(ValueError, "identities changed"):
                workflow.apply(self.project, self.work, Path("authored-cli"))
        self.fixture.assert_originals()

    def test_changed_plan_or_tooling_refuses_before_project_writes(self):
        self.prepare()
        plan = self.work / "plan.json"
        original = plan.read_bytes()
        plan.write_bytes(original + b" ")
        with self.assertRaisesRegex(ValueError, "input changed"):
            workflow.apply(self.project, self.work, Path("authored-cli"))
        plan.write_bytes(original)
        (self.project / workflow.EXPORTER).write_text("// Changed exporter\n")
        with self.assertRaisesRegex(ValueError, "tooling changed"):
            workflow.apply(self.project, self.work, Path("authored-cli"))
        self.assertFalse((self.work / "backup").exists())

    def test_native_assets_need_a_matching_audit(self):
        path = self.fixture.put("Assets/Opaque.asset", b"Authored native metadata fixture")
        with self.assertRaisesRegex(ValueError, "no-script audit"):
            workflow.asset_inputs(self.project, {})
        self.prepare()
        stale = {"Assets/Opaque.asset": {"NoScriptReferences": True, "Sha256": workflow.digest(path)}}
        path.write_bytes(b"Later native asset edit")
        with patch.object(workflow, "capture", return_value=self.catalog):
            with self.assertRaisesRegex(ValueError, "no-script audit"):
                workflow.apply(self.project, self.work, Path("authored-cli"), audit=lambda project: stale)
        self.assertTrue((self.work / "backup/ROLLED_BACK").is_file())

    def test_a_native_asset_the_audit_cannot_clear_refuses_the_cutover(self):
        self.fixture.put("Assets/Opaque.asset", b"Authored native metadata fixture")
        self.prepare()
        with patch.object(workflow, "capture", return_value=self.catalog):
            with self.assertRaisesRegex(ValueError, "Assets/Opaque.asset: not a format 29"):
                workflow.apply(self.project, self.work, Path("authored-cli"))
        self.fixture.assert_originals()
        self.assertTrue((self.work / "backup/ROLLED_BACK").is_file())

    def test_asset_created_during_the_catalog_import_refuses_the_cutover(self):
        self.prepare()

        def capture(*args):
            self.fixture.put("Assets/NewDuringImport.asset", b"%YAML 1.1\nAuthored later asset\n")
            return self.catalog
        with patch.object(workflow, "capture", side_effect=capture):
            with self.assertRaisesRegex(ValueError, "asset roster changed"):
                workflow.apply(self.project, self.work, Path("authored-cli"))
        self.fixture.assert_originals()
        self.assertTrue((self.project / "Assets/NewDuringImport.asset").is_file())
        self.assertTrue((self.work / "backup/ROLLED_BACK").is_file())

    def test_open_editor_and_unsafe_work_refuse_before_any_write(self):
        for work in (self.project / "Assets/Bad", self.project / "SetupWork/../Assets/Escaped"):
            with self.assertRaisesRegex(ValueError, "fresh subdirectory"):
                self.prepare(work)
        self.fixture.put("Temp/UnityLockfile", b"Authored active Editor")
        with self.assertRaisesRegex(ValueError, "Close this project's"):
            self.prepare()
        self.assertFalse(self.work.exists())

    def test_a_newer_dll_replaces_the_installed_one_when_every_reference_still_resolves(self):
        self.prepare()
        with patch.object(workflow, "capture", return_value=self.catalog):
            workflow.apply(self.project, self.work, Path("authored-cli"))
        installed = self.project / "Assets/Generated/Authored.dll"
        newer = self.fixture.root / "Newer.dll"
        newer.write_bytes(b"MZ authored newer DLL")
        inputs = {"Authored.dll": newer}
        with patch.object(workflow, "references", return_value={("b" * 32, -732192)}), \
                patch.object(workflow.cutover, "path_at", side_effect=lambda p, r: p / r.replace("LustreGenerated", "Generated")):
            lost = copy.deepcopy(self.catalog)
            lost["Scripts"] = []                              # the newer DLL lost the type an asset uses
            with patch.object(workflow, "capture", return_value=lost):
                with self.assertRaisesRegex(ValueError, "no longer resolve"):
                    workflow.update(self.project, inputs, Path("authored-cli"))
            self.assertEqual(installed.read_bytes(), b"MZ authored SDK fixture")
            seen = []
            with patch.object(workflow, "capture", return_value=self.catalog):
                work = workflow.update(self.project, inputs, Path("authored-cli"),
                                       lambda w: seen.append(installed.read_bytes()))     # recorded before any DLL changes
        self.assertEqual(seen, [b"MZ authored SDK fixture"])
        self.assertEqual(installed.read_bytes(), b"MZ authored newer DLL")
        with patch.object(workflow.cutover, "path_at", side_effect=lambda p, r: p / r.replace("LustreGenerated", "Generated")):
            workflow.restore_previous(self.project, work)                                 # (a run killed after the swap)
        self.assertEqual(installed.read_bytes(), b"MZ authored SDK fixture")
        self.assertEqual((self.project / "Assets/Generated/Authored.dll.meta").read_bytes(), self.fixture.meta.read_bytes())

    def test_references_finds_the_installed_dlls_script_references(self):
        self.fixture.put("Assets/Ref.prefab", b"a: {fileID: 42, guid: " + b"b" * 32 + b", type: 3}\nb: {fileID: 7, guid: "
                         + b"c" * 32 + b", type: 3}\n")
        self.assertEqual(workflow.references(self.project, {"b" * 32}), {("b" * 32, 42)})


if __name__ == "__main__":
    unittest.main()
