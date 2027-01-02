"""setup/lib/android_app.py: which files may lie in the Android app. What it converts the game with does, a file of the game does not."""
import importlib.util
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET
from unittest import mock
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "setup/lib"))
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import android_app  # noqa: E402
import emulator_collector  # noqa: E402


def problems_of(files, debuggable=True):
    """What android_app.check says about an app of these files (name -> content), without Android's tools."""
    with tempfile.TemporaryDirectory() as folder:
        apk = Path(folder, "app.apk")
        with zipfile.ZipFile(apk, "w") as z:
            for name, content in files.items():
                z.writestr(name, content)
        with mock.patch.object(android_app, "run", return_value="application-debuggable"), mock.patch.object(android_app, "newest", return_value=""):
            return android_app.check(str(apk), "", debuggable)


BYTES = """package org.lustre.app;
import java.io.*;
import java.util.Arrays;
class Try {
    static byte[] data = new byte[3 << 20];
    static long told, room = 1L << 40, stopAt = Long.MAX_VALUE;
    static String copy(long size) {
        told = 0;
        // (as from a pipe: a few bytes at a time, and no place can be looked up)
        InputStream from = new InputStream() {
            int at;
            public int read() { throw new IllegalStateException(); }
            public int read(byte[] b, int off, int n) { if (at == data.length) return -1; n = Math.min(Math.min(n, 65536), data.length - at); System.arraycopy(data, at, b, off, n); at += n; return n; }
        };
        ByteArrayOutputStream to = new ByteArrayOutputStream();
        File in = new File(".") { public long getUsableSpace() { return room - to.size(); } };
        try {
            long n = LustreBytes.copy(from, to, size, in, 1 << 20, new LustreBytes.Steps() { public boolean stopped() { return told >= stopAt; } public void copied(long b) { told += b; } });
            return n + " " + (told == n) + " " + Arrays.equals(to.toByteArray(), Arrays.copyOf(data, (int) n));
        } catch (IOException e) { return e.getMessage() + (to.size() <= data.length && room - to.size() >= 1 << 20 ? "" : " (too late)"); }
    }
    public static void main(String[] a) {
        for (int i = 0; i < data.length; i++) data[i] = (byte) (i * 31 >> 3);
        System.out.println(copy(data.length)); System.out.println(copy(-1)); System.out.println(copy(data.length + 5)); System.out.println(copy(data.length - 5));
        room = 4 << 20; System.out.println(copy(-1)); System.out.println(copy(data.length));
        room = 1L << 40; stopAt = 1 << 20; System.out.println(copy(-1));
    }
}
"""


