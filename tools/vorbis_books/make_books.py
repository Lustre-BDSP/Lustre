#!/usr/bin/env python3
"""Makes Assets/Scripts/_Ours/Player/Converter/WwiseCodebooks.cs: the Vorbis codebooks that Wwise sounds name by number.

    python3 tools/vorbis_books/make_books.py [--check]

A Wwise sound (.wem) does not carry its codebooks, it names them by number. They are the ordinary ones of the Vorbis encoder: this script asks
the installed libvorbis (Xiph.Org, BSD-3-Clause) for the headers it writes at its usual rates, channels, qualities and bitrates, and takes the
codebooks from there. No sound and no other program's file is read. Which number means which codebook is public knowledge (ww2ogg by Adam
Gashlin, BSD-3-Clause, describes the numbering); numbers.txt has it as the first eight digits of each codebook's SHA-256. A number whose
codebook this libvorbis does not write stays empty, and a sound that names it is told as unreadable.

The result is the same bytes everywhere: TABLE below is its SHA-256 (libvorbis 1.3.7). --check: compare only.
"""
import argparse
import base64
import ctypes
import ctypes.util
import hashlib
from pathlib import Path
import struct
import sys
import textwrap

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUT = ROOT / "Assets/Scripts/_Ours/Player/Converter/WwiseCodebooks.cs"
TABLE = "8a88b90ce361256778adf321d8f9d863ae6e11752714ef491726a5b9afd87df8"
RATES = (8000, 9000, 11025, 12000, 15000, 16000, 19000, 22050, 24000, 26000, 32000, 36000, 40000, 44100, 48000, 50000, 64000, 88200, 96000, 192000)
CHANNELS = (1, 2, 3, 4, 5, 6, 7, 8)
QUALITIES = [q / 20 for q in range(-2, 21)]
BITRATES = tuple(1000 * k for k in (8, 16, 24, 32, 48, 64, 80, 96, 128, 192, 256, 320))        # (they have codebooks of their own)


class Bits:
    """Vorbis' bit order: the least significant first."""
    def __init__(self, data):
        self.value, self.at, self.size = int.from_bytes(data, "little"), 0, 8 * len(data)

    def read(self, n):
        if self.at + n > self.size:
            raise ValueError("a header that ends early")
        v = self.value >> self.at & (1 << n) - 1
        self.at += n
        return v


