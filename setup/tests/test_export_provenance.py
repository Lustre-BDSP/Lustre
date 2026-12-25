"""Authored dump/export controls: provenance must precede identity mutation, with no game or exporter process needed."""
import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import export_provenance as provenance


class ExportProvenanceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name); self.dump = self.base / "dump"; self.export = self.base / "export"
        self.assets = self.export / "ExportedProject/Assets"
        self.tool = self.base / "tool/Exporter"; self.html = self.base / "used.html"
        self.recipe = {"ImageExportFormat": "Png", "IgnoreStreamingAssets": False}
        self.write(self.dump / "exefs/main", b"authored executable fingerprint")
        self.write(self.tool, b"authored local apphost")
        self.write(self.tool.parent / "Exporter.dll", b"authored implementation")
        self.write(self.html, b'<input name="ImageExportFormat" type="text" value="Png"><input name="IgnoreStreamingAssets" type="checkbox">')
        self.write(self.assets / "Prefabs/Toy.prefab", b"%YAML 1.1\nAuthored: fixture\n")
        self.fingerprints = [("exefs/main", hashlib.sha1((self.dump / "exefs/main").read_bytes()).hexdigest(),
                              (self.dump / "exefs/main").stat().st_size)]

    @staticmethod
    def write(path, content):
        path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(content)

    def state(self, **changes):
        args = dict(dump=self.dump, tool=self.tool, settings_file=self.html, recipe=self.recipe, fingerprints=self.fingerprints)
        args.update(changes); return provenance.input_state(**args)

    def finish(self):
        record = provenance.complete(self.export, self.state())
        self.write(self.export / "EXPORT_DONE", b"authored completion marker\n")
        return record

    def validate(self, **changes):
        args = dict(export=self.export, assets=self.assets, recipe=self.recipe, dump=self.dump)
        args.update(changes); return provenance.validate(**args)

    def test_receipt_binds_exact_output_and_tiny_apphost_companion(self):
        before = (self.assets / "Prefabs/Toy.prefab").read_bytes(); record = self.finish()
        self.assertEqual(self.validate(), record)
        self.assertEqual(record["output"]["files"], 1)
        self.assertEqual(record["output"]["bytes"], len(before))
        self.assertIn(str(self.tool.parent / "Exporter.dll"), record["source"]["inputs"])
        self.assertEqual((self.assets / "Prefabs/Toy.prefab").read_bytes(), before)

    def test_wrong_dump_bytes_size_or_missing_file_refuse(self):
        original = (self.dump / "exefs/main").read_bytes()
        same_size = original[:-1] + bytes([original[-1] ^ 1])   # one byte differs, so only the digest can tell
        for value in (same_size, b"x", None):
            with self.subTest(value=value):
                path = self.dump / "exefs/main"
                self.assertEqual(self.fingerprints[0][2], len(original))
                if value is None: path.unlink()
                else: path.write_bytes(value)
                with self.assertRaisesRegex(ValueError, "dump"):
                    self.state()

    def test_layer_replacements_are_validated_and_listing_is_bound(self):
        layer = self.base / "layer.json"; replacement = b"authored modded executable"
        (self.dump / "exefs/main").write_bytes(replacement)
        layer.write_text(json.dumps({"main": [len(replacement), hashlib.sha1(replacement).hexdigest()]}))
        layers = [{"name": "authored", "root": "exefs/", "list": str(layer)}]
        state = self.state(layers=layers)
        self.assertIn(str(layer), state["inputs"])
        provenance.complete(self.export, state); self.write(self.export / "EXPORT_DONE", b"done")
        self.validate(layers=layers)
        layer.write_text("{}")
        with self.assertRaisesRegex(ValueError, "input changed"):
            self.validate(layers=layers)

    def test_layer_path_escape_and_conflicting_layers_refuse(self):
        layer = self.base / "layer.json"; layer.write_text(json.dumps({"../escape": [1, "0" * 40]}))
        with self.assertRaisesRegex(ValueError, "leaves"):
            self.state(layers=[{"root": "exefs/", "list": str(layer)}])
        a = self.base / "a.json"; b = self.base / "b.json"
        a.write_text(json.dumps({"main": [1, "a" * 40]})); b.write_text(json.dumps({"main": [1, "b" * 40]}))
        with self.assertRaisesRegex(ValueError, "disagree"):
            self.state(layers=[{"root": "exefs/", "list": str(a)}, {"root": "exefs/", "list": str(b)}])

    def test_input_changes_before_completion_do_not_create_receipt(self):
        state = self.state(); (self.tool.parent / "Exporter.dll").write_bytes(b"other implementation")
        with self.assertRaisesRegex(ValueError, "input changed"):
            provenance.complete(self.export, state)
        self.assertFalse((self.export / provenance.RECEIPT).exists())

    def test_nonversion_nested_dump_file_changes_cannot_complete_or_validate(self):
        path = self.dump / "romfs/Data/nested/sharedassets0.arbitrary"
        original = b"authored bundle outside the version and mod lists"
        self.write(path, original); state = self.state()
        self.assertIn("romfs/Data/nested/sharedassets0.arbitrary", state["dump_tree"]["files"])
        path.write_bytes(b"different unlisted base bundle")
        with self.assertRaisesRegex(ValueError, "dump input tree"):
            provenance.complete(self.export, state)
        self.assertFalse((self.export / provenance.RECEIPT).exists())
        path.write_bytes(original); self.finish(); path.write_bytes(b"another late unlisted replacement")
        with self.assertRaisesRegex(ValueError, "dump input tree"):
            self.validate()

    def test_complete_dump_membership_additions_removals_and_empty_directories_are_bound(self):
        path = self.dump / "romfs/Data/nested/unlisted.payload"; self.write(path, b"original unlisted bytes")
        self.finish()
        for operation in ("addition", "removal", "empty-directory"):
            with self.subTest(operation=operation):
                extra = path.parent / "other.unknown"
                if operation == "addition":extra.write_bytes(b"added bytes")
                elif operation == "removal":path.unlink()
                else:(path.parent / "empty").mkdir()
                with self.assertRaisesRegex(ValueError, "dump input tree"):
                    self.validate()
                path.write_bytes(b"original unlisted bytes"); extra.unlink(missing_ok=True)
                if (path.parent / "empty").exists():(path.parent / "empty").rmdir()
                self.validate()

    def test_dump_file_and_directory_symlinks_refuse_at_capture_and_later_validation(self):
        target = self.base / "outside.dat"; target.write_bytes(b"outside input")
        alias = self.dump / "linked.dat"
        try:alias.symlink_to(target)
        except (OSError, NotImplementedError) as error:self.skipTest("symlink fixture unsupported: " + str(error))
        with self.assertRaisesRegex(ValueError, "non-regular"):
            self.state()
        alias.unlink(); alias.symlink_to(target.parent, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symbolic directory"):
            self.state()
        alias.unlink(); root_alias = self.base / "dump-alias"; root_alias.symlink_to(self.dump, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symbolic dump root or ancestor"):
            self.state(dump=root_alias)
        ancestor_alias = self.base / "parent-alias"; ancestor_alias.symlink_to(self.base, target_is_directory=True)
        with self.assertRaisesRegex(ValueError, "symbolic dump root or ancestor"):
            self.state(dump=ancestor_alias / "dump")
        self.finish(); alias.symlink_to(target)
        with self.assertRaisesRegex(ValueError, "dump input tree is missing or unsafe"):
            self.validate()

    def test_dump_change_while_version_checks_are_read_cannot_be_frozen_as_new_input(self):
        path = self.dump / "romfs/Data/nested/unlisted.payload"; self.write(path, b"original bytes")
        checked = provenance.checked_dump
        def changed(*args, **kwargs):
            result = checked(*args, **kwargs)
            path.write_bytes(b"late changed bytes after initial dump snapshot")
            return result
        with mock.patch.object(provenance, "checked_dump", side_effect=changed):
            with self.assertRaisesRegex(ValueError, "dump input tree"):
                self.state()

    def test_output_outside_dump_does_not_change_immutable_dump_identity(self):
        state = self.state()
        self.write(self.assets / "other.bin", b"new generated output outside the input dump")
        provenance.verify_inputs(state)
        record = provenance.complete(self.export, state)
        self.write(self.export / "EXPORT_DONE", b"done")
        self.assertEqual(self.validate(), record)

    def test_exact_output_roster_content_and_empty_directory_changes_refuse(self):
        self.finish(); path = self.assets / "Prefabs/Toy.prefab"; before = path.read_bytes()
        for operation in ("content", "addition", "removal", "empty-directory"):
            with self.subTest(operation=operation):
                if operation == "content": path.write_bytes(b"changed")
                elif operation == "addition": self.write(self.assets / "extra.bin", b"new")
                elif operation == "removal": path.unlink()
                else: (self.assets / "empty").mkdir()
                with self.assertRaisesRegex(ValueError, "contents/roster"):
                    self.validate()
                path.write_bytes(before); (self.assets / "extra.bin").unlink(missing_ok=True)
                if (self.assets / "empty").exists(): (self.assets / "empty").rmdir()

    def test_tool_roster_changes_and_configured_source_changes_refuse(self):
        self.finish(); extra = self.tool.parent / "added.dll"; extra.write_bytes(b"new module")
        with self.assertRaisesRegex(ValueError, "roster"):
            self.validate()
        extra.unlink()
        with self.assertRaisesRegex(ValueError, "configured"):
            self.validate(dump=self.base / "other")
        with self.assertRaisesRegex(ValueError, "configured"):
            self.validate(recipe={"ImageExportFormat": "Other"})

    def test_completion_and_checksum_are_required(self):
        with self.assertRaisesRegex(ValueError, "incomplete"):
            self.validate()
        self.write(self.export / "EXPORT_DONE", b"old timestamp")
        with self.assertRaisesRegex(ValueError, "provenance receipt"):
            self.validate()
        record = self.finish(); record["output"]["files"] += 1
        (self.export / provenance.RECEIPT).write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "corrupt"):
            self.validate()

    def test_wrong_or_empty_effective_settings_refuse(self):
        self.html.write_text('<input name="ImageExportFormat" type="text" value="Other">')
        with self.assertRaisesRegex(ValueError, "settings"):
            self.state()
        self.html.write_text("<html></html>")
        with self.assertRaisesRegex(ValueError, "empty"):
            self.state()

    def test_empty_output_and_failed_receipt_write_do_not_finish(self):
        state = self.state(); (self.assets / "Prefabs/Toy.prefab").unlink()
        with self.assertRaisesRegex(ValueError, "without any asset"):
            provenance.complete(self.export, state)
        self.write(self.assets / "one.bin", b"authored")
        with mock.patch.object(provenance, "atomic_bytes", side_effect=OSError("authored IO failure")):
            with self.assertRaises(OSError): provenance.complete(self.export, state)
        self.assertFalse((self.export / provenance.RECEIPT).exists())
        self.assertFalse((self.export / "EXPORT_DONE").exists())


if __name__ == "__main__":
    unittest.main()
