"""The phones' steps of the product build: what has to be given before Unity is started, an existing Xcode project that is only finished, the assemblies a phone builds against,
and the C# side of an iPhone's sound. Unity, Xcode and Wwise are not used."""
import contextlib
import importlib.util
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "setup" / "lib"))
import android_app  # noqa: E402
import references  # noqa: E402


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


product = load("product_of_the_phones", ROOT / "setup/stages/product.py")
sound = load("ios_sound_of_the_phones", ROOT / "native/ios_sound/build.py")


class PhoneBuildTests(unittest.TestCase):
    def main(self, target, *arguments):
        """The steps product.py takes, or what it refuses with."""
        did = []
        step = lambda name, result=None: mock.Mock(side_effect=lambda *a, **k: did.append((name, *a)) or result)
        with mock.patch.multiple(product, TARGET=target, make_project=step("project", "/project"), build_player=step("unity", "/made"), finish_ios=step("ios"), finish_android=step("android")), \
                mock.patch("sys.argv", ["product.py", *arguments]), contextlib.redirect_stdout(io.StringIO()):
            try:
                product.main()
            except SystemExit as e:
                self.assertIn("--editlayer-from", str(e))
                return "refused", did
        return [d[0] for d in did], did

    def test_what_it_needs_is_asked_for_first(self):
        given = ("--editlayer-from", "/linux", "--converter-from", "/package")
        for target in ("ios", "android"):
            with self.subTest(target):
                self.assertEqual(self.main(target), ("refused", []))
                self.assertEqual(self.main(target, "--until", "editlayer"), ("refused", []))
                self.assertEqual(self.main(target, "--until", "project")[0], ["project"])
                self.assertEqual(self.main(target, "--until", "player")[0], ["project", "unity"])
                self.assertEqual(self.main(target, *given)[0], ["project", "unity", target])
                for until in ((), ("--until", "player"), ("--until", "project")):
                    self.assertEqual(self.main(target, "--player", "/before", *until), ("refused", []))
                steps, did = self.main(target, "--player", "/before", *given)
                self.assertEqual((steps, did[0][1:4]), ([target], tuple(str(Path(p).absolute()) for p in ("/before", "/linux", "/package"))))

    def test_android_absolute_il2cpp_maps_quote_paths_and_repair_existing_export(self):
        prefix = "X:/Fixture Workspace/Player SDK"
        flags = "-fno-strict-aliasing"
        stack = "-DIL2CPP_ENABLE_PLATFORM_THREAD_STACKSIZE=1"
        text = f'def command = "{prefix}/il2cpp/bin/Release/il2cpp.exe"\n{flags} {stack}'
        first = f"-ffile-prefix-map={prefix}=il2cpp"
        second = "-ffile-prefix-map=${workingDir}=app"
        old = text.replace(flags, f"{flags} {first} {second}")
        expected = text.replace(flags, " ".join((flags, r'\"' + first + r'\"', r'\"' + second + r'\"')))
        self.assertEqual(android_app.remap_il2cpp_paths(text), expected)
        self.assertEqual(android_app.remap_il2cpp_paths(old), expected)
        self.assertEqual(android_app.remap_il2cpp_paths(expected), expected)

    def test_android_takes_windows_or_linux_desktop_references(self):
        for windows in (True, False):
            with self.subTest(windows=windows), tempfile.TemporaryDirectory() as folder:
                desktop = Path(folder, "desktop")
                data = desktop / "Lustre_Data"
                shipped = data / "StreamingAssets/Lustre"
                editlayer = shipped / "editlayer"
                editlayer.mkdir(parents=True)
                (editlayer / "manifest.tsv").write_text("fixture")
                packs = shipped / "converter"
                packs.mkdir()
                (packs / "scripts.pack").write_bytes(b'{"scripts": {}}')
                managed = (desktop if windows else data) / "Managed"
                managed.mkdir()
                if windows:
                    (desktop / "Lustre.exe").touch()
                phone = Path(folder, "android")
                with mock.patch.object(product.references, "make") as strip:
                    product.phone_converter(str(phone), str(desktop), str(desktop), android=True)
                    strip.assert_called_once_with(str(managed), str(phone / "references"))
                self.assertEqual((phone / "converter/scripts.pack").read_bytes(), b'{"scripts": {}}')
                if windows:
                    with self.assertRaisesRegex(SystemExit, "needs a Linux product player"):
                        product.phone_converter(str(phone), str(desktop), str(desktop))

    def test_the_assemblies_that_are_read_are_never_deleted(self):
        with tempfile.TemporaryDirectory() as folder:
            managed = Path(folder, "player", "Managed")
            managed.mkdir(parents=True)
            (managed / "a.dll").write_bytes(b"code")
            for output in (managed, managed.parent, Path(folder), managed / ".." / "Managed"):
                with self.assertRaisesRegex(SystemExit, "holds the assemblies"):
                    references.make(managed, output)
                self.assertEqual((managed / "a.dll").read_bytes(), b"code")

    def test_the_sounds_functions_stay_when_there_are_no_new_ones(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            api, out = Path(folder, "API"), Path(folder, "out")
            made, mac = out / "API/iOS", api / "Generated/Mac"
            made.mkdir(parents=True)
            (made / "Before_iOS.cs").write_text("before")
            with self.assertRaisesRegex(SystemExit, "no functions for C#"):
                sound.csharp(api, out)
            mac.mkdir(parents=True)
            (mac / "Enum_Mac.cs").write_text("#if %s\n#endif // %s\n" % (sound.GUARD, sound.GUARD))        # (a file without a function)
            with self.assertRaisesRegex(SystemExit, "no functions for C#"):
                sound.csharp(api, out)
            (mac / "A_Mac.cs").write_text("another guard")
            with self.assertRaisesRegex(SystemExit, "guard"):
                sound.csharp(api, out)
            self.assertEqual([p.name for p in made.iterdir()], ["Before_iOS.cs"])
            (mac / "A_Mac.cs").write_text('#if %s\n[DllImport("AkSoundEngine", EntryPoint="CSharp_Init")]\n#endif // %s\n' % (sound.GUARD, sound.GUARD))
            self.assertEqual(sound.csharp(api, out), {"CSharp_Init"})
            self.assertEqual(sorted(p.name for p in made.iterdir()), ["A_iOS.cs", "Enum_iOS.cs"])
            self.assertIn('DllImport("__Internal"', (made / "A_iOS.cs").read_text())


if __name__ == "__main__":
    unittest.main()
