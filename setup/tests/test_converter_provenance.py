"""The shader converter's way into a package: shader_convert's machine-path check counts a login only as a path
component; an install cut short leaves no writer registration; product.py copies only a converter that is complete for the target
and this checkout's pinned build (else --custom-converter) and checks the copy; release.py checks the package's converter binaries
and Lustre.Player's writer identity against the pin."""
import contextlib
import io
import os
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest import mock

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "setup" / "stages"))
sys.argv = sys.argv[:1]
import shader_convert  # noqa: E402
import product  # noqa: E402
import release  # noqa: E402

WIN_LIB = "Windows/x86_64/lustre_shader_compiler.dll"


def quiet(fn, *args, **kw):
    with contextlib.redirect_stdout(io.StringIO()):
        return fn(*args, **kw)


class BuildPathsTest(unittest.TestCase):
    def test_a_login_is_a_path_component_not_a_word(self):
        with mock.patch("getpass.getuser", return_value="user"):
            self.assertEqual(shader_convert.build_paths(b"MZ\0\0userDefinedMap\0test\0root\0"), [])
            self.assertEqual(shader_convert.build_paths(b"MZ\0\0D:/work/user/obj/a.pdb\0"), ["login"])
            self.assertEqual(shader_convert.build_paths("D:\\user\\src\\a.cs".encode("utf-16-le")), ["login"])

    def test_the_pinned_builds_pass_for_short_logins(self):
        for login in ("user", "root", "test", "lustre"):
            with mock.patch("getpass.getuser", return_value=login):
                for f in shader_convert.pinned():
                    self.assertEqual(shader_convert.build_paths(f.read_bytes()), [], (login, f.name))


class InstallOrderTest(unittest.TestCase):
    def setUp(self):
        self.p = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.p)
        for rel in (shader_convert.PLAYER_ASMDEF, shader_convert.HOOK_FILE):
            (self.p / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(REPO / rel, self.p / rel)
        self.reg = self.p / shader_convert.TARGET / shader_convert.REGISTRATION_FILE

    def test_an_install_cut_short_leaves_no_writer(self):
        quiet(shader_convert.install, self.p, shader_convert.plan(self.p, *shader_convert.pinned()))
        self.assertTrue(self.reg.is_file())
        self.assertEqual(shader_convert.stale(self.p), [])
        other = self.p / "other.dll"
        other.write_bytes(b"MZ another translator build")
        t, lin, win = shader_convert.pinned()
        files = shader_convert.plan(self.p, other, lin, win)
        real, n = shader_convert.write, [0]

        def cut(path, data):
            n[0] += 1
            if n[0] > 3:
                raise KeyboardInterrupt
            real(path, data)
        with mock.patch.object(shader_convert, "write", cut), self.assertRaises(KeyboardInterrupt):
            quiet(shader_convert.install, self.p, files)
        self.assertFalse(self.reg.exists())

    def test_an_obsolete_file_keeps_the_writer_out_until_it_is_gone(self):
        files = shader_convert.plan(self.p, *shader_convert.pinned())
        quiet(shader_convert.install, self.p, files)
        old = self.p / shader_convert.TARGET / "Sources" / "Old.cs"       # an earlier install's file; nothing else changed
        old.write_text("//", encoding="utf-8")
        real, seen = Path.unlink, []

        def cut(path, *a, **k):
            if path.name == "Old.cs":
                seen.append(self.reg.exists())
                raise KeyboardInterrupt
            return real(path, *a, **k)
        with mock.patch.object(Path, "unlink", cut), self.assertRaises(KeyboardInterrupt):
            quiet(shader_convert.install, self.p, files)
        self.assertEqual(seen, [False])                       # gone before the cleanup, not back after it was cut short
        self.assertFalse(self.reg.exists())
        quiet(shader_convert.install, self.p, files)          # a rerun finishes it
        self.assertTrue(self.reg.is_file())
        self.assertFalse(old.exists())
        self.assertEqual(shader_convert.stale(self.p), [])

    def test_the_registration_is_written_last_and_kept_when_nothing_changes(self):
        files = shader_convert.plan(self.p, *shader_convert.pinned())
        order = []
        with mock.patch.object(shader_convert, "write", lambda path, data: order.append(path)):
            quiet(shader_convert.install, self.p, files)
        self.assertEqual(order[-2:], [self.reg, self.reg.with_name(self.reg.name + ".meta")])
        quiet(shader_convert.install, self.p, files)
        before = self.reg.stat().st_mtime_ns
        quiet(shader_convert.install, self.p, files)
        self.assertEqual(self.reg.stat().st_mtime_ns, before)


class PickConverterTest(unittest.TestCase):
    def setUp(self):
        self.t = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.t)
        self.local, self.installed = str(self.t / "local"), str(self.t / "installed")
        self.pinned = set()
        for p in (
                mock.patch.object(product, "CONVERTER_NEEDS", ["Lustre.ShaderXlate.dll", "Sources/Registration.cs", WIN_LIB]),
                mock.patch.object(product.paths, "PROJECT", self.local),
                mock.patch.object(product, "converter_state",
                                  lambda b: product.PINNED if b in self.pinned else "NOT the pinned one: 1 files differ")):
            p.start()
            self.addCleanup(p.stop)

    def make(self, base, *parts):
        for rel in parts:
            f = Path(base, product.CONVERTER, rel)
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_bytes(b"x")

    def test_a_local_install_without_the_target_library_gives_way(self):
        self.make(self.local, "Lustre.ShaderXlate.dll", "Sources/Registration.cs", "Linux/x86_64/liblustre_shader_compiler.so")
        self.make(self.installed, "Lustre.ShaderXlate.dll", "Sources/Registration.cs", WIN_LIB)
        self.pinned |= {self.local, self.installed}
        self.assertEqual(product.pick_converter(self.installed, False), self.installed)

    def test_a_pinned_install_wins_over_a_stale_local_one(self):
        for b in (self.local, self.installed):
            self.make(b, "Lustre.ShaderXlate.dll", "Sources/Registration.cs", WIN_LIB)
        self.pinned.add(self.installed)
        self.assertEqual(product.pick_converter(self.installed, False), self.installed)
        self.pinned.add(self.local)
        self.assertEqual(product.pick_converter(self.installed, False), self.local)

    def test_no_writer_or_no_pinned_build_stops(self):
        self.make(self.local, "Lustre.ShaderXlate.dll", WIN_LIB)            # no Registration.cs
        self.pinned.add(self.local)
        with self.assertRaises(SystemExit) as e:
            product.pick_converter(self.local, False)
        self.assertIn("no Sources/Registration.cs", str(e.exception))
        self.make(self.installed, "Lustre.ShaderXlate.dll", "Sources/Registration.cs", WIN_LIB)
        with self.assertRaises(SystemExit) as e:
            product.pick_converter(self.installed, False)
        self.assertIn("--custom-converter", str(e.exception))
        self.assertEqual(product.pick_converter(self.installed, True), self.installed)   # a test build of one's own


