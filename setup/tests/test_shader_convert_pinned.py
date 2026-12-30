"""Setup stage converter: shader_convert.py installs the builds this checkout pins (setup/data/shader_converter.json), and its
stale() check says when a project's install is not that one."""
import ast
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest import mock

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "setup" / "stages"))
import shader_convert  # noqa: E402


class PinnedBuildsTest(unittest.TestCase):
    def test_the_checkout_holds_its_pinned_builds(self):
        man = json.loads((REPO / "setup/data/shader_converter.json").read_text(encoding="utf-8"))
        for key in ("translator", "linux_lib", "windows_lib"):
            f = REPO / man[key]["path"]
            self.assertEqual(hashlib.sha256(f.read_bytes()).hexdigest(), man[key]["sha256"], key)
        self.assertEqual([f.name for f in shader_convert.pinned()],
                         ["Lustre.ShaderXlate.dll", "liblustre_shader_compiler.so", "lustre_shader_compiler.dll"])

    def test_the_mac_phone_and_metal_libraries_are_installed_and_do_not_count_for_linux_and_windows(self):
        more = dict(zip(shader_convert.MORE.values(), shader_convert.pinned(keys=tuple(shader_convert.MORE))))
        with tempfile.TemporaryDirectory() as d:
            project = Path(d)
            (project / shader_convert.PLAYER_ASMDEF).parent.mkdir(parents=True)
            (project / shader_convert.PLAYER_ASMDEF).write_text("{}", encoding="utf-8")
            files = shader_convert.plan(project, *shader_convert.pinned())
        magic = {"Linux": b"\x7fELF", "Windows": b"MZ", "macOS": b"\xcf\xfa\xed\xfe", "Android": b"\x7fELF", "iOS": b"!<arch>\n"}
        for place, f in more.items():
            data, (importer, platforms) = files[place]
            self.assertEqual(data, f.read_bytes())
            self.assertTrue(data.startswith(magic[place.split("/")[0]]), place)
            system = place.split("/")[0]
            player = {"Linux": "Linux64", "Windows": "Win64", "macOS": "OSXUniversal", "Android": "Android", "iOS": "iOS"}[system]
            editor = [] if system in ("Android", "iOS") else ["Editor"]        # (the editor never loads a phone's library)
            self.assertEqual([name for name, _ in platforms], editor + [player], place)
        self.assertIn("Notices/SPIRV-Cross-LICENSE.txt", files)
        for line in shader_convert.REGISTRATION.splitlines():                  # (a C# text does not go over a line's end)
            self.assertEqual(line.count('"') % 2, 0, line)
        self.assertEqual(len(shader_convert.pinned()), 3)                      # (the identity's: shader_convert.converter_identity)

    def test_a_build_that_is_not_the_pinned_one_is_refused(self):
        with tempfile.TemporaryDirectory() as t:
            repo, pins = Path(t), {}
            for key, name in (("translator", "a.dll"), ("linux_lib", "b.so"), ("windows_lib", "c.dll")):
                (repo / name).write_bytes(key.encode())
                pins[key] = {"path": name, "sha256": hashlib.sha256(key.encode()).hexdigest()}
            (repo / "pin.json").write_text(json.dumps(pins), encoding="utf-8")
            self.assertEqual(len(shader_convert.pinned(repo / "pin.json", repo)), 3)
            (repo / "b.so").write_bytes(b"another build")
            with self.assertRaises(SystemExit) as e:
                shader_convert.pinned(repo / "pin.json", repo)
            self.assertIn("b.so", str(e.exception))


