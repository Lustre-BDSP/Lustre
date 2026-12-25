"""prepare.py against a small fixture package; no game files, SDK or network needed."""
import importlib.util
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("shader_xlate_prepare", TOOL / "prepare.py")
prepare = importlib.util.module_from_spec(spec); spec.loader.exec_module(prepare)


class SourcePreparationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name); self.package = self.root / "package"; self.package.mkdir()
        self.vendor = self.package / "vendor/ryujinx"; self.vendor.mkdir(parents=True)
        self.original = b"namespace Authored { public class Toy { public const int Value = 1; } }\n"
        self.revised = self.original.replace(b"Value = 1", b"Value = 2")
        self.write("vendor/ryujinx/src/Shader/Toy.cs", self.original)
        self.write("vendor/ryujinx/src/Spv.Generator/LICENSE", b"Authored MIT fixture notice\n")
        self.write("vendor/ryujinx/LICENSE.txt", b"MIT License\nAuthored fixture notice\n")
        self.write("owned/Shims.cs", b"// Authored fixture shim\n")
        self.write("ShaderXlate.csproj", b"<Project />\n"); self.write("NuGet.Config", b"<configuration />\n")
        self.write("THIRD_PARTY.md", b"Authored fixture notices\n")
        self.lock = {"Format": 1, "Upstream": {"Commit": "a" * 40, "ArchiveSha256": "b" * 64,
            "Repository": "https://example.invalid/authored", "Tag": "fixture"}, "Files": []}
        for relative in ["src/Shader/Toy.cs", "src/Spv.Generator/LICENSE", "LICENSE.txt"]:
            data = (self.vendor / relative).read_bytes()
            self.lock["Files"].append({"Path": relative, "Bytes": len(data), "Sha256": prepare.sha256(data),
                "GitBlobSha1": prepare.hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()})
        self.profile = {"Format": 1, "Edits": [{"Path": "Shader/Toy.cs", "BeforeSha256": prepare.sha256(self.original),
            "AfterSha256": prepare.sha256(self.revised), "Operations": [{"StartLine": 0, "EndLine": 1,
                "Before": self.original.decode(), "After": self.revised.decode()}]}],
            "OwnedSources": [{"Path": "Shims.cs", "Sha256": prepare.sha256((self.package / "owned/Shims.cs").read_bytes())}]}
        self.save()

    def write(self, relative, data):
        path = self.package / relative; path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(data)
        return path

    def save(self):
        self.write("vendor/ryujinx/SOURCE.json", json.dumps(self.lock).encode())
        self.write("patches/netstandard21.json", json.dumps(self.profile).encode())

    def verify(self):
        return prepare.verified_sources(self.package)

    def test_prepared_source_is_patched_and_vendor_unchanged(self):
        before = prepare.source_package_hashes(self.package)
        output = self.root / "prepared"; record = prepare.prepare(output, self.package)
        self.assertEqual((output / "source/Shader/Toy.cs").read_bytes(), self.revised)
        self.assertEqual((self.vendor / "src/Shader/Toy.cs").read_bytes(), self.original)
        self.assertEqual(before, prepare.source_package_hashes(self.package))
        self.assertEqual(record["TargetFramework"], "netstandard2.1")
        self.assertEqual(prepare.verify_work(output, self.package), record)

    def test_incomplete_upstream_pin_refuses_before_output(self):
        self.lock["Upstream"]["Commit"] = None; self.save(); output = self.root / "must-not-exist"
        with self.assertRaisesRegex(ValueError, "pin is incomplete"):
            prepare.prepare(output, self.package)
        self.assertFalse(output.exists())

    def test_changed_missing_extra_and_symbolic_upstream_inputs_refuse(self):
        path = self.vendor / "src/Shader/Toy.cs"; path.write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "hash mismatch"): self.verify()
        path.unlink()
        with self.assertRaisesRegex(ValueError, "missing or symbolic"): self.verify()
        path.write_bytes(self.original); extra = self.write("vendor/ryujinx/src/Shader/Unexpected.cs", b"extra")
        with self.assertRaisesRegex(ValueError, "file list differs"): self.verify()
        extra.unlink()

    def test_symbolic_upstream_input_refuses(self):
        path = self.vendor / "src/Shader/Toy.cs"; outside = self.root / "outside.cs"; outside.write_bytes(self.original)
        path.unlink()
        try:
            path.symlink_to(outside)
        except (OSError, NotImplementedError) as e:      # (Windows without the privilege to make links)
            self.skipTest("cannot create a symbolic link here: %s" % e)
        with self.assertRaisesRegex(ValueError, "symbolic"): self.verify()

    def test_duplicate_and_traversal_manifest_paths_refuse(self):
        self.lock["Files"].append(dict(self.lock["Files"][0])); self.save()
        with self.assertRaisesRegex(ValueError, "duplicate"): self.verify()
        self.lock["Files"][-1]["Path"] = "../../outside.cs"; self.save()
        with self.assertRaisesRegex(ValueError, "unsafe source path"): self.verify()

    def test_compatibility_profile_cannot_retarget_changed_text(self):
        self.profile["Edits"][0]["Operations"][0]["Before"] = "different\n"; self.save()
        with self.assertRaisesRegex(ValueError, "text mismatch"): self.verify()

    def test_compatibility_output_hash_and_source_overwrite_refuse(self):
        self.profile["Edits"][0]["AfterSha256"] = "0" * 64; self.save()
        with self.assertRaisesRegex(ValueError, "output mismatch"): self.verify()
        self.profile["Edits"][0]["AfterSha256"] = prepare.sha256(self.revised)
        self.profile["OwnedSources"][0]["Destination"] = "Shader/Toy.cs"; self.save()
        with self.assertRaisesRegex(ValueError, "overwrite upstream"): self.verify()

    def test_preparation_refuses_existing_and_source_or_unity_output(self):
        existing = self.root / "existing"; existing.mkdir(); sentinel = existing / "keep"; sentinel.write_bytes(b"keep")
        for path in [existing, self.package / "new", self.root / "Unity/Assets/new"]:
            with self.assertRaises(ValueError): prepare.prepare(path, self.package)
        self.assertEqual(sentinel.read_bytes(), b"keep")

    def test_preparation_refuses_a_linked_parent_into_unity_assets(self):
        assets = self.root / "Unity/Assets"; assets.mkdir(parents=True); link = self.root / "elsewhere"
        try:
            link.symlink_to(assets, target_is_directory=True)
        except (OSError, NotImplementedError) as e:
            self.skipTest("cannot create a symbolic link here: %s" % e)
        with self.assertRaises(ValueError): prepare.prepare(link / "new", self.package)
        self.assertFalse((assets / "new").exists())

    def test_prepared_file_list_and_wiring_changes_are_detected(self):
        output = self.root / "prepared"; prepare.prepare(output, self.package)
        extra = output / "source/Shader/Unexpected.cs"; extra.write_bytes(b"not in the pinned sources")
        with self.assertRaisesRegex(ValueError, "file list changed"): prepare.verify_work(output, self.package)
        extra.unlink(); (output / "ShaderXlate.csproj").write_text("<Project><Import Project='unexpected'/></Project>")
        with self.assertRaisesRegex(ValueError, "hash mismatch"): prepare.verify_work(output, self.package)

    def test_changed_record_and_source_folder_are_detected(self):
        output = self.root / "prepared"; prepare.prepare(output, self.package)
        record = json.loads((output / "source-inputs.json").read_text()); record["InputHashes"]["source/Shader/Toy.cs"] = "f" * 64
        (output / "source-inputs.json").write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "differs from the verified sources"): prepare.verify_work(output, self.package)
        self.write("THIRD_PARTY.md", b"changed source input")
        with self.assertRaisesRegex(ValueError, "source folder changed"): prepare.verify_work(output, self.package)

    def test_record_with_other_target_framework_refuses(self):
        output = self.root / "prepared"; prepare.prepare(output, self.package)
        record = json.loads((output / "source-inputs.json").read_text()); record["TargetFramework"] = "net10.0"
        (output / "source-inputs.json").write_text(json.dumps(record))
        with self.assertRaisesRegex(ValueError, "target framework"): prepare.verify_work(output, self.package)

    def test_missing_cached_dependency_never_launches_sdk(self):
        output = self.root / "prepared"; prepare.prepare(output, self.package)
        with self.assertRaisesRegex(ValueError, "not in the NuGet package cache"):
            prepare.build(output, self.root / "must-not-run", self.root / "empty-cache", self.package)
        self.assertFalse((output / "build.log").exists())


if __name__ == "__main__":
    unittest.main()
