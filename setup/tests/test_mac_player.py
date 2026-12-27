"""The Mac target of the product build: where its parts are, its ad-hoc signature (setup/lib/macsign.py), and the clear "not yet" of
the steps that do not handle it. The app and its program are authored here, byte by byte; no Mac, no Unity."""
import importlib.util
import os
from pathlib import Path
import plistlib
import struct
import sys
import tempfile
import unittest

SETUP = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SETUP / "lib"))
import macsign  # noqa: E402
import sdl3  # noqa: E402
import targets  # noqa: E402

spec = importlib.util.spec_from_file_location("product_under_mac_test", SETUP / "stages/product.py")
product = importlib.util.module_from_spec(spec)
spec.loader.exec_module(product)


def program(code=b"\x1f\x20\x03\xd5" * 3000, cpu=macsign.ARM64):
    """A Mach-O file with a __TEXT and a __LINKEDIT segment and an empty place for a signature."""
    text = (0x4000 + len(code) + 0x3FFF) // 0x4000 * 0x4000
    segment = lambda name, vm, size, offset, filesize: struct.pack("<II16sQQQQiiII", 0x19, 72, name, vm, size, offset, filesize, 5, 5, 0, 0)
    commands = segment(b"__TEXT", 1 << 32, text, 0, text) + segment(b"__LINKEDIT", (1 << 32) + text, 0x4000, text, 48) + struct.pack("<IIII", 0x1D, 16, text + 32, 16)
    head = macsign.MACHO + struct.pack("<IIIIIII", cpu, 0, 2, 3, len(commands), 0, 0) + commands
    body = head + b"\0" * (0x4000 - len(head)) + code
    return body + b"\0" * (text - len(body)) + b"s" * 32 + b"\0" * 16


class MacPlayerTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.player = Path(temp.name)
        self.app = self.player / "Lustre.app"
        contents = self.app / "Contents"
        for folder in ("MacOS", "Frameworks", "PlugIns", "Resources/Data/Managed", "Resources/Data/StreamingAssets/Lustre"):
            (contents / folder).mkdir(parents=True)
        (contents / "MacOS/Lustre").write_bytes(program())
        (contents / "Info.plist").write_bytes(plistlib.dumps({"CFBundleExecutable": "Lustre", "CFBundleIdentifier": "org.lustre.lustre"}))
        self.library = contents / "Frameworks/UnityPlayer.dylib"
        self.library.write_bytes(macsign.sign_program(program(b"lib!" * 5000), "UnityPlayer", b"", b""))
        self.managed = contents / "Resources/Data/Managed/Lustre.Player.dll"
        self.managed.write_bytes(b"MZ owned")
        self.icon = contents / "Resources/PlayerIcon.icns"
        self.icon.write_bytes(b"icns of Unity's")

    def test_the_parts_of_each_player(self):
        self.assertEqual(targets.of(str(self.player)), "macos")
        self.assertEqual(targets.data(str(self.player)), str(self.app / "Contents/Resources/Data"))
        self.assertEqual(targets.managed(str(self.player)), str(self.managed.parent))
        self.assertEqual(product.managed_dir(str(self.player)), str(self.managed.parent))
        with tempfile.TemporaryDirectory() as other:
            self.assertEqual((targets.of(other), targets.managed(other)), ("linux64", None))
            Path(other, "Managed").mkdir()
            Path(other, "Lustre.exe").write_bytes(b"")
            self.assertEqual((targets.of(other), targets.managed(other)), ("win64", os.path.join(other, "Managed")))

    def test_signed_and_every_later_change_is_noticed(self):
        app = str(self.app)
        product.seal_mac(str(self.player))
        self.assertEqual(macsign.check_app(app), [])
        self.assertEqual(self.icon.read_bytes(), (Path(product.paths.PROJECT) / "native/mac_app/Lustre.icns").read_bytes())
        first = (self.app / "Contents/MacOS/Lustre").read_bytes()
        product.seal_mac(str(self.player))                                   # (again over the same files: the same signature)
        self.assertEqual((self.app / "Contents/MacOS/Lustre").read_bytes(), first)
        self.assertTrue(os.access(self.app / "Contents/MacOS/Lustre", os.X_OK))
        added = self.managed.with_name("Assembly-CSharp.dll")
        for change, undo, words in ((lambda: added.write_bytes(b"x"), added.unlink, "not in the seal"),
                                    (lambda: self.managed.write_bytes(b"MZ other"), lambda: self.managed.write_bytes(b"MZ owned"), "changed"),
                                    (lambda: self.library.write_bytes(macsign.sign_program(program(b"new!" * 5000), "UnityPlayer", b"", b"")), None, "changed")):
            change()
            self.assertIn(words, " ".join(macsign.check_app(app)))
            if undo:
                undo()
                self.assertEqual(macsign.check_app(app), [])
        product.seal_mac(str(self.player))
        self.assertEqual(macsign.check_app(app), [])
        broken = bytearray((self.app / "Contents/MacOS/Lustre").read_bytes())
        broken[0x4100] ^= 1
        (self.app / "Contents/MacOS/Lustre").write_bytes(broken)
        self.assertIn("pages", " ".join(macsign.check_app(app)))

    def test_unsigned_code_inside_the_app_is_refused(self):
        self.library.write_bytes(b"\xcf\xfa\xed\xfe" + struct.pack("<IIIIIII", macsign.ARM64, 0, 6, 0, 0, 0, 0))
        with self.assertRaises(macsign.SignError) as e:
            macsign.sign_app(str(self.app))
        self.assertIn("UnityPlayer.dylib", str(e.exception))

    def test_a_library_gets_a_librarys_signature(self):
        # SDL's library comes out of a framework: its signature speaks of an Info.plist and sealed resources, and macOS calls an app
        # with it damaged
        library = self.app / "Contents/PlugIns/libSDL3.0.dylib"
        library.parent.mkdir(exist_ok=True)
        library.write_bytes((SETUP.parent / "Assets/Plugins/macOS" / sdl3.NAMES["macos"]).read_bytes())
        self.assertIn("framework", " ".join(macsign.library_problems(library.read_bytes())))
        macsign.sign_app(str(self.app))
        self.assertEqual(macsign.library_problems(library.read_bytes()), [])
        self.assertEqual(macsign.check_app(str(self.app)), [])
        self.assertEqual(library.read_bytes()[:4], macsign.MACHO)            # (its Apple silicon code only)
        broken = bytearray(library.read_bytes())
        broken[0x5000] ^= 1
        self.assertIn("pages", " ".join(macsign.library_problems(bytes(broken))))

    def test_a_library_is_not_named_after_the_folder_it_was_built_in(self):
        def named(name):
            data = bytearray(program())
            size = 24 + 64
            count, commands = struct.unpack_from("<II", data, 16)
            struct.pack_into("<II", data, 16, count + 1, commands + size)
            struct.pack_into("<IIIIII", data, 32 + commands, macsign.LC_ID_DYLIB, size, 24, 0, 0, 0)
            data[32 + commands + 24:32 + commands + size] = name.ljust(64, b"\0")
            return bytes(data)
        out = macsign.neutral_name(named(b"/build/box/Temp/Burst/1.bundle"), "lib_burst_generated.bundle")
        self.assertIn(b"@rpath/lib_burst_generated.bundle\0", out)
        self.assertNotIn(b"/build/box", out)
        kept = named(b"@rpath/libSDL3.dylib")
        self.assertEqual(macsign.neutral_name(kept, "libSDL3.0.dylib"), kept)

    def test_a_certificate_does_not_stay_in_the_app(self):
        data = bytearray(self.library.read_bytes())
        struct.pack_into(">I", data, data.index(macsign.WRAPPER) + 4, 9)      # (a certificate part with something in it, as Unity's libraries have)
        self.library.write_bytes(bytes(data))
        self.assertIn("certificate", " ".join(macsign.library_problems(bytes(data))))
        macsign.sign_app(str(self.app))
        self.assertEqual(macsign.check_app(str(self.app)), [])
        self.assertEqual(macsign.signature(self.library.read_bytes())[2], len(macsign.WRAPPER))

    def test_apple_silicon_code_is_told_apart(self):
        self.assertIsNotNone(macsign.arm64_slice(program()))
        self.assertIsNone(macsign.arm64_slice(program(cpu=0x01000007)))
        both = macsign.FAT + struct.pack(">I", 2) + struct.pack(">IIIII", 0x01000007, 3, 4096, 10, 12) + struct.pack(">IIIII", macsign.ARM64, 0, 8192, 20, 14)
        self.assertEqual(macsign.arm64_slice(both), (8192, 20))
        self.assertIsNone(macsign.arm64_slice(b"\x7fELF"))
        library = SETUP.parent / "Assets/Plugins/macOS" / sdl3.NAMES["macos"]
        self.assertIsNotNone(macsign.arm64_slice(library.read_bytes()))
        self.assertEqual(len(macsign.code_hashes(library.read_bytes())), 2)

    def test_a_mac_player_carries_its_controller_library(self):
        self.assertIn("libSDL3", sdl3.problem(str(self.player), "macos"))
        library = SETUP.parent / "Assets/Plugins/macOS" / sdl3.NAMES["macos"]
        (self.app / "Contents/PlugIns/libSDL3.0.dylib").write_bytes(library.read_bytes())
        self.assertIsNone(sdl3.problem(str(self.player), "macos"))
        product.seal_mac(str(self.player))                                    # (the finished app's, signed as a library: still the pinned one)
        self.assertIsNone(sdl3.problem(str(self.player), "macos"))
        changed = self.app / "Contents/PlugIns/libSDL3.0.dylib"
        changed.write_bytes(changed.read_bytes() + b"x")
        self.assertIn("not the pinned", sdl3.problem(str(self.player), "macos"))

    def test_an_intel_only_sound_library_is_left_out(self):
        project = self.player / "project"
        wwise = project / product.WWISE_MAC / "Release/AkSoundEngine.bundle/Contents/MacOS"
        wwise.mkdir(parents=True)
        (wwise / "AkSoundEngine").write_bytes(program(cpu=0x01000007))
        with self.assertRaises(SystemExit) as e:
            product.mac_sound(str(project), None)
        self.assertIn("Apple silicon", str(e.exception))
        silent = self.player / "silent.dylib"
        silent.write_bytes(program())
        product.mac_sound(str(project), str(silent))
        self.assertTrue((project / product.MAC_SOUND).is_file())
        self.assertFalse((project / product.WWISE_MAC).exists())
        (project / product.MAC_SOUND).unlink()
        wwise.mkdir(parents=True)
        (wwise / "AkSoundEngine").write_bytes(program())
        product.mac_sound(str(project), None)                                 # (one with Apple silicon code is used as it is)
        self.assertTrue((wwise / "AkSoundEngine").is_file())
        self.assertFalse((project / product.MAC_SOUND).exists())

    @unittest.skipIf(os.name == "nt", "a Mac package is not made on Windows (the archive could not say which files are programs)")
    def test_the_package_holds_the_app_and_a_read_me(self):
        import contextlib, io, types, zipfile
        from unittest import mock
        spec = importlib.util.spec_from_file_location("release_under_mac_test", SETUP / "stages/release.py")
        release = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(release)
        generator = self.app / "Contents/Resources/Data/StreamingAssets/Lustre/generator"
        generator.mkdir(parents=True)
        (generator / "profiles.tsv").write_text("# id\tname\nbd130\tBrilliant Diamond 1.3.0\n")
        (self.app / "Contents/PlugIns/libSDL3.0.dylib").write_bytes((SETUP.parent / "Assets/Plugins/macOS" / sdl3.NAMES["macos"]).read_bytes())
        (self.player / "converter_layouts").mkdir()
        options = types.SimpleNamespace(without_edition=[], allow_path_leak=[], no_archive=False, custom_converter=False, ooz=None)
        # (the packs come from a development player's bundles, the libraries have tests of their own: test_shader_convert_pinned)
        packs = mock.patch.object(release, "add_packs"), mock.patch.object(release, "converter_files", return_value={}), mock.patch.object(release, "converter_provenance", return_value=[])
        stage = types.SimpleNamespace(check_player=mock.Mock(), check_profiles=mock.Mock(), check_pads=product.check_pads, seal_mac=product.seal_mac)
        with tempfile.TemporaryDirectory() as t, mock.patch.dict(sys.modules, product=stage), contextlib.redirect_stdout(io.StringIO()), packs[0] as added, packs[1], packs[2]:
            out = Path(t) / "Lustre-macos-1"
            self.assertEqual(release.make_mac_package(options, str(self.player), "bundles", str(out), t, out.name), "release")
            self.assertEqual(added.call_args.args[0::2], ("bundles", targets.data(str(out)), True))       # (into the app, as a product's)
            self.assertEqual(sorted(p.name for p in out.iterdir()), ["Lustre.app", "Read me.txt", "recomplauncher.json"])
            self.assertIn('"Brilliant Diamond.lustre"', (out / "Read me.txt").read_text())
            self.assertTrue((out / "Lustre.app/Contents/Resources/licenses/SDL3-LICENSE.txt").is_file())
            self.assertTrue((out / "Lustre.app/Contents/Resources/licenses/SPIRV-Cross-LICENSE.txt").is_file())
            self.assertEqual(macsign.check_app(str(out / "Lustre.app")), [])
            with zipfile.ZipFile(release.make_archive(str(out), t, out.name, "macos")) as z:
                program = z.getinfo(out.name + "/Lustre.app/Contents/MacOS/Lustre")
                self.assertEqual((program.create_system, program.external_attr >> 16 & 0o111), (3, 0o111))   # (still a program after unpacking)
            (self.app / "Contents/Resources/Data/Managed/Bad.dll").write_bytes(b"MZ " + release.private_markers()[-1])
            with self.assertRaises(SystemExit):
                release.make_mac_package(options, str(self.player), "bundles", str(Path(t) / "again"), t, "again")

    @unittest.skipIf(os.name == "nt", "a Mac package is not made on Windows (the archive could not say which files are programs)")
    def test_the_kraken_helper_of_an_app(self):
        import hashlib, runpy, stat, types, zipfile
        from unittest import mock
        spec = importlib.util.spec_from_file_location("release_under_mac_test", SETUP / "stages/release.py")
        release = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(release)
        script = SETUP.parent / "native/ooz/build.py"
        helper = runpy.run_path(str(script))
        built, archive = macsign.sign_program(program(b"ooz!" * 5000), "a.out", b"", b""), b"src"      # (as the linker signs it)
        with tempfile.TemporaryDirectory() as t:
            source = Path(t, "ooz")
            source.mkdir()
            for name in ("GPL-3.0.txt", "SIMDe-MIT.txt", "TOOLCHAIN-macos.txt", "src.tar.gz"):
                (source / name).write_bytes(archive)
            for name in ("build.py", helper["FRONT"]):
                (source / name).write_bytes(script.with_name(name).read_bytes())
            headers = SETUP.parent / "native/shader_compiler/toolchains/macos_include"
            for path in headers.rglob("*"):
                if path.is_file():
                    to = source / "macos_include" / path.relative_to(headers)
                    to.parent.mkdir(parents=True, exist_ok=True)
                    to.write_bytes(path.read_bytes())
            (source / "ooz").write_bytes(built)
            helper["stage"].__globals__["PINS"] = {"src": hashlib.sha256(archive).hexdigest()}
            problem = lambda: release.mac_helper_problem(str(self.app), str(source))
            with mock.patch.object(release, "TARGET", "macos"), mock.patch.object(release, "ooz_pin", lambda: hashlib.sha256(built).hexdigest()), \
                    mock.patch.object(runpy, "run_path", return_value=helper):
                self.assertIn("missing", problem())
                self.assertIsNone(release.ooz_problem(types.SimpleNamespace(ooz=str(source), without_ooz=False), True))
                self.assertIn("--without-ooz", release.ooz_problem(types.SimpleNamespace(ooz=None, without_ooz=False), True))
                release.stage_mac_helper(str(self.app), str(source))
                inside, texts = self.app / release.MAC_HELPER, self.app / "Contents/Resources/ooz"
                self.assertTrue((texts / "GPL-3.0.txt").is_file() and (texts / "src.tar.gz").is_file())
                self.assertFalse((texts / "ooz").exists())                       # (the program is in Contents/Helpers alone)
                self.assertIsNotNone(problem())                                   # (not signed as a part of the app yet)
                product.seal_mac(str(self.player))
                self.assertIsNone(problem())
                self.assertEqual(macsign.check_app(str(self.app)), [])
                inside.chmod(0o644)
                self.assertIn("not marked as a program", problem())
                with zipfile.ZipFile(Path(t, "plain.zip"), "w") as z:
                    z.write(inside, "Lustre/Lustre.app/Contents/Helpers/ooz")
                with self.assertRaisesRegex(SystemExit, "after unpacking"):
                    release.check_mac_programs(str(Path(t, "plain.zip")))
                inside.chmod(0o755)
                self.assertEqual(stat.S_IMODE(inside.stat().st_mode), 0o755)
                signed = inside.read_bytes()
                inside.write_bytes(macsign.signed_library(macsign.sign_program(program(b"else" * 5000), "a.out", b"", b""), "ooz"))
                self.assertIn("not the build", problem())
                inside.write_bytes(program(b"ooz!" * 5000))
                self.assertIn("not signed", problem())
                inside.write_bytes(program(b"ooz!" * 5000, cpu=0x01000007))
                self.assertIn("Apple silicon", problem())
                inside.write_bytes(signed)
                (source / "ooz").write_bytes(b"another build")
                self.assertIn("another build", problem())

    def test_other_steps_say_they_are_not_for_a_mac(self):
        with self.assertRaises(SystemExit) as e:
            targets.need("macos", ("win64", "linux64"), "build")
        self.assertIn("build: not for a Mac yet", str(e.exception))
        with self.assertRaises(SystemExit):
            targets.need("amiga", targets.UNITY, "product")
        targets.need("macos", targets.UNITY, "product")


if __name__ == "__main__":
    unittest.main()