class ReleaseProvenanceTest(unittest.TestCase):
    def setUp(self):
        patch = mock.patch.object(release, "TARGET", "win64")                  # (a Windows package, whatever this machine builds)
        patch.start()
        self.addCleanup(patch.stop)
        self.out = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.out)
        t, _lin, win = shader_convert.pinned()
        (self.out / "Managed").mkdir()
        (self.out / "Lustre_Data/Plugins/x86_64").mkdir(parents=True)
        shutil.copy(t, self.out / "Managed" / t.name)
        shutil.copy(win, self.out / "Lustre_Data/Plugins/x86_64" / win.name)
        self.metal, = shader_convert.pinned(keys=("windows_metal",))
        shutil.copy(self.metal, self.out / "Lustre_Data/Plugins/x86_64" / self.metal.name)
        self.identity = "Lustre.ShaderConvert:" + shader_convert.converter_identity(*shader_convert.pinned())
        self.files = ["Managed/" + t.name, "Lustre_Data/Plugins/x86_64/" + win.name]

    def player(self, identity):
        (self.out / "Managed/Lustre.Player.dll").write_bytes(b"MZ\0\0" + identity.encode("utf-16-le") + b"\0\0")

    def test_the_pinned_converter_passes(self):
        self.player(self.identity)
        self.assertIn("the pinned build", quiet_out(release.converter_provenance, str(self.out), self.files))

    def test_a_package_gets_the_licences_of_what_it_contains(self):
        for target in ("linux64", "win64", "macos"):
            folder = self.out / target
            release.add_licences(str(folder), target)
            names = {f.name for f in folder.iterdir()}
            for part in ("Ryujinx-", "SPIRV-Cross-", "SPIRV-Tools-", "glslang-", "shaderc-", "SMOLV-", "Generator-libraries-", "SDL3-", "uDPRE-"):
                self.assertTrue([n for n in names if n.startswith(part)], (target, part, sorted(names)))
            self.assertEqual(target == "win64", bool([n for n in names if n.startswith("llvm-mingw")]))

    def test_a_missing_or_other_metal_writer_is_refused(self):
        self.player(self.identity)
        packed = self.out / "Lustre_Data/Plugins/x86_64" / self.metal.name
        packed.write_bytes(packed.read_bytes() + b"\0")
        with self.assertRaisesRegex(SystemExit, "shader_msl"):
            quiet(release.converter_provenance, str(self.out), self.files)
        packed.unlink()
        with self.assertRaisesRegex(SystemExit, "0 .*shader_msl"):
            quiet(release.converter_provenance, str(self.out), self.files)

    def test_a_mac_app_carries_the_signed_libraries(self):
        import macsign
        out = Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, out)
        translator, = shader_convert.pinned(keys=("translator",))
        libraries = shader_convert.pinned(keys=("mac_lib", "mac_metal"))
        shutil.copy(translator, out / translator.name)
        (out / "Lustre.Player.dll").write_bytes(b"MZ\0\0" + self.identity.encode("utf-16-le") + b"\0\0")
        files = [translator.name, libraries[0].name]
        for sign in (False, True):
            for f in libraries:
                data = f.read_bytes()
                (out / f.name).write_bytes(macsign.signed_library(data, f.name) if sign else data)
            self.assertIn("the pinned build", quiet_out(release.converter_provenance, str(out), files, False, "macos"))
        (out / libraries[0].name).write_bytes(macsign.signed_library(libraries[1].read_bytes(), libraries[0].name))
        with self.assertRaisesRegex(SystemExit, "shader_compiler"):
            quiet(release.converter_provenance, str(out), files, False, "macos")

    def test_another_library_or_writer_is_refused(self):
        self.player(self.identity[:-4] + "0000")
        with self.assertRaises(SystemExit) as e:
            quiet(release.converter_provenance, str(self.out), self.files)
        self.assertIn("shader writer", str(e.exception))
        self.player("")
        with self.assertRaises(SystemExit) as e:
            quiet(release.converter_provenance, str(self.out), self.files)
        self.assertIn("no registration", str(e.exception))
        self.player(self.identity)
        with open(self.out / self.files[1], "ab") as f:
            f.write(b"\0")
        with self.assertRaises(SystemExit):
            quiet(release.converter_provenance, str(self.out), self.files)
        self.assertIn("NOT the pinned build", quiet_out(release.converter_provenance, str(self.out), self.files, True))

    def test_the_report_names_the_packaged_writer_and_returns_what_differs(self):
        other = self.identity[:-4] + "0000"
        self.player(other)
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            problems = release.converter_provenance(str(self.out), self.files, True, "win64")
        self.assertIn("writer " + other[len("Lustre.ShaderConvert:"):][:16], buf.getvalue())
        self.assertEqual(len(problems), 1)
        self.player("")
        self.assertIn("writer missing", quiet_out(release.converter_provenance, str(self.out), self.files, True))
        self.player(self.identity)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(release.converter_provenance(str(self.out), self.files, False, "win64"), [])

    def test_the_target_library_is_the_one_checked(self):
        self.player(self.identity)
        _t, lin, _win = shader_convert.pinned()
        shutil.copy(lin, self.out / "Lustre_Data/Plugins/x86_64" / lin.name)     # (the other platform's: not what win64 loads)
        self.assertEqual(release.converter_files(str(self.out), "win64"), self.files)
        (self.out / self.files[1]).unlink()
        with self.assertRaises(SystemExit) as e:                               # the pinned Linux library alone does not do
            release.converter_files(str(self.out), "win64")
        self.assertIn("library", str(e.exception))
        shutil.copy(lin, self.out / self.files[1])                             # Linux bytes under the Windows name: refused
        with self.assertRaises(SystemExit):
            quiet(release.converter_provenance, str(self.out), self.files, False, "win64")

    def test_two_copies_are_refused(self):
        t, _lin, win = shader_convert.pinned()
        (self.out / "Lustre_Data/Managed").mkdir(parents=True)
        shutil.copy(t, self.out / "Lustre_Data/Managed" / t.name)
        with self.assertRaises(SystemExit) as e:
            release.converter_files(str(self.out), "win64")
        self.assertIn("more than one", str(e.exception))
        self.assertIn("Lustre_Data/Managed/" + t.name, str(e.exception))


