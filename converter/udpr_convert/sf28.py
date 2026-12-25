"""Reader for Unity 7000 (a20) serialized files, format version 28 (and 29, Unity 7000.0.0a23: the same layout - checked
2026-12-02 on the a23 Android subset bundles: header, metadata tail and all 471 objects read to their exact sizes), which
UnityPy 1.25 cannot open.

Layout found by probing our own a20 build (2026-11-20). Differences from version 22 (Unity 2022-6000):
  - a type entry carries two 16-byte hashes (three for MonoBehaviour: script ID first);
  - its type tree is a "mhtt" blob: magic, u32 35, u32 node count, u32 string-buffer size, nodes of 32 bytes in the classic
    layout (u16 version, u8 level, u8 flags, u32 type, u32 name, i32 byte size, i32 index, u32 meta flags, u64 ref), the
    string buffer, then u32 n + n 16-byte hashes;
  - a node with flag 0x20 does not list its children: they are those of the SHARED tree whose hash is hashes[ref];
    the shared trees (same blob format, may nest) follow the externals: after a u32 ref-type count, u32 n + n x
    (hash[16], u32 size, blob). The node's m_Index counts the children that were left out.
Object data is unchanged: little-endian, read through UnityPy's TypeTreeHelper.

read_bundle(path) -> [SerializedFile28]; sf.objects {path ID: Obj}; obj.read() -> dict.
Check a bundle: python -m udpr_convert.sf28 <bundle> [type name to list]
"""
import struct
import sys

from UnityPy.helpers.TypeTreeHelper import TypeTreeConfig, read_value
from UnityPy.helpers.TypeTreeNode import TypeTreeNode, get_common_strings
from UnityPy.streams import EndianBinaryReader

from . import unityfs

CS = get_common_strings()
SHARED = 0x20


class Blob:
    """One "mhtt" type tree as stored: flat nodes + the hashes its shared nodes name."""

    def __init__(self, data):
        magic, fmt, nn, sb = struct.unpack_from('<4sIII', data, 0)
        if magic != b'mhtt':
            raise ValueError(f'type tree blob magic {magic!r}')
        self.fmt = fmt
        sbuf = data[16 + 32 * nn:16 + 32 * nn + sb]
        self.nodes = []
        for k in range(nn):
            ver, lvl, fl, t, nm, bs, idx, meta, ref = struct.unpack_from('<HBBIIiiIQ', data, 16 + 32 * k)
            self.nodes.append((ver, lvl, fl, self._s(sbuf, t), self._s(sbuf, nm), bs, idx, meta, ref))
        q = 16 + 32 * nn + sb
        n = struct.unpack_from('<I', data, q)[0]
        self.hashes = [data[q + 4 + 16 * i:q + 20 + 16 * i] for i in range(n)]
        if q + 4 + 16 * n != len(data):
            raise ValueError(f'type tree blob: {len(data) - q - 4 - 16 * n} bytes left over')

    @staticmethod
    def _s(buf, v):
        if v & 0x80000000:
            return CS[v & 0x7fffffff]
        return buf[v:buf.index(b'\0', v)].decode()


def expand(blob, pool, level0=0, _depth=0):
    """-> flat list of (level, type, name, byte size, version, type flags, meta flags) with shared trees inlined."""
    if _depth > 32:
        raise ValueError('shared type trees nest too deep')
    out = []
    base = blob.nodes[0][1]
    for ver, lvl, fl, t, nm, bs, idx, meta, ref in blob.nodes:
        L = lvl - base + level0
        out.append((L, t, nm, bs, ver, fl & ~SHARED, meta))
        if fl & SHARED:
            sub = pool[blob.hashes[ref]]
            if sub.nodes[0][3] != t:
                raise ValueError(f'shared tree {sub.nodes[0][3]} for a {t} node')
            out.extend(expand(sub, pool, L, _depth + 1)[1:])
    return out


def build(flat):
    root = None
    stack = []
    for L, t, nm, bs, ver, fl, meta in flat:
        node = TypeTreeNode(m_Level=L, m_Type=t, m_Name=nm, m_ByteSize=bs, m_Version=ver, m_Children=[],
                            m_TypeFlags=fl, m_MetaFlag=meta)
        while stack and stack[-1].m_Level >= L:
            stack.pop()
        if stack:
            stack[-1].m_Children.append(node)
        else:
            root = node
        stack.append(node)
    return root


class Obj:
    def __init__(self, sf, path_id, start, size, type_index):
        self.sf, self.path_id, self.start, self.size, self.type_index = sf, path_id, start, size, type_index
        self.class_id = sf.types[type_index]['class_id']

    @property
    def tree(self):
        return self.sf.type_tree(self.type_index)

    @property
    def type_name(self):
        return self.tree.m_Type

    def raw(self):
        o = self.sf.data_offset + self.start
        return self.sf.data[o:o + self.size]

    def read(self, check=True):
        r = EndianBinaryReader(self.raw(), '<')
        v = read_value(self.tree, r, TypeTreeConfig(True, None, False))
        if check and r.Position != self.size:
            raise ValueError(f'{self.type_name} {self.path_id}: read {r.Position} of {self.size} bytes')
        return v


