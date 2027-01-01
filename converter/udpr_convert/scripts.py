"""Script pack: MonoBehaviour data of scripts whose serialized layout changed since the Switch build, rebuilt in OUR layout.

The a20 player reads a 2019.4 MonoBehaviour through the file's type tree and maps it onto the current script; for the
game's own scripts that works (Message tables, 641 of 651 Assembly-CSharp scripts have the same layout). Package scripts
moved on: TextMeshPro's TMP_FontAsset (uGUI 7.0) came out of that mapped read with no m_Material even though the field
carries [FormerlySerializedAs("material")] (log: "Mapped read: TMPro.TMP_FontAsset left to v1: changed collection at
m_Version"), so every font had material hash 0 and the game stopped before the title. Census of the v1.3.0 dump against our
build (2026-11-20): 8 scripts drop data in the mapped read, 16 only gain fields.

So the converter writes such objects in our exact layout and Unity reads them natively:
  - fields are matched by name (a few renames: RENAMES, the scripts' own FormerlySerializedAs), values converted to the
    new type (int -> float ...), structs and arrays recursively;
  - fields the Switch data does not have get the value OUR build stores in most objects of that script (our build came out
    of Unity's own upgrade, so these are the scripts' defaults - m_characterHorizontalScale 1, not 0); fields our build
    never varies on get that value, otherwise the type's zero;
  - the type entry gets our tree and our hashes.

Pack file (JSON, zlib): {"version", "unity", "scripts": {"Assembly|Namespace|Class": {"nodes": [...flat tree...],
"hashes": hex of script ID + old type hash, "defaults": {field path: value}}}, "classes": {"<class ID>": {"nodes": [...],
"hashes": hex of the type entry's two hashes}}}. "classes" (optional, 2026-11-21): engine classes in OUR layout - 74
AnimationClip, which the player's converter writes with Unity's own muscle-clip blob (PcConvert.ClipUpgrade).

  python -m udpr_convert.scripts make <our AssetAssistant> <switch AssetAssistant> <out.pack>
  python -m udpr_convert.scripts add-classes <pack> <a bundle of our build holding the classes>   (patch a pack)
  python -m udpr_convert.scripts relayout <pack> <layouts bundle> [required script key ...]

relayout (2026-12-19, Unity 7000.0.0b2): a pack made from a development build carries THAT build's Unity layouts; a product
player built by a newer Unity reads its own (b2 added TMP_FontAsset.m_DynamicDataPersistence). The product build writes a bundle
of empty objects of every pack script and class in its own layouts (Assets/Editor/LustreProduct/ConverterLayouts.cs); relayout
takes each entry's tree and hashes from it, keeps the defaults of the fields that are still there and gives a field new in that
layout the value an empty object of the new version has (the script's own default). An entry the bundle does not hold is an
error.
"""
import collections
import json
import os
import sys
import zlib
from multiprocessing import Pool

from UnityPy.files.SerializedFile import SerializedFile
from UnityPy.helpers.TypeTreeHelper import TypeTreeConfig, read_value, write_value
from UnityPy.helpers.TypeTreeNode import TypeTreeNode
from UnityPy.streams import EndianBinaryReader, EndianBinaryWriter

from . import sf28

VERSION = 1
CLASSES = {74: 'AnimationClip'}     # engine classes whose layout the pack carries (the converter rewrites them in it)
# old name -> new name, per class name (the scripts' own [FormerlySerializedAs], where the mapped read loses data)
RENAMES = {
    'TMP_FontAsset': {'material': 'm_Material'},
    '*TMP_Text': {'m_enableWordWrapping': 'm_TextWrappingMode', 'm_isRightToLeft': 'm_TextDirection'},
}
TMP_TEXT_FIELDS = ('m_enableWordWrapping', 'm_isRightToLeft')


class ScriptPackError(ValueError):
    pass


def script_key(assembly, namespace, cls):
    if assembly.endswith('.dll'):
        assembly = assembly[:-4]
    return f'{assembly}|{namespace}|{cls}'


def flat_of(node):
    out = []

    def rec(n):
        out.append([n.m_Level, n.m_Type, n.m_Name, n.m_ByteSize, n.m_Version, n.m_TypeFlags or 0, n.m_MetaFlag or 0])
        for c in n.m_Children:
            rec(c)
    rec(node)
    base = out[0][0]
    for x in out:
        x[0] -= base
    return out