class IdentityTest(unittest.TestCase):
    def test_the_mac_part_does_not_make_other_players_convert_again(self):
        names = {f.name for f in shader_convert.sources()}
        for f in shader_convert.METAL:
            self.assertTrue(f.is_file(), f)
            self.assertNotIn(f.name, names)
        self.assertIn("ProgramBuilder.cs", names)
        with tempfile.TemporaryDirectory() as t:
            project = Path(t)
            (project / shader_convert.PLAYER_ASMDEF).parent.mkdir(parents=True)
            (project / shader_convert.PLAYER_ASMDEF).write_text("{}", encoding="utf-8")
            files = shader_convert.plan(project, *shader_convert.pinned())
            for f in shader_convert.METAL:                       # (installed all the same: the shared parts call them)
                self.assertIn("Sources/" + f.name, files)

    def test_a_mac_knows_when_its_part_changed(self):
        identity = shader_convert.converter_identity(*shader_convert.pinned())
        with tempfile.TemporaryDirectory() as t:
            other = Path(t) / "MetalPrograms.cs"
            other.write_bytes(shader_convert.METAL[0].read_bytes() + b"// changed\n")
            mark = shader_convert.metal_identity()
            with mock.patch.object(shader_convert, "METAL", [other, shader_convert.METAL[1]]):
                self.assertNotEqual(shader_convert.metal_identity(), mark)
            files = shader_convert.plan(REPO, *shader_convert.pinned())
        registration = files[shader_convert.REGISTRATION_FILE][0].decode()
        self.assertIn(identity + '" + (ShaderTarget.Metal ? ":metal:' + mark, registration)


    def pin(self, same):
        t = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, t)
        (t / "pin.json").write_text(json.dumps({"same_output": same}), encoding="utf-8")
        return t / "pin.json"

    def test_the_same_output_list_counts_only_for_the_converter_it_was_proven_for(self):
        entry = {"identity": "0" * 32, "date": "2026-12-28", "compared": "everything"}
        pin = self.pin({"identity": "1" * 32, "as": [entry]})
        self.assertEqual(shader_convert.same_output("1" * 32, pin), ["0" * 32])
        self.assertEqual(shader_convert.same_output("2" * 32, pin), [])
        for lacking in ("date", "compared"):
            with self.assertRaises(SystemExit):
                shader_convert.same_output("1" * 32, self.pin({"identity": "1" * 32, "as": [{**entry, lacking: ""}]}))

    def test_the_pinned_list_is_for_this_converter_and_reaches_the_player(self):
        identity = shader_convert.converter_identity(*shader_convert.pinned())
        listed = json.loads(shader_convert.PIN.read_text(encoding="utf-8")).get("same_output")
        same = shader_convert.same_output(identity)
        if listed:
            self.assertEqual(listed["identity"], identity, "the converter changed: prove its output again or take the list out")
        self.assertNotIn(identity, same)
        registration = shader_convert.plan(REPO, *shader_convert.pinned())[shader_convert.REGISTRATION_FILE][0].decode()
        line = next(l for l in registration.splitlines() if "SameOutput" in l)
        self.assertEqual(line.count("Lustre.ShaderConvert:"), len(same))
        for s in same:
            self.assertIn('"Lustre.ShaderConvert:%s" + (ShaderTarget.Metal ? ":metal:%s" : "")' % (s, shader_convert.metal_identity()), line)


class StaleTest(unittest.TestCase):
    def project(self):
        t = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, t)
        (t / shader_convert.PLAYER_ASMDEF).parent.mkdir(parents=True)
        (t / shader_convert.PLAYER_ASMDEF).write_text("{}", encoding="utf-8")
        return t

    def test_an_install_of_the_pinned_builds_is_up_to_date(self):
        p = self.project()
        self.assertIn(shader_convert.TARGET + ".meta", shader_convert.stale(p))          # (nothing installed yet)
        shader_convert.install(p, shader_convert.plan(p, *shader_convert.pinned()))
        self.assertEqual(shader_convert.stale(p), [])
        self.assertTrue((p / shader_convert.TARGET / "Windows/x86_64/lustre_shader_compiler.dll").is_file())
        self.assertTrue((p / shader_convert.TARGET / "Linux/x86_64/liblustre_shader_compiler.so").is_file())

    def test_a_changed_or_extra_file_makes_it_stale(self):
        p = self.project()
        shader_convert.install(p, shader_convert.plan(p, *shader_convert.pinned()))
        dll = p / shader_convert.TARGET / "Lustre.ShaderXlate.dll"
        dll.write_bytes(dll.read_bytes() + b"\0")
        (p / shader_convert.TARGET / "Sources" / "Old.cs").write_text("//", encoding="utf-8")
        self.assertEqual(shader_convert.stale(p), [shader_convert.TARGET + "/Lustre.ShaderXlate.dll",
                                                   shader_convert.TARGET + "/Sources/Old.cs"])
        shader_convert.install(p, shader_convert.plan(p, *shader_convert.pinned()))      # (a rerun repairs it)
        self.assertEqual(shader_convert.stale(p), [])


class SetupStageTest(unittest.TestCase):
    def test_converter_runs_before_the_product_player_is_built(self):
        tree = ast.parse((REPO / "setup/setup.py").read_text(encoding="utf-8"))
        names = next(ast.literal_eval(n.value) for n in tree.body
                     if isinstance(n, ast.Assign) and getattr(n.targets[0], "id", "") == "NAMES")
        self.assertLess(names.index("converter"), names.index("gamecode"))
        self.assertEqual(names.index("converter"), names.index("generator") + 1)

    def test_the_product_needs_the_converter(self):
        source = (REPO / "setup/stages/product.py").read_text(encoding="utf-8")
        self.assertIn('("Assets/Plugins/LustreShaderConvert", "converter")', source)
        self.assertNotIn('("Assets/Plugins/LustreShaderConvert", "optional")', source)


if __name__ == "__main__":
    unittest.main()