class SerializedFile28:
    def __init__(self, data, name=''):
        self.data, self.name = data, name
        self.version = struct.unpack_from('>I', data, 8)[0]
        if self.version not in (28, 29):
            raise ValueError(f'{name}: serialized version {self.version}, this reader knows 28 and 29')
        if data[16] != 0:
            raise ValueError(f'{name}: big-endian file')
        self.metadata_size = struct.unpack_from('>I', data, 20)[0]
        self.data_offset = struct.unpack_from('>q', data, 32)[0]
        p = 48
        e = data.index(b'\0', p)
        self.unity_version = data[p:e].decode()
        p = e + 1
        self.platform, self.has_type_tree = struct.unpack_from('<IB', data, p)
        p += 5
        if not self.has_type_tree:
            raise ValueError(f'{name}: no type trees')
        n = struct.unpack_from('<i', data, p)[0]
        p += 4
        self.types = []
        for _ in range(n):
            cid, stripped, sidx = struct.unpack_from('<iBh', data, p)
            p += 7
            hashes = data[p:p + (48 if cid == 114 else 32)]
            p += len(hashes)
            size = struct.unpack_from('<I', data, p)[0]
            blob = Blob(data[p + 4:p + 4 + size])
            p += 4 + size
            deps = struct.unpack_from('<I', data, p)[0]
            p += 4 + 4 * deps
            self.types.append({'class_id': cid, 'script_index': sidx, 'hashes': hashes, 'blob': blob})
        n = struct.unpack_from('<i', data, p)[0]
        p += 4
        p = (p + 3) & ~3
        self.objects = {}
        for _ in range(n):
            pid, start, size, ti = struct.unpack_from('<qqIi', data, p)
            p += 24
            self.objects[pid] = Obj(self, pid, start, size, ti)
        n = struct.unpack_from('<i', data, p)[0]
        p += 4
        self.scripts = []
        for _ in range(n):
            fi, lid = struct.unpack_from('<iq', data, p)
            p += 12
            self.scripts.append((fi, lid))
        n = struct.unpack_from('<i', data, p)[0]
        p += 4
        self.externals = []
        for _ in range(n):
            e = data.index(b'\0', p)
            p = e + 1
            guid = data[p:p + 16]
            etype = struct.unpack_from('<i', data, p + 16)[0]
            p += 20
            e = data.index(b'\0', p)
            self.externals.append({'path': data[p:e].decode(), 'guid': guid, 'type': etype})
            p = e + 1
        nref = struct.unpack_from('<i', data, p)[0]
        p += 4
        if nref:
            raise ValueError(f'{name}: {nref} ref types (SerializeReference) - not handled yet')
        n = struct.unpack_from('<i', data, p)[0]
        p += 4
        self.pool = {}
        for _ in range(n):
            h = data[p:p + 16]
            size = struct.unpack_from('<I', data, p + 16)[0]
            self.pool[h] = Blob(data[p + 20:p + 20 + size])
            p += 20 + size
        self.metadata_end = p
        self._trees = {}

    def type_tree(self, i):
        t = self._trees.get(i)
        if t is None:
            t = self._trees[i] = build(expand(self.types[i]['blob'], self.pool))
        return t


def read_bundle(path):
    files, _ = unityfs.read(path)
    return [SerializedFile28(b, n) for n, b in files.items() if not n.endswith(('.resS', '.resource'))]


if __name__ == '__main__':
    for sf in read_bundle(sys.argv[1]):
        print(sf.name, sf.unity_version, 'platform', sf.platform, 'objects', len(sf.objects), 'pool', len(sf.pool),
              'metadata', sf.metadata_end - 48, 'of', sf.metadata_size)
        print('externals', [e['path'] for e in sf.externals])
        want = sys.argv[2] if len(sys.argv) > 2 else None
        bad = 0
        counts = {}
        for pid, o in sf.objects.items():
            counts[o.type_name] = counts.get(o.type_name, 0) + 1
            try:
                v = o.read()
            except Exception as x:
                bad += 1
                if bad <= 5:
                    print('  FAIL', o.type_name, pid, type(x).__name__, str(x)[:120])
                continue
            if want and o.type_name == want:
                nm = v.get('m_Name') or (v.get('m_ParsedForm') or {}).get('m_Name')
                print(' ', pid, o.type_name, nm, {k: v[k] for k in ('m_Shader',) if k in v})
        print('types', counts, 'read failures', bad)
