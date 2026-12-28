#!/usr/bin/env python3
"""A Windows package's first page, as on Windows: with the Khronos loader's rule Wine's own Vulkan loader does not have (start/vulkan_loader.c),
and with a garbage collection every 256 KB, so that whatever a finalizer does wrong happens within seconds instead of minutes. Lustre 1 passed
every test under Wine and closed itself on Windows: a plugin that had not started was shut down by a finalizer.

It needs a graphics card and a display (gamescope --backend headless -- ... makes one):
  LUSTRE_WINE_TESTS      an existing folder for the copy of the package and the Wine prefix
  LUSTRE_WINDOWS_PACKAGE the unpacked package
  WINE                   the wine to use (default: wine; or the path of Proton's files/bin/wine)
  LUSTRE_START_SECONDS   how long the page has to stay (default 60)"""
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
MINGW = next((c for c in (os.environ.get("CC_WIN"), "/opt/llvm-mingw/bin/x86_64-w64-mingw32-clang", shutil.which("x86_64-w64-mingw32-gcc"))
              if c and os.access(c, os.X_OK)), None)
OWN = ("vkCreateInstance", "vkGetInstanceProcAddr")


def exports(dll):
    """The names a 64-bit PE file exports."""
    data = Path(dll).read_bytes()
    word = lambda at: struct.unpack_from("<I", data, at)[0]
    pe = word(0x3C)
    sections = pe + 24 + struct.unpack_from("<H", data, pe + 20)[0]
    table = [struct.unpack_from("<4I", data, sections + 40 * i + 8) for i in range(struct.unpack_from("<H", data, pe + 6)[0])]

    def at(rva):
        return next(rva - start + raw for size, start, stored, raw in table if start <= rva < start + max(size, stored))
    directory = at(word(pe + 24 + 112))
    names = at(word(directory + 32))
    found = []
    for i in range(word(directory + 24)):
        name = at(word(names + 4 * i))
        found.append(data[name:data.index(b"\0", name)].decode("ascii"))
    return found


def build_loader(winevulkan, folder):
    """vulkan-1.dll in folder: everything winevulkan.dll has, passed on to it, but the two functions of start/vulkan_loader.c."""
    lines = ["LIBRARY vulkan-1.dll", "EXPORTS"] + ["  " + n for n in OWN]
    lines += ["  %s=winevulkan.%s" % (n, n) for n in exports(winevulkan) if n.startswith("vk") and not n.startswith("vk_") and n not in OWN]
    definition = Path(folder) / "vulkan-1.def"
    definition.write_text("\n".join(lines) + "\n")
    subprocess.run([MINGW, "-O1", "-Wall", "-shared", "-D_WIN32_WINNT=0x0A00", "-o", str(Path(folder) / "vulkan-1.dll"),
                    str(HERE / "start/vulkan_loader.c"), str(definition), "-luser32"], check=True)


@unittest.skipUnless(MINGW and os.environ.get("LUSTRE_WINE_TESTS") and os.environ.get("LUSTRE_WINDOWS_PACKAGE"),
                     "needs LUSTRE_WINE_TESTS, LUSTRE_WINDOWS_PACKAGE and a MinGW-w64 compiler")
class WindowsStartTests(unittest.TestCase):
    def test_the_first_page_stays(self):
        work = Path(tempfile.mkdtemp(prefix="windows_start.", dir=os.environ["LUSTRE_WINE_TESTS"]))
        self.addCleanup(shutil.rmtree, work, True)
        wine, seconds = os.environ.get("WINE", "wine"), int(os.environ.get("LUSTRE_START_SECONDS", "60"))
        env = dict(os.environ, WINEPREFIX=str(work / "prefix"), WINEDEBUG="-all", DOTNET_SYSTEM_GLOBALIZATION_USENLS="1",
                   WINEDLLOVERRIDES="winemenubuilder.exe,mshtml=d;dxgi,d3d11,d3d12,d3d12core=n,b")
        subprocess.run([wine, "wineboot", "-i"], env=env, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        server = str(Path(wine).with_name("wineserver")) if "/" in wine else "wineserver"
        self.addCleanup(subprocess.run, [server, "-k"], env=env, stderr=subprocess.DEVNULL)
        # (Proton keeps Direct3D beside Wine and copies it into a prefix itself; UnityPlayer.dll does not load without it)
        for dll in Path(wine).resolve().parents[1].glob("lib/wine/*/x86_64-windows/*.dll") if "/" in wine else ():
            if dll.parts[-3] in ("dxvk", "vkd3d-proton"):
                shutil.copy2(dll, work / "prefix/drive_c/windows/system32" / dll.name)
        game = work / "Lustre"
        subprocess.run(["cp", "-r", "--reflink=auto", os.environ["LUSTRE_WINDOWS_PACKAGE"], str(game)], check=True)
        build_loader(work / "prefix/drive_c/windows/system32/winevulkan.dll", game)
        env.update(WINEDLLOVERRIDES=env["WINEDLLOVERRIDES"] + ";vulkan-1=n", DOTNET_GCgen0size="0x40000")
        with open(work / "output", "wb") as out:
            started = subprocess.Popen([wine, str(game / "Lustre.exe"), "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"],
                                       cwd=game, env=env, stdin=subprocess.DEVNULL, stdout=out, stderr=out)
            try:
                code = started.wait(seconds)
            except subprocess.TimeoutExpired:
                code = None
        log = game / "logs/Lustre.log"
        text = (log.read_text("utf-8", "replace") if log.is_file() else "") + (work / "output").read_text("utf-8", "replace")
        self.assertIn("[test loader] instance for Vulkan 1.3: 0", text, "the player did not use the test's loader")
        self.assertIn("frame pacing measured", text, "the first page was not reached")
        self.assertNotIn("Crash!!!", text)
        self.assertIsNone(code, "Lustre ended by itself with %s\n%s" % (code, text[-3000:]))


if __name__ == "__main__":
    unittest.main()
