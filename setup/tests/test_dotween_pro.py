"""Authored archive/metadata fixtures only: no vendor implementation, game data, Unity, or network."""
import contextlib
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

STAGE = Path(__file__).resolve().parents[1] / "stages/dotween_pro.py"
SPEC = importlib.util.spec_from_file_location("dotween_stage_test", STAGE)
stage = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(stage)


def identity(path):
    return hashlib.md5(("authored fixture " + path).encode()).hexdigest()


class InstallTests(unittest.TestCase):
    def setUp(self):
        base = Path(os.environ.get("LUSTRE_TEST_TMP", str(Path(stage.paths.WORK) / "dotween_pro_tests")))
        base.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=base)
        self.addCleanup(self.temp.cleanup)
        self.home = Path(self.temp.name)
        self.project, self.work = self.home / "project", self.home / "work"
        self.project.mkdir()
        self.counter = 0

    def write(self, rel, data):
        p = self.project / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)

    def files(self):
        return {p.relative_to(self.project).as_posix(): p.read_bytes() for p in (self.project / "Assets").rglob("*") if p.is_file()}

    def package(self, extra=(), special=None, declaration=b"public bool optionalBool0, optionalBool1;", corrupt_meta=False):
        self.counter += 1
        p = self.home / ("fixture%d.unitypackage" % self.counter)
        entries = [
            (stage.PLUGIN + "/DOTween/DOTween.dll", b"MZ authored runtime fixture"),
            (stage.PRO + "/DOTweenPro.dll", b"MZ authored Pro fixture"),
            (stage.PRO + "/DOTweenAnimation.cs", b"class ToyTween { " + declaration + b" }"),
            (stage.PRO + "/DOTweenProShortcuts.cs", b"class ToyShortcuts {}"),
            (stage.PLUGIN + "/DOTween/Editor/DOTweenUpgradeManager.dll", b"MZ excluded helper"),
            (stage.PLUGIN + "/DOTween/Editor/DOTweenUpgradeManager.dll.mdb", b"excluded symbols"),
            (stage.PLUGIN + "/DOTween/Editor/DOTweenUpgradeManager.XML", b"excluded documentation"),
            (stage.PLUGIN + "/DOTweenPro Examples/Toy.prefab", b"%YAML 1.1\nexample: true\n"),
            *extra,
        ]
        with tarfile.open(p, "w:gz") as archive:
            for n, (rel, data) in enumerate(entries):
                guid = identity(rel)
                meta = ("fileFormatVersion: 2\nguid: %s\n%sDefaultImporter:\n" %
                        ("0" * 32 if corrupt_meta and n == 0 else guid, "folderAsset: yes\n" if data is None else "")).encode()
                fields = [("pathname", (rel + "\n00").encode()), ("asset.meta", meta)]
                if data is not None:
                    fields.append(("asset", data))
                for name, payload in fields:
                    member = tarfile.TarInfo(guid + "/" + name)
                    member.size = len(payload)
                    archive.addfile(member, io.BytesIO(payload))
            if special:
                archive.addfile(special)
        return p

    def install(self, package):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            stage.install(self.project, package, self.work)
        return output.getvalue()

    def legacy(self):
        self.write("Assets/Plugins/DOTween/DOTween.dll", b"old runtime")
        self.write("Assets/Plugins/DOTween/DOTween.dll.meta", b"fileFormatVersion: 2\nguid: " + b"a" * 32 + b"\nPluginImporter:\n")
        for name, guid in (("DOTweenAnimation.cs", "b"), ("DOTweenProShortcuts.cs", "c")):
            self.write("Assets/Scripts/Game/DG/Tweening/" + name, b"\xff never inspect this old implementation")
            self.write("Assets/Scripts/Game/DG/Tweening/" + name + ".meta", b"guid: " + guid.encode() * 32 + b"\n")
        self.write("Assets/Scripts/DOTweenPro/Core/ABSAnimationComponent.cs", b"\xff never inspect this old implementation")
        self.write("Assets/Scripts/DOTweenPro/Core/ABSAnimationComponent.cs.meta", b"guid: " + b"d" * 32 + b"\n")
        self.write("Assets/Toy.prefab", b"%YAML 1.1\nscript: {fileID: 11500000, guid: " + b"d" * 32 + b", type: 3}\n")

    def test_fresh_normalise_and_install_share_the_purchase_core_identity(self):
        package = self.package()
        export = self.work / "export/ExportedProject/Assets"
        script = export / "Scripts/DOTween/DG/Tweening/Core/DOTweenSettings.cs"
        script.parent.mkdir(parents=True)
        script.write_text("namespace DG.Tweening.Core { public class DOTweenSettings {} }")
        Path(str(script) + ".meta").write_text("guid: " + "a" * 32 + "\n")
        asset = export / "Settings.asset"
        asset.write_text("%YAML 1.1\n  m_Script: {fileID: 11500000, guid: " + "a" * 32 + ", type: 3}\n")
        data = self.home / "setup-data"; data.mkdir()
        # Mock only the game-origin gate; the purchase validator, script/asset planning and transaction remain real.
        import export_provenance
        from identity_transaction import digest, snapshot
        origin = self.home / "authored-dump/origin.bin"; origin.parent.mkdir(); origin.write_text("authored game-origin fixture\n")
        tool = self.home / "authored-tool/AssetRipper.bin"; tool.parent.mkdir(); tool.write_text("authored exporter fixture\n")
        provenance = {"source": {"inputs": {str(origin): digest(origin), str(tool): digest(tool)}, "tool": str(tool),
                                  "tool_files": [str(tool)], "dump": str(origin.parent), "dump_tree": snapshot(origin.parent)},
                      "output": export_provenance.output_state(export)}
        (export.parent.parent / export_provenance.RECEIPT).write_text(json.dumps(provenance))
        spec = importlib.util.spec_from_file_location("fresh_normalise_tween", STAGE.with_name("normalise_guids.py"))
        normalise = importlib.util.module_from_spec(spec); spec.loader.exec_module(normalise)
        config = SimpleNamespace(SETUP_DATA=str(data), PROJECT=str(self.project), CFG={"dotween_pro": str(package)},
                                 EXPORT_ASSETS=str(export), unity=lambda: str(self.home / "Editor/Unity"))
        with mock.patch.object(normalise, "paths", config), mock.patch.object(sys, "argv", [str(normalise.__file__)]), \
                mock.patch.object(normalise.tween_route, "current", return_value=normalise.tween_route.PRO), \
                mock.patch.object(export_provenance, "validate", return_value=provenance), contextlib.redirect_stdout(io.StringIO()):
            normalise.main()
        expected = ("fileID: 16995157, guid: " + identity(stage.PLUGIN + "/DOTween/DOTween.dll")).encode()
        self.assertIn(expected, asset.read_bytes())
        self.assertFalse((self.project / "Assets").exists())  # Normalise only reads the purchase, before installation/import.
        self.write("Assets/Settings.asset", asset.read_bytes())
        before = (self.project / "Assets/Settings.asset").read_bytes()
        self.install(package)
        installed = (self.project / stage.PLUGIN / "DOTween/DOTween.dll.meta").read_bytes()
        self.assertIn(identity(stage.PLUGIN + "/DOTween/DOTween.dll").encode(), installed)
        self.assertEqual((self.project / "Assets/Settings.asset").read_bytes(), before)
        self.assertIn("already installed", self.install(package))

    def test_cold_install_uses_exported_metadata_without_legacy_sources(self):
        export = self.work / "export/ExportedProject/Assets/Scripts/DOTweenPro/DG/Tweening"
        export.mkdir(parents=True)
        guid = identity("authored exported component")
        (export / "DOTweenVisualManager.cs.meta").write_text("guid: " + guid + "\n")
        (export / "DOTweenVisualManager.cs").write_bytes(b"\xff never inspect exported implementation")
        self.write("Assets/Toy.prefab", ("%%YAML 1.1\nscript: {fileID: 11500000, guid: %s, type: 3}\n" % guid).encode())
        package = self.package()
        self.install(package)
        expected = "fileID: %d, guid: %s" % (stage.CLASS_IDS["DOTweenVisualManager"], identity(stage.PRO + "/DOTweenPro.dll"))
        self.assertIn(expected.encode(), (self.project / "Assets/Toy.prefab").read_bytes())
        # Persisted identities support reruns after the developer removes export scratch.
        shutil.rmtree(self.work / "export")
        self.assertIn("already installed", self.install(package))

    def test_ambiguous_export_metadata_refuses_before_install(self):
        export = self.work / "export/ExportedProject/Assets/Scripts/DOTweenPro"
        for name in ("first", "second"):
            folder = export / name
            folder.mkdir(parents=True)
            (folder / "DOTweenVisualManager.cs.meta").write_text("guid: " + identity(name) + "\n")
        with self.assertRaisesRegex(ValueError, "ambiguous exported class metadata"):
            self.install(self.package())
        self.assertEqual(self.files(), {})

    def test_fresh_metadata_references_backups_and_idempotence(self):
        self.legacy()
        package = self.package()
        self.install(package)
        a = self.project / "Assets"
        self.assertEqual(stage.meta_guid((a / "Plugins/Demigiant/DOTween/DOTween.dll.meta").read_bytes(), "dll"), "a" * 32)
        self.assertEqual(stage.meta_guid((a / "DOTweenProSources/DOTweenAnimation.cs.meta").read_bytes(), "source"), "b" * 32)
        self.assertIn(b"optionalBool1 = true;", (a / "DOTweenProSources/DOTweenAnimation.cs").read_bytes())
        self.assertIn(("fileID: %d, guid: %s" % (stage.CLASS_IDS["Core.ABSAnimationComponent"], identity(stage.PRO + "/DOTweenPro.dll"))).encode(), (a / "Toy.prefab").read_bytes())
        self.assertFalse(list(a.rglob("DOTweenUpgradeManager*")))
        self.assertFalse((a / "Plugins/Demigiant/DOTweenPro Examples").exists())
        backups = list((self.project / "_dotween_aside").iterdir())
        self.assertEqual(len(backups), 1)
        self.assertEqual((backups[0] / "Assets/Plugins/DOTween/DOTween.dll").read_bytes(), b"old runtime")
        before = {str(p): p.stat().st_mtime_ns for p in self.project.rglob("*") if p.is_file()}
        self.assertIn("already installed", self.install(package))
        self.assertEqual(before, {str(p): p.stat().st_mtime_ns for p in self.project.rglob("*") if p.is_file()})

    def test_previous_install_preserves_assembly_definitions_and_removes_upgrade_helper(self):
        self.legacy()
        for base in ("Assets/Plugins/DOTween", "Assets/Scripts/DOTweenPro"):
            self.write(base + "/Toy.asmdef", b'{"name":"Owned.Assembly"}')
            self.write(base + "/AssemblyInfo.cs", b"// Authored owner file, kept verbatim.")
            self.write(base + "/local-notes.txt", b"Authored local notes.")
        self.write("Assets/Plugins/DOTween/Editor/DOTweenUpgradeManager.dll", b"MZ old-layout helper")
        package = self.package()
        self.install(package)
        self.write(stage.PLUGIN + "/DOTween.Modules.asmdef", b'{"name":"Toy.Modules"}')
        self.write(stage.PLUGIN + "/DOTween/Editor/DOTweenUpgradeManager.dll", b"MZ previous helper")
        self.write(stage.PLUGIN + "/DOTween/Editor/DOTweenUpgradeManager.XML", b"previous helper documentation")
        self.write(stage.SOURCES + "/DOTweenAnimation.cs", b"locally modified source before reinstall")
        self.install(package)
        self.assertEqual((self.project / stage.PLUGIN / "DOTween.Modules.asmdef").read_bytes(), b'{"name":"Toy.Modules"}')
        for base in ("Assets/Plugins/DOTween", "Assets/Scripts/DOTweenPro"):
            self.assertEqual((self.project / base / "Toy.asmdef").read_bytes(), b'{"name":"Owned.Assembly"}')
            self.assertEqual((self.project / base / "AssemblyInfo.cs").read_bytes(), b"// Authored owner file, kept verbatim.")
            self.assertEqual((self.project / base / "local-notes.txt").read_bytes(), b"Authored local notes.")
        self.assertFalse(list((self.project / "Assets").rglob("DOTweenUpgradeManager*")))
        self.assertTrue(any(p.read_bytes() == b"locally modified source before reinstall" for p in (self.project / "_dotween_aside").rglob("DOTweenAnimation.cs")))

    def test_adopts_complete_install_without_old_manifest(self):
        package = self.package()
        self.install(package)
        (self.work / "dotween_pro/install.json").unlink()
        before = self.files()
        self.install(package)
        self.assertEqual(before, self.files())
        self.assertIn("already installed", self.install(package))

    def test_unknown_referenced_legacy_type_fails_without_reading_its_body(self):
        self.write("Assets/Scripts/DOTweenPro/OwnedComponent.cs", b"\xff authored body never inspected")
        self.write("Assets/Scripts/DOTweenPro/OwnedComponent.cs.meta", b"guid: " + b"e" * 32 + b"\n")
        package = self.package()
        self.install(package)  # An unrelated, unreferenced owner script remains in its folder.
        self.assertTrue((self.project / "Assets/Scripts/DOTweenPro/OwnedComponent.cs").is_file())
        self.write("Assets/Unknown.prefab", b"%YAML 1.1\nscript: {fileID: 11500000, guid: " + b"e" * 32 + b", type: 3}\n")
        before = self.files()
        with self.assertRaisesRegex(ValueError, "no reviewed DOTween DLL mapping"):
            self.install(package)
        self.assertEqual(before, self.files())

    def test_legacy_owner_folder_metadata_keeps_its_identity(self):
        rel = stage.PLUGIN + "/DOTween"
        old_meta = ("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n" % identity(rel)).encode()
        self.write("Assets/Plugins/DOTween/local-notes.txt", b"Owned notes in the preserved old folder.")
        self.write("Assets/Plugins/DOTween.meta", old_meta)
        self.install(self.package(extra=((rel, None),)))
        self.assertEqual((self.project / "Assets/Plugins/DOTween.meta").read_bytes(), old_meta)
        self.assertNotEqual(stage.meta_guid((self.project / (rel + ".meta")).read_bytes(), "new folder"), identity(rel))

    def test_bad_package_is_rejected_before_any_project_write(self):
        self.legacy()
        before = self.files()
        for extra in (((stage.PLUGIN + "/../escape.cs", b"bad"),), ((stage.PLUGIN + "/NUL.cs", b"bad"),),
                      ((stage.PLUGIN + "/Toy.txt", b"one"), (stage.PLUGIN + "/toy.txt", b"two"))):
            with self.subTest(extra=extra), self.assertRaises(ValueError):
                self.install(self.package(extra=extra))
            self.assertEqual(before, self.files())
        with self.assertRaises(ValueError):
            self.install(self.package(corrupt_meta=True))
        self.assertEqual(before, self.files())
        with self.assertRaises(ValueError):
            self.install(self.package(declaration=b"public bool unsupportedDeclaration;"))
        self.assertEqual(before, self.files())
        self.assertFalse((self.project / "_dotween_aside").exists())

    def test_archive_links_and_duplicate_members_are_refused(self):
        for kind in (tarfile.SYMTYPE, tarfile.LNKTYPE):
            member = tarfile.TarInfo("e" * 32 + "/asset")
            member.type, member.linkname = kind, "/outside"
            with self.subTest(kind=kind), self.assertRaises(ValueError):
                self.install(self.package(special=member))
        duplicate = tarfile.TarInfo(identity(stage.PRO + "/DOTweenPro.dll") + "/asset")
        with self.assertRaises(ValueError):
            self.install(self.package(special=duplicate))
        self.assertFalse((self.project / "Assets").exists())

    def test_target_symlink_and_destination_directory_conflict_are_refused(self):
        outside = self.home / "outside"
        outside.mkdir()
        (self.project / "Assets").mkdir()
        (self.project / stage.SOURCES).symlink_to(outside, target_is_directory=True)
        with self.assertRaises(ValueError):
            self.install(self.package())
        self.assertEqual(list(outside.iterdir()), [])
        (self.project / stage.SOURCES).unlink()
        (self.project / stage.PRO / "DOTweenPro.dll").mkdir(parents=True)
        with self.assertRaises(ValueError):
            self.install(self.package())
        self.assertFalse((self.project / "_dotween_aside").exists())

    def test_failed_write_restores_original_assets(self):
        self.legacy()
        before = self.files()
        original, calls = stage.atomic_write, 0
        def fail_second(path, data):
            nonlocal calls
            calls += 1
            if calls == 2:
                raise OSError("authored injected write failure")
            return original(path, data)
        with mock.patch.object(stage, "atomic_write", side_effect=fail_second), self.assertRaises(OSError):
            self.install(self.package())
        self.assertEqual(before, self.files())
        self.assertFalse((self.work / "dotween_pro/install.json").exists())

    def test_editor_outputs_share_validation_manifest_and_repeat_install(self):
        editor = stage.PLUGIN + "/DOTween/Editor/DOTweenEditor.dll"
        helper = "Assets/Plugins/LustreEditorCompatibility/Editor/Lustre.EditorCompatibility.dll"
        package = self.package(extra=((editor, b"MZ authored Editor fixture"),))
        def transform(files):
            self.assertEqual(files[editor], b"MZ authored Editor fixture")
            files[editor] = b"MZ authored metadata redirect output"
            files[helper] = b"MZ authored helper output"
            files[helper + ".meta"] = ("guid: " + identity(helper) + "\n").encode()
            return {"fixture": True}
        stage.install(self.project, package, self.work, transform)
        self.assertEqual((self.project / editor).read_bytes(), b"MZ authored metadata redirect output")
        record = json.loads((self.work / "dotween_pro/install.json").read_text())
        self.assertEqual(record["editor_compatibility"], {"fixture": True})
        self.assertEqual(record["files"][helper], hashlib.sha256(b"MZ authored helper output").hexdigest())
        before = self.files()
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            stage.install(self.project, package, self.work, transform)
        self.assertIn("already installed", output.getvalue())
        self.assertEqual(self.files(), before)

    def test_editor_preparation_failure_precedes_every_asset_write(self):
        self.legacy()
        before = self.files()
        def transform(files):
            files["Assets/Plugins/AnUninstalledHelper.dll"] = b"authored pending helper"
            raise RuntimeError("authored compiler/metadata refusal")
        with self.assertRaises(RuntimeError):
            stage.install(self.project, self.package(), self.work, transform)
        self.assertEqual(self.files(), before)
        self.assertFalse((self.project / "_dotween_aside").exists())
        self.assertFalse((self.work / "dotween_pro/install.json").exists())

    def test_editor_helper_write_failure_rolls_back_vendor_and_helper(self):
        self.legacy()
        helper = "Assets/Plugins/LustreEditorCompatibility/Editor/Lustre.EditorCompatibility.dll"
        self.write(helper, b"authored previous helper")
        self.write(helper + ".meta", ("guid: " + identity(helper) + "\n").encode())
        before = self.files()
        def transform(files):
            files[helper] = b"authored replacement helper"
            files[helper + ".meta"] = ("guid: " + identity(helper) + "\n").encode()
            return {"fixture": True}
        original = stage.atomic_write
        def fail_metadata(path, data):
            if path.as_posix().endswith(helper + ".meta"):
                raise OSError("authored helper-meta write failure after helper replacement")
            original(path, data)
        # Force the meta through the transaction as well as the helper DLL.
        self.write(helper + ".meta", ("guid: " + identity(helper) + "\n# old metadata\n").encode())
        before = self.files()
        with mock.patch.object(stage, "atomic_write", side_effect=fail_metadata), self.assertRaises(OSError):
            stage.install(self.project, self.package(), self.work, transform)
        self.assertEqual(self.files(), before)
        self.assertFalse((self.work / "dotween_pro/install.json").exists())

    def test_editor_outputs_receive_normal_destination_validation(self):
        self.legacy()
        before = self.files()
        def transform(files):
            files["Assets/../outside.dll"] = b"authored refused output"
            return {"fixture": True}
        with self.assertRaises(ValueError):
            stage.install(self.project, self.package(), self.work, transform)
        self.assertEqual(self.files(), before)
        self.assertFalse((self.home / "outside.dll").exists())

    def test_finished_setup_schedules_editor_compatibility_upgrade(self):
        self.work.mkdir()
        (self.work / "state.json").write_text(json.dumps({"dotween_pro": {"done": "authored previous run", "version": 1}}))
        config = self.home / "config.json"
        config.write_text(json.dumps({"work": str(self.work), "dotween_pro": str(self.package())}))
        runtime = self.home / "runtime"
        runtime.mkdir()
        result = subprocess.run([sys.executable, "-I", str(STAGE.parents[1] / "setup.py"), "--plan"],
            env=dict(os.environ, BDSP_SETUP_CONFIG=str(config), XDG_RUNTIME_DIR=str(runtime)),
            text=True, capture_output=True, check=True)
        self.assertRegex(result.stdout, r"UPDATE\s+dotween_pro\s+version 1 -> 2")
        self.assertRegex(result.stdout, r"RUN\s+dotween_pro\s")
        self.assertEqual(json.loads((self.work / "state.json").read_text())["dotween_pro"]["version"], 1)

    def test_setup_flag_persists_and_stage_order_precedes_startup(self):
        package = self.package()
        config = self.home / "config.json"
        runtime = self.home / "runtime"
        runtime.mkdir()
        env = dict(os.environ, BDSP_SETUP_CONFIG=str(config), XDG_RUNTIME_DIR=str(runtime))
        setup = STAGE.parents[1] / "setup.py"
        result = subprocess.run([sys.executable, "-I", str(setup), "--dotween-pro", str(package), "--work", str(self.work),
                                 "--only", "dotween_pro", "--plan"], env=env, text=True, capture_output=True, check=True)
        self.assertEqual(json.loads(config.read_text())["dotween_pro"], str(package))
        self.assertIn("RUN  dotween_pro", result.stdout)
        listed = subprocess.run([sys.executable, "-I", str(setup), "--list"], env=env, text=True, capture_output=True, check=True).stdout
        self.assertLess(listed.index("wwise "), listed.index("dotween_pro "))
        self.assertLess(listed.index("dotween_pro "), listed.index("startup "))


if __name__ == "__main__":
    unittest.main()