def tree_of(nodes):
    root, stack = None, []
    for i, (lvl, t, nm, bs, ver, fl, meta) in enumerate(nodes):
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


def _shape(nodes):
    return [(l, t, n) for l, t, n, *_ in nodes]


# ---------------------------------------------------------------- make (developer step, from our player build)

def _switch_layouts(path):
    import UnityPy
    out = {}
    try:
        env = UnityPy.load(path)
    except Exception:
        return out
    for f in env.files.values():
        for name, sf in [(n, g) for n, g in getattr(f, 'files', {}).items() if isinstance(g, SerializedFile)]:
            scripts = {}
            for o in sf.objects.values():
                if o.type.name == 'MonoScript':
                    m = o.read_typetree(check_read=False)
                    scripts[o.path_id] = script_key(m['m_AssemblyName'], m['m_Namespace'], m['m_ClassName'])
            for st in sf.types:
                if st.class_id != 114 or st.script_type_index < 0 or st.node is None:
                    continue
                si = sf.script_types[st.script_type_index]
                if si.local_serialized_file_index == 0 and si.local_identifier_in_file in scripts:
                    out.setdefault(scripts[si.local_identifier_in_file], set()).add(
                        json.dumps(_shape(flat_of(st.node))))
    return out


def _our_layouts(path, identities=None):
    out = {}
    try:
        sfs = sf28.read_bundle(path)
    except Exception:
        return out
    for sf in sfs:
        for i, t in enumerate(sf.types):
            if t['class_id'] != 114 or t['script_index'] < 0:
                continue
            fi, lid = sf.scripts[t['script_index']]
            if fi != 0 or lid not in sf.objects:
                continue
            m = sf.objects[lid].read()
            key = script_key(m['m_AssemblyName'], m['m_Namespace'], m['m_ClassName'])
            if identities is not None and key in identities:
                previous = identities[key]
                if previous is not None and previous != m:
                    raise ScriptPackError(f'{key}: conflicting MonoScript identities in {path}')
                identities[key] = m
            nodes = flat_of(sf.type_tree(i))
            objs = [o for o in sf.objects.values() if o.type_index == i]
            vals = []
            for o in objs[:50]:
                try:
                    vals.append(o.read())
                except Exception:
                    pass
            out.setdefault(key, []).append((nodes, t['hashes'][:32].hex(), vals))
    return out


def _leaf_values(v, prefix, acc):
    if isinstance(v, dict):
        for k, x in v.items():
            _leaf_values(x, f'{prefix}/{k}' if prefix else k, acc)
    elif isinstance(v, (int, float, str, bool)):
        acc[prefix][json.dumps(v)] += 1
    elif isinstance(v, list) and not v:
        acc[prefix]['[]'] += 1


def _class_layouts(path, want):
    """{class ID: {"nodes", "hashes"}} of the classes in `want` that this bundle of our build holds."""
    out = {}
    try:
        sfs = sf28.read_bundle(path)
    except Exception:
        return out
    for sf in sfs:
        for i, t in enumerate(sf.types):
            if t['class_id'] in want and t['class_id'] not in out:
                out[t['class_id']] = {'nodes': flat_of(sf.type_tree(i)), 'hashes': t['hashes'][:32].hex()}
    return out


def find_classes(our_aa, rels, want=CLASSES):
    found = {}
    for r in rels:
        for cid, v in _class_layouts(os.path.join(our_aa, r), set(want) - set(found)).items():
            found[cid] = v
        if len(found) == len(want):
            break
    return {str(k): v for k, v in sorted(found.items())}


def add_classes(pack_path, bundle_path):
    raw = open(pack_path, 'rb').read()
    d = json.loads(zlib.decompress(raw) if raw[:1] == b'x' else raw)
    d['classes'] = {str(k): v for k, v in sorted(_class_layouts(bundle_path, set(CLASSES)).items())}
    data = zlib.compress(json.dumps(d).encode(), 9)
    with open(pack_path + '.part', 'wb') as f:
        f.write(data)
    os.replace(pack_path + '.part', pack_path)
    return d['classes']


