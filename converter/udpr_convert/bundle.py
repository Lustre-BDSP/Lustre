"""One Switch asset bundle -> a bundle the Lustre player (Unity 7000.0.0a20, Universal Render Pipeline) loads.

Adapted from uDPRE's converter (github.com/u2-bot/uDPRE, converter/udpre/bundle.py + unityfiles.py at debfeb60; MIT License,
Copyright (c) 2026 u2-bot), which turned Switch bundles into Windows ones for a Unity 2019.4 player. What this player needs:
  - the target platform of every serialized file (38 Switch -> ours: 24 Linux, 19 Windows, 2 macOS); the file stays
    format 21 - the a20 player upgrades the 2019.4 objects on load through their type trees;
  - texture data (textures.py, uDPRE's: ASTC / ETC decoded to RGBA32, crunch unpacked, the rest copied);
  - Shader objects: our Unity 7000 build of each one, from the shader pack, keeping the Switch path ID (shaderpack.py);
  - MonoBehaviours of scripts whose layout changed since 2019.4 (TextMeshPro, uGUI, a few of ours): rebuilt in our layout
    from the script pack (scripts.py);
  - the Universal Render Pipeline's data rules of setup/stages/shaders.py (fix_material, fix_renderer);
  - a new .resS per serialized file holding the converted texture data and the untouched mesh streams.
Every other object keeps its bytes; bundle names and CAB names stay the Switch ones, so references between converted
bundles need no change. Converted and unconverted bundles of one reference chain must not be mixed (path IDs differ).
"""
import os

import UnityPy
from UnityPy.enums import BuildTarget
from UnityPy.files.SerializedFile import SerializedFile
from UnityPy.streams import EndianBinaryWriter

from . import scripts, shaderpack, textures

SWITCH = 38
PLATFORMS = {'linux64': 24, 'win64': 19, 'macos': 2}
TEXTURE_TYPES = ('Texture2D', 'Cubemap')
STREAM_TYPES = ('Mesh',)
UNHANDLED_STREAM_TYPES = ('AudioClip', 'VideoClip', 'Texture2DArray', 'Texture3D', 'SparseTexture', 'CubemapArray')

# setup/stages/shaders.py, cascade_fallback: Delphis/Map/Standard has programs for no BlendUV1 keyword; a BlendUV1 material
# (_Cascade 4) without a cascade keyword got the _CASCADE_BLENDUV0 program on the built-in pipeline by closest match, URP's
# tie-break picks _CASCADE_MASK (black). Such materials get _CASCADE_BLENDUV0.
MAP_STANDARD = 'Delphis/Map/Standard'
CASCADE_KEYWORDS = {'_CASCADE_SINGLE', '_CASCADE_MULTI', '_CASCADE_BLENDUV0', '_CASCADE_EMISSION', '_CASCADE_MASK',
                    '_CASCADE_SINGLE_SPEC'}
CASCADE_BLENDUV1 = 4
CASCADE_FALLBACK = '_CASCADE_BLENDUV0'
# setup/stages/shaders.py, receive_shadows_bits: a renderer with Receive Shadows off gets bit 31 of its rendering-layer mask;
# the recovered shaders' screen-shadow lookups read lit for it (the built-in pipeline gave it the program without
# SHADOWS_SCREEN; URP sets the keyword for the whole pass).
RECEIVE_OFF_BIT = 0x80000000


class ConvertError(ValueError):
    pass


def _tolerant_assetbundle_header():
    """UnityPy refuses an AssetBundle object longer than its type tree; Unity reads the fields and ignores the rest
    (Luminescent's Dpr/field/camera/chapter111 carries 72 such bytes). Only that type is read leniently (uDPRE)."""
    from UnityPy.enums import ClassIDType
    from UnityPy.files.ObjectReader import ObjectReader
    orig = ObjectReader.parse_as_object
    if getattr(orig, '_udpr', False):
        return

    def parse_as_object(self, node=None, check_read=True):
        try:
            return orig(self, node, check_read)
        except ValueError:
            if check_read and self.type == ClassIDType.AssetBundle:
                return orig(self, node, False)
            raise
    parse_as_object._udpr = True
    ObjectReader.parse_as_object = parse_as_object


