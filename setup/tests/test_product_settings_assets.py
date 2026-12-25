"""product.py: an asset at the top of Assets that the copied settings name by GUID (NetCodeClientAndServerSettings ->
NetcodeConfig.asset, the URP global settings -> DefaultVolumeProfile.asset) is copied with them. Otherwise the product project's
Unity makes its own under a new GUID, and the next run's settings name the missing GUID again: "NetcodeConfig 1.asset"."""
import ast
from pathlib import Path
import re
import unittest

REPO = Path(__file__).resolve().parents[2]
GUID = re.compile(r"guid: ([0-9a-f]{32})")


def roster():
    tree = ast.parse((REPO / "setup/stages/product.py").read_text(encoding="utf-8"))
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(getattr(t, "id", None) == "ROSTER" for t in node.targets):
            return ast.literal_eval(node.value)
    raise AssertionError("product.py has no ROSTER")


class SettingsAssetsTest(unittest.TestCase):
    def test_root_assets_the_copied_settings_name_are_copied_too(self):
        entries = dict(roster())
        copied = [p for p in (REPO / "ProjectSettings").glob("*.asset")]
        copied += [REPO / rel for rel, kind in entries.items()
                   if kind == "own" and rel.startswith("Assets/") and rel.count("/") == 1 and rel.endswith(".asset")]
        root = {}
        for meta in (REPO / "Assets").glob("*.asset.meta"):
            m = GUID.search(meta.read_text(encoding="utf-8"))
            if m:
                root[m.group(1)] = "Assets/" + meta.name[:-5]
        self.assertIn("Assets/NetcodeConfig.asset", root.values())
        named = {}
        for f in copied:
            for g in GUID.findall(f.read_text(encoding="utf-8", errors="replace")):
                if g in root:
                    named[root[g]] = f.name
        self.assertIn("Assets/NetcodeConfig.asset", named)
        self.assertIn("Assets/DefaultVolumeProfile.asset", named)
        for asset, by in named.items():
            self.assertEqual(entries.get(asset), "own", "%s (named by %s) is not copied" % (asset, by))
            self.assertEqual(entries.get(asset + ".meta"), "own", "%s.meta (named by %s) is not copied" % (asset, by))


if __name__ == "__main__":
    unittest.main()
