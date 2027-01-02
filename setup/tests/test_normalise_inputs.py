"""Authored SDK/base metadata discovery and frozen-input boundaries; no SDK binaries or network required."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

LIB = Path(__file__).resolve().parents[1] / "lib"
sys.path.insert(0, str(LIB))
import normalise_inputs as inputs


class NormaliseInputTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name); self.project = self.root / "project"; self.editor = self.root / "Editor/Unity"

    def write(self, path, data):
        path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(data.encode() if isinstance(data, str) else data)
        return path

    def candidates(self, config=None):
        return inputs.candidates(self.project, self.editor, config or {}, self.project / "SetupWork/config.json")

    def test_missing_unused_sdk_candidates_are_recorded_and_not_required(self):
        frozen = inputs.FrozenInputs(rosters=self.candidates())
        frozen.verify()
        self.assertTrue(frozen.rosters)
        self.assertTrue(all(not row["snapshot"]["exists"] for row in frozen.rosters))
        self.assertEqual(frozen.all_files(), [])

    def test_added_base_meta_or_config_invalidates_even_when_previous_files_are_unchanged(self):
        for target in [self.project / "Assets/New.asset.meta", self.project / "SetupWork/config.json"]:
            with self.subTest(target=target):
                frozen = inputs.FrozenInputs(rosters=self.candidates())
                self.write(target, "guid: " + "a" * 32 + "\n")
                with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()
                target.unlink()
                # Empty-directory existence is itself part of the discovery input.
                for directory in sorted(self.project.rglob("*"), key=lambda p: -len(p.parts)):
                    if directory.is_dir() and not any(directory.iterdir()):directory.rmdir()
                if self.project.exists() and not any(self.project.iterdir()):self.project.rmdir()

    def test_used_package_source_additions_and_removals_are_captured(self):
        package = self.editor.parent / "Data/Resources/PackageManager/BuiltInPackages/com.unity.ugui"
        source = self.write(package / "Runtime/Toy.cs", "namespace Example; class Toy {}\n")
        self.write(Path(str(source) + ".meta"), "guid: " + "a" * 32 + "\n")
        frozen = inputs.FrozenInputs(rosters=self.candidates())
        extra = self.write(package / "Runtime/Other/Toy.cs", "namespace Example; class Toy {}\n")
        with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()
        extra.unlink(); frozen.verify()
        source.unlink()
        with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()

    def test_configured_wwise_source_membership_and_canonical_meta_are_inputs(self):
        sdk = self.root / "builder-sdk"
        source = self.write(sdk / "Assets/Wwise/Deployment/AkToy.cs", "class AkToy {}\n")
        canonical = self.write(self.project / "Assets/Wwise/Deployment/AkToy.cs.meta", "guid: " + "a" * 32 + "\n")
        frozen = inputs.FrozenInputs(rosters=self.candidates({"wwise": str(sdk)}))
        self.assertEqual(frozen.preserved_guids(), {b"a" * 32})
        self.write(source, "class AkToy { int changed; }\n")
        with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()
        self.write(source, "class AkToy {}\n"); frozen.verify()
        self.write(canonical, "guid: " + "b" * 32 + "\n")
        with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()

    def test_preserved_identity_collection_reserves_all_valid_metadata_ids_without_parsing_unused_sdks(self):
        self.write(self.project / "Assets/Owned.asset.meta", "guid: " + "a" * 32 + "\n")
        self.write(self.project / "Assets/Unused.meta", "unused malformed metadata has no identity\n")
        runtime = self.editor.parent / "Data/Resources/PackageManager/BuiltInPackages/com.unity.ugui/Runtime"
        self.write(runtime / "Unused.cs.meta", "guid: " + "b" * 32 + "\n")
        frozen = inputs.FrozenInputs(rosters=self.candidates())
        self.assertEqual(frozen.preserved_guids(), {b"a" * 32, b"b" * 32})
        frozen.verify()

    def test_project_wwise_fallback_and_installed_dotween_provider_bytes_are_frozen(self):
        for relative in ("Assets/Wwise/Deployment/AkToy.cs", "Assets/Plugins/DOTween/DOTween.dll",
                         "Assets/Plugins/Demigiant/DOTween/DOTween.dll"):
            with self.subTest(provider=relative):
                provider = self.write(self.project / relative, "authored provider\n")
                frozen = inputs.FrozenInputs(rosters=self.candidates())
                provider.write_text("changed provider\n")
                with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()

    def test_purchase_is_frozen_before_archive_parsing_and_changes_invalidate(self):
        purchase = self.write(self.root / "purchase/Local.unitypackage", b"authored bytes before validation")
        frozen = inputs.FrozenInputs(rosters=inputs.purchase_candidates({"dotween_pro": str(purchase)}))
        frozen.verify(); purchase.write_bytes(b"changed archive bytes")
        with self.assertRaisesRegex(ValueError, "roster changed"):frozen.verify()

    def test_producer_bytes_are_checked_and_combine_preserves_roster_specs(self):
        producer = self.write(self.root / "normalizer.py", "authored producer\n")
        one = inputs.FrozenInputs([producer], self.candidates())
        two = inputs.FrozenInputs(rosters=[(self.project / "Assets", ("**/*.meta",))])
        files, rosters = inputs.combine([one, two])
        self.assertEqual(files, [str(producer.resolve())]); self.assertTrue(rosters)
        producer.write_text("changed producer\n")
        with self.assertRaisesRegex(ValueError, "producer/provider input changed"):inputs.combine([one, two])

    def test_context_binds_default_purchase_search_roots_without_requiring_them(self):
        with mock.patch.dict(os.environ, {"APPDATA": str(self.root / "profile-a")}):
            a = inputs.context(self.project, self.editor, {}, {"recipe": "authored"})
        with mock.patch.dict(os.environ, {"APPDATA": str(self.root / "profile-b")}):
            b = inputs.context(self.project, self.editor, {}, {"recipe": "authored"})
        self.assertNotEqual(a, b)
        self.assertFalse((self.root / "profile-a").exists()); self.assertFalse((self.root / "profile-b").exists())


if __name__ == "__main__":
    unittest.main()