_tolerant_assetbundle_header()


class StreamFile:
    """A new .resS: chunks 16-byte aligned (as Unity writes them)."""

    def __init__(self):
        self.parts, self.size = [], 0

    def add(self, data):
        pad = (-self.size) % 16
        if pad:
            self.parts.append(b'\0' * pad)
            self.size += pad
        off = self.size
        self.parts.append(bytes(data))
        self.size += len(data)
        return off

    def bytes(self):
        return b''.join(self.parts)

    def __len__(self):
        return self.size


class StreamSource:
    """Reads stream ranges out of named sources and records every range used, so a conversion can prove it carried
    the whole .resS (uDPRE)."""

    def __init__(self, sources):
        self.sources = sources
        self.used = {}

    def read(self, sd):
        if not sd or not sd.get('size'):
            return b''
        name = sd['path'].rsplit('/', 1)[-1]
        if name not in self.sources:
            raise ConvertError(f'stream path {sd["path"]} names no known stream file ({sorted(self.sources)})')
        src = self.sources[name]
        off, size = sd['offset'], sd['size']
        if off + size > len(src):
            raise ConvertError(f'stream {name} range {off}+{size} beyond its {len(src)} bytes')
        self.used.setdefault(name, []).append((off, size))
        return bytes(src[off:off + size])

    def uncovered(self):
        out = {}
        for name, src in self.sources.items():
            ranges = sorted(self.used.get(name, []))
            covered, end = 0, 0
            for off, size in ranges:
                if off + size > end:
                    covered += off + size - max(off, end)
                    end = off + size
            gap = len(src) - covered
            if gap > 16 * (len(ranges) + 1):
                out[name] = gap
        return out


class Context:
    """What one conversion run shares: the target platform, the shader pack, and the names of the Switch shaders in the
    shader containers (CAB name -> {path ID: name}) so a material's shader can be recognised."""

    def __init__(self, platform='linux64', pack=None, shader_names=None, scripts=None, script_index=None):
        if platform not in PLATFORMS:
            raise ConvertError(f'platform {platform}: one of {sorted(PLATFORMS)}')
        self.platform = PLATFORMS[platform]
        self.pack = pack
        self.scripts = scripts
        self.script_index = script_index or {}     # MonoScripts of other bundles: {(CAB, path ID): (key, class)}
        self.shader_names = shader_names or {}

    @staticmethod
    def names_of(paths):
        """{CAB: {path ID: shader name}} of Switch shader containers (e.g. the top layer's Dpr/shaders)."""
        out = {}
        for p in paths:
            env = UnityPy.load(p)
            for name, sf in serialized_files(env):
                out[name] = {o.path_id: o.read_typetree(check_read=False)['m_ParsedForm']['m_Name']
                             for o in sf.objects.values() if o.type.name == 'Shader'}
        return out


def serialized_files(env):
    if isinstance(env.file, SerializedFile):
        return [(env.file.name, env.file)]
    return [(n, f) for n, f in env.file.files.items() if isinstance(f, SerializedFile)]


def read_tree(obj, stats):
    """-> (typetree, tail). Meshes Luminescent rebuilt end with up to 16 zero bytes their type tree does not describe; such
    an object is read without the length check when its bytes are the re-written tree + zeros; the tail is kept (uDPRE)."""
    try:
        return obj.read_typetree(), b''
    except ValueError:
        raw = obj.get_raw_data()
        tree = obj.read_typetree(check_read=False)
        body = obj.save_typetree(tree)
        obj.set_raw_data(raw)
        tail = raw[len(body):]
        if not raw.startswith(body) or len(tail) > 16 or any(tail):
            raise
        stats['zero_tails'] = stats.get('zero_tails', 0) + 1
        return tree, tail


def save_tree(obj, tree, tail):
    data = obj.save_typetree(tree)
    obj.set_raw_data(data + tail if tail else data)