class AndroidAppTests(unittest.TestCase):
    def test_an_app_with_the_free_dotween_holds_nothing_of_pro(self):
        for path in ("editlayer/DOTweenPro.Scripts.dll", "references/DOTweenPro.dll", "references/DEMILIB.dll.bytes"):
            self.assertTrue(android_app.foreign("assets/Lustre/" + path, free=True), path)

    @unittest.skipUnless(importlib.util.find_spec("PIL"), "Needs the setup environment's Pillow")
    def test_lustre_launcher_resources_are_reproducible_and_keep_the_original_art(self):
        from PIL import Image

        root = Path(__file__).resolve().parents[2]
        originals = [*sorted((root / "Assets/_Ours/Icon").glob("*.png")),
                     root / "native/ios_app/icon_1024.png", root / "native/mac_app/Lustre.icns",
                     root / "native/windows_launcher/lustre.ico"]
        before = {path: path.read_bytes() for path in originals}
        namespace = "{http://schemas.android.com/apk/res/android}"
        with tempfile.TemporaryDirectory() as folder:
            res = Path(folder)
            command = [sys.executable, "-B", str(root / "tools/icon/make_icon.py"), "--android-res", folder]
            subprocess.run(command, check=True)
            generated = {p.relative_to(res): p.read_bytes() for p in res.rglob("*") if p.is_file()}
            subprocess.run(command, check=True)
            self.assertEqual(generated, {p.relative_to(res): p.read_bytes() for p in res.rglob("*") if p.is_file()})
            self.assertEqual(len(generated), 23)

            sizes = (("ldpi", 36, 81), ("mdpi", 48, 108), ("hdpi", 72, 162),
                     ("xhdpi", 96, 216), ("xxhdpi", 144, 324), ("xxxhdpi", 192, 432))
            for density, legacy, layer in sizes:
                mipmap = res / ("mipmap-" + density)
                for name, corner in (("lustre_launcher", 255), ("lustre_launcher_round", 0)):
                    with Image.open(mipmap / (name + ".png")) as tile:
                        self.assertEqual(tile.size, (legacy, legacy))
                        self.assertEqual(tile.getpixel((0, 0))[3], corner)
                        self.assertEqual(tile.getpixel((legacy // 2, legacy // 2))[3], 255)
                with Image.open(res / ("drawable-" + density) / "lustre_launcher_foreground.png") as foreground:
                    self.assertEqual(foreground.size, (layer, layer))
                    alpha = foreground.getchannel("A")
                    self.assertIsNotNone(alpha.getbbox())
                    center = (layer - 1) / 2
                    radius = 33 * layer / 108
                    for y in range(layer):
                        for x in range(layer):
                            if alpha.getpixel((x, y)):
                                self.assertLessEqual((x - center) ** 2 + (y - center) ** 2, radius ** 2)

            for version, elements in ((26, ["background", "foreground"]), (33, ["background", "foreground", "monochrome"])):
                for name in ("lustre_launcher", "lustre_launcher_round"):
                    icon = ET.parse(res / ("mipmap-anydpi-v" + str(version)) / (name + ".xml")).getroot()
                    self.assertEqual(icon.tag, "adaptive-icon")
                    self.assertEqual([layer.tag for layer in icon], elements)
                    self.assertEqual(icon.find("foreground").get(namespace + "drawable"), "@drawable/lustre_launcher_foreground")
        self.assertEqual(before, {path: path.read_bytes() for path in originals})

    def test_a_chosen_file_is_copied_from_a_pipe_too(self):
        """LustreBytes: whole with and without a known size; a larger one than it is said to be, and one that takes the last room, are given up."""
        javac, java = shutil.which("javac"), shutil.which("java")
        if not javac or not java or subprocess.run([javac, "-version"], capture_output=True).returncode:
            self.skipTest("Needs an already installed JDK")
        with tempfile.TemporaryDirectory() as folder:
            Path(folder, "Try.java").write_text(BYTES, encoding="utf-8")
            built = subprocess.run([javac, "-encoding", "UTF-8", "-d", folder, str(Path(folder, "Try.java")), str(Path(android_app.OWN, "java/org/lustre/app/LustreBytes.java"))], capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stderr)
            said = subprocess.run([java, "-cp", folder, "org.lustre.app.Try"], capture_output=True, text=True)
        whole = "%d true true" % (3 << 20)
        self.assertEqual(said.stdout.splitlines(), [whole, whole, whole, "it is larger than it is said to be", "there is not enough room on the phone", whole, "%d true true" % (1 << 20)], said.stderr)

    def test_android_window_refresh_mode_prefers_a_supported_matching_cadence(self):
        javac, java = shutil.which("javac"), shutil.which("java")
        if not javac or not java:
            self.skipTest("Needs an already installed JDK")
        fixture = '''
package org.lustre.app;
class TryRefresh {
    private static void check(int fps, int expected, float... rates) {
        int result = LustreRefreshMode.choose(fps, rates);
        if (result != expected) throw new AssertionError(fps + " selected " + result);
    }
    public static void main(String[] args) {
        check(120, 1, 60, 119.88f, 90);
        check(90, -1, 60, 120);
        check(90, 2, 0, 180, 90);
        check(60, 1, 120, 59.94f, 90);
        check(30, 0, 60, 120);
        check(0, 1, 60, 120, 90, 0);
        check(0, -1, 0, 0);
    }
}
'''
        source = Path(android_app.OWN, "java/org/lustre/app/LustreRefreshMode.java")
        with tempfile.TemporaryDirectory() as folder:
            fixture_path = Path(folder, "TryRefresh.java")
            fixture_path.write_text(fixture, encoding="utf-8")
            subprocess.run([javac, "-d", folder, str(source), str(fixture_path)], check=True)
            subprocess.run([java, "-cp", folder, "org.lustre.app.TryRefresh"], check=True)

    def test_a_key_beside_the_builder(self):
        """--android-key test.keystore: a name without a folder."""
        with mock.patch.object(android_app, "run") as run, mock.patch.object(android_app.os, "chmod"):
            self.assertEqual(android_app.test_key("not there.keystore", "/java"), "not there.keystore")
        self.assertIn("not there.keystore", run.call_args[0][0])

    def test_a_login_that_is_a_word_is_not_a_name(self):
        words = b"rootn\0missing user function\0early_fragment_tests\0"
        for login in ("root", "user", "test"):
            home = "/root" if login == "root" else "/home/" + login
            with self.subTest(login), mock.patch.object(android_app.getpass, "getuser", return_value=login), mock.patch.object(android_app.socket, "gethostname", return_value="function"), \
                    mock.patch.object(android_app.os.path, "expanduser", return_value=home):
                self.assertEqual([p for p in problems_of({"assets/a.bin": words}) if "names this machine" in p], [])
                for leak in ("%s/x.c" % home, "/mnt/%s/x.c" % login, "C:\\Users\\%s\\x.c" % login, "%s@function" % login, "Built-By: %s" % login, "/net/function/x"):
                    for content in (leak.encode(), leak.encode("utf-16le")):
                        self.assertTrue(any("names this machine" in p for p in problems_of({"assets/a.bin": words + content})), leak)

    def test_a_credit_is_no_leak_and_hides_none(self):
        credit = b"Copyright (c) 2026 SomeBody - github.com/SomeBody/a-library |"
        with mock.patch.object(android_app.getpass, "getuser", return_value="somebody"), mock.patch.object(android_app.socket, "gethostname", return_value="function"), \
                mock.patch.object(android_app.os.path, "expanduser", return_value="/home/somebody"):
            self.assertEqual([p for p in problems_of({"assets/THIRD_PARTY.md": credit}) if "names this machine" in p], [])
            for leak in ("/home/somebody/x.c", "/mnt/somebody/x.c", "C:\\Users\\somebody\\x.c"):
                self.assertTrue(any("names this machine" in p for p in problems_of({"assets/THIRD_PARTY.md": credit + leak.encode()})), leak)

    def test_the_converters_files_belong_into_the_app(self):
        for name in ("editlayer/patch/Assembly-CSharp.dll", "editlayer/DOTween.Modules.dll", "editlayer/DOTweenPro.Scripts.dll", "references/System.Core.dll", "references/Assembly-CSharp-firstpass.dll",
                     "references/UnityEngine.CoreModule.dll", "converter/scripts.pack"):
            self.assertFalse(android_app.foreign("assets/Lustre/" + name), name)
        self.assertFalse(android_app.foreign("assets/bin/Data/Managed/Metadata/global-metadata.dat"))

    def test_the_games_files_do_not(self):
        for name in ("Lustre/references/Assembly-CSharp.dll", "Lustre/references/AssetAssistant.dll", "Lustre/references/nn.dll", "Lustre/editlayer/Assembly-CSharp.dll",
                     "Lustre/editlayer/patch/AssetAssistant.dll", "Lustre/references/more/System.Core.dll", "Assembly-CSharp.dll", "Brilliant Diamond.lustre",
                     "AssetAssistant/Dpr.bin", "a.bnk", "main.nso", "global-metadata.dat", "Lustre/tool.exe"):
            self.assertTrue(android_app.foreign("assets/" + name), name)

    def test_an_app_with_the_collector_for_emulators_is_refused(self):
        source = ('#include "private/pthread_support.h"\n  GC_store_stack_ptr(me);\n\n# ifdef THREAD_SANITIZER\n'
                  "           && AO_load(&GC_stop_count) == my_stop_count);\n")
        changed = emulator_collector.collector(source)
        self.assertIn("uc_mcontext.regs", changed)
        self.assertEqual(changed, emulator_collector.collector(changed))
        for library, refused in ((changed.encode(), True), (source.encode(), False)):
            problems = problems_of({"assets/a.txt": library})
            self.assertEqual(refused, any("never given to anyone" in p for p in problems), problems)

    def test_the_emulators_copy_of_the_compiler(self):
        with tempfile.TemporaryDirectory() as folder:
            project, own = Path(folder, "project"), Path(folder, "project", "il2cpp_emulator")
            (project / "unityLibrary").mkdir(parents=True)
            gradle = project / "unityLibrary/build.gradle"
            for unity, left in (("first", True), ("second", False)):               # (first: a copy that was cut short lies there; second: the project was exported again)
                compiler = Path(folder, unity)
                (compiler / "il2cpp").mkdir(parents=True)
                (compiler / "il2cpp/which").write_text(unity)
                if left:
                    (own / "il2cpp").mkdir(parents=True)
                gradle.write_text('def command = "%s/il2cpp/bin/Release/x"\n' % compiler)
                for _ in range(2):
                    self.assertEqual(emulator_collector.own_compiler(str(project)), str(own))
                    self.assertEqual((own / "il2cpp/which").read_text(), unity)
                    self.assertEqual(sorted(p.name for p in own.iterdir()), ["il2cpp"])
                    self.assertIn(str(own) + "/il2cpp/bin", gradle.read_text())
                self.assertEqual((compiler / "il2cpp/which").read_text(), unity)

    def test_a_collector_that_is_written_differently_stays_as_it_is(self):
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder, "pthread_stop_world.c")
            source.write_text("another collector\n")
            with self.assertRaises(SystemExit):
                emulator_collector.change(str(source), emulator_collector.collector)
            self.assertEqual(source.read_text(), "another collector\n")
            emulator_collector.change(str(source), str.upper)
            self.assertEqual([(p.name, p.read_text()) for p in Path(folder).iterdir()], [(source.name, "ANOTHER COLLECTOR\n")])


if __name__ == "__main__":
    unittest.main()