def make(our_aa, switch_aa, out_path, workers=8):
    rels = []
    for dp, _dn, fn in os.walk(our_aa):
        for f in fn:
            if f == 'Dpr.bin' or f.endswith(('.a20', '.manifest')):
                continue
            r = os.path.relpath(os.path.join(dp, f), our_aa)
            if os.path.isfile(os.path.join(switch_aa, r)):
                rels.append(r)
    sw = collections.defaultdict(set)
    with Pool(workers) as pool:
        for res in pool.imap_unordered(_switch_layouts, [os.path.join(switch_aa, r) for r in rels], chunksize=16):
            for k, v in res.items():
                sw[k] |= v
    ours = {}
    with Pool(workers) as pool:
        for res in pool.imap_unordered(_our_layouts, [os.path.join(our_aa, r) for r in rels], chunksize=16):
            for k, lst in res.items():
                ours.setdefault(k, []).extend(lst)
    scripts, unity = {}, None
    for key, lst in sorted(ours.items()):
        shapes = {json.dumps(_shape(n)) for n, _, _ in lst}
        if len(shapes) != 1:
            raise ScriptPackError(f'{key}: {len(shapes)} layouts in our build')
        if key not in sw or sw[key] <= shapes:
            continue                                    # the same layout everywhere: Unity reads it natively
        acc = collections.defaultdict(collections.Counter)
        for _, _, vals in lst:
            for v in vals:
                _leaf_values(v, '', acc)
        defaults = {p: json.loads(c.most_common(1)[0][0]) for p, c in acc.items()}
        nodes, hashes, _ = lst[0]
        scripts[key] = {'nodes': nodes, 'hashes': hashes, 'defaults': defaults}
    classes = find_classes(our_aa, sorted(rels, key=lambda r: ('animation' not in r, r)))   # (animation bundles first: AnimationClip)
    data = zlib.compress(json.dumps({'version': VERSION, 'scripts': scripts, 'classes': classes}).encode(), 9)
    with open(out_path + '.part', 'wb') as f:
        f.write(data)
    os.replace(out_path + '.part', out_path)
    return scripts


def _node_paths(nodes):
    """The field paths of a flat tree as _leaf_values writes them (a/b/c; nothing below an array)."""
    out, stack = set(), []
    for lvl, t, name, *_ in nodes:
        del stack[lvl:]
        stack.append(name)
        if lvl == 0 or 'Array' in stack[1:-1] or name == 'Array':
            continue
        out.add('/'.join(stack[1:]))
    return out


def relayout(pack_path, bundle_path, include_keys=()):
    """The pack's scripts and classes in the layouts of the bundle (see the module notes). Returns the changed entries."""
    with open(pack_path, 'rb') as f:
        raw = f.read()
    d = json.loads(zlib.decompress(raw) if raw[:1] == b'x' else raw)
    identities = dict.fromkeys(include_keys)
    ours = _our_layouts(bundle_path, identities)
    missing = sorted((set(d['scripts']) | set(include_keys)) - ours.keys())
    if missing:
        raise ScriptPackError(f'{bundle_path}: no layout for ' + ', '.join(missing))
    changed = []
    for key in sorted(set(include_keys) - d['scripts'].keys()):
        nodes, hashes, vals = ours[key][0]
        if not vals:
            raise ScriptPackError(f'{key}: the layouts bundle\'s object does not read')
        defaults = collections.defaultdict(collections.Counter)
        _leaf_values(vals[0], '', defaults)
        d['scripts'][key] = {
            'nodes': nodes, 'hashes': hashes,
            'defaults': {path: json.loads(count.most_common(1)[0][0]) for path, count in defaults.items()},
        }
        changed.append(f'{key}: added migration destination layout')
    for key, e in sorted(d['scripts'].items()):
        if key in identities and e.get('mono_script') != identities[key]:
            e['mono_script'] = identities[key]
            changed.append(f'{key}: updated destination MonoScript identity')
        nodes, hashes, vals = ours[key][0]
        if nodes == e['nodes'] and hashes == e['hashes']:
            continue
        if not vals:
            raise ScriptPackError(f'{key}: the layouts bundle\'s object does not read')
        acc = collections.defaultdict(collections.Counter)
        _leaf_values(vals[0], '', acc)
        fresh = {p: json.loads(c.most_common(1)[0][0]) for p, c in acc.items()}
        have, had = _node_paths(nodes), _node_paths(e['nodes'])
        kept = {p: v for p, v in e['defaults'].items() if p in have}
        added = {p: v for p, v in fresh.items() if p not in had and p not in e['defaults']}     # (fields new in this layout)
        dropped = sorted(set(e['defaults']) - set(kept))
        e['nodes'], e['hashes'], e['defaults'] = nodes, hashes, {**kept, **added}
        changed.append(f'{key}: defaults +{len(added)} ({", ".join(f"{p}={v}" for p, v in sorted(added.items())) or "-"}), '
                       f'-{len(dropped)} ({", ".join(dropped) or "-"})')
    want = {int(k) for k in d.get('classes', {})}
    cls = _class_layouts(bundle_path, want)
    gone = sorted(want - set(cls))
    if gone:
        raise ScriptPackError(f'{bundle_path}: no layout for class ' + ', '.join(map(str, gone)))
    for cid, v in sorted(cls.items()):
        if d['classes'][str(cid)] != v:
            d['classes'][str(cid)] = v
            changed.append(f'class {cid}: {len(v["nodes"])} nodes')
    if changed:
        with open(pack_path + '.part', 'wb') as f:
            f.write(zlib.compress(json.dumps(d, separators=(',', ':')).encode('utf-8'), 9))
        os.replace(pack_path + '.part', pack_path)
    return changed