def convert_texture(obj, streams, out_stream, stats):
    tree, tail = read_tree(obj, stats)
    sd = tree.get('m_StreamData') or {}
    data = streams.read(sd) if sd.get('size') else bytes(tree.get('image data', b'') or b'')
    images = tree.get('m_ImageCount', 1) or 1
    fmt, new, kind = textures.convert(tree['m_TextureFormat'], tree['m_Width'], tree['m_Height'], tree['m_MipCount'],
                                      images, data)
    stats[kind] = stats.get(kind, 0) + 1
    if kind == 'copy':
        if sd.get('size'):
            tree['m_StreamData'] = dict(sd, offset=out_stream.add(new), size=len(new))
            tree['m_PlatformBlob'] = []
            save_tree(obj, tree, tail)
        elif tree.get('m_PlatformBlob'):
            tree['m_PlatformBlob'] = []
            save_tree(obj, tree, tail)
        return
    tree['m_TextureFormat'] = fmt
    tree['m_CompleteImageSize'] = len(new) // images
    tree['m_PlatformBlob'] = []
    if sd.get('size'):
        tree['image data'] = b''
        tree['m_StreamData'] = dict(sd, offset=out_stream.add(new), size=len(new))
    else:
        tree['image data'] = new
    save_tree(obj, tree, tail)


def convert_stream_object(obj, streams, out_stream, stats):
    tree, tail = read_tree(obj, stats)
    sd = tree.get('m_StreamData') or {}
    if sd.get('size'):
        data = streams.read(sd)
        tree['m_StreamData'] = dict(sd, offset=out_stream.add(data), size=len(data))
        save_tree(obj, tree, tail)
        stats['streams'] = stats.get('streams', 0) + 1


def material_shader_name(sf, tree, ctx, local_names):
    sh = tree.get('m_Shader') or {}
    fid, pid = sh.get('m_FileID', 0), sh.get('m_PathID', 0)
    if not pid:
        return None
    if fid == 0:
        return local_names.get(pid)
    path = sf.externals[fid - 1].path
    cab = path.rsplit('/', 1)[-1]
    return ctx.shader_names.get(cab, {}).get(pid)


def fix_material(obj, sf, ctx, local_names, stats):
    """URP rule: Delphis/Map/Standard in cascade mode BlendUV1 without a cascade keyword -> + _CASCADE_BLENDUV0."""
    tree, tail = read_tree(obj, stats)
    if material_shader_name(sf, tree, ctx, local_names) != MAP_STANDARD:
        return
    floats = dict((k, v) for k, v in tree['m_SavedProperties']['m_Floats'])
    if int(floats.get('_Cascade', -1)) != CASCADE_BLENDUV1:
        return
    if 'm_ShaderKeywords' in tree:
        kws = tree['m_ShaderKeywords'].split()
        if CASCADE_KEYWORDS & set(kws):
            return
        tree['m_ShaderKeywords'] = ' '.join(kws + [CASCADE_FALLBACK])
    else:
        valid = tree.get('m_ValidKeywords')
        if valid is None:
            raise ConvertError(f'material {tree.get("m_Name")}: no keyword field this converter knows')
        if CASCADE_KEYWORDS & (set(valid) | set(tree.get('m_InvalidKeywords') or [])):
            return
        valid.append(CASCADE_FALLBACK)
    save_tree(obj, tree, tail)
    stats['blenduv1_materials'] = stats.get('blenduv1_materials', 0) + 1


def fix_renderer(obj, stats):
    """URP rule: Receive Shadows off -> bit 31 of the rendering-layer mask."""
    tree, tail = read_tree(obj, stats)
    if tree.get('m_ReceiveShadows', 1) != 0 or 'm_RenderingLayerMask' not in tree:
        return
    mask = tree['m_RenderingLayerMask']
    if mask & RECEIVE_OFF_BIT:
        return
    tree['m_RenderingLayerMask'] = mask | RECEIVE_OFF_BIT
    save_tree(obj, tree, tail)
    stats['receive_off_renderers'] = stats.get('receive_off_renderers', 0) + 1


