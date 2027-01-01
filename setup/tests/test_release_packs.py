"""setup/stages/release.py make_packs: desktop packs carry no shaders.pack (shaders-7); phone packs still do."""
import hashlib
import importlib.util
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

STAGES = Path(__file__).resolve().parents[1] / "stages"
sys.path.insert(0, str(STAGES.parent / "lib"))


def load(name):
    spec = importlib.util.spec_from_file_location(name + "_under_test", STAGES / (name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


release = load("release")


class MakePacksTests(unittest.TestCase):
    def run_packs(self, **kw):
        calls = []

        def fake_run(cmd, cwd=None):
            calls.append(cmd[2])                                   # (python -m udpr_convert.<tool>)
            return mock.Mock(returncode=0)

        with tempfile.TemporaryDirectory() as t:
            aa, out = os.path.join(t, "aa"), os.path.join(t, "out")
            os.makedirs(os.path.join(aa, "sub"))
            for rel in ("Dpr.bin", "sub/b1", "a0"):
                Path(aa, rel).write_bytes(b"x")
            os.makedirs(out)
            Path(out, "shaders.pack").write_bytes(b"stale")
            with mock.patch.object(release.subprocess, "run", fake_run), \
                 mock.patch.object(release.paths, "need", lambda v, what: "/dump/aa"):
                release.make_packs(aa, out, **kw)
            listed = Path(out, "bundles.txt").read_text().split()
            return calls, os.path.exists(os.path.join(out, "shaders.pack")), listed

    def test_desktop_makes_no_shader_pack_and_drops_a_stale_one(self):
        calls, pack, listed = self.run_packs()
        self.assertEqual(calls, ["udpr_convert.scripts"])
        self.assertFalse(pack)
        self.assertEqual(listed, ["a0", "sub/b1"])                 # (Dpr.bin is not a bundle)

    def test_phones_still_make_the_shader_pack(self):
        calls, _, _ = self.run_packs(shaders=True)
        self.assertEqual(calls, ["udpr_convert.shaderpack", "udpr_convert.scripts"])


class RelayoutTests(unittest.TestCase):
    """release.relayout (2026-12-19, Unity 7000.0.0b2): a product's scripts.pack is put in the product build's own layouts, read from
    the bundle the build leaves beside the player (converter_layouts/layouts), which the package never carries."""
    def test_the_product_bundle_is_used(self):
        calls = []
        with tempfile.TemporaryDirectory() as player:
            bundle = Path(player, "converter_layouts", "layouts")
            bundle.parent.mkdir()
            bundle.write_bytes(b"x")
            with mock.patch.object(release.subprocess, "run", lambda cmd, cwd=None: calls.append(cmd) or mock.Mock(returncode=0)):
                release.relayout("/out/scripts.pack", player)
                release.relayout("/out/scripts.pack", player, release.tween_route.FREE)
        command = ["-m", "udpr_convert.scripts", "relayout", "/out/scripts.pack", str(bundle)]
        self.assertEqual(calls[0][1:], command)                          # (with DOTween Pro the pack names no layouts of Lustre's own)
        self.assertEqual(calls[1][1:], command + ["Lustre.Player|Lustre.Animation|SceneTween", "Lustre.Player|Lustre.Animation|SceneTweenLifecycle"])

    def test_a_player_without_the_bundle_is_refused(self):
        with tempfile.TemporaryDirectory() as player, self.assertRaises(SystemExit) as e:
            release.relayout("/out/scripts.pack", player)
        self.assertIn("converter_layouts", str(e.exception))

    def test_the_bundle_folder_is_not_packaged(self):
        self.assertIn("converter_layouts", release.SKIP_TOP)


class ArrangeTests(unittest.TestCase):
    def test_the_second_lustre_exe_is_the_checked_one(self):
        def damaged(src, dst):
            Path(dst).write_bytes(b"not it")
        with tempfile.TemporaryDirectory() as d, mock.patch.object(release, "copy_file", damaged):
            Path(d, "Lustre.exe").write_bytes(b"MZ")
            with self.assertRaises(SystemExit):
                release.arrange(d, True, "win64")


class ConverterFilesTests(unittest.TestCase):
    def package(self, files):
        t = tempfile.mkdtemp()
        for rel in files:
            Path(t, rel).parent.mkdir(parents=True, exist_ok=True)
            Path(t, rel).write_bytes(b"x")
        return t

    def test_windows_and_linux_layouts(self):
        win = self.package(["Managed/Lustre.ShaderXlate.dll", "Lustre_Data/Plugins/x86_64/lustre_shader_compiler.dll", "Lustre.exe"])
        self.assertEqual(release.converter_files(win, "win64"),
                         ["Managed/Lustre.ShaderXlate.dll", "Lustre_Data/Plugins/x86_64/lustre_shader_compiler.dll"])
        lin = self.package(["Lustre_Data/Managed/Lustre.ShaderXlate.dll", "Lustre_Data/Plugins/x86_64/liblustre_shader_compiler.so"])
        self.assertEqual(release.converter_files(lin, "linux64"),
                         ["Lustre_Data/Managed/Lustre.ShaderXlate.dll", "Lustre_Data/Plugins/x86_64/liblustre_shader_compiler.so"])
        for package, other in ((win, "linux64"), (lin, "win64")):      # the other platform's library is not the target's
            with self.assertRaises(SystemExit) as e:
                release.converter_files(package, other)
            self.assertIn("library", str(e.exception))

    def test_a_package_without_the_native_library_is_refused(self):
        with self.assertRaises(SystemExit) as e:
            release.converter_files(self.package(["Managed/Lustre.ShaderXlate.dll"]), "win64")
        self.assertIn("library", str(e.exception))


if __name__ == "__main__":
    unittest.main()