# ---------------------------------------------------------------- apply (converter step)

class ScriptPack:
    def __init__(self, path):
        with open(path, 'rb') as f:
            d = json.loads(zlib.decompress(f.read()))
        if d.get('version') != VERSION:
            raise ScriptPackError(f'{path}: version {d.get("version")}, this converter reads {VERSION}')
        self.scripts = d['scripts']

    def get(self, key):
        return self.scripts.get(key)


def _zero(node):
    t = node.m_Type
    if node.m_Children and node.m_Children[0].m_Type == 'Array':
        return [] if node.m_Children[0].m_Children[1].m_Type != 'char' else ''
    if t == 'string':
        return ''
    if t in ('float', 'double'):
        return 0.0
    if t == 'bool':
        return False
    if not node.m_Children:
        return 0
    return {c.m_Name: _zero(c) for c in node.m_Children}


def _coerce(value, node):
    t = node.m_Type
    if t in ('float', 'double'):
        return float(value)
    if t == 'bool':
        return bool(value)
    if not node.m_Children and isinstance(value, (int, float, bool)):
        return int(value)
    return value


def _rebuild(old, node, defaults, path, renames):
    """old value (read with the Switch tree, may be None) -> a value for `node` (our tree)."""
    if node.m_Type == 'string' or not node.m_Children:
        if old is None:
            return defaults.get(path, _zero(node))
        return _coerce(old, node)
    arr = node.m_Children[0] if node.m_Children[0].m_Type == 'Array' else None
    if arr is not None:
        if old is None:
            return defaults.get(path, []) if defaults.get(path) == [] else _zero(node)
        elem = arr.m_Children[1]
        if elem.m_Type == 'char':
            return old
        return [_rebuild(x, elem, {}, '', {}) if isinstance(x, dict) or not elem.m_Children else
                (tuple(x) if isinstance(x, (list, tuple)) else x) for x in old]
    if node.m_Type == 'pair':
        return old if old is not None else (_zero(node.m_Children[0]), _zero(node.m_Children[1]))
    out = {}
    src = old if isinstance(old, dict) else {}
    back = {new: o for o, new in renames.items()}
    for c in node.m_Children:
        p = f'{path}/{c.m_Name}' if path else c.m_Name
        if c.m_Name in src:
            v = src[c.m_Name]
        elif c.m_Name in back and back[c.m_Name] in src:
            v = src[back[c.m_Name]]
        else:
            v = None
        out[c.m_Name] = _rebuild(v, c, defaults, p, {})
    return out


def _renames_for(cls, old_tree_fields):
    r = dict(RENAMES.get(cls, {}))
    if any(f in old_tree_fields for f in TMP_TEXT_FIELDS):        # TMP_Text and its subclasses (Dpr.UI.UIText ...)
        r.update(RENAMES['*TMP_Text'])
    return r