def convert_serialized(sf, sources, own_res, container, ctx, stats, strict_streams=True, bundle_scripts=None):
    """Converts one SerializedFile in place. sources = {stream entry name: bytes}; own_res = the name of its .resS.
    -> {stream entry name: new bytes}."""
    if sf._m_target_platform != SWITCH:
        raise ConvertError(f'{container}: target platform {sf._m_target_platform}, expected Switch ({SWITCH})')
    sf._m_target_platform = ctx.platform
    sf.target_platform = BuildTarget(ctx.platform)
    shaders = [o for o in sf.objects.values() if o.type.name == 'Shader']
    local_names = {o.path_id: o.read_typetree(check_read=False)['m_ParsedForm']['m_Name'] for o in shaders}
    streams = StreamSource(sources)
    out = StreamFile()
    for obj in list(sf.objects.values()):
        t = obj.type.name
        if t in TEXTURE_TYPES:
            convert_texture(obj, streams, out, stats)
        elif t in STREAM_TYPES:
            convert_stream_object(obj, streams, out, stats)
        elif t == 'Material':
            fix_material(obj, sf, ctx, local_names, stats)
        elif t.endswith('Renderer') and t not in ('CanvasRenderer',):
            fix_renderer(obj, stats)
        elif t in UNHANDLED_STREAM_TYPES:
            raise ConvertError(f'{container}: {t} objects are not handled yet')
    if ctx.scripts is not None:
        index = dict(ctx.script_index)
        index.update(bundle_scripts or {})
        scripts.apply(sf, ctx.scripts, stats, index)
    if shaders:
        if ctx.pack is None:
            raise ConvertError(f'{container}: holds Shader objects and no shader pack was given')
        shaderpack.apply(sf, container, ctx.pack, stats)      # after everything that reads the old Shader tree
    gaps = streams.uncovered() if strict_streams else None
    if gaps:
        raise ConvertError(f'{container}: stream data no converted object accounts for: {gaps}')
    res = {}
    if own_res in sources or len(out):
        res[own_res] = out.bytes()
    return res


def convert_bundle(src, dst, container, ctx, strict_streams=True):
    """src: Switch bundle path; dst: output path; container: path under AssetAssistant ('Dpr/shaders').
    strict_streams=False for mod bundles (mod tools leave replaced texture data in the .resS with nothing pointing at it:
    58 of Luminescent's bundles); the unreferenced bytes are not carried over. -> stats."""
    env = UnityPy.load(src)
    bf = env.file
    entries = dict(bf.files)
    sfs = serialized_files(env)
    if not sfs:
        raise ConvertError(f'{container}: no serialized file in the bundle')
    raw = {n: f for n, f in entries.items() if not isinstance(f, SerializedFile)}
    for n in raw:
        if not n.endswith('.resS'):
            raise ConvertError(f'{container}: archive entry {n} is not a .resS (not handled yet)')
    sources = {n: f.bytes for n, f in raw.items()}
    stats, new_streams = {}, {}
    bundle_scripts = {}
    for _name, sf in sfs:
        bundle_scripts.update(scripts.monoscripts(sf))
    for name, sf in sfs:
        mine = {n: b for n, b in sources.items() if n == name + '.resS'}
        new_streams.update(convert_serialized(sf, mine, name + '.resS', container, ctx, stats, strict_streams,
                                              bundle_scripts))
    leftover = set(sources) - set(new_streams)
    if leftover:
        raise ConvertError(f'{container}: stream entries without their serialized file: {sorted(leftover)}')
    files = {}
    for n, f in entries.items():
        if isinstance(f, SerializedFile):
            files[n] = f
        else:
            w = EndianBinaryWriter()
            w.write_bytes(new_streams[n])
            w.flags = f.flags
            files[n] = w
    bf.files = files
    data = bf.save(packer='lz4')
    os.makedirs(os.path.dirname(dst) or '.', exist_ok=True)
    tmp = dst + '.part'
    with open(tmp, 'wb') as f:
        f.write(data)
    os.replace(tmp, dst)
    stats['bytes'] = len(data)
    return stats
