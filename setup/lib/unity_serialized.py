"""Read and rewrite the one object of a small Unity serialized file that THIS editor wrote (the d7 texture templates).

Why not UnityPy: Unity 7 (7000.0.0a23) writes serialized files of format 29, whose type trees are a new layout UnityPy (1.25.x)
cannot parse ("mhtt" blobs: a sub-structure that occurs more than once - PPtr, string, Hash128, vector, StreamingInfo ... - is a
single node that names a shared sub-tree by index; the sub-trees follow the object table, each keyed by a 16-byte hash). The
stages only ever need one thing from such a file: take the template the editor wrote (BdspD7.WriteTemplate), change some fields
of its single object and write it back. So this module:
  - parses the file header (format 22 and newer: 64-bit sizes) and the main type tree, expanding every shared sub-tree;
  - reads the object's fields with that tree (Unity's rules: little-endian, align to 4 after a node whose meta flag has 0x4000,
    arrays = int32 count + elements, byte arrays kept as bytes);
  - writes the fields back with the same tree and returns the file with the new object data, the object's size in the object
    table and the file size in the header updated. Everything else (header, type tree, object table) stays byte for byte.
Older files (format < 29, classic type trees) are left to UnityPy: Template refuses them and the stages fall back to it.

  t = Template(open(path, "rb").read())        # exactly one object
  v = t.values                                   # {field: value}; structs are dicts, arrays lists (bytes for byte arrays)
  blob = t.build({"m_Name": "x", "image data": data, ...}, {"m_TextureSettings": {...}})
Self-check: Template(blob).build({}) == blob (python -I setup/lib/unity_serialized.py <file>).
"""
import struct
import sys

# Unity's common strings (offsets with bit 31 set point here) - the table every editor since 5.x shares; only the entries the
# texture types use need to resolve, an unknown offset reads as "?<offset>" and is harmless for names we never look up.
_COMMON = (b"AABB\0AnimationClip\0AnimationCurve\0AnimationState\0Array\0Base\0BitField\0bitset\0bool\0char\0ColorRGBA\0"
           b"Component\0data\0deque\0double\0dynamic_array\0FastPropertyName\0first\0float\0Font\0GameObject\0Generic Mono\0"
           b"GradientNEW\0GUID\0GUIStyle\0int\0list\0long long\0map\0Matrix4x4f\0MdFour\0MonoBehaviour\0MonoScript\0m_ByteSize\0"
           b"m_Curve\0m_EditorClassIdentifier\0m_EditorHideFlags\0m_Enabled\0m_ExtensionPtr\0m_GameObject\0m_Index\0m_IsArray\0"
           b"m_IsStatic\0m_MetaFlag\0m_Name\0m_ObjectHideFlags\0m_PrefabInternal\0m_PrefabParentObject\0m_Script\0"
           b"m_StaticEditorFlags\0m_Type\0m_Version\0Object\0pair\0PPtr<Component>\0PPtr<GameObject>\0PPtr<Material>\0"
           b"PPtr<MonoBehaviour>\0PPtr<MonoScript>\0PPtr<Object>\0PPtr<Prefab>\0PPtr<Sprite>\0PPtr<TextAsset>\0PPtr<Texture>\0"
           b"PPtr<Texture2D>\0PPtr<Transform>\0Prefab\0Quaternionf\0Rectf\0RectInt\0RectOffset\0second\0set\0short\0size\0"
           b"SInt16\0SInt32\0SInt64\0SInt8\0staticvector\0string\0TextAsset\0TextMesh\0Texture\0Texture2D\0Transform\0"
           b"TypelessData\0UInt16\0UInt32\0UInt64\0UInt8\0unsigned int\0unsigned long long\0unsigned short\0vector\0Vector2f\0"
           b"Vector3f\0Vector4f\0m_ScriptingClassIdentifier\0Gradient\0Type*\0int2_storage\0int3_storage\0BoundsInt\0"
           b"m_CorrespondingSourceObject\0m_PrefabInstance\0m_PrefabAsset\0FileSize\0Hash128\0RenderingLayerMask\0fixed_array\0EntityId\0")
COMMON = {}
_o = 0
for _s in _COMMON.split(b"\0")[:-1]:
    COMMON[_o] = _s.decode()
    _o += len(_s) + 1

SIZES = {"bool": 1, "char": 1, "UInt8": 1, "SInt8": 1, "SInt16": 2, "UInt16": 2, "short": 2, "unsigned short": 2,
         "int": 4, "unsigned int": 4, "SInt32": 4, "UInt32": 4, "float": 4, "Type*": 4,
         "SInt64": 8, "UInt64": 8, "long long": 8, "unsigned long long": 8, "double": 8, "FileSize": 8}
