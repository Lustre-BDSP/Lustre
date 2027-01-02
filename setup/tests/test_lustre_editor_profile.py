"""Lustre preset policy/provenance controls with authored inputs; no game bytes or Unity invocation."""
import importlib.util
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup/lib"))
import lustre_editor_profile as preset
import editor_cutover as cutover
spec = importlib.util.spec_from_file_location("preset_workflow", ROOT / "setup/generated_editor.py")
workflow = importlib.util.module_from_spec(spec)
spec.loader.exec_module(workflow)


class LustreEditorProfileTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.project, self.generated = self.root / "project", self.root / "generated"
        self.originals = {}
        # the project's own sources only: no game source (the game's types come from the export's table)
        files = ["Assets/Editor/PcPlatform/PcStaticReset.cs", "Assets/Editor/PcPlatform/PcSwkbdWindow.cs",
                 "Assets/Scripts/_Ours/PcPlatform/PcFeature.cs", "Assets/DOTweenProSources/DOTweenAnimation.cs",
                 "Assets/Plugins/Demigiant/DOTween/Modules/DOTweenModuleUI.cs"]
        for index, name in enumerate(files, 1):
            self.put(name, ("// Authored input %d\nclass %s { }\n" % (index, Path(name).stem)).encode())
            self.put(name + ".meta", ("fileFormatVersion: 2\nguid: " + str(index) * 32 + "\n").encode())
        self.put("Assets/Scripts/_Ours/Player/Lustre.Player.asmdef", b'{"name":"Lustre.Player"}')
        self.put("Assets/Scripts/_Ours/Player/Player.cs", b"// Retained owned child\n")
        self.put("Assets/Editor/Owned.cs", b"// Authored Editor source, outside every scope\n")
        self.put("Assets/Editor/LustreSetup/Lustre.Setup.Editor.asmdef", b'{"name":"Lustre.Setup.Editor"}')
        self.put(workflow.EXPORTER, b"// Authored exporter marker, no Unity call in these unit tests\n")
        self.put("ProjectSettings/ProjectVersion.txt", b"m_EditorVersion: 7000.0.0a23\n")
        self.game_guid = "a" * 32
        self.put("Assets/Authored.prefab", ("%YAML 1.1\nm_Script: {fileID: 11500000, guid: " + self.game_guid + ", type: 3}\n"
                                            "m_Script: {fileID: 11500000, guid: " + "3" * 32 + ", type: 3}\n").encode())
        self.table = [{"Guid": self.game_guid, "Assembly": "Assembly-CSharp", "Targets": ["Game.Main"]}]
        self.generated.mkdir()
        for name in ("Assembly-CSharp.dll", "DebugLog.dll"):
            (self.generated / name).write_bytes(("MZ authored generated " + name).encode())
        # A stale external firstpass must never replace the product project's compile.
        (self.generated / "Assembly-CSharp-firstpass.dll").write_bytes(b"MZ stale external firstpass")
        self.switch = self.root / "UnityEngine.SwitchModule.dll"
        self.switch.write_bytes(b"MZ authored SDK")
        self.firstpass = self.root / "product/Library/ScriptAssemblies/Assembly-CSharp-firstpass.dll"
        self.player_firstpass = self.root / "product/player/Lustre_Data/Managed/Assembly-CSharp-firstpass.dll"
        for path, raw in ((self.firstpass, b"MZ authored editor compile\0UnityEditor.CoreModule\0"),
                          (self.player_firstpass, b"MZ authored player compile\0UnityEngine\0")):
            path.parent.mkdir(parents=True)
            path.write_bytes(raw)
        self.snapshot = self.root / "snapshot"

    def put(self, name, value):
        path = self.project / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(value)
        self.originals[name] = value
        return path

    def create(self, output=None):
        return preset.create(self.project, self.firstpass, self.player_firstpass, self.generated, self.switch,
                             output or self.snapshot)

    def prepare(self, work):
        with patch.object(workflow.script_types, "read", return_value=self.table):
            workflow.prepare(self.project, work, self.generated, self.switch, self.firstpass, self.player_firstpass,
                             self.root / "export")

    def test_policy_of_a_checkout_with_the_free_dotween(self):
        shutil.rmtree(self.project / "Assets/DOTweenProSources")
        self.put("Assets/Plugins/Demigiant/DOTween/DOTween.dll", b"made up")
        profile = self.create()
        self.assertEqual([s["Root"] for s in profile["Scopes"]], ["Assets/Scripts", "Assets/Plugins/Demigiant/DOTween/Modules"])
        editor, = profile["EditorDefinitions"]
        self.assertIn("Unity.Timeline", editor["Document"]["references"])
        self.assertEqual(editor["Document"]["precompiledReferences"],
                         ["Assembly-CSharp.dll", "DOTween.dll", "UnityEngine.SwitchModule.dll", "Assembly-CSharp-firstpass.dll"])
        record = cutover.plan(self.project, profile, self.table)
        self.assertEqual([r["Guid"] for r in record["BindingSources"]], [self.game_guid, "3" * 32, "5" * 32])

    def test_policy_composes_source_exclusion_and_restoration(self):
        profile = self.create()
        record = cutover.plan(self.project, profile, self.table)
        self.assertEqual([r["Guid"] for r in record["BindingSources"]], [self.game_guid, "3" * 32, "4" * 32, "5" * 32])
        backup = self.project / "SetupWork/backup"
        cutover.apply(record, self.project, backup)
        self.assertTrue((self.project / "Assets/Editor/PcPlatform/PcStaticReset.cs").exists())     # Editor-only: outside every scope
        self.assertTrue((self.project / "Assets/Scripts/_Ours/Player/Player.cs").exists())
        self.assertTrue((self.project / "Assets/Scripts/Lustre.RestoredSources.asmdef").exists())
        cutover.rollback(backup, self.project)
        for name, value in self.originals.items():
            self.assertEqual((self.project / name).read_bytes(), value)

    def test_firstpass_comes_from_the_product_project_and_snapshots_are_private(self):
        profile = self.create()
        first = next(p for p in profile["Plugins"] if p["Path"] == "Assets/LustreGenerated/Assembly-CSharp-firstpass.dll")
        self.assertEqual(first["Sha256"], preset.digest(self.firstpass))
        self.assertNotEqual(first["Sha256"], preset.digest(self.generated / "Assembly-CSharp-firstpass.dll"))
        game = next(p for p in profile["Plugins"] if p["Path"].endswith("/Assembly-CSharp.dll"))
        before = Path(game["Source"]).read_bytes()
        (self.generated / "Assembly-CSharp.dll").write_bytes(b"Later developer input")
        self.assertEqual(Path(game["Source"]).read_bytes(), before)
        self.assertFalse((self.project / "Assets/LustreGenerated").exists())

    def test_firstpass_variants_are_split_between_editor_and_player(self):
        profile = self.create()
        editor = next(p for p in profile["Plugins"] if p["Path"] == "Assets/LustreGenerated/Assembly-CSharp-firstpass.dll")
        player = next(p for p in profile["Plugins"] if p["Path"] == "Assets/LustreGenerated/Player/Assembly-CSharp-firstpass.dll")
        self.assertEqual(player["Sha256"], preset.digest(self.player_firstpass))
        self.assertIn("    Any:\n      enabled: 0\n", Path(editor["Meta"]).read_text())
        self.assertIn("    Editor:\n      enabled: 1\n", Path(editor["Meta"]).read_text())
        self.assertIn("        Exclude Editor: 1\n", Path(player["Meta"]).read_text())
        self.assertIn("    Editor:\n      enabled: 0\n", Path(player["Meta"]).read_text())
        self.assertEqual([p["Path"] for p in profile["Plugins"] if not p["Editor"]], [player["Path"]])
        # The Editor catalogs only what it loads; the player variant is installed by the cutover all the same.
        record = cutover.plan(self.project, profile, self.table)
        self.assertNotIn(player["Path"], record["Plugins"])
        self.assertIn(editor["Path"], record["Plugins"])
        self.assertIn(player["Path"], [row["Path"] for row in record["Operations"]])

    def test_missing_or_editor_referencing_player_firstpass_refuses(self):
        self.player_firstpass.unlink()
        with self.assertRaisesRegex(ValueError, "compiles of firstpass"):
            self.create()
        self.player_firstpass.write_bytes(b"MZ editor compile\0UnityEditor.CoreModule\0")
        with self.assertRaisesRegex(ValueError, "references UnityEditor"):
            self.create()
        self.assertFalse(self.snapshot.exists())

    def test_existing_metadata_is_preserved_otherwise_guids_are_stable(self):
        meta = b"fileFormatVersion: 2\nguid: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\nPluginImporter:\n  isExplicitlyReferenced: 1\n"
        (self.generated / "Assembly-CSharp.dll.meta").write_bytes(meta)
        a, b = self.create(), self.create(self.root / "second")
        self.assertEqual((self.snapshot / "Assembly-CSharp.dll.meta").read_bytes(), meta)
        self.assertEqual([p["MetaSha256"] for p in a["Plugins"]], [p["MetaSha256"] for p in b["Plugins"]])
        with self.assertRaises(FileExistsError):
            self.create()

    def test_missing_inputs_refuse_before_snapshot_writes(self):
        self.switch.unlink()
        with self.assertRaisesRegex(ValueError, "Need local"):
            self.create()
        self.assertFalse(self.snapshot.exists())

    def test_assets_and_symlink_output_refuse(self):
        with self.assertRaisesRegex(ValueError, "outside Assets"):
            self.create(self.project / "Assets/Bad")
        link = self.root / "link"; link.symlink_to(self.project, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symlink"):
            self.create(link / "snapshot")

    def test_bad_local_inputs_stop_before_any_project_write(self):
        work = self.project / "SetupWork/bad-input"
        (self.generated / "DebugLog.dll").write_bytes(b"not an assembly")
        with self.assertRaisesRegex(ValueError, "PE assembly"):
            self.prepare(work)
        self.assertFalse((work / "plan.json").exists())
        for name, value in self.originals.items():
            self.assertEqual((self.project / name).read_bytes(), value)

    def catalog(self, work):
        """The catalog Unity would write for the prepared workflow's DLLs: (catalog, the game DLL's GUID)."""
        profile = json.loads((work / "profile.json").read_text())
        plugins = [{"Path": p["Path"], "Guid": re.search(r"(?m)^guid: (\w+)$", Path(p["Meta"]).read_text())[1],
                    "Sha256": p["Sha256"]} for p in profile["Plugins"] if p["Editor"]]
        game = next(p for p in plugins if p["Path"].endswith("/Assembly-CSharp.dll"))
        return {"Errors": [], "ProjectRoot": str(self.project), "TypeCount": 2, "Plugins": plugins, "UnboundScripts": [],
                "Scripts": [{"Type": "Game.Main", "Guid": game["Guid"], "FileId": -732192},
                            {"Type": "PcFeature", "Guid": game["Guid"], "FileId": 4711}]}, game["Guid"]

    def test_workflow_first_import_then_catalog_binding(self):
        work = self.project / "SetupWork/preset"
        self.prepare(work)
        catalog, guid = self.catalog(work)
        calls = []

        def first_import():           # the Wwise settings: runs with the DLLs installed, before any catalog
            calls.append("import")
            self.assertTrue((self.project / "Assets/LustreGenerated/Assembly-CSharp.dll").is_file())
            (self.project / "Assets/Wwise/ScriptableObjects").mkdir(parents=True)
            (self.project / "Assets/Wwise/ScriptableObjects/Windows.asset").write_bytes(b"%YAML 1.1\nsettings: 1\n")

        def capture(cli, project, work, phase, plugins):
            calls.append(phase)
            return catalog
        with patch.object(workflow, "capture", side_effect=capture):
            workflow.apply(self.project, work, Path("authored-cli"), first_import)
        self.assertEqual(calls, ["import", "catalog", "verified"])
        prefab = (self.project / "Assets/Authored.prefab").read_bytes()
        self.assertIn(b"fileID: -732192, guid: " + guid.encode(), prefab)
        self.assertIn(b"fileID: 4711, guid: " + guid.encode(), prefab)
        self.assertIn("Assets/Wwise/ScriptableObjects/Windows.asset", json.loads((work / "assets.json").read_text())["Files"])

    def test_native_assets_the_first_import_writes_are_audited_after_it(self):
        # Unity's first import rewrites the scenes' LightingData in its binary format: the audit sees the project after it
        work = self.project / "SetupWork/native"
        self.prepare(work)
        lighting = self.project / "Assets/Scenes/LightingData.asset"
        audited = []

        def first_import():
            lighting.parent.mkdir(parents=True, exist_ok=True)
            lighting.write_bytes(b"\0\0\0\0 authored binary lighting data")

        def audit(project):
            audited.append(lighting.is_file())
            return {"Assets/Scenes/LightingData.asset": {"NoScriptReferences": True, "Sha256": workflow.digest(lighting)}}
        with patch.object(workflow, "capture", return_value=self.catalog(work)[0]):
            workflow.apply(self.project, work, Path("authored-cli"), first_import, audit)
        self.assertEqual(audited, [True])
        self.assertIn("Assets/Scenes/LightingData.asset", json.loads((work / "assets.json").read_text())["Opaque"])

    def test_a_failed_first_import_rolls_the_files_back(self):
        work = self.project / "SetupWork/failed"
        self.prepare(work)

        def first_import():
            raise RuntimeError("authored settings failure")
        with self.assertRaisesRegex(RuntimeError, "authored settings failure"):
            workflow.apply(self.project, work, Path("authored-cli"), first_import)
        self.assertTrue(workflow.untouched(work))
        for name, value in self.originals.items():
            self.assertEqual((self.project / name).read_bytes(), value)
        self.assertFalse((self.project / "Assets/LustreGenerated").exists())

    def test_a_changed_plan_or_tool_refuses_before_project_writes(self):
        work = self.project / "SetupWork/changed"
        self.prepare(work)
        plan = work / "plan.json"
        plan.write_text(plan.read_text().replace('"Format": 1', '"Format":  1'))
        with self.assertRaisesRegex(ValueError, "input changed: plan.json"):
            workflow.apply(self.project, work, Path("authored-cli"))
        self.assertFalse((self.project / "Assets/LustreGenerated").exists())



class CleanCheckoutTests(unittest.TestCase):
    def test_every_file_the_cutover_writes_is_ignored_by_the_checkout(self):
        # editor_mode only adds files (no move, no edit of a tracked file): the scopes' disabled definitions, the Editor
        # definitions and the DLLs in Assets/LustreGenerated. All of them must be ignored, so `git status` stays clean after
        # setup and a later `git pull` meets no changed or unknown file
        if not (ROOT / ".git").exists() or shutil.which("git") is None:
            self.skipTest("not a git checkout")
        profile = json.loads(preset.POLICY.read_text())
        self.assertNotIn("Moves", profile)
        written = []
        for scope in profile["Scopes"]:
            written.append(scope["Root"] + "/" + scope["Name"] + ".asmdef")
        written += [d["Path"] for d in profile["EditorDefinitions"]]
        written += ["Assets/LustreGenerated/" + name for name in ("Assembly-CSharp.dll", "DebugLog.dll")]
        written += [p + ".meta" for p in written] + ["Assets/LustreGenerated.meta"]
        result = subprocess.run(["git", "-C", str(ROOT), "check-ignore", "--no-index", "--verbose", "--non-matching", *written],
                                capture_output=True, text=True)
        missed = [line.split("\t", 1)[1] for line in result.stdout.splitlines() if line.startswith("::")]
        self.assertEqual(missed, [])
        tracked = subprocess.run(["git", "-C", str(ROOT), "ls-files", "--", *written], capture_output=True, text=True).stdout
        self.assertEqual(tracked, "")

    def test_tracked_settings_name_tracked_default_assets(self):
        # the Editor makes a package's default asset when the one a setting names is missing, with a new GUID, and rewrites the
        # tracked setting: so the named assets are tracked too
        if not (ROOT / ".git").exists() or shutil.which("git") is None:
            self.skipTest("not a git checkout")
        for setting, field in (("Assets/UniversalRenderPipelineGlobalSettings.asset", "m_VolumeProfile"),
                               ("ProjectSettings/NetCodeClientAndServerSettings.asset", "GlobalNetcodeConfig")):
            guid = re.search(field + r": \{fileID: 11400000, guid: ([0-9a-f]{32}), type: 2\}", (ROOT / setting).read_text()).group(1)
            metas = [m for m in (ROOT / "Assets").glob("*.asset.meta") if re.search(r"(?m)^guid: " + guid + "$", m.read_text())]
            self.assertEqual(len(metas), 1, setting)
            listed = subprocess.run(["git", "-C", str(ROOT), "ls-files", "--error-unmatch", "--", str(metas[0]), str(metas[0])[:-5]],
                                    capture_output=True, text=True)
            self.assertEqual(listed.returncode, 0, listed.stderr)

    def test_tracked_settings_hold_what_the_first_import_writes(self):
        # the project's first import (editor_mode) saves these settings: tracked as it writes them, they stay unchanged
        if not (ROOT / ".git").exists() or shutil.which("git") is None:
            self.skipTest("not a git checkout")
        # URP's settings container clears its player list on every Editor save (it is filled only while a player builds, and the
        # player builds write the file back)
        urp = (ROOT / "Assets/UniversalRenderPipelineGlobalSettings.asset").read_text()
        self.assertIn("    m_RuntimeSettings:\n      m_List: []\n", urp)
        # the shadow map's fixed slope bias (docs/URP.md): Unity's own default for a new asset is the slope-scale mode, 1
        self.assertIn("        m_DepthBiasMode: 0\n        m_NormalBiasMode: 0\n", urp)
        settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text()
        # a fresh export's assets have their own GUIDs: a preloaded one would be a missing reference, which a build saves away
        self.assertIn("  preloadedAssets: []\n", settings)
        # DOTween's import adds its two defines to every build target group that lacks them
        block = re.search(r"(?m)^  scriptingDefineSymbols:\n((?:    .*\n)+)", settings)[1]
        groups = dict(line.strip().split(": ", 1) for line in block.splitlines())
        self.assertEqual(len(groups), 17)
        self.assertEqual([g for g, defines in groups.items() if not {"DOTWEEN", "DOTWEENPRO"} <= set(defines.split(";"))], [])
        # files Unity writes or deletes on its own: ignored, never tracked
        written = ["ProjectSettings/PackageManager.policy", "Assets/Editor/EditorAssetAssistant/bundle_map.tsv.meta"]
        result = subprocess.run(["git", "-C", str(ROOT), "check-ignore", "--no-index", "--verbose", "--non-matching", *written],
                                capture_output=True, text=True)
        self.assertEqual([line for line in result.stdout.splitlines() if line.startswith("::")], [])
        self.assertEqual(subprocess.run(["git", "-C", str(ROOT), "ls-files", "--", *written], capture_output=True, text=True).stdout, "")


if __name__ == "__main__":
    unittest.main()