def monoscripts(sf):
    """{(serialized file name, path ID): (script key, class name)} of the MonoScripts in one file."""
    out = {}
    for o in sf.objects.values():
        if o.type.name == 'MonoScript':
            m = o.read_typetree(check_read=False)
            out[(sf.name, o.path_id)] = (script_key(m['m_AssemblyName'], m['m_Namespace'], m['m_ClassName']),
                                         m['m_ClassName'])
    return out


def _bundle_monoscripts(path):
    import UnityPy
    out = {}
    try:
        env = UnityPy.load(path)
    except Exception:
        return out
    for f in env.files.values():
        for sf in [g for g in getattr(f, 'files', {}).values() if isinstance(g, SerializedFile)]:
            out.update(monoscripts(sf))
    return out


def index_tree(paths, workers=8):
    """{(file name, path ID): (key, class)} of every MonoScript in the given Switch bundles (for scripts that a bundle
    references in another bundle)."""
    out = {}
    with Pool(workers) as pool:
        for d in pool.imap_unordered(_bundle_monoscripts, paths, chunksize=16):
            out.update(d)
    return out


def apply(sf, pack, stats=None, script_index=None):
    """Rebuild, in our layout, the MonoBehaviours of a UnityPy SerializedFile (format 21) whose script the pack lists.
    script_index: {(file name, path ID): (key, class)} of MonoScripts in OTHER files - the other files of the bundle (a
    scene's level file uses its .sharedAssets' scripts) and, given by the caller, other bundles. -> objects rebuilt."""
    index = dict(script_index or {})
    index.update(monoscripts(sf))
    n = 0
    for st in sf.types:
        if st.class_id != 114 or st.script_type_index < 0 or st.node is None:
            continue
        si = sf.script_types[st.script_type_index]
        fi = si.local_serialized_file_index
        owner = sf.name if fi == 0 else sf.externals[fi - 1].path.rsplit('/', 1)[-1]
        key, cls = index.get((owner, si.local_identifier_in_file), (None, None))
        entry = pack.get(key) if key else None
        if entry is None:
            continue
        objs = [o for o in sf.objects.values() if o.serialized_type is st]
        old_fields = {c.m_Name for c in st.node.m_Children}
        renames = _renames_for(cls, old_fields)
        olds = [(o, o.read_typetree(check_read=False)) for o in objs]          # before the tree changes
        new_tree = tree_of(entry['nodes'])
        st.node = new_tree
        h = bytes.fromhex(entry['hashes'])
        st.script_id, st.old_type_hash = h[:16], h[16:32]
        st.type_dependencies = ()
        cfg = TypeTreeConfig(True, sf, False)
        endian = sf.header.endian                  # UnityPy's writer is big-endian unless told otherwise
        for o, old in olds:
            value = _rebuild(old, new_tree, entry['defaults'], '', renames)
            w = EndianBinaryWriter(endian=endian)
            write_value(value, new_tree, w, cfg)
            raw = w.bytes
            r = EndianBinaryReader(raw, endian)
            check = read_value(new_tree, r, TypeTreeConfig(True, None, False))
            if set(check) != set(value) or r.Position != len(raw):
                raise ScriptPackError(f'{key}: rebuilt object does not read back')
            o.set_raw_data(raw)
            n += 1
        if stats is not None:
            stats.setdefault('scripts_migrated', {})
            stats['scripts_migrated'][cls] = stats['scripts_migrated'].get(cls, 0) + len(objs)
    return n


def main(argv):
    if argv[:1] == ['make'] and len(argv) == 4:
        s = make(argv[1], argv[2], argv[3])
        print(f'{argv[3]}: {len(s)} scripts with a changed layout')
        for k in sorted(s):
            print('  ' + k)
        return 0
    if argv[:1] == ['add-classes'] and len(argv) == 3:
        c = add_classes(argv[1], argv[2])
        print(f'{argv[1]}: classes ' + ', '.join(f'{k} ({len(v["nodes"])} nodes)' for k, v in c.items()))
        return 0 if c else 1
    if argv[:1] == ['relayout'] and len(argv) >= 3:
        c = relayout(argv[1], argv[2], argv[3:])
        print(f'{argv[1]}: ' + (f'{len(c)} entries in the layouts of {argv[2]}' if c else 'already in those layouts'))
        for x in c:
            print('  ' + x)
        return 0
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
