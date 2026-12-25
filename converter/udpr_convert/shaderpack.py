"""Shader pack: OUR compiled Shader objects (Unity 7000), put in place of the Switch ones when a bundle is converted.

A Switch Shader object holds NVN programs no PC GPU runs. The converter keeps every Switch Shader object - its path ID,
so every reference to it stays valid - and replaces its bytes with our build of the shader of the same name (uDPRE's
method). References into shader containers are not only materials: in the v1.3.0 dump 916 SkinnedMeshRenderers,
22 MonoBehaviours and 91 PreloadData objects point into Dpr/shaders or Effects/fxparticle, so rewriting references to
our path IDs (shader_table.py) would not be enough.

The file stays serialized format 21 (Unity 2019.4); the Shader type entry gets our expanded type tree and type hash, and
the Unity 7000 player reads the object as written (probe 2026-11-20: Effects/fxparticle transplanted, converted battle
effects drew through it). Unity compiles an embedded shader with the variants of ITS bundle's materials, so the pack keys
entries by (container, name); a container the pack does not know (a mod's bundle) gets the build in Dpr/shaders, then
the first container holding that name.

References inside a shader (m_Dependencies: UsePass / Fallback shaders) are stored by meaning and patched in place:
  local    - a shader of the same container, by name (our Dpr/shaders' URP ObjectMotionVectorFallback, which the Switch
             file does not have, is ADDED to the converted file under our path ID);
  builtin  - Unity's own Resources/unity_builtin_extra or Library/unity default resources: same path IDs in every file of
             the player, so only the converted file's external list may need the entry.

Pack file: b"UDPRSHP1", u32 index size, JSON index, then the object bytes. Index: {"version", "unity",
"entries": [{container, name, path_id, offset, size, type_hash, nodes, refs}]}, refs = [{at: byte offset of the
PPtr in the object, kind: local|builtin, name | path, path_id, guid, type}], nodes = the flat expanded tree
[[level, type, name, byte size, version, type flags, meta flags], ...].

  python -m udpr_convert.shaderpack make <our AssetAssistant> <out.pack>     (developer step, from our player build)
  python -m udpr_convert.shaderpack list <pack>
"""
import json
import os
import struct
import sys
from multiprocessing import Pool

import copy

from UnityPy.files.SerializedFile import FileIdentifier
from UnityPy.helpers.TypeTreeHelper import TypeTreeConfig, read_value
from UnityPy.helpers.TypeTreeNode import TypeTreeNode
from UnityPy.streams import EndianBinaryReader

from . import sf28

MAGIC = b'UDPRSHP1'
VERSION = 1
SHADER_CLASS = 48
BUILTIN = ('Resources/unity_builtin_extra', 'Library/unity default resources')


class ShaderPackError(ValueError):
    pass


def _pptrs(x):
    if isinstance(x, dict):
        if 'm_FileID' in x and 'm_PathID' in x:
            yield x
        else:
            for v in x.values():
                yield from _pptrs(v)
    elif isinstance(x, list):
        for v in x:
            yield from _pptrs(v)


def _dep_offsets(raw, tree):
    """Byte offsets of the PPtrs in m_Dependencies (a vector of 12-byte PPtrs) of a Shader object."""
    r = EndianBinaryReader(raw, '<')
    cfg = TypeTreeConfig(True, None, False)
    for child in tree.m_Children:
        if child.m_Name == 'm_Dependencies':
            p = r.Position
            n = struct.unpack_from('<i', raw, p)[0]
            return [p + 4 + 12 * k for k in range(n)]
        read_value(child, r, cfg)
    return []


