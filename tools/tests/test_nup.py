"""A game as one .nup file (Player/Converter/NupFile.cs): the real reader on small packages made here. Needs a .NET SDK; downloads nothing."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
DOTNET = shutil.which("dotnet")
NONE = 0xFFFFFFFF
TEXT = b"Lustre " * 100_000


def frame(data):
    """A zstd frame that holds `data` as it is (raw blocks): enough to see that frames are unpacked, whatever is installed here."""
    out = struct.pack("<IB", 0xFD2FB528, 0xA0) + struct.pack("<I", len(data))              # (one segment, a 4-byte size)
    blocks = [data[i:i + (1 << 17)] for i in range(0, len(data), 1 << 17)]
    for i, block in enumerate(blocks):
        out += struct.pack("<I", len(block) << 3 | (i == len(blocks) - 1))[:3] + block
    return out


def package(titles, packed=()):
    """titles: (kind, version, {"exefs/main": bytes, ...}). A .nup as SPEC.md describes it; the names in `packed` go in as zstd frames."""
    dirs, files, children, pool, blob = [], [], [], bytearray(), bytearray()

    def name(text):
        at = len(pool)
        pool.extend(text.encode())
        return at, len(text.encode())

    trees = []
    for kind, version, content in titles:
        tree = {}
        for path, data in content.items():
            *folders, last = path.split("/")
            at = tree
            for f in folders:
                at = at.setdefault(f, {})
            at[last] = data
        def add(label, node, path):
            me = len(dirs)
            dirs.append(None)
            kids = []
            for key in sorted(node):
                kids.append(("d", add(key, node[key], path + key + "/")) if isinstance(node[key], dict) else ("f", put(key, node[key], path + key)))
            dirs[me] = (*name(label), kids)
            return me
        def put(label, data, path):
            stored = frame(data) if path in packed else data
            while len(blob) % 16:
                blob.append(0)
            files.append((*name(label), len(data), len(blob) if data else None, len(stored) if data else 0, hashlib.sha256(data).digest(), int(path in packed)))
            blob.extend(stored if data else b"")
            return len(files) - 1
        root = add("", tree, "")
        def find(label):
            return next((i for t, i in dirs[root][2] if t == "d" and bytes(pool[dirs[i][0]:dirs[i][0] + dirs[i][1]]) == label), NONE)
        trees.append((kind, version, root, find(b"exefs"), find(b"romfs")))
    records = b""
    for at, length, kids in dirs:
        records += struct.pack("<IIIIQ", at, length, len(children), len(kids), 0)
        children += [i if t == "d" else i + len(dirs) for t, i in kids]
    names_at = 0x30 + 0x40 * len(trees) + 0x18 * len(dirs) + 0x50 * len(files) + 4 * len(children)
    size = names_at + len(pool)
    start = (0x80 + size + 15) // 16 * 16
    toc = b"TOC\x01" + struct.pack("<IQQQQQ", len(trees), len(dirs), len(files), names_at, len(pool), 0)
    for kind, version, root, exefs, romfs in trees:
        toc += struct.pack("<QIIIIBBHI", 0x0100000000010000, root, exefs, romfs, version, kind, 0, 0, 0).ljust(0x40, b"\0")
    toc += records
    for at, length, whole, offset, stored, digest, codec in files:
        toc += struct.pack("<IIQQQ", at, length, whole, 0 if offset is None else start + offset, stored) + digest + bytes([codec]) + bytes(15)
    toc += b"".join(struct.pack("<I", c) for c in children) + bytes(pool)
    head = b"NUP\x01" + struct.pack("<HHQQ", 0x80, 1, 0x80, len(toc)) + hashlib.sha256(toc).digest() + struct.pack("<QQII", start, start + len(blob), len(trees), 0)
    return bytearray((head.ljust(0x80, b"\0") + toc).ljust(start, b"\0") + blob)


GAME = {"exefs/main": b"code", "exefs/main.npdm": b"title", "romfs/Data/globalgamemanagers": TEXT, "romfs/Data/empty": b"",
        "romfs/Data/StreamingAssets/a": b"old", "romfs/Data/StreamingAssets/b": b"kept", "data/notes.txt": b"never written"}


def again(image):
    """The table of contents was changed on purpose: its hash is made to fit."""
    size = struct.unpack_from("<Q", image, 0x10)[0]
    image[0x18:0x38] = hashlib.sha256(image[0x80:0x80 + size]).digest()
    return image


@unittest.skipUnless(DOTNET, "Needs an already installed .NET SDK")
class NupFiles(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        run = lambda *a: subprocess.run([DOTNET, *a], env=cls.env, capture_output=True, text=True)
        sdks = re.findall(r"^(\S+) \[(.+)\]\s*$", run("--list-sdks").stdout, re.MULTILINE)
        if not sdks:
            raise unittest.SkipTest("No installed .NET SDK")
        version, folder = sdks[-1]
        major = version.split(".")[0]
        packs = sorted((Path(folder).parent / "packs/Microsoft.NETCore.App.Ref").glob(major + ".*/ref/net*"))
        runtimes = re.findall(r"^Microsoft.NETCore.App (" + major + r"\.\S+) \[", run("--list-runtimes").stdout, re.MULTILINE)
        if not packs or not runtimes:
            raise unittest.SkipTest("No installed SDK reference pack or runtime")
        archives = shutil.copy(ROOT / "Assets/Plugins/SharpCompress/SharpCompress.dll", cls.temp.name)
        cls.program = Path(cls.temp.name) / "NupChecks.dll"
        sources = (Path(__file__).with_name("NupChecks.cs"), ROOT / "Assets/Scripts/_Ours/Player/Converter/NupFile.cs")
        response = Path(cls.temp.name) / "compile.rsp"
        response.write_text("\n".join(["-nologo", "-nostdlib+", "-target:exe", '-out:"%s"' % cls.program] +
                                      ['-r:"%s"' % p for p in [archives, *packs[-1].glob("*.dll")]] + ['"%s"' % p for p in sources]) + "\n")
        built = run(str(Path(folder) / version / "Roslyn/bincore/csc.dll"), "@" + str(response))
        if built.returncode:
            raise AssertionError(built.stdout[:3000])
        cls.program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "framework": {"name": "Microsoft.NETCore.App", "version": runtimes[-1]}}}))

    def read(self, image, *more, name="game.nup"):
        self.place = Path(tempfile.mkdtemp(dir=self.temp.name))
        (self.place / name).write_bytes(image)
        result = subprocess.run([DOTNET, str(self.program), str(self.place / name), str(self.place / "out"), *more], env=self.env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stderr, "")
        out = self.place / "out"
        self.files = {p.relative_to(out).as_posix(): p.read_bytes() for p in out.rglob("*") if p.is_file()} if out.exists() else {}
        return result.returncode, result.stdout.strip()

    def test_the_game_alone(self):
        for packed in ((), ("romfs/Data/globalgamemanagers", "exefs/main")):
            code, said = self.read(package([(0, 0, GAME)], packed), name="GAME.NUP" if packed else "game.nup")
            want = {n: d for n, d in GAME.items() if not n.startswith("data/")}
            self.assertEqual((code, self.files), (0, want))
            self.assertEqual(said.splitlines(), ["True %d %d" % (sum(map(len, want.values())), len(want)), *sorted(want)])

    def test_the_newest_update_goes_over_the_game_and_dlc_is_left_out(self):
        update = lambda text: {"exefs/main": text, "romfs/Data/StreamingAssets/a": text, "romfs/Data/new": text}
        image = package([(1, 3 << 16, update(b"1.3")), (0, 0, GAME), (1, 1 << 16, update(b"1.1")), (2, 9 << 16, {"romfs/dlc": b"dlc"})])
        self.assertEqual(self.read(image)[0], 0)
        self.assertEqual(self.files, {**{n: d for n, d in GAME.items() if not n.startswith("data/")}, **update(b"1.3")})

    def test_what_cannot_be_used_says_why(self):
        whole = package([(0, 0, GAME)])
        def changed(at, to):
            image = bytearray(whole)
            image[at:at + len(to)] = to
            return image
        first = 0x80 + 0x30 + 0x40 + 2 * 0x18                              # (the record of exefs/)
        cases = (("no .nup file", b"PK\3\4" + bytes(200)), ("no .nup file", b"NUP"), ("newer kind", changed(3, b"\2")), ("newer kind", changed(0x4C, b"\1")),
                 ("not complete", whole[:-1]), ("not complete", whole + b"\0"), ("table of contents is damaged", changed(0x90, b"\xff")),
                 ("table of contents is damaged", changed(0x10, b"\xff" * 8)), ("table of contents is damaged", again(changed(0x88, b"\xff" * 8))),
                 ("table of contents is damaged", again(changed(first + 12, b"\xff\xff"))), ("main in it is damaged", whole.replace(b"code", b"c0de")),
                 ("holds no game", package([(2, 0, {"romfs/dlc": b"dlc"})])),
                 ("outside itself", again(whole.replace(b"globalgamemanagers", b"../balgamemanagers"))))
        for why, image in cases:
            with self.subTest(why):
                code, said = self.read(bytes(image))
                self.assertEqual(code, 2, said)
                self.assertRegex(said, r"^This \.nup file cannot be used: .*" + re.escape(why) + r".*\.$")
        self.assertEqual(self.read(package([(0, 0, GAME)]), name="game.zip"), (3, "not taken for one"))

    def test_a_loop_of_folders_ends(self):
        image = package([(0, 0, {"romfs/a/b/file": b"x"})])
        dirs, files = struct.unpack_from("<QQ", image, 0x88)
        children = 0x80 + 0x30 + 0x40 + 0x18 * dirs + 0x50 * files
        nodes = struct.unpack_from("<%dI" % (dirs + files - 1), image, children)
        image = bytearray(image)
        struct.pack_into("<I", image, children + 4 * nodes.index(dirs), 1)          # (the file's place names a folder above it)
        code, said = self.read(again(image))
        self.assertEqual((code, "table of contents is damaged" in said), (2, True), said)

    def test_a_table_of_contents_beyond_the_file(self):
        image = package([(0, 0, GAME)])
        struct.pack_into("<QQ", image, 8, (1 << 63) - 1, 0x3FFFFFFF)                 # (their sum is more than a number holds)
        struct.pack_into("<Q", image, 0x38, 0x80)
        code, said = self.read(image)
        self.assertEqual((code, "table of contents is damaged" in said), (2, True), said)

    def test_many_folders_with_the_same_files(self):
        many = 1500
        image = package([(0, 0, {"romfs/d%d/f" % i: b"" for i in range(many)})])
        dirs, files = struct.unpack_from("<QQ", image, 0x88)
        children = 0x80 + 0x30 + 0x40 + 0x18 * dirs + 0x50 * files
        nodes = struct.unpack_from("<%dI" % (dirs + files - 1), image, children)
        # (every folder lists all the files: the files' places are written one after the other over the first ones of the list)
        for i in range(dirs):
            at = 0x80 + 0x30 + 0x40 + 0x18 * i
            first, count = struct.unpack_from("<II", image, at + 8)
            if count == 1 and nodes[first] >= dirs:
                struct.pack_into("<II", image, at + 8, 0, many)
        moved = [n for n in nodes if n >= dirs] + [n for n in nodes if n < dirs]
        struct.pack_into("<%dI" % len(moved), image, children, *moved)
        for i in range(dirs):
            at = 0x80 + 0x30 + 0x40 + 0x18 * i
            first, count = struct.unpack_from("<II", image, at + 8)
            if (first, count) != (0, many):
                struct.pack_into("<I", image, at + 8, moved.index(nodes[first]))
        code, said = self.read(again(image))
        self.assertEqual((code, "table of contents is damaged" in said), (2, True), said[:300])

    def test_stopped(self):
        self.assertEqual(self.read(package([(0, 0, GAME)]), "0"), (0, "False"))


if __name__ == "__main__":
    unittest.main()