FMT = {"bool": "?", "char": "B", "UInt8": "B", "SInt8": "b", "SInt16": "h", "UInt16": "H", "short": "h", "unsigned short": "H",
       "int": "i", "unsigned int": "I", "SInt32": "i", "UInt32": "I", "float": "f", "Type*": "i",
       "SInt64": "q", "UInt64": "Q", "long long": "q", "unsigned long long": "Q", "double": "d", "FileSize": "Q"}
ALIGN = 0x4000


class Node:
    __slots__ = ("type", "name", "size", "flags", "meta", "level", "ref", "children")

    def __init__(self, type_, name, size, flags, meta, level, ref):
        self.type, self.name, self.size, self.flags, self.meta, self.level, self.ref = type_, name, size, flags, meta, level, ref
        self.children = []

    def dump(self, indent=0):
        out = ["%s%s %s size=%d flags=%#x meta=%#x" % ("  " * indent, self.type, self.name, self.size, self.flags, self.meta)]
        for c in self.children:
            out += c.dump(indent + 1)
        return out


def _parse_blob(b, pos, modern):
    """One type-tree blob at b[pos:] -> (flat node list, dependency hashes, end position)."""
    if modern:
        magic, ver, n, sb = struct.unpack_from("<4sIII", b, pos)
        if magic != b"mhtt":
            raise ValueError("no type tree at %#x" % pos)
        pos += 16
    else:
        n, sb = struct.unpack_from("<ii", b, pos)
        pos += 8
    strs = b[pos + n * 32: pos + n * 32 + sb]

    def name(off):
        if off & 0x80000000:
            return COMMON.get(off & 0x7FFFFFFF, "?%d" % (off & 0x7FFFFFFF))
        return strs[off:strs.index(b"\0", off)].decode()

    nodes = []
    for k in range(n):
        ver_, lvl, fl, to, no, size, idx, meta, ref = struct.unpack_from("<HBBIIiiIQ", b, pos + k * 32)
        nodes.append(Node(name(to), name(no), size, fl, meta, lvl, ref))
    pos += n * 32 + sb
    deps = []
    if modern:
        (nd,) = struct.unpack_from("<I", b, pos)
        pos += 4
        deps = [b[pos + 16 * i: pos + 16 * (i + 1)] for i in range(nd)]
        pos += 16 * nd
    return nodes, deps, pos


def _tree(flat):
    root, stack = flat[0], [flat[0]]
    for nd in flat[1:]:
        while stack[-1].level >= nd.level:
            stack.pop()
        stack[-1].children.append(nd)
        stack.append(nd)
    return root