def _scan(args):
    path, rel = args
    try:
        sfs = sf28.read_bundle(path)
    except Exception as x:
        return rel, None, f'{type(x).__name__} {x}'
    found = []
    for sf in sfs:
        for pid, o in sf.objects.items():
            if o.class_id != SHADER_CLASS:
                continue
            v = o.read()
            name = v['m_ParsedForm']['m_Name']
            raw = o.raw()
            deps = v['m_Dependencies']
            others = [p for p in _pptrs({k: x for k, x in v.items() if k != 'm_Dependencies'}) if p['m_FileID'] or p['m_PathID']]
            if others:
                return rel, None, f'shader {name}: references outside m_Dependencies {others[:3]} (not handled)'
            offs = _dep_offsets(raw, o.tree)
            refs = []
            for at, d in zip(offs, deps):
                if struct.unpack_from('<iq', raw, at) != (d['m_FileID'], d['m_PathID']):
                    return rel, None, f'shader {name}: m_Dependencies not where the tree says'
                if d['m_FileID'] == 0 and d['m_PathID'] == 0:
                    continue
                if d['m_FileID'] == 0:
                    t = sf.objects[d['m_PathID']]
                    if t.class_id != SHADER_CLASS:
                        return rel, None, f'shader {name}: depends on a local {t.type_name}'
                    refs.append({'at': at, 'kind': 'local', 'name': t.read()['m_ParsedForm']['m_Name']})
                else:
                    ext = sf.externals[d['m_FileID'] - 1]
                    if ext['path'] not in BUILTIN:
                        return rel, None, f'shader {name}: depends on {ext["path"]} (not handled)'
                    refs.append({'at': at, 'kind': 'builtin', 'path': ext['path'], 'path_id': d['m_PathID'],
                                 'guid': ext['guid'].hex(), 'type': ext['type']})
            found.append({'name': name, 'raw': raw, 'path_id': pid, 'refs': refs,
                          'type_hash': sf.types[o.type_index]['hashes'][:16].hex(),
                          'nodes': sf28.expand(sf.types[o.type_index]['blob'], sf.pool), 'unity': sf.unity_version})
    return rel, found, None


def make(aa, out_path, workers=8):
    jobs = []
    for dp, _dn, fn in os.walk(aa):
        for f in fn:
            if f in ('Dpr.bin',) or f.endswith(('.a20', '.manifest')):
                continue
            p = os.path.join(dp, f)
            jobs.append((p, os.path.relpath(p, aa).replace(os.sep, '/')))
    found_all, errors = {}, []
    unity = None
    with Pool(workers) as pool:
        for rel, found, err in pool.imap_unordered(_scan, jobs, chunksize=16):
            if err:
                errors.append(f'{rel}: {err}')
                continue
            for s in found or ():
                if (rel, s['name']) in found_all:
                    raise ShaderPackError(f'{rel}: two shaders named {s["name"]}')
                unity = unity or s['unity']
                found_all[(rel, s['name'])] = s
    if errors:
        raise ShaderPackError('shader scan failed:\n  ' + '\n  '.join(errors[:20]))
    entries, data, off = [], [], 0          # sorted by (container, name): the same pack from the same build
    for (rel, name), s in sorted(found_all.items()):
        entries.append({'container': rel, 'name': name, 'path_id': s['path_id'], 'offset': off, 'size': len(s['raw']),
                        'type_hash': s['type_hash'], 'nodes': s['nodes'], 'refs': s['refs']})
        data.append(s['raw'])
        off += len(s['raw'])
    index = json.dumps({'version': VERSION, 'unity': unity, 'entries': entries}, separators=(',', ':')).encode()
    tmp = out_path + '.part'
    with open(tmp, 'wb') as f:
        f.write(MAGIC + struct.pack('<I', len(index)) + index)
        for raw in data:
            f.write(raw)
    os.replace(tmp, out_path)
    return entries


class ShaderPack:
    def __init__(self, path):
        with open(path, 'rb') as f:
            d = f.read()
        if d[:8] != MAGIC:
            raise ShaderPackError(f'{path}: not a Lustre shader pack')
        n = struct.unpack_from('<I', d, 8)[0]
        idx = json.loads(d[12:12 + n])
        if idx.get('version') != VERSION:
            raise ShaderPackError(f'{path}: pack version {idx.get("version")}, this converter reads {VERSION}')
        self.unity = idx['unity']
        self._data = d
        self._base = 12 + n
        self.entries = {(e['container'], e['name']): e for e in idx['entries']}
        self._by_name = {}
        for (c, nm) in sorted(self.entries, key=lambda k: (k[0] != 'Dpr/shaders', k[0])):
            self._by_name.setdefault(nm, self.entries[(c, nm)])

    def find(self, container, name):
        """-> (entry, exact). A container the pack was not made for gets Dpr/shaders' build, else the first holding it."""
        e = self.entries.get((container, name))
        if e is not None:
            return e, True
        e = self._by_name.get(name)
        if e is None:
            raise ShaderPackError(f'no build of shader "{name}" (for {container}) in the shader pack')
        return e, False

    def raw(self, e):
        o = self._base + e['offset']
        return self._data[o:o + e['size']]

    @staticmethod
    def tree(e):
        root, stack = None, []
        for i, (lvl, t, nm, bs, ver, fl, meta) in enumerate(e['nodes']):
            node = TypeTreeNode(m_Level=lvl, m_Type=t, m_Name=nm, m_ByteSize=bs, m_Version=ver, m_Children=[],
                                m_TypeFlags=fl, m_MetaFlag=meta, m_Index=i, m_RefTypeHash=0)
            while stack and stack[-1].m_Level >= lvl:
                stack.pop()
            if stack:
                stack[-1].m_Children.append(node)
            else:
                root = node
            stack.append(node)
        return root


