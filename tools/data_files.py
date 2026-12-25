#!/usr/bin/env python3
"""Look into and change Lustre's data files ("Brilliant Diamond.lustre"). docs/DATA_FILES.md has the format; the player's own code for it is
Assets/Scripts/_Ours/Player/Converter/PackFile.cs.

  data_files.py info <file>                      its facts, how much is in it, how much room is unused
  data_files.py list <file> [text]               paths (with this text in them), with size and place
  data_files.py read <file> <path> [to]          one entry, to a file or to the output
  data_files.py put <file> <path> <from>         a file under a path, over what is there
  data_files.py remove <file> <path> ...         entries
  data_files.py fact <file> <name> [value|-]     a fact; with a value it is set, with - removed
  data_files.py verify <file>                    every entry against its checksum
  data_files.py pack <folder> <file> [fact=value ...]    a folder as a new data file (sounds first)
  data_files.py unpack <file> <folder>           all of it
  data_files.py split <game> <small> [older ...] the small file that makes older files of this game into this one: the code, the shaders and
                                                 whatever differs from the older ones (data files, or their lists from sums)
  data_files.py sums <file>                      checksum, size and path of every entry, for split

Changes are appended and count all at once, as the player's do. Not while Lustre writes the same file."""
import hashlib
import os
from pathlib import Path
import struct
import sys
import time

ROOM, SLOT, LABEL = 256 * 1024, 4096, 48
FIRST = ROOM + 2 * SLOT
EPOCH = 621355968000000000                       # .NET ticks of 1970


def up(at, align):
    return (at + align - 1) // align * align


def is_sound(path):
    p = path.lower()
    return p.startswith("audio/generatedsoundbanks/") and p.endswith((".bnk", ".wem"))


