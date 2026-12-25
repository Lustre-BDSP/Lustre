"""UnityFS archive reader for formats 6-9 (read side only; writing is UnityPy's, format 7).

Format 9 (Unity 7000, found on our a20 build, 2026-11-20): each block record is 18 bytes - u32 uncompressed size,
u32 compressed size, u16 flags, then a u64 offset of the block from the start of the block data; blocks are 16-byte
aligned there (a 16808-byte block is followed by the next at 16816). Formats 6-8 store 10-byte records and pack the
blocks end to end. The directory (node list) is unchanged.

read(path) -> ({node name: bytes}, unity version)
"""
import lzma
import struct

import lz4.block

NONE, LZMA, LZ4, LZ4HC = 0, 1, 2, 3
BLOCKS_AT_END = 0x80
PAD_BEFORE_DATA = 0x200


def _cstr(d, p):
    e = d.index(b'\0', p)
    return d[p:e].decode(), e + 1


def _decompress(data, flags, size):
    kind = flags & 0x3f
    if kind == NONE:
        return bytes(data)
    if kind in (LZ4, LZ4HC):
        return lz4.block.decompress(data, uncompressed_size=size)
    if kind == LZMA:
        props = data[0]
        dec = lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[{
            'id': lzma.FILTER_LZMA1, 'dict_size': struct.unpack_from('<I', data, 1)[0],
            'lc': props % 9, 'lp': props // 9 % 5, 'pb': props // 45}])
        return dec.decompress(data[5:], size)
    raise ValueError(f'compression {kind} not handled')


def read(path):
    with open(path, 'rb') as f:
        d = f.read()
    sig, p = _cstr(d, 0)
    if sig != 'UnityFS':
        raise ValueError(f'{path}: {sig!r} archive, not UnityFS')
    ver = struct.unpack_from('>I', d, p)[0]
    p += 4
    if not 6 <= ver <= 9:
        raise ValueError(f'{path}: UnityFS format {ver} not handled')
    _, p = _cstr(d, p)
    unity, p = _cstr(d, p)
    _size, csz, usz, flags = struct.unpack_from('>qIII', d, p)
    p += 20
    if ver >= 7:
        p = (p + 15) & ~15
    if flags & BLOCKS_AT_END:
        info = d[len(d) - csz:]
    else:
        info = d[p:p + csz]
        p += csz
    raw = _decompress(info, flags, usz)
    q = 16                                   # uncompressed data hash
    nb = struct.unpack_from('>i', raw, q)[0]
    q += 4
    blocks = []
    for _ in range(nb):
        u, c, f = struct.unpack_from('>IIH', raw, q)
        off = struct.unpack_from('>Q', raw, q + 10)[0] if ver >= 9 else None
        q += 18 if ver >= 9 else 10
        blocks.append((u, c, f, off))
    nodes = []
    nn = struct.unpack_from('>i', raw, q)[0]
    q += 4
    for _ in range(nn):
        off, sz, _fl = struct.unpack_from('>qqI', raw, q)
        q += 20
        name, q = _cstr(raw, q)
        nodes.append((name, off, sz))
    if flags & PAD_BEFORE_DATA:
        p = (p + 15) & ~15
    out = bytearray()
    for u, c, f, off in blocks:
        start = p + off if off is not None else p
        out += _decompress(d[start:start + c], f, u)
        if off is None:
            p += c
    for n, o, s in nodes:
        if o < 0 or s < 0 or o + s > len(out):
            raise ValueError(f'{path}: node {n!r} at {o}+{s} lies outside the {len(out)} bytes of data')
    return {n: bytes(out[o:o + s]) for n, o, s in nodes}, unity