def _external_index(sf, ref):
    for i, e in enumerate(sf.externals):
        if e.path == ref['path']:
            return i + 1
    if sf.externals:
        e = copy.copy(sf.externals[0])
    else:
        e = FileIdentifier.__new__(FileIdentifier)   # its constructor reads a stream: set the fields write() needs
        e.temp_empty = ''
    e.path = ref['path']
    e.guid = bytes.fromhex(ref['guid'])
    e.type = ref['type']
    sf.externals.append(e)
    return len(sf.externals)


def apply(sf, container, pack, stats=None):
    """Replace every Shader object of a UnityPy SerializedFile (format 21) with our build of the same name, keeping its
    path ID; the Shader type entry gets our tree + hash; shaders that ours depend on and the file lacks are added under
    our path ID; dependency references are patched for this file. -> number of shaders replaced."""
    shaders = [o for o in sf.objects.values() if o.type.name == 'Shader']
    if not shaders:
        return 0
    st = shaders[0].serialized_type
    if any(o.serialized_type is not st for o in shaders):
        raise ShaderPackError(f'{container}: Shader objects under more than one type entry')
    placed = []                                      # (object, pack entry)
    for obj in shaders:
        name = obj.read_typetree(check_read=False)['m_ParsedForm']['m_Name']
        e, exact = pack.find(container, name)
        placed.append((obj, e))
        if stats is not None:
            stats['shaders'] = stats.get('shaders', 0) + 1
            if not exact:
                stats['shaders_by_name'] = stats.get('shaders_by_name', 0) + 1
    hashes = {e['type_hash'] for _, e in placed}
    if len(hashes) != 1:
        raise ShaderPackError(f'{container}: our shaders for it come with different type trees')
    st.node = pack.tree(placed[0][1])
    st.old_type_hash = bytes.fromhex(placed[0][1]['type_hash'])
    st.type_dependencies = ()
    by_name = {}
    for obj, e in placed:
        by_name.setdefault(e['name'], obj.path_id)
    # add the local dependencies the file lacks (our container's build of them)
    todo = [e for _, e in placed]
    while todo:
        e = todo.pop()
        for ref in e['refs']:
            if ref['kind'] != 'local' or ref['name'] in by_name:
                continue
            dep, _ = pack.find(container, ref['name'])
            if dep['path_id'] in sf.objects:
                raise ShaderPackError(f'{container}: path ID {dep["path_id"]} of added shader {dep["name"]} is taken')
            twin = copy.copy(placed[0][0])
            twin.path_id = dep['path_id']
            sf.objects[dep['path_id']] = twin
            placed.append((twin, dep))
            by_name[dep['name']] = dep['path_id']
            todo.append(dep)
            if stats is not None:
                stats['shaders_added'] = stats.get('shaders_added', 0) + 1
    for obj, e in placed:
        raw = bytearray(pack.raw(e))
        for ref in e['refs']:
            if ref['kind'] == 'local':
                struct.pack_into('<iq', raw, ref['at'], 0, by_name[ref['name']])
            else:
                struct.pack_into('<iq', raw, ref['at'], _external_index(sf, ref), ref['path_id'])
        obj.set_raw_data(bytes(raw))
    return len(shaders)


def main(argv):
    if argv[:1] == ['make'] and len(argv) == 3:
        entries = make(argv[1], argv[2])
        conts = sorted({e['container'] for e in entries})
        print(f'{argv[2]}: {len(entries)} shaders in {len(conts)} containers, '
              f'{sum(e["size"] for e in entries) / 1e6:.1f} MB')
        for c in conts:
            print(f'  {c}: {sorted(e["name"] for e in entries if e["container"] == c)}')
        return 0
    if argv[:1] == ['list'] and len(argv) == 2:
        p = ShaderPack(argv[1])
        for (c, nm), e in sorted(p.entries.items()):
            print(f'{c}\t{nm}\t{e["size"]}')
        return 0
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