def wwise_table(entries):
    def number(name):
        h = 2166136261
        for c in name.lower().encode():
            h = (h * 16777619 & 0xFFFFFFFF) ^ c
        return h
    banks, streams = {}, {}
    for path, e in entries.items():
        if is_sound(path):
            stem = path.rsplit("/", 1)[-1][:-4]
            if path.lower().endswith(".bnk"):
                banks[number(stem)] = e
            elif stem.isdigit():
                streams[int(stem)] = e
    lut = lambda d: struct.pack("<I", len(d)) + b"".join(struct.pack("<5I", k, 64, d[k][1], d[k][0] // 64, 0) for k in sorted(d))
    b, s = lut(banks), lut(streams)
    body = struct.pack("<5I", 1, 4, len(b), len(s), 4) + bytes(4) + b + s + bytes(4)
    return b"AKPK" + struct.pack("<I", len(body)) + body


class DataFile:
    """entries: {path: [offset, length, hash, time]}; paths as written, found in any case."""

    def __init__(self, path, write=False, new=False):
        self.path, self.entries, self.facts, self.sequence, self.at = Path(path), {}, {}, 0, (0, 0)
        if new:
            self.file = open(path, "x+b")
            self.end = FIRST
        else:
            self.file = open(path, "r+b" if write else "rb")
            self.load()

    def load(self):
        slots = []
        for i in range(2):
            self.file.seek(ROOM + i * SLOT)
            b = self.file.read(SLOT)
            if b[:8] == b"LUSTRE1\0" and hashlib.sha256(b[:80]).digest() == b[80:112]:
                slots.append((struct.unpack_from("<q", b, 16)[0], struct.unpack_from("<qq", b, 24), b[40:72], struct.unpack_from("<q", b, 72)[0]))
        if not slots:
            sys.exit("%s: not a Lustre data file" % self.path)
        self.sequence, self.at, digest, self.end = max(slots)
        self.file.seek(self.at[0])
        b = self.file.read(self.at[1])
        if hashlib.sha256(b).digest() != digest:
            sys.exit("%s: its list of contents is damaged or cut off" % self.path)
        magic, version, facts, count = struct.unpack_from("<4s3I", b)
        p = 16

        def text():
            nonlocal p
            n = shift = 0
            while True:
                c = b[p]
                p += 1
                n |= (c & 127) << shift
                shift += 7
                if c < 128:
                    break
            p += n
            return b[p - n:p].decode()
        for _ in range(facts):
            k = text()
            self.facts[k] = text()
        for _ in range(count):
            k = text()
            off, length, digest, ticks = struct.unpack_from("<qq16sq", b, p)
            p += 40
            self.entries[k] = [off, length, digest, ticks]

    def find(self, path):
        want = path.replace("\\", "/").strip("/").lower()
        return next((k for k in self.entries if k.lower() == want), None)

    def read(self, path):
        off, length = self.entries[path][:2]
        self.file.seek(off)
        return self.file.read(length)

    def put(self, path, data):
        path = "/".join(p for p in path.replace("\\", "/").split("/") if p)
        if not path or any(p in (".", "..") for p in path.split("/")):
            sys.exit("not a path inside a data file: " + path)
        align = 4096 if data[:7] == b"UnityFS" else 64 if is_sound(path) else 16
        name, digest = path.encode(), hashlib.sha256(data).digest()[:16]
        off = up(self.end + LABEL + len(name), align)
        if is_sound(path) and off + len(data) > 1 << 32:
            sys.exit("a sound would lie beyond the first 4 GB, where Wwise cannot read it: " + path)
        head = b"LABL" + struct.pack("<iqq", len(name), off, len(data)) + digest
        self.file.seek(self.end)
        self.file.write(head + hashlib.sha256(head + name).digest()[:8] + name)
        self.file.seek(off)
        self.file.write(data)
        self.end = up(off + len(data), 16)
        old = self.find(path)
        if old:
            del self.entries[old]
        self.entries[path] = [off, len(data), digest, EPOCH + time.time_ns() // 100]

    def commit(self):
        table = wwise_table(self.entries)
        if len(table) > ROOM:                        # (before anything is written: behind its room the first sounds begin)
            sys.exit("%s: too many sounds for one data file (their table needs %d bytes, and there is room for %d); nothing was changed" % (self.path, len(table), ROOM))
        def text(s):
            b, n, out = s.encode(), len(s.encode()), bytearray()
            while n > 127:
                out.append(n & 127 | 128)
                n >>= 7
            return bytes(out) + bytes([n]) + b
        index = struct.pack("<4s3I", b"LIDX", 1, len(self.facts), len(self.entries)) + b"".join(text(k) + text(v) for k, v in sorted(self.facts.items()))
        index += b"".join(text(k) + struct.pack("<qq16sq", *self.entries[k]) for k in sorted(self.entries))
        off = up(self.end + LABEL, 16)
        head = b"LIDX" + struct.pack("<iqq", 0, off, len(index)) + bytes(16)
        self.file.seek(self.end)
        self.file.write(head + hashlib.sha256(head).digest()[:8])
        self.file.seek(off)
        self.file.write(index)
        self.end = up(off + len(index), 16)
        self.file.seek(0)
        self.file.write(table)
        self.file.truncate(self.end)
        self.file.flush()
        os.fsync(self.file.fileno())
        self.sequence += 1
        slot = b"LUSTRE1\0" + struct.pack("<iiqqq", 1, 0, self.sequence, off, len(index)) + hashlib.sha256(index).digest() + struct.pack("<q", self.end)
        self.file.seek(ROOM + (self.sequence & 1) * SLOT)
        self.file.write((slot + hashlib.sha256(slot).digest()).ljust(SLOT, b"\0"))
        self.file.flush()
        os.fsync(self.file.fileno())


def base_of(entries, inside, without):
    """PackUpdate.BaseOf: the checksum over what the big file has to have."""
    gone = {p.lower() for p in list(inside) + list(without)}
    rest = sorted((k for k in entries if k.lower() not in gone), key=lambda k: k.encode("utf-16-be"))
    return hashlib.sha256("".join("%s\t%d\t%s\n" % (k, entries[k][1], entries[k][2].hex().upper()) for k in rest).encode()).hexdigest().upper()


def sums(path):
    """{path in lower case: (checksum, length, path)} of a data file or of a list made by sums."""
    with open(path, "rb") as f:
        text = f.read(2) != b"AK"                    # (a data file begins with its Wwise table)
    if not text:
        return {k.lower(): (e[2].hex(), e[1], k) for k, e in DataFile(path).entries.items()}
    rows = [line.rstrip("\n").split("\t") for line in open(path, encoding="utf-8")]
    return {k.lower(): (h, int(n), k) for h, n, k in rows}


def split(game, small, older):
    """The small file beside a prepared game (docs/DATA_FILES.md, "The small file")."""
    d = DataFile(game)
    if d.facts.get("kind") != "game" or "ready" not in d.facts:
        sys.exit("%s: not a finished game file" % game)
    take = {k for k in d.entries if k.lower().startswith("code/") or k.lower() == "lustre/resources.bundle"}
    take |= {d.find("AssetAssistant/" + b) or d.find(b) for b in d.facts.get("shader bundles", "").split("\n") if b} - {None}
    without, here = {}, {k.lower() for k in d.entries}
    for old in older:
        had = sums(old)
        take |= {k for k, e in d.entries.items() if had.get(k.lower(), ("", 0))[:2] != (e[2].hex(), e[1])}
        without.update((k, v[2]) for k, v in had.items() if k not in here)
    if any(is_sound(k) for k in take):
        sys.exit("a sound differs: Wwise reads the big file itself, so the whole new one is needed")
    out = DataFile(small, new=True)
    for k in sorted(take):
        out.put(k, d.read(k))
        out.entries[k][3] = d.entries[k][3]
    out.facts = {k: v for k, v in d.facts.items() if k != "sound room"}
    out.facts.update(kind="update", base=base_of(d.entries, take, without.values()), without="\n".join(sorted(without.values())))
    out.commit()
    return len(take), len(without), out.end


def main(args):
    if len(args) < 2 or args[0] in ("-h", "--help"):
        sys.exit(__doc__)
    what, file, rest = args[0], args[1], args[2:]
    if what == "split":
        made = split(file, rest[0], rest[1:])
        return print("%s: %d entries, %d left out, %.1f MB" % (rest[0], made[0], made[1], made[2] / 1e6))
    if what == "sums":
        for h, n, k in sorted(sums(file).values(), key=lambda x: x[2]):
            print("%s\t%d\t%s" % (h, n, k))
        return
    if what == "pack":
        folder, out = Path(file), rest[0]
        d = DataFile(out, new=True)
        files = sorted((p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file()), key=lambda p: (not is_sound(p), p))
        for f in files:
            d.put(f, (folder / f).read_bytes())
        d.facts.update(x.split("=", 1) for x in rest[1:])
        d.commit()
        return print("%s: %d entries, %.2f GB" % (out, len(files), d.end / 1e9))
    d = DataFile(file, write=what in ("put", "remove") or what == "fact" and len(rest) > 1)

    def known(path):
        return d.find(path) or sys.exit("%s: there is no %s" % (file, path))
    if what == "info":
        for k, v in sorted(d.facts.items()):
            print("%s: %s" % (k, v if len(v) < 200 else "%d lines" % (v.count("\n") + 1)))
        used = sum(e[1] for e in d.entries.values())
        print("%d entries, %.2f GB; the file is %.2f GB" % (len(d.entries), used / 1e9, os.path.getsize(file) / 1e9))
    elif what == "list":
        for k in sorted(d.entries):
            if not rest or rest[0].lower() in k.lower():
                print("%12d %14d  %s" % (d.entries[k][1], d.entries[k][0], k))
    elif what == "read":
        data = d.read(known(rest[0]))
        Path(rest[1]).write_bytes(data) if len(rest) > 1 else sys.stdout.buffer.write(data)
    elif what == "put":
        d.put(rest[0], Path(rest[1]).read_bytes())
        d.commit()
    elif what == "remove":
        for p in rest:
            del d.entries[known(p)]
        d.commit()
    elif what == "fact":
        if len(rest) == 1:
            return print(d.facts.get(rest[0], ""))
        d.facts.pop(rest[0], None)
        if rest[1] != "-":
            d.facts[rest[0]] = rest[1]
        d.commit()
    elif what == "verify":
        bad = [k for k in d.entries if hashlib.sha256(d.read(k)).digest()[:16] != d.entries[k][2]]
        print("%d entries, %d damaged" % (len(d.entries), len(bad)), *bad, sep="\n")
        sys.exit(bool(bad))
    elif what == "unpack":
        root = Path(rest[0])
        root.mkdir(parents=True, exist_ok=True)
        root = root.resolve()
        for k in d.entries:                          # (all of them first: a file from somebody else may name places outside the folder)
            if any(p in ("", ".", "..") or set(p) & set(':\\') for p in k.split("/")):
                sys.exit("%s: refused, it names a place outside its folder: %s" % (file, k))
        for k in d.entries:
            to = root.joinpath(*k.split("/"))
            to.parent.mkdir(parents=True, exist_ok=True)
            if to.parent.resolve() != to.parent or to.is_symlink():
                sys.exit("%s: a link in %s leads elsewhere: %s" % (file, root, k))
            to.write_bytes(d.read(k))
        print("%d files" % len(d.entries))
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main(sys.argv[1:])
