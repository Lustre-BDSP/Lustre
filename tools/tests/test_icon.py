"""The icon: Unity's settings name it in every size, Lustre.exe carries it, and its files hold nothing but pixels."""
import re
import struct
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UNITY = ROOT / "Assets/_Ours/Icon"
LAUNCHER = ROOT / "native/windows_launcher"


def png_chunks(data):
    at, names = 8, []
    while at < len(data):
        size, name = struct.unpack_from(">I4s", data, at)
        names.append(name.decode("ascii"))
        at += 12 + size
    return names


def png_size(data):
    return struct.unpack_from(">II", data, 16)


def ico_images(data):
    count = struct.unpack_from("<HHH", data)[2]
    for n in range(count):
        width, _, _, _, _, _, size, at = struct.unpack_from("<BBBBHHII", data, 6 + 16 * n)
        yield width or 256, data[at:at + size]


class IconTest(unittest.TestCase):
    def test_unity_builds_desktop_players_with_it(self):
        settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
        block = re.search(r"(?m)^  m_BuildTargetIcons:\n((?:  [- ] .*\n)+)", settings)
        self.assertIsNotNone(block, "no icons in ProjectSettings.asset")
        self.assertIn("m_BuildTarget: Standalone\n", block[1])
        icons = re.findall(r"m_Icon: \{fileID: 2800000, guid: (\w+), type: 3\}\n +m_Width: (\d+)\n +m_Height: (\d+)", block[1])
        self.assertEqual([int(w) for _, w, _ in icons], [1024, 512, 256, 128, 64, 48, 32, 16])
        for guid, width, height in icons:
            picture = UNITY / f"icon_{width}.png"
            self.assertEqual(re.search(r"(?m)^guid: (\w+)$", (UNITY / f"icon_{width}.png.meta").read_text())[1], guid)
            self.assertEqual(png_size(picture.read_bytes()), (int(width), int(height)))

    def test_the_windows_program_carries_it(self):
        images = dict(ico_images((LAUNCHER / "lustre.ico").read_bytes()))
        self.assertEqual(sorted(images), [16, 24, 32, 48, 64, 128, 256])
        self.assertIn('103 ICON "lustre.ico"', (LAUNCHER / "launcher.rc").read_text())
        program = (LAUNCHER / "bin/Lustre.exe").read_bytes()
        for size, image in images.items():
            self.assertIn(image, program, f"Lustre.exe has another {size} pixel icon: run native/windows_launcher/build.sh")

    def test_the_mac_app_has_every_size(self):
        data = (ROOT / "native/mac_app/Lustre.icns").read_bytes()
        self.assertEqual((data[:4], struct.unpack_from(">I", data, 4)[0]), (b"icns", len(data)))
        at, parts = 8, {}
        while at < len(data):
            kind, size = struct.unpack_from(">4sI", data, at)
            parts[kind.decode()] = data[at + 8:at + size]
            at += size
        self.assertEqual({k: png_size(v)[0] for k, v in parts.items() if v[:4] == b"\x89PNG"},
                         {"ic11": 32, "ic12": 64, "ic07": 128, "ic13": 256, "ic08": 256, "ic14": 512, "ic09": 512, "ic10": 1024})
        self.assertEqual({len(parts["s8mk"]), len(parts["l8mk"])}, {256, 1024})
        for kind, picture in parts.items():
            if picture[:4] == b"\x89PNG":
                self.assertEqual(set(png_chunks(picture)), {"IHDR", "IDAT", "IEND"}, kind)

    def test_the_files_hold_pixels_only(self):
        pictures = {p.name: p.read_bytes() for p in [*UNITY.glob("*.png"), *(ROOT / "docs/images").glob("logo_*.png")]}
        pictures.update((f"lustre.ico {s}", d) for s, d in ico_images((LAUNCHER / "lustre.ico").read_bytes()) if d[:4] == b"\x89PNG")
        self.assertEqual(len(pictures), 12)
        for name, data in pictures.items():
            self.assertEqual(set(png_chunks(data)), {"IHDR", "IDAT", "IEND"}, name)

    def test_the_drawings_need_no_other_file_or_font(self):
        drawings = list((ROOT / "tools/icon").glob("*.svg"))
        self.assertEqual(len(drawings), 9)
        for drawing in drawings:
            self.assertNotRegex(drawing.read_text(encoding="utf-8"), r"<image|<text|href|font-family|url\((?!#)", drawing.name)


if __name__ == "__main__":
    unittest.main()