class Writer:
    def __init__(self):
        self.value, self.size = 0, 0

    def write(self, v, n):
        if not 0 <= v < 1 << n:
            raise ValueError("%d does not fit %d bits" % (v, n))
        self.value |= v << self.size
        self.size += n

    def bytes(self):
        return self.value.to_bytes((self.size + 7) // 8, "little")


def values(entries, dimensions):
    n = 1
    while (n + 1) ** dimensions <= entries:
        n += 1
    return n


def read_book(b):
    """One codebook of a Vorbis setup header (Vorbis I, 3.2.1): dimensions, the length of each codeword, the values of its vectors."""
    if b.read(24) != 0x564342:
        raise ValueError("not a codebook")
    dimensions, entries, lengths = b.read(16), b.read(24), []
    if b.read(1):
        length = b.read(5) + 1
        while len(lengths) < entries:
            lengths += [length] * b.read((entries - len(lengths)).bit_length())
            length += 1
    else:
        sparse = b.read(1)
        lengths = [b.read(5) + 1 if not sparse or b.read(1) else 0 for _ in range(entries)]
    kind, vectors = b.read(4), None
    if kind == 1:
        low, step, size, sequence = b.read(32), b.read(32), b.read(4) + 1, b.read(1)
        vectors = (low, step, sequence, tuple(b.read(size) for _ in range(values(entries, dimensions))))
    elif kind:
        raise ValueError("an unexpected kind of vectors")
    return dimensions, tuple(lengths), vectors


def pack_book(book):
    """The same codebook as Wwise packs it, which WwiseVorbis.Codebook reads."""
    dimensions, lengths, vectors = book
    w = Writer()
    w.write(dimensions, 4)
    w.write(len(lengths), 14)
    if 0 not in lengths and list(lengths) == sorted(lengths):
        w.write(1, 1)
        length, done = lengths[0], 0
        w.write(length - 1, 5)
        while done < len(lengths):
            run = lengths.count(length)
            w.write(run, (len(lengths) - done).bit_length())
            done += run
            length += 1
    else:
        size, sparse = max(1, (max(lengths) - 1).bit_length()), 0 in lengths
        w.write(0, 1)
        w.write(size, 3)
        w.write(sparse, 1)
        for length in lengths:
            if sparse:
                w.write(length > 0, 1)
            if length:
                w.write(length - 1, size)
    w.write(vectors is not None, 1)
    if vectors:
        low, step, sequence, numbers = vectors
        size = max(1, max(numbers).bit_length())
        w.write(low, 32)
        w.write(step, 32)
        w.write(size - 1, 4)
        w.write(sequence, 1)
        for n in numbers:
            w.write(n, size)
    return w.bytes()


def name(book):
    """The codebook's first eight digits in numbers.txt: over its contents, whatever way they are packed."""
    return hashlib.sha256(repr(book).encode("ascii")).hexdigest()[:8]


class Packet(ctypes.Structure):
    _fields_ = [("packet", ctypes.POINTER(ctypes.c_ubyte)), ("bytes", ctypes.c_long), ("begin", ctypes.c_long), ("end", ctypes.c_long),
                ("position", ctypes.c_int64), ("number", ctypes.c_int64)]


def library(kind):
    found = ctypes.util.find_library(kind)
    if not found:
        sys.exit("make_books: %s is not installed (libvorbis 1.3.7: https://xiph.org/vorbis/)" % kind)
    return ctypes.CDLL(found)


def books_of_libvorbis():
    """Every codebook in the headers that libvorbis writes at RATES, CHANNELS, QUALITIES and BITRATES."""
    vorbis, encoder = library("vorbis"), library("vorbisenc")
    encoder.vorbis_encode_init_vbr.argtypes = [ctypes.c_void_p, ctypes.c_long, ctypes.c_long, ctypes.c_float]
    encoder.vorbis_encode_init.argtypes = [ctypes.c_void_p] + [ctypes.c_long] * 5
    found = set()
    for channels in CHANNELS:
        for rate in RATES:
            for quality, least, most, bitrate in [(q, 0, 0, 0) for q in QUALITIES] + [(0, b, b, b) for b in BITRATES] + \
                        [(0, -1, -1, b * channels // 2) for b in BITRATES]:
                # (libvorbis' own structures, never looked into here: each is well below 4 KB)
                info, comment, state = (ctypes.create_string_buffer(4096) for _ in range(3))
                vorbis.vorbis_info_init(info)
                if (encoder.vorbis_encode_init(info, channels, rate, most, bitrate, least) if bitrate else
                        encoder.vorbis_encode_init_vbr(info, channels, rate, quality)) == 0:
                    vorbis.vorbis_comment_init(comment)
                    head, words, setup = Packet(), Packet(), Packet()
                    if vorbis.vorbis_analysis_init(state, info) or \
                            vorbis.vorbis_analysis_headerout(state, comment, ctypes.byref(head), ctypes.byref(words), ctypes.byref(setup)):
                        sys.exit("make_books: libvorbis wrote no header (%d channels, %d Hz, %s)" % (channels, rate, bitrate or quality))
                    data = ctypes.string_at(setup.packet, setup.bytes)
                    if data[:7] != b"\x05vorbis":
                        raise ValueError("not a setup header")
                    b = Bits(data[7:])
                    found.update(read_book(b) for _ in range(b.read(8) + 1))
                    vorbis.vorbis_dsp_clear(state)
                    vorbis.vorbis_comment_clear(comment)
                vorbis.vorbis_info_clear(info)
    return found


def table(numbers, books):
    """The packed codebooks one after the other, then where each number's starts and where the last ends (u32); an empty one: not written by libvorbis."""
    by_name = {}
    for book in books:
        if by_name.setdefault(name(book), book) != book:
            sys.exit("make_books: two codebooks have the same eight digits")
    body, places = b"", []
    for n in numbers:
        places.append(len(body))
        if n in by_name:
            body += pack_book(by_name[n])
    places.append(len(body))
    return body + struct.pack("<%dI" % len(places), *places), sum(n in by_name for n in numbers)


def source(data):
    notice = (HERE / "COPYING.libvorbis.txt").read_text(encoding="utf-8").rstrip().split("\n")
    lines = textwrap.wrap(base64.b64encode(data).decode("ascii"), 150)
    return ("""// Made by tools/vorbis_books/make_books.py; do not edit. The codebooks of the Vorbis encoder libvorbis 1.3.7 (Xiph.Org Foundation), in the
// order in which Wwise sounds name them. See THIRD_PARTY.md "Vorbis codebooks". libvorbis' licence:
//
""" + "".join(("//   " + line).rstrip() + "\n" for line in notice) + """using System;
using System.IO;

namespace PcConvert
{
    internal static class WwiseCodebooks
    {
        const int Numbers=@N@;
        static readonly Lazy<byte[]> library=new Lazy<byte[]>(()=>Convert.FromBase64String(Packed));

        /// <summary>Where the numbered codebook lies (WwiseVorbis.Codebook reads it).</summary>
        internal static (byte[] library,int at,int size) Get(int number)
        {
            var all=library.Value;
            int list=all.Length-4*(Numbers+1);
            if ((uint)number<Numbers)
            {
                int at=BitConverter.ToInt32(all,list+4*number), end=BitConverter.ToInt32(all,list+4*number+4);
                if (end>at) return (all,at,end-at);
            }
            throw new InvalidDataException("Unknown Vorbis codebook "+number);
        }

        const string Packed=
""" + " +\n".join('            "' + line + '"' for line in lines) + ";\n    }\n}\n")


def main():
    parser = argparse.ArgumentParser(description="Makes the codebook table for Wwise sounds from the installed libvorbis.")
    parser.add_argument("--check", action="store_true", help="compare with the table in the repository, write nothing")
    parser.add_argument("--out", type=Path, default=OUT)
    a = parser.parse_args()
    numbers = (HERE / "numbers.txt").read_text(encoding="ascii").split()
    data, have = table(numbers, books_of_libvorbis())
    digest = hashlib.sha256(data).hexdigest()
    print("%d of %d codebooks, %d bytes, SHA-256 %s" % (have, len(numbers), len(data), digest))
    if digest != TABLE:
        sys.exit("make_books: not the table of libvorbis 1.3.7 (%s)" % TABLE)
    text = source(data).replace("@N@", str(len(numbers)))
    if a.check:
        if a.out.read_text(encoding="utf-8") != text:
            sys.exit("make_books: %s is not what this script makes" % a.out)
        print("the same as " + a.out.name)
    else:
        a.out.write_text(text, encoding="utf-8")


if __name__ == "__main__":
    main()