class ReleaseStagingTest(unittest.TestCase):
    def test_a_package_is_published_only_after_its_checks(self):
        source = (REPO / "setup/stages/release.py").read_text(encoding="utf-8")
        main = source[source.index("def main():"):source.index("\ndef make_package(")]
        package = source[source.index("\ndef make_package("):]
        made, archived, published = (main.index(s) for s in ("make_package(", "make_archive(", "publish("))
        self.assertLess(made, archived)
        self.assertLess(archived, published)                     # (the archive is made from the checked, staged tree)
        self.assertLess(main.index("new_staging("), made)
        for check in ("converter_provenance(", "refuse_private_paths(", "check_player(out)", "not_for_release"):
            self.assertIn(check, package, check)               # (all on the staged tree, before main publishes it)

    def test_a_custom_converter_package_is_marked_and_gets_no_archive(self):
        source = (REPO / "setup/stages/release.py").read_text(encoding="utf-8")
        body = source[source.index("\ndef make_package("):]
        self.assertIn("waived = converter_provenance(", body)
        self.assertIn("if waived:", body)
        self.assertIn('if not_for_release:\n        return "test"', body)
        main = source[source.index("def main():"):source.index("\ndef make_package(")]
        self.assertIn('make_archive(out, staging, name) if kind == "release" else None', main)


def quiet_out(fn, *args):
    buf = io.StringIO()
    with contextlib.redirect_stdout(buf):
        fn(*args)
    return buf.getvalue()


if __name__ == "__main__":
    unittest.main()
