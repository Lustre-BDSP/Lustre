"""Authored fresh-export fixtures for deterministic identity planning; no game or SDK payloads."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest import mock
import unicodedata
import uuid

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import asset_identity as identity
from identity_transaction import snapshot


class AssetIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name) / "Assets"; self.root.mkdir()
        probe = self.root / "CaseProbe"; probe.mkdir()
        self.case_sensitive = not (self.root / "caseprobe").exists(); probe.rmdir()
        self.mapping = {(b"d" * 32, b"11500000"): (b"b" * 32, b"16995157")}
        self.write("Scripts/Example/Script.cs", "namespace Example { class Script {} }\n")
        self.write("Scripts/Example/Script.cs.meta", "guid: " + "d" * 32 + "\n")
        self.write("Textures/Opaque.bin", b"\0opaque bytes\xff")
        self.meta("Textures/Opaque.bin", "a")
        self.write("Prefabs/Fixture.prefab", "%YAML 1.1\nFixture:\n"
                   "  texture: {fileID: 2800000, guid: " + "a" * 32 + ", type: 3}\n"
                   "  m_Script: {fileID: 11500000, guid: " + "d" * 32 + ", type: 3}\n"
                   "  missing: {fileID: 11500000, guid: " + "7" * 32 + ", type: 3}\n")
        self.meta("Prefabs/Fixture.prefab", "c", "  source: {fileID: 2800000, guid: " + "a" * 32 + ", type: 3}\n")
        self.write("StreamingAssets/unity.data", b"stream without a meta")
        (self.root / "Empty").mkdir()

    def write(self, relative, data):
        path = self.root / relative; path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data.encode() if isinstance(data, str) else data)
        return path

    def meta(self, relative, letter, extra=""):
        return self.write(relative + ".meta", "fileFormatVersion: 2\nguid: " + letter * 32 + "\nDefaultImporter:\n" + extra)

    def plan(self, **kwargs):
        return identity.plan(self.root, self.mapping, **kwargs)

    def test_uuid_contract_is_independent_of_case_and_uses_separate_folder_domain(self):
        name = "Materials/Caf\u00e9.mat"
        raw = hashlib.sha1(uuid.NAMESPACE_OID.bytes + ("Lustre.Asset:" + name.casefold()).encode()).digest()
        expected = bytearray(raw[:16]); expected[6] = (expected[6] & 15) | 80; expected[8] = (expected[8] & 63) | 128
        self.assertEqual(identity.stable_guid(name), uuid.UUID(bytes=bytes(expected)).hex)
        self.assertEqual(identity.stable_guid(name.upper()), identity.stable_guid(unicodedata.normalize("NFD", name)))
        self.assertNotEqual(identity.stable_guid("Textures"), identity.stable_guid("Textures", "folder"))

    def test_plan_is_read_only_and_preparation_rewrites_asset_and_script_and_metadata_references(self):
        before = snapshot(self.root); prepared = self.plan(preserved_guids=["b" * 32])
        self.assertEqual(snapshot(self.root), before)
        self.assertEqual(json.loads(json.dumps(prepared)), prepared)
        new_guid = identity.stable_guid("Textures/Opaque.bin")
        result = identity.apply(self.root, prepared)
        self.assertIs(result, prepared)
        self.assertEqual(snapshot(self.root), prepared["after"])
        self.assertEqual((self.root / "Textures/Opaque.bin").read_bytes(), b"\0opaque bytes\xff")
        data = (self.root / "Prefabs/Fixture.prefab").read_bytes()
        self.assertIn(new_guid.encode(), data)
        self.assertIn(b"fileID: 16995157, guid: " + b"b" * 32, data)
        self.assertIn(b"fileID: 11500000, guid: " + b"7" * 32, data)
        self.assertIn(new_guid.encode(), (self.root / "Prefabs/Fixture.prefab.meta").read_bytes())
        self.assertEqual((self.root / "Scripts/Example/Script.cs.meta").read_bytes(), b"guid: " + b"d" * 32 + b"\n")
        self.assertTrue((self.root / "StreamingAssets/unity.data.meta").is_file())
        self.assertIn(b"folderAsset: yes", (self.root / "Empty.meta").read_bytes())
        self.assertEqual(result["counts"]["new_asset_metas"], 1)

    def test_yaml_without_directive_header_and_with_bom_is_rewritten(self):
        reference = "  texture: {fileID: 2800000, guid: " + "a" * 32 + ", type: 3}\n"
        for name, head in (("Prefabs/Document.prefab", b"--- !u!1 &100\n"), ("Prefabs/Bom.prefab", b"\xef\xbb\xbf--- !u!1 &100\n"),
                           ("Prefabs/BomYaml.prefab", b"\xef\xbb\xbf%YAML 1.1\n")):
            self.write(name, head + reference.encode())
        self.write("Textures/Plain.txt", reference)
        identity.prepare(self.root, self.mapping)
        new_guid = identity.stable_guid("Textures/Opaque.bin").encode()
        for name in ("Prefabs/Document.prefab", "Prefabs/Bom.prefab", "Prefabs/BomYaml.prefab"):
            with self.subTest(name=name):
                data = (self.root / name).read_bytes()
                self.assertIn(b"fileID: 2800000, guid: " + new_guid, data)
                self.assertNotIn(b"a" * 32, data)
        self.assertEqual((self.root / "Textures/Plain.txt").read_text(), reference)

    def test_new_fresh_export_random_guids_produce_the_same_normalized_tree(self):
        other = Path(self.temp.name) / "other"; shutil.copytree(self.root, other)
        for path in other.rglob("*"):
            if path.is_file() and "Scripts" not in path.relative_to(other).parts:
                raw = path.read_bytes().replace(b"a" * 32, b"e" * 32).replace(b"c" * 32, b"f" * 32)
                path.write_bytes(raw)
        identity.prepare(self.root, self.mapping)
        identity.prepare(other, self.mapping)
        self.assertEqual(snapshot(self.root), snapshot(other))

    def test_replanning_normalized_tree_is_a_byte_preserving_noop(self):
        identity.prepare(self.root, self.mapping)
        before = snapshot(self.root)
        second = identity.prepare(self.root, self.mapping)
        self.assertEqual(snapshot(self.root), before)
        self.assertEqual(second["counts"]["file_writes"], 0)
        self.assertEqual(second["counts"]["new_asset_metas"], 0)
        self.assertEqual(second["counts"]["new_folder_metas"], 0)

    def twins(self, conflict=False):
        self.write("SharedAssets/Games/A.asset", b"A"); self.meta("SharedAssets/Games/A.asset", "e")
        self.write("sharedassets/common/B.asset", b"B"); self.meta("sharedassets/common/B.asset", "f")
        self.meta("SharedAssets", "8", "  extra: keep\n")
        self.meta("sharedassets", "9", "  extra: " + ("different" if conflict else "keep") + "\n")
        data = (self.root / "Prefabs/Fixture.prefab").read_text()
        self.write("Prefabs/Fixture.prefab", data + "  folderA: {fileID: 102900000, guid: " + "8" * 32 + ", type: 3}\n"
                   "  folderB: {fileID: 102900000, guid: " + "9" * 32 + ", type: 3}\n")

    def test_directory_case_twins_merge_and_all_folder_references_map_to_one_identity(self):
        if not self.case_sensitive:self.skipTest("fixture needs a case-sensitive filesystem")
        self.twins(); before = snapshot(self.root); prepared = self.plan()
        self.assertEqual(snapshot(self.root), before)
        self.assertIn({"source": "sharedassets", "path": "SharedAssets"}, prepared["case_moves"])
        identity.apply(self.root, prepared)
        self.assertTrue((self.root / "SharedAssets/Games/A.asset").is_file())
        self.assertTrue((self.root / "SharedAssets/common/B.asset").is_file())
        self.assertFalse((self.root / "sharedassets").exists())
        self.assertFalse((self.root / "sharedassets.meta").exists())
        folder_guid = identity.stable_guid("SharedAssets", "folder").encode()
        self.assertEqual((self.root / "Prefabs/Fixture.prefab").read_bytes().count(folder_guid), 2)
        self.assertIn(folder_guid, (self.root / "SharedAssets.meta").read_bytes())
        self.assertEqual({r["after"] for r in prepared["guid_map"] if r["before"] in {"8" * 32, "9" * 32}}, {folder_guid.decode()})

    def test_conflicting_case_twin_folder_metadata_refuses_without_mutation(self):
        if not self.case_sensitive:self.skipTest("fixture needs a case-sensitive filesystem")
        self.twins(conflict=True); before = snapshot(self.root)
        with self.assertRaisesRegex(ValueError, "conflicting content"):self.plan()
        self.assertEqual(snapshot(self.root), before)

    def test_unknown_reference_kinds_are_retained_and_not_reclassified_as_provider_guids(self):
        old = (self.root / "Prefabs/Fixture.prefab").read_text()
        refs = [("again", 11500000, "7" * 32), ("outside", 2800000, "6" * 32),
                ("builtin", 2800000, "0000000000000000e000000000000000"),
                ("atlas", 687078895, identity.ATLAS_PLACEHOLDER), ("null", 0, "0" * 32)]
        self.write("Prefabs/Fixture.prefab", old + "".join("  %s: {fileID: %d, guid: %s, type: 3}\n" % r for r in refs))
        prepared = self.plan(); rows = prepared["preserved_references"]
        missing = [r for r in rows if r["guid"] == "7" * 32]
        self.assertEqual(len(missing), 1); self.assertEqual(missing[0]["kind"], "missing-script"); self.assertEqual(missing[0]["count"], 2)
        self.assertTrue({"missing-script", "external-preserved", "builtin", "atlas-placeholder", "null"} <= {r["kind"] for r in rows})
        identity.apply(self.root, prepared)
        data = (self.root / "Prefabs/Fixture.prefab").read_text()
        for name, file_id, guid in refs:
            with self.subTest(field=name):   # the whole reference at its own field, not only its GUID somewhere
                self.assertEqual(data.count("\n  %s: " % name), 1)
                self.assertIn("\n  %s: {fileID: %d, guid: %s, type: 3}\n" % (name, file_id, guid), data)

    def test_generated_collisions_with_sdk_or_unresolved_reference_guids_refuse(self):
        original = identity.stable_guid
        for reserved, extra in [("b" * 32, ["b" * 32]), ("7" * 32, [])]:
            def collision(relative, kind="asset"):
                return reserved if relative == "Textures/Opaque.bin" and kind == "asset" else original(relative, kind)
            before = snapshot(self.root)
            with self.subTest(reserved=reserved), mock.patch.object(identity, "stable_guid", collision), self.assertRaisesRegex(ValueError, "collides"):
                self.plan(preserved_guids=extra)
            self.assertEqual(snapshot(self.root), before)

    def test_duplicate_raw_asset_folder_or_script_guids_refuse_before_changes(self):
        for relative in ["Prefabs/Fixture.prefab", "Textures", "Textures/Opaque.bin"]:
            with self.subTest(relative=relative):
                meta = self.root / (relative + ".meta"); saved = meta.read_bytes() if meta.exists() else None
                self.meta(relative, "d" if relative == "Textures/Opaque.bin" else "a")
                before = snapshot(self.root)
                with self.assertRaisesRegex(ValueError, "raw GUID"):self.plan()
                self.assertEqual(snapshot(self.root), before)
                if saved is None:meta.unlink()
                else:meta.write_bytes(saved)

    def test_raw_asset_and_folder_guids_cannot_alias_preserved_sdk_or_base_identity(self):
        self.meta("Textures", "e")
        before = snapshot(self.root)
        for guid in ("a" * 32, "e" * 32):
            with self.subTest(guid=guid), self.assertRaisesRegex(ValueError, "aliases a preserved SDK/base identity"):
                self.plan(preserved_guids=[guid])
            self.assertEqual(snapshot(self.root), before)

    def test_case_colliding_files_and_file_directory_pairs_refuse(self):
        if not self.case_sensitive:self.skipTest("fixture needs a case-sensitive filesystem")
        twin = self.write("Textures/opaque.bin", b"collision"); before = snapshot(self.root)
        with self.assertRaisesRegex(ValueError, "case-colliding"):self.plan()
        self.assertEqual(snapshot(self.root), before); twin.unlink()
        directory = self.root / "Textures/OPAQUE.BIN"; directory.mkdir()
        with self.assertRaisesRegex(ValueError, "case-colliding"):self.plan()

    def test_invalid_or_orphan_metadata_refuses_without_mutation(self):
        meta = self.root / "Textures/Opaque.bin.meta"; original = meta.read_bytes()
        for raw in [b"no guid\n", b"guid: " + b"0" * 32 + b"\n", original + b"guid: " + b"1" * 32 + b"\n"]:
            meta.write_bytes(raw); before = snapshot(self.root)
            with self.subTest(raw=raw), self.assertRaises(ValueError):self.plan()
            self.assertEqual(snapshot(self.root), before)
        meta.write_bytes(original); self.meta("NoOwner", "e"); before = snapshot(self.root)
        with self.assertRaisesRegex(ValueError, "orphan"):self.plan()
        self.assertEqual(snapshot(self.root), before)

    def test_checksum_tampering_and_changed_source_fail_before_applying(self):
        prepared = self.plan(); altered = json.loads(json.dumps(prepared)); altered["files"][0]["path"] = "../escape"
        before = snapshot(self.root)
        with self.assertRaisesRegex(ValueError, "checksum"):identity.apply(self.root, altered)
        self.assertEqual(snapshot(self.root), before)
        self.write("Textures/Opaque.bin", b"user edit"); edited = snapshot(self.root)
        with self.assertRaisesRegex(ValueError, "export changed"):identity.apply(self.root, prepared)
        self.assertEqual(snapshot(self.root), edited)

    def test_bom_yaml_references_are_rewritten_and_script_subtree_is_not(self):
        path = self.root / "Prefabs/Fixture.prefab"; self.write("Prefabs/Fixture.prefab", b"\xef\xbb\xbf" + path.read_bytes())
        raw_script = b"%YAML 1.1\nunused: {fileID: 2800000, guid: " + b"a" * 32 + b", type: 3}\n"
        self.write("Scripts/Keep.asset", raw_script)
        identity.prepare(self.root, self.mapping)
        self.assertNotIn(b"a" * 32, path.read_bytes())
        self.assertEqual((self.root / "Scripts/Keep.asset").read_bytes(), raw_script)

    def test_generated_asset_and_folder_identity_collisions_refuse(self):
        original = identity.stable_guid
        target = original("Textures/Opaque.bin")
        def collision(relative, kind="asset"):
            return target if relative == "Textures" and kind == "folder" else original(relative, kind)
        before = snapshot(self.root)
        with mock.patch.object(identity, "stable_guid", collision), self.assertRaisesRegex(ValueError, "collides"):
            self.plan()
        self.assertEqual(snapshot(self.root), before)

    def test_consumed_scripts_only_export_is_not_a_fresh_plan(self):
        other = Path(self.temp.name) / "consumed"; other.mkdir(); shutil.copytree(self.root / "Scripts", other / "Scripts")
        before = snapshot(other)
        with self.assertRaisesRegex(ValueError, "no asset files"):
            identity.plan(other, self.mapping)
        self.assertEqual(snapshot(other), before)

    def test_invalid_relative_paths_and_duplicate_normalized_script_mappings_refuse(self):
        for name in [".", "../bad", "/absolute", "a\\b", "a/../b", "a:b", "a//b"]:
            with self.subTest(name=name), self.assertRaises(ValueError):identity.stable_guid(name)
        duplicate = dict(self.mapping); duplicate[("d" * 32, "11500000")] = ("b" * 32, "16995157")
        with self.assertRaisesRegex(ValueError, "duplicate normalized script"):identity.plan(self.root, duplicate)


if __name__ == "__main__":
    unittest.main()
