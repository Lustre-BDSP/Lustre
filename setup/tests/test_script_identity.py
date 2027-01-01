"""Authored export/SDK fixtures; no game dump, vendor source or Unity needed."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import script_identity as identity
import asset_identity
import export_provenance
from identity_transaction import digest, snapshot


class ScriptIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.project = self.root / "project"
        self.export = self.root / "export/ExportedProject/Assets"
        self.editor = self.root / "Editor/Unity"
        self.builtins = self.editor.parent / "Data/Resources/PackageManager/BuiltInPackages"
        self.package = self.builtins / "com.unity.ugui"
        self.write(self.package / "package.json", json.dumps({"name": "com.unity.ugui", "version": "7.0.0"}))
        self.lock = self.project / "Packages/packages-lock.json"
        self.write(self.lock, json.dumps({"dependencies": {"com.unity.ugui": {"source": "builtin", "version": "7.0.0"}}}))
        self.source = self.export / "Scripts/UnityEngine.UI/Toy.cs"
        self.target = self.package / "Runtime/Toy.cs"
        self.cs(self.source, "UnityEngine.UI", "a")
        self.cs(self.target, "UnityEngine.UI", "b")
        self.asset = self.export / "Prefabs/Fixture.prefab"
        self.write(self.asset, "%YAML 1.1\nToy:\n  m_Script: {fileID: 11500000, guid: " + "a" * 32 + ", type: 3}\n")

    def write(self, path, text):
        path.parent.mkdir(parents=True, exist_ok=True); path.write_text(text, encoding="utf-8")

    def cs(self, path, namespace, guid):
        self.write(path, "// namespace Misleading.Comment {\n" + ("namespace " + namespace + ";\n" if namespace else "") +
                   "public class " + path.stem + " {}\n")
        self.write(Path(str(path) + ".meta"), "fileFormatVersion: 2\nguid: " + guid * 32 + "\n")

    def plan(self, wwise=None):
        return identity.build_map(self.export, self.project, self.editor, wwise)

    def test_md4_public_vectors_and_unity_observed_dll_identity(self):
        vectors = {b"": "31d6cfe0d16ae931b73c59d7e0c089c0", b"a": "bde52cb31de33e46245e05fbdbd6fb24",
                   b"abc": "a448017aaf21d8525fc10ae87aa6729d", b"message digest": "d9130a8164549fe818874806e1c7014b",
                   b"abcdefghijklmnopqrstuvwxyz": "d79e1c308aa5bbcdeea8ed63df412da9",
                   b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789": "043f8582f241db351ce627e153e7f0e4",
                   b"1234567890" * 8: "e33b4ddc9c38f2199c3e7b164fcc0536"}
        for raw, digest in vectors.items():
            self.assertEqual(identity.md4(raw).hex(), digest)
        # Independently observed with AssetDatabase.TryGetGUIDAndLocalFileIdentifier on the installed SDK MonoScript.
        self.assertEqual(identity.dll_file_id("DG.Tweening.Core.DOTweenSettings"), 16995157)

    def test_package_identity_uses_installed_meta_and_only_used_types(self):
        unused = self.export / "Scripts/UnityEngine.UI/Unused.cs"; self.cs(unused, "UnityEngine.UI", "c")
        mapping, report = self.plan()
        self.assertEqual(mapping, {(b"a" * 32, b"11500000"): (b"b" * 32, b"11500000")})
        self.assertEqual([r["type"] for r in report["types"]], ["UnityEngine.UI.Toy"])
        self.assertEqual(report["yaml_files"], 1)
        # No cache, script_refs table, reference project, or Main project import exists in this fixture.
        self.assertFalse((self.project / "Library").exists())

    def test_document_only_yaml_reference_reaches_sdk_mapping(self):
        # A prefab that starts at `--- !u!` (with or without a BOM) is YAML for identity rendering,
        # so SDK discovery must read it too, even when another ordinary %YAML asset is present.
        ref = "Toy:\n  m_Script: {fileID: 11500000, guid: " + "a" * 32 + ", type: 3}\n"
        for prefix in ("", "﻿"):
            with self.subTest(bom=bool(prefix)):
                self.write(self.asset, prefix + "--- !u!114 &1\n" + ref)
                self.write(self.export / "Prefabs/Other.prefab", "%YAML 1.1\nOther:\n  m_Name: x\n")
                mapping, report = self.plan()
                self.assertEqual(mapping, {(b"a" * 32, b"11500000"): (b"b" * 32, b"11500000")})
                self.assertEqual(report["yaml_files"], 2)
        self.assertIs(identity.unity_yaml, asset_identity.unity_yaml)

    def test_wrong_or_missing_package_and_ambiguous_source_fail(self):
        self.write(self.package / "package.json", json.dumps({"name": "com.unity.ugui", "version": "6.0.0"}))
        with self.assertRaisesRegex(ValueError, "does not match"):
            self.plan()
        self.write(self.package / "package.json", json.dumps({"name": "com.unity.ugui", "version": "7.0.0"}))
        self.cs(self.package / "Runtime/Duplicate/Toy.cs", "UnityEngine.UI", "c")
        with self.assertRaisesRegex(ValueError, "found 2"):
            self.plan()

    def test_wwise_reads_configured_sdk_but_keeps_canonical_target_meta(self):
        exported = self.export / "Scripts/Assembly-CSharp/AkToy.cs"; self.cs(exported, "", "c")
        target = self.project / "Assets/Wwise/Deployment/Components/AkToy.cs"
        self.write(Path(str(target) + ".meta"), "guid: " + "d" * 32 + "\n")
        sdk = self.root / "builder-sdk"
        self.cs(sdk / "Assets/Wwise/Deployment/Components/AkToy.cs", "", "e")
        self.write(self.asset, self.asset.read_text() + "  sdk: {fileID: 11500000, guid: " + "c" * 32 + ", type: 3}\n")
        mapping, _report = self.plan(sdk)
        self.assertEqual(mapping[(b"c" * 32, b"11500000")], (b"d" * 32, b"11500000"))
        with self.assertRaisesRegex(ValueError, "Wwise SDK source"):
            self.plan(self.root / "missing-sdk")

    def test_dll_identity_uses_actual_meta_and_type_hash(self):
        self.cs(self.export / "Scripts/DOTween/DOTweenSettings.cs", "DG.Tweening.Core", "c")
        plugin = self.project / identity.DLL_TYPES[("DOTween", "DG.Tweening.Core.DOTweenSettings")]
        self.write(plugin, "authored runtime fixture")
        self.write(Path(str(plugin) + ".meta"), "guid: " + "d" * 32 + "\n")
        self.write(self.asset, "%YAML 1.1\n  m_Script: {fileID: 11500000, guid: " + "c" * 32 + ", type: 3}\n")
        mapping, _report = self.plan()
        self.assertEqual(mapping[(b"c" * 32, b"11500000")], (b"d" * 32, b"16995157"))
        self.cs(self.export / "Scripts/DOTween/Unsupported.cs", "DG.Tweening", "e")
        self.write(self.asset, self.asset.read_text() + "  other: {fileID: 11500000, guid: " + "e" * 32 + ", type: 3}\n")
        with self.assertRaisesRegex(ValueError, "unsupported serialized DLL"):
            self.plan()

    def test_bad_fileid_missing_target_duplicate_guid_and_consumed_export_refuse(self):
        before = self.asset.read_text()
        self.write(self.asset, before.replace("11500000", "123"))
        with self.assertRaisesRegex(ValueError, "unexpected exported MonoScript fileID"):
            self.plan()
        self.write(self.asset, before)
        Path(str(self.target) + ".meta").unlink()
        with self.assertRaises(FileNotFoundError):self.plan()
        self.cs(self.target, "UnityEngine.UI", "b")
        self.cs(self.export / "Scripts/UnityEngine.UI/Duplicate.cs", "UnityEngine.UI", "a")
        with self.assertRaisesRegex(ValueError, "duplicate exported script GUID"):
            self.plan()
        self.asset.unlink()
        with self.assertRaisesRegex(ValueError, "no YAML assets"):
            self.plan()

    def test_game_class_is_unchanged_and_comment_namespace_is_ignored(self):
        self.cs(self.export / "Scripts/Assembly-CSharp/ToyGame.cs", "Example.Game", "c")
        self.cs(self.export / "Scripts/Assembly-CSharp/AkGameOnly.cs", "", "d")
        self.write(self.asset, self.asset.read_text() + "  game: {fileID: 11500000, guid: " + "c" * 32 + ", type: 3}\n" +
                   "  otherGame: {fileID: 11500000, guid: " + "d" * 32 + ", type: 3}\n")
        mapping, _ = self.plan()
        self.assertNotIn((b"c" * 32, b"11500000"), mapping)
        self.assertNotIn((b"d" * 32, b"11500000"), mapping)
        self.assertEqual(identity.primary_type(self.source), "UnityEngine.UI.Toy")

    def test_used_wwise_source_with_missing_canonical_meta_still_refuses(self):
        self.cs(self.export / "Scripts/Assembly-CSharp/AkToy.cs", "", "c")
        sdk = self.root / "builder-sdk"
        self.cs(sdk / "Assets/Wwise/Deployment/Components/AkToy.cs", "", "d")
        self.write(self.asset, self.asset.read_text() + "  sdk: {fileID: 11500000, guid: " + "c" * 32 + ", type: 3}\n")
        with self.assertRaisesRegex(ValueError, "canonical .meta"):
            self.plan(sdk)

    def stage(self, dry=False):
        spec = importlib.util.spec_from_file_location("normalise_fixture", LIB.parent / "stages/normalise_guids.py")
        stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
        data = self.root / "setup-data"; data.mkdir(exist_ok=True)
        # The authored fixture replaces only game-origin provenance. SDK resolution, staging, publication and GUID rules
        # below are the real implementations, and no inherited GUID table is created.
        origin = self.root / "authored-dump/origin.bin"
        receipt = self.export.parent.parent / export_provenance.RECEIPT
        if not origin.exists():self.write(origin, "authored game-origin fixture\n")
        tool = self.root / "authored-tool/AssetRipper.bin"; self.write(tool, "authored exporter fixture\n")
        provenance = {"source": {"inputs": {str(origin): digest(origin), str(tool): digest(tool)}, "tool": str(tool),
                                  "tool_files": [str(tool)], "dump": str(origin.parent), "dump_tree": snapshot(origin.parent)},
                      "output": export_provenance.output_state(self.export)}
        if not receipt.exists():receipt.write_text(json.dumps(provenance))
        config = SimpleNamespace(SETUP_DATA=str(data), PROJECT=str(self.project), CFG={},
                                 EXPORT_ASSETS=str(self.export), unity=lambda: str(self.editor))
        args = [str(stage.__file__)] + (["--dry"] if dry else [])
        with mock.patch.object(stage, "paths", config), mock.patch.object(sys, "argv", args), \
                mock.patch.object(export_provenance, "validate", return_value=provenance), contextlib.redirect_stdout(io.StringIO()):
            stage.main()

    def test_actual_normalise_stage_rewrites_from_metadata_and_reruns_without_table(self):
        self.write(Path(str(self.asset) + ".meta"), "guid: " + "e" * 32 + "\n")
        before = self.asset.read_bytes()
        self.stage(dry=True)
        self.assertEqual(self.asset.read_bytes(), before)
        self.stage()
        self.assertIn(b"b" * 32, self.asset.read_bytes()); self.assertNotIn(b"a" * 32, self.asset.read_bytes())
        self.assertIn(asset_identity.stable_guid("Prefabs/Fixture.prefab").encode(), Path(str(self.asset) + ".meta").read_bytes())
        marker = self.export.parent.parent / "NORMALISED"; self.assertTrue(marker.is_file())
        after = self.asset.read_bytes(); marker.unlink(); self.stage()
        self.assertEqual(self.asset.read_bytes(), after)

    def test_preflight_failure_leaves_export_metas_and_yaml_untouched(self):
        meta = Path(str(self.asset) + ".meta"); self.write(meta, "guid: " + "e" * 32 + "\n")
        original = (meta.read_bytes(), self.asset.read_bytes())
        Path(str(self.target) + ".meta").unlink()
        with self.assertRaisesRegex(SystemExit, "script identity preflight"):
            self.stage()
        self.assertEqual((meta.read_bytes(), self.asset.read_bytes()), original)
        self.assertFalse((self.export.parent.parent / "NORMALISED").exists())


if __name__ == "__main__":
    unittest.main()