class Template:
    def __init__(self, blob):
        self.blob = blob
        b = blob
        self.format = struct.unpack_from(">I", b, 8)[0]
        # Older files can have a 20-byte header. Route them before reading the newer 64-bit header layout.
        self.modern = self.format >= 29
        if not self.modern:
            raise ValueError("serialized file format %d: older files are UnityPy's (format 29 and newer only)" % self.format)
        if b[0x10] != 0:
            raise ValueError("big-endian metadata")
        self.file_size, self.data_offset = struct.unpack_from(">QQ", b, 0x18)
        if self.file_size != len(b):
            raise ValueError("file size %d != header %d" % (len(b), self.file_size))
        start = b.index(b"mhtt", 0x30)
        flat, deps, end = _parse_blob(b, start, self.modern)
        self._subs = {}
        self.root = self._expand(flat, deps)
        size = self.file_size - self.data_offset
        entry = None
        for q in range(end, self.data_offset - 24):
            pid, bstart, bsize = struct.unpack_from("<qqI", b, q)
            if bstart == 0 and bsize == size and pid != 0:
                entry = q
                break
        if entry is None:
            raise ValueError("object table entry not found (more than one object?)")
        self.path_id = struct.unpack_from("<q", b, entry)[0]
        self._size_at = entry + 16
        data = b[self.data_offset:]
        self.values, used = self._read(self.root, data, 0)
        if used != len(data):
            raise ValueError("object data: read %d of %d bytes" % (used, len(data)))

    # shared sub-trees (format 29): a collapsed node (type flag 0x20) takes the children of the sub-tree its ref indexes
    def _sub(self, h):
        if h not in self._subs:
            q = self.blob.find(h, 0x30, self.data_offset)
            while q >= 0 and self.blob[q + 20:q + 24] != b"mhtt":
                q = self.blob.find(h, q + 1, self.data_offset)
            if q < 0:
                raise ValueError("shared type tree %s not found" % h.hex())
            flat, deps, _ = _parse_blob(self.blob, q + 20, True)
            self._subs[h] = self._expand(flat, deps)
        return self._subs[h]

    def _expand(self, flat, deps):
        root = _tree(flat)

        def walk(nd):
            if self.modern and nd.flags & 0x20:
                sub = self._sub(deps[nd.ref])
                nd.children = sub.children          # already expanded with the sub-tree's own dependency list
                nd.flags |= sub.flags & 1
                return
            for c in nd.children:
                walk(c)
        walk(root)
        return root

    @staticmethod
    def _is_array(nd):
        return nd.type == "Array" or (nd.flags & 1 and len(nd.children) == 2 and nd.children[0].name == "size")

    def _read(self, nd, d, p):
        if self._is_array(nd):
            (n,) = struct.unpack_from("<i", d, p)
            p += 4
            el = nd.children[1]
            if el.type in ("UInt8", "char", "SInt8") and not el.children:
                v = bytes(d[p:p + n])
                p += n
            else:
                v = []
                for _ in range(n):
                    x, p = self._read(el, d, p)
                    v.append(x)
        elif nd.children:
            if nd.type == "string" and len(nd.children) == 1 and self._is_array(nd.children[0]):
                arr = nd.children[0]
                (n,) = struct.unpack_from("<i", d, p)
                v = d[p + 4:p + 4 + n].decode("utf-8")
                p += 4 + n
                if arr.meta & ALIGN:
                    p = (p + 3) & ~3
            elif len(nd.children) == 1 and self._is_array(nd.children[0]):     # vector / TypelessData: the array itself
                v, p = self._read(nd.children[0], d, p)
                if nd.children[0].meta & ALIGN:
                    p = (p + 3) & ~3
            else:
                v = {}
                for c in nd.children:
                    v[c.name], p = self._read(c, d, p)
        else:
            if nd.type not in FMT:
                raise ValueError("unknown primitive %s %s" % (nd.type, nd.name))
            (v,) = struct.unpack_from("<" + FMT[nd.type], d, p)
            p += SIZES[nd.type]
        if nd.meta & ALIGN:
            p = (p + 3) & ~3
        return v, p

    def _write(self, nd, v, out):
        if self._is_array(nd):
            el = nd.children[1]
            out += struct.pack("<i", len(v))
            if isinstance(v, (bytes, bytearray, memoryview)):
                out += v
            else:
                for x in v:
                    self._write(el, x, out)
        elif nd.children:
            if nd.type == "string" and len(nd.children) == 1 and self._is_array(nd.children[0]):
                raw = v.encode("utf-8")
                out += struct.pack("<i", len(raw)) + raw
                if nd.children[0].meta & ALIGN:
                    out += b"\0" * (-len(out) % 4)
            elif len(nd.children) == 1 and self._is_array(nd.children[0]):
                self._write(nd.children[0], v, out)
                if nd.children[0].meta & ALIGN:
                    out += b"\0" * (-len(out) % 4)
            else:
                for c in nd.children:
                    self._write(c, v[c.name], out)
        else:
            out += struct.pack("<" + FMT[nd.type], v)
        if nd.meta & ALIGN:
            out += b"\0" * (-len(out) % 4)

    def build(self, values=None, merge=None):
        """The file with the object's fields replaced by `values` (top-level fields) and dict fields merged with `merge`."""
        v = dict(self.values)
        v.update(values or {})
        for k, sub in (merge or {}).items():
            v[k] = dict(v[k], **sub)
        out = bytearray()
        self._write(self.root, v, out)
        blob = bytearray(self.blob[:self.data_offset])
        struct.pack_into("<I", blob, self._size_at, len(out))
        struct.pack_into(">Q", blob, 0x18, self.data_offset + len(out))
        return bytes(blob + out)


if __name__ == "__main__":
    for path in sys.argv[1:]:
        data = open(path, "rb").read()
        t = Template(data)
        print("%s: format %d, %s %s, path id %d" % (path, t.format, t.root.type, t.root.name, t.path_id))
        for k, val in t.values.items():
            print("  %s = %r" % (k, val if not isinstance(val, (bytes, bytearray)) or len(val) <= 32 else "<%d bytes>" % len(val)))
        same = t.build() == data
        print("  rebuild identical:", same)
        if not same:
            sys.exit(1)
