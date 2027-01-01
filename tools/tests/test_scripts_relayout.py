"""converter/udpr_convert/scripts.py relayout (2026-12-19, Unity 7000.0.0b2): a scripts.pack made from one Unity version's
development build, put in another version's layouts. Synthetic layouts only (no bundle, no game data); needs UnityPy (the setup
venv's), skipped without it."""
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
import zlib
from unittest import mock

CONVERTER = Path(__file__).resolve().parents[2] / "converter"
HAVE_UNITYPY = importlib.util.find_spec("UnityPy") is not None
if HAVE_UNITYPY:
    sys.path.insert(0, str(CONVERTER))
    from udpr_convert import scripts

KEY = "Unity.TextMeshPro|TMPro|TMP_FontAsset"
OLD = [[0, "MonoBehaviour", "Base", -1, 1, 0, 0], [1, "string", "m_Version", -1, 1, 0, 0],
       [1, "int", "m_AtlasPopulationMode", 4, 1, 0, 0], [1, "bool", "m_ClearDynamicDataOnBuild", 1, 1, 0, 0]]
NEW = OLD[:3] + [[1, "bool", "m_ClearDynamicDataOnBuild", 1, 1, 0, 16384], [1, "int", "m_DynamicDataPersistence", 4, 1, 0, 0]]
CLIP = {"nodes": [[0, "AnimationClip", "Base", -1, 6, 0, 0]], "hashes": "00" * 32}


@unittest.skipUnless(HAVE_UNITYPY, "UnityPy is not installed (the setup venv has it)")
class RelayoutTests(unittest.TestCase):
    def pack(self, t, scripts_, classes):
        p = os.path.join(t, "scripts.pack")
        Path(p).write_bytes(zlib.compress(json.dumps({"version": 1, "scripts": scripts_, "classes": classes}).encode()))
        return p

    def read(self, p):
        return json.loads(zlib.decompress(Path(p).read_bytes()))

    def run_relayout(self, pack, ours, classes, identities=None):
        def read_layouts(_path, requested):
            for key, identity in (identities or {}).items():
                if key in requested:
                    requested[key] = identity
            return ours

        with mock.patch.object(scripts, "_our_layouts", read_layouts), mock.patch.object(
            scripts, "_class_layouts", lambda _path, want: {k: v for k, v in classes.items() if k in want}
        ):
            return scripts.relayout(pack, "layouts", tuple(identities or {}))

    def test_migration_destination_records_layout_and_script_identity(self):
        new_key = "Lustre.Player|Lustre.Animation|SceneTween"
        identity = {"m_AssemblyName": "Lustre.Player.dll", "m_Namespace": "Lustre.Animation", "m_ClassName": "SceneTween"}
        defaults = {"m_Duration": 0.25}
        with tempfile.TemporaryDirectory() as t:
            pack = self.pack(t, {}, {"74": CLIP})
            layouts = {new_key: [(OLD, "aa" * 32, [defaults])]}
            result = self.run_relayout(pack, layouts, {74: CLIP}, {new_key: identity})
            entry = self.read(pack)["scripts"][new_key]
            self.assertEqual(entry, {"nodes": OLD, "hashes": "aa" * 32, "defaults": defaults, "mono_script": identity})
            self.assertEqual(len(result), 2)
            self.assertEqual(self.run_relayout(pack, layouts, {74: CLIP}, {new_key: identity}), [])

    def test_new_fields_get_the_new_versions_default_and_old_defaults_stay(self):
        with tempfile.TemporaryDirectory() as t:
            p = self.pack(t, {KEY: {"nodes": OLD, "hashes": "aa" * 32,
                                    "defaults": {"m_Version": "1.1.0", "m_AtlasPopulationMode": 0, "m_ClearDynamicDataOnBuild": 0,
                                                 "m_Gone": 3}}}, {"74": CLIP})
            empty = {"m_Version": "", "m_AtlasPopulationMode": 1, "m_ClearDynamicDataOnBuild": False, "m_DynamicDataPersistence": 1}
            changed = self.run_relayout(p, {KEY: [(NEW, "bb" * 32, [empty])]}, {74: CLIP})
            e = self.read(p)["scripts"][KEY]
            self.assertEqual((e["nodes"], e["hashes"]), (NEW, "bb" * 32))
            self.assertEqual(e["defaults"], {"m_Version": "1.1.0", "m_AtlasPopulationMode": 0, "m_ClearDynamicDataOnBuild": 0,
                                             "m_DynamicDataPersistence": 1})
            self.assertEqual(len(changed), 1)
            self.assertIn("m_DynamicDataPersistence=1", changed[0])

    def test_the_same_layouts_leave_the_pack_as_it_is(self):
        with tempfile.TemporaryDirectory() as t:
            p = self.pack(t, {KEY: {"nodes": OLD, "hashes": "aa" * 32, "defaults": {}}}, {"74": CLIP})
            before = Path(p).read_bytes()
            self.assertEqual(self.run_relayout(p, {KEY: [(OLD, "aa" * 32, [{}])]}, {74: CLIP}), [])
            self.assertEqual(Path(p).read_bytes(), before)

    def test_an_entry_the_bundle_lacks_is_an_error(self):
        with tempfile.TemporaryDirectory() as t:
            p = self.pack(t, {KEY: {"nodes": OLD, "hashes": "aa" * 32, "defaults": {}}}, {"74": CLIP})
            with self.assertRaises(scripts.ScriptPackError):
                self.run_relayout(p, {}, {74: CLIP})
            with self.assertRaises(scripts.ScriptPackError):
                self.run_relayout(p, {KEY: [(OLD, "aa" * 32, [{}])]}, {})

    def test_paths_below_arrays_are_not_fields(self):
        nodes = [[0, "MonoBehaviour", "Base", -1, 1, 0, 0], [1, "vector", "m_List", -1, 1, 0, 0],
                 [2, "Array", "Array", -1, 1, 0, 0], [3, "int", "size", 4, 1, 0, 0], [3, "Item", "data", -1, 1, 0, 0],
                 [4, "int", "x", 4, 1, 0, 0], [1, "Struct", "m_S", -1, 1, 0, 0], [2, "float", "y", 4, 1, 0, 0]]
        self.assertEqual(scripts._node_paths(nodes), {"m_List", "m_S", "m_S/y"})


if __name__ == "__main__":
    unittest.main()
