"""The game's per-type MonoScript table from an authored export fixture (no game dump or Unity needed)."""
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import script_types


class ScriptTypesTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.work = Path(self.temp.name)
        self.scripts = script_types.export_scripts(self.work)
        for assembly in script_types.GAME_ASSEMBLIES:
            (self.scripts / assembly).mkdir(parents=True)

    def script(self, assembly, relative, namespace, name, guid):
        path = self.scripts / assembly / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        body = "public class %s : UnityEngine.MonoBehaviour { }\n" % name
        path.write_text(("namespace %s\n{\n%s}\n" % (namespace, body)) if namespace else body)
        Path(str(path) + ".meta").write_text("fileFormatVersion: 2\nguid: %s\n" % guid)

    def test_rows_carry_guid_assembly_and_declared_type(self):
        self.script("Assembly-CSharp", "Fixture/UI/Panel.cs", "Fixture.UI", "Panel", "1" * 32)
        self.script("AssetAssistant", "Loader.cs", "", "Loader", "2" * 32)
        self.script("Assembly-CSharp", "AkSwitchSettings.cs", "", "AkSwitchSettings", "5" * 32)   # UNBOUND
        rows = script_types.read(self.scripts)
        self.assertEqual(rows, [{"Guid": "1" * 32, "Assembly": "Assembly-CSharp", "Targets": ["Fixture.UI.Panel"]},
                                {"Guid": "2" * 32, "Assembly": "AssetAssistant", "Targets": ["Loader"]}])

    def test_duplicate_guid_missing_assembly_or_empty_export_refuse(self):
        with self.assertRaisesRegex(ValueError, "no game scripts"):
            script_types.read(self.scripts)
        self.script("Assembly-CSharp", "A.cs", "", "A", "3" * 32)
        self.script("nn", "B.cs", "", "B", "3" * 32)
        with self.assertRaisesRegex(ValueError, "Duplicate exported script GUID"):
            script_types.read(self.scripts)
        (self.scripts / "nn" / "B.cs.meta").unlink()
        (self.scripts / "DebugLog").rmdir()
        with self.assertRaisesRegex(ValueError, "script folder"):
            script_types.read(self.scripts)

    def test_table_wins_and_the_inventory_supplies_the_rest(self):
        table = [{"Guid": "1" * 32, "Assembly": "Assembly-CSharp", "Targets": ["Game.Panel"]}]
        inventory = [{"Path": "Assets/Scripts/Game/Panel.cs", "Guid": "1" * 32, "Targets": ["Game.Panel", "Game.Helper"]},
                     {"Path": "Assets/Plugins/Firstpass.cs", "Guid": "4" * 32, "Targets": ["Firstpass"]}]
        self.assertEqual(script_types.binding_sources(inventory, table), [table[0], inventory[1]])


if __name__ == "__main__":
    unittest.main()
