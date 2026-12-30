"""The committed libraries a phone converts with (native/phones): the pinned builds, for the right processor and system, with our functions only; and the
converter's sources as they are installed call them by the right name on iOS."""
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import struct
import unittest

ROOT = Path(__file__).resolve().parents[2]


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


build = load("phones_build", "native/phones/build.py")
KIND = {"android_lib": build.SHADER, "ios_lib": build.SHADER, "ios_metal": build.TRANSLATOR}


def pinned():
    shaders = json.loads((ROOT / "setup/data/shader_converter.json").read_text(encoding="utf-8"))
    return {k: (ROOT / shaders[k]["path"], shaders[k]["sha256"]) for k in ("android_lib", "ios_lib", "ios_metal")}


def elf(data):
    """The names an ELF library offers, and the alignment of its loaded parts."""
    assert data[:6] == b"\x7fELF\2\1" and struct.unpack_from("<HH", data, 16) == (3, 183)            # (64 bit, a library, ARM64)
    at, sections, _, _, size, n, wide, count, _ = struct.unpack_from("<QQIHHHHHH", data, 32)
    aligned = [struct.unpack_from("<Q", data, at + i * size + 48)[0] for i in range(n) if struct.unpack_from("<I", data, at + i * size)[0] == 1]
    table = [struct.unpack_from("<IIQQQQIIQQ", data, sections + i * wide) for i in range(count)]
    symbols = next(t for t in table if t[1] == 11)
    names, offered = table[symbols[6]][4], set()
    for i in range(symbols[4], symbols[4] + symbols[5], 24):
        name, info, _, section = struct.unpack_from("<IBBH", data, i)
        if info & 15 == 2 and section:
            offered.add(data[names + name:data.index(b"\0", names + name)].decode())
    return offered, aligned


def macho(data):
    """The names the only object of an archive gives to others, and the system it is for."""
    assert data[:8] == b"!<arch>\n"
    at, objects = 8, []
    while at < len(data):
        size, start = int(data[at + 48:at + 58]), at + 60
        extra = int(data[at + 3:at + 16]) if data[at:at + 3] == b"#1/" else 0
        if data[start + extra:start + extra + 4] == b"\xcf\xfa\xed\xfe":
            objects.append(data[start + extra:start + size])
        at = start + size + size % 2
    assert len(objects) == 1
    o = objects[0]
    processor, _, kind, commands = struct.unpack_from("<IIII", o, 4)
    assert processor == 0x100000C and kind == 1                                                      # (ARM64, an object file)
    at, system, offered = 32, None, set()
    for _ in range(commands):
        command, size = struct.unpack_from("<II", o, at)
        if command == 0x32:
            system = struct.unpack_from("<II", o, at + 8)
        if command == 2:
            symbols, n, strings, _ = struct.unpack_from("<IIII", o, at + 8)
            for i in range(symbols, symbols + 16 * n, 16):
                name, kind = struct.unpack_from("<IB", o, i)
                if kind & 0xEF == 0x0F:                                                              # (defined, for others)
                    offered.add(o[strings + name:o.index(b"\0", strings + name)].decode())
        at += size
    return offered, system


class PhoneLibraries(unittest.TestCase):
    def test_the_pinned_builds(self):
        self.assertEqual(set(pinned()), set(KIND))
        for key, (path, digest) in pinned().items():
            with self.subTest(key):
                data = path.read_bytes()
                self.assertEqual(hashlib.sha256(data).hexdigest(), digest)
                if key.startswith("android"):
                    offered, aligned = elf(data)
                    self.assertEqual(offered, set(KIND[key]))
                    self.assertGreaterEqual(min(aligned), 16384)
                else:
                    offered, system = macho(data)
                    self.assertEqual(offered, {"_" + n for n in KIND[key]})
                    self.assertEqual(system, (2, 15 << 16))                                          # (iOS 15.0)

    def test_what_the_player_calls_is_there(self):
        for source, names in (("setup/runtime_shader_sources/compiler/GlslCompiler.cs", build.SHADER), ("setup/runtime_shader_sources/compiler/MetalTranslator.cs", build.TRANSLATOR),
                              ("Assets/Scripts/_Ours/Player/Converter/TrinityArchive.cs", ["lustre_kraken"])):
            text = (ROOT / source).read_text(encoding="utf-8")
            called = set(re.findall(r"static extern [\w ]+? (\w+)\(", text))
            self.assertTrue(called)
            self.assertEqual(called - set(names), set())

    def test_the_library_is_a_part_of_the_app_on_ios(self):
        converter = load("shader_convert", "setup/stages/shader_convert.py")
        for source in converter.sources() + converter.METAL:
            before = source.read_bytes()
            after = converter.in_the_app(source.name, before)
            own = source.name in ("GlslCompiler.cs", "MetalTranslator.cs")
            self.assertEqual(after != before, own, source.name)
            if own:
                self.assertEqual(after.count(b'"__Internal"'), 1)
                desktop = re.sub(rb'#if UNITY_IOS && !UNITY_EDITOR\n[^\n]*\n#else\n(.*?\n)#endif\n', rb'\1', after, flags=re.S)
                self.assertEqual(desktop, before)                                                    # (the computers' part is the file as it is)


if __name__ == "__main__":
    unittest.main()
