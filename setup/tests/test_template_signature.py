"""template_copies.content_signature with authored objects (no UnityPy, no bundle)."""
import hashlib
import importlib.util
from pathlib import Path
import sys
from types import ModuleType, SimpleNamespace
import unittest
from unittest import mock

SOURCE = Path(__file__).resolve().parents[1] / "stages/template_copies.py"
spec = importlib.util.spec_from_file_location("lustre_template_signature_tests", SOURCE)
copies = importlib.util.module_from_spec(spec)
spec.loader.exec_module(copies)


def obj(file, path_id, raw, kind="Texture2D"):
    return SimpleNamespace(assets_file=file, path_id=path_id, type=SimpleNamespace(name=kind), get_raw_data=lambda: raw)


class ContentSignatureTests(unittest.TestCase):
    def signature(self, objects, container=()):
        unitypy = ModuleType("UnityPy")
        unitypy.load = lambda path: SimpleNamespace(objects=objects)
        with mock.patch.dict(sys.modules, {"UnityPy": unitypy}):
            return copies.content_signature("authored", container)

    def test_objects_sharing_a_path_id_in_two_files_all_count(self):
        # Path IDs are local to each serialized file
        main, other = object(), object()
        a = self.signature([obj(main, 1, b"bundle", "AssetBundle"), obj(main, 1, b"x"), obj(other, 1, b"y")])
        b = self.signature([obj(main, 1, b"bundle", "AssetBundle"), obj(main, 1, b"x"), obj(other, 1, b"z")])
        self.assertEqual(len(a[0]), 2)
        self.assertNotEqual(a, b)

    def test_a_container_key_reaches_the_object_in_the_asset_bundles_own_file(self):
        main, other = object(), object()
        objects = [obj(other, 5, b"elsewhere"), obj(main, 1, b"bundle", "AssetBundle"), obj(main, 5, b"own")]
        _, reached = self.signature(objects, [("Key", "Texture2D", 0, 5), ("Far", "Texture2D", 1, 7)])
        own = hashlib.md5(b"own").hexdigest()
        self.assertEqual(reached, (("far", "Texture2D", "external 1 7"), ("key", "Texture2D", own)))


if __name__ == "__main__":
    unittest.main()
