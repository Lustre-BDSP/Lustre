#!/usr/bin/env python3
"""Stage template_copies (dump layers only): tell apart the exports of bundles a mod made from another bundle as a template.

A mod can make a new bundle by copying a shipped one and replacing its content while the copy keeps the template's internal
bundle name and container paths (Luminescent 2.2F: persons/field/fc_rowan from fc2028_00, arenas g070-g075 from g078, 30 Pokedex
pictures from pm0395, contest cw546 from cw545...). AssetRipper exports every such bundle's assets under the same paths and
suffixes the later ones (fc2028_00.prefab, fc2028_00_0.prefab, ...) in ITS load order, which is not the file-name order (the
fc2028_00 file got the _0 set, fc_rowan the plain one). So which exported set belongs to which bundle is decided here by
CONTENT, against the Switch bundle itself:
  - textures (.png / .asset Texture2D): 32x32 thumbnails, mean absolute difference;
  - meshes (.asset with m_VertexCount): vertex count;
  - prefabs / ScriptableObjects (YAML): the vertex counts of the meshes the file references (one level of GUID references), plus
    the numeric literals of the file against the typetree numbers of the bundle's MonoBehaviours / Transforms.
Each group (template + its copies) gets a one-to-one assignment of candidate suffixes (best total score; a bundle whose best
candidate is not clearly better than the second is an error, nothing is guessed).

Output: <work>/build/template_copies.json  {bundle key: {container key (lower): project path}} for EVERY member of a group,
the template included (its map row may point at a copy's content). winbuild_plan.py uses it instead of the map row.

  python -I setup/stages/template_copies.py
"""
import collections
import glob
import itertools
import json
import math
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from winbuild_survey import CONTAINERS, load_manifest, load_map  # noqa: E402

OUT = paths.work("build", "template_copies.json")
GUID_LINE = re.compile(r"^guid: ([0-9a-f]{32})", re.M)
REF_GUID = re.compile(r"guid: ([0-9a-f]{32})")
NUM = re.compile(r"(?<![\w.])-?\d+\.\d+(?:[eE][-+]?\d+)?")
SEARCH_BUDGET = 3628800   # most assignments one exhaustive search may try (10!); larger searches are reported, not run


def groups_of(files, recs):
    """internal bundle name -> member keys, for names that a mod's template copy shares: members are the bundle files the
    manifest reaches (record name = key without its project, record project = the key's project); a group counts when at
    least one member's record name differs from the internal name (language variant sets never do)"""
    by = collections.defaultdict(list)
    for k, v in files.items():
        proj, rec = k.split("/", 1)
        r = recs.get(rec)
        if v.get("assetBundleName") and r and r["project"] == proj:
            by[v["assetBundleName"]].append(k)
    return {name: sorted(keys) for name, keys in by.items()
            if len(keys) > 1 and any(k.split("/", 1)[1] not in (name, ) and not is_variant_of(k.split("/", 1)[1], name)
                                     for k in keys)}


def is_variant_of(rec, name):
    """rec is a language variant of bundle name (gmsgraphictext.en of gmsgraphictext)"""
    return "." in rec.rsplit("/", 1)[-1] and rec.rsplit(".", 1)[0] == name


def content_signature(path, container=()):
    """the bundle's objects' raw data (AssetBundle object aside), as a sorted hash list, plus the content each container key
    reaches: equal = interchangeable exports"""
    import hashlib
    import UnityPy
    env = UnityPy.load(path)
    # path IDs are local to each serialized file: every object's hash stays in the multiset, and a container key (file ID 0 =
    # the AssetBundle object's own file) reaches the object of that ID in that file
    hashes, by_file_id, owners = [], {}, []
    for o in env.objects:
        if o.type.name == "AssetBundle":
            owners.append(o.assets_file)
            continue
        h = hashlib.md5(o.get_raw_data()).hexdigest()
        hashes.append(h)
        by_file_id[(id(o.assets_file), o.path_id)] = h
    own = id(owners[0]) if len(owners) == 1 else None
    reached = tuple(sorted((ck.lower(), cls, by_file_id.get((own, pid)) if fid == 0 else "external %s %s" % (fid, pid))
                           for ck, cls, fid, pid in container))
    return tuple(sorted(hashes)), reached


class GuidIndex:
    def __init__(self):
        self.map = None

    def path(self, guid):
        if self.map is None:
            self.map = {}
            for dp, dn, fn in os.walk(paths.ASSETS):
                dn[:] = [d for d in dn if d not in ("StreamingAssets", "Scripts")]
                for f in fn:
                    if f.endswith(".meta"):
                        try:
                            with open(os.path.join(dp, f), encoding="utf-8", errors="replace") as h:
                                m = GUID_LINE.search(h.read(400))
                        except OSError:
                            continue
                        if m:
                            self.map[m.group(1)] = os.path.join(dp, f[:-5])
        return self.map.get(guid)


def vertex_count(path):
    try:
        with open(path, "rb") as h:
            m = re.search(rb"m_VertexCount: (\d+)", h.read())
        return int(m.group(1)) if m else None
    except OSError:
        return None


def thumb_of_image(img):
    import numpy as np
    return np.asarray(img.convert("RGBA").resize((32, 32)), dtype=np.float32)


YAML_TEX = re.compile(r"^  (m_Width|m_Height|m_TextureFormat|image data|_typelessdata): ?(.*)$", re.M)


def yaml_texture_image(path):
    """the first mip of a Texture2D saved as text (Unity 7 re-saves the binary 2019.4 .asset textures of the Lumi layers as
    YAML on import), decoded by UnityPy's converter; None when the file is no such texture or keeps its data in a .resS"""
    with open(path, "rb") as f:
        if f.read(5) != b"%YAML":
            return None
        text = (b"%YAML" + f.read()).decode("utf-8", "replace")
    if "\nTexture2D:" not in text:
        return None
    v = dict(YAML_TEX.findall(text))
    if not v.get("_typelessdata"):
        return None
    from UnityPy.export import Texture2DConverter
    data = bytes.fromhex(v["_typelessdata"].strip())
    return Texture2DConverter.parse_image_data(data, int(v["m_Width"]), int(v["m_Height"]), int(v["m_TextureFormat"]),
                                               (2019, 4, 27, 1), 13)   # (13 = BuildTarget.Switch: layout only, the data is plain)


def project_thumb(path):
    from PIL import Image
    try:
        if path.lower().endswith((".png", ".tga", ".jpg")):
            return thumb_of_image(Image.open(path))
        img = yaml_texture_image(path)
        if img is not None:
            return thumb_of_image(img)
        img = binary_texture_image(path)
        if img is not None:
            return thumb_of_image(img)
        import UnityPy
        env = UnityPy.load(path)
        for o in env.objects:
            if o.type.name == "Texture2D":
                return thumb_of_image(o.read(check_read=False).image)
    except Exception:
        return None
    return None


def binary_texture_image(path):
    """Unity 7's format-29 native Texture2D: use the setup's template reader for its type tree, then decode plain texels.

    UnityPy still decodes the texture format; only its unsupported serialized-file/type-tree reader is bypassed. YAML,
    older serialized files and streamed textures without inline data keep the existing paths.
    """
    import struct
    with open(path, "rb") as f:
        header = f.read(48)
        if len(header) < 48 or struct.unpack_from(">I", header, 8)[0] != 29:
            return None
        blob = header + f.read()
    from unity_serialized import Template
    texture = Template(blob)
    if texture.root.type != "Texture2D" or not texture.values.get("image data"):
        return None
    v = texture.values
    from UnityPy.export import Texture2DConverter
    from UnityPy.enums import BuildTarget
    return Texture2DConverter.parse_image_data(v["image data"], v["m_Width"], v["m_Height"], v["m_TextureFormat"],
                                               (7000, 0, 0, 0), BuildTarget.StandaloneLinux64)


def yaml_numbers(text):
    return collections.Counter(round(float(x), 3) for x in NUM.findall(text))


def flatten_numbers(node, out):
    if isinstance(node, dict):
        for v in node.values():
            flatten_numbers(v, out)
    elif isinstance(node, (list, tuple)):
        if len(node) > 4096:
            return
        for v in node:
            flatten_numbers(v, out)
    elif isinstance(node, float):
        out[round(node, 3)] += 1


class SwitchBundle:
    """the Switch bundle's objects, read once"""

    def __init__(self, path):
        import UnityPy
        self.env = UnityPy.load(path)
        self.by_id = {o.path_id: o for o in self.env.objects}
        self._verts = self._nums = self._thumbs = None

    def thumbs(self):
        if self._thumbs is None:
            self._thumbs = []
            for o in self.env.objects:
                if o.type.name == "Texture2D":
                    try:
                        self._thumbs.append(thumb_of_image(o.read(check_read=False).image))
                    except Exception:
                        pass
        return self._thumbs

    def thumb(self, path_id):
        o = self.by_id.get(path_id)
        if o is None:
            return None
        d = o.read(check_read=False)
        if o.type.name == "Sprite":
            d = d.m_RD.texture.read()
        try:
            return thumb_of_image(d.image)
        except Exception:
            return None

    def verts(self):
        if self._verts is None:
            self._verts = collections.Counter()
            for o in self.env.objects:
                if o.type.name == "Mesh":
                    vd = o.read(check_read=False).m_VertexData
                    self._verts[vd.m_VertexCount] += 1
        return self._verts

    def nums(self):
        if self._nums is None:
            self._nums = collections.Counter()
            for o in self.env.objects:
                if o.type.name in ("MonoBehaviour", "Transform", "Material"):
                    try:
                        flatten_numbers(o.read_typetree(check_read=False), self._nums)
                    except Exception:
                        pass
        return self._nums

    def mesh_verts_of(self, path_id):
        o = self.by_id.get(path_id)
        return o.read(check_read=False).m_VertexData.m_VertexCount if o is not None and o.type.name == "Mesh" else None


def overlap(a, b):
    """multiset similarity 0..1"""
    if not a and not b:
        return 1.0
    inter = sum((a & b).values())
    return inter / max(sum(a.values()), sum(b.values()))


def score(sb, cls, path_id, cand, guids):
    """similarity 0..1 of Switch object (cls, path_id) in sb with project file cand; None = no signal"""
    ext = cand.lower().rsplit(".", 1)[-1]
    if cls in ("Texture2D", "Sprite"):
        a, b = sb.thumb(path_id), project_thumb(cand)
        if a is None or b is None or a.shape != b.shape:
            return None
        return max(0.0, 1.0 - float(abs(a - b).mean()) / 64.0)
    if cls == "Mesh":
        v = vertex_count(cand)
        want = sb.mesh_verts_of(path_id)
        return None if v is None or want is None else (1.0 if v == want else 0.0)
    if ext in ("prefab", "asset", "mat", "anim", "controller", "unity"):
        try:
            text = open(cand, encoding="utf-8", errors="replace").read()
        except OSError:
            return None
        parts = []
        refs = collections.Counter()
        for g in set(REF_GUID.findall(text)):
            p = guids.path(g)
            if p and p.endswith(".asset"):
                v = vertex_count(p)
                if v is not None:
                    refs[v] += 1
        if refs or sb.verts():
            parts.append(overlap(refs, sb.verts()))
        n = yaml_numbers(text)
        if n:
            parts.append(overlap(n, sb.nums()))
        # textures the file reaches through its materials (two levels of GUID references), each against its closest Switch
        # texture of this bundle: copies that share meshes and differ in materials / textures (the arenas) differ here
        tex = []
        for g in set(REF_GUID.findall(text)):
            p = guids.path(g)
            if not p or not p.endswith(".mat"):
                continue
            mt = open(p, encoding="utf-8", errors="replace").read()
            for g2 in set(REF_GUID.findall(mt)):
                p2 = guids.path(g2)
                if p2 and p2.lower().endswith((".png", ".tga", ".asset")) and vertex_count(p2) is None:
                    t = project_thumb(p2)
                    if t is not None:
                        tex.append(t)
        if tex and sb.thumbs():
            d = [min(float(abs(t - u).mean()) for u in sb.thumbs() if u.shape == t.shape) for t in tex]
            parts.append(max(0.0, 1.0 - (sum(d) / len(d)) / 16.0))
        return sum(parts) / len(parts) if parts else None
    return None


def candidates(pp):
    """pp and its AssetRipper collision siblings <stem>_<N><ext> (never a layered duplicate <stem>__<bundle><ext>)"""
    stem, ext = os.path.splitext(os.path.join(paths.PROJECT, pp))
    out = [pp]
    for f in glob.glob(glob.escape(stem) + "_*" + ext):
        tail = f[len(stem) + 1:-len(ext)] if ext else f[len(stem) + 1:]
        if tail.isdigit():
            out.append(os.path.relpath(f, paths.PROJECT).replace("\\", "/"))
    return out


def suffix_of(pp, base):
    s0, s1 = os.path.splitext(base)[0], os.path.splitext(pp)[0]
    return "" if s1 == s0 else s1[len(s0):]


def restore_sprite_meta(sb, pid_sprite, png):
    """a single-sprite .png's import settings <- the shipped Sprite (pivot, border, pixels per unit): AssetRipper's _N siblings
    never went through sprite_restore_shipped (it follows the bundle map), so they keep AssetRipper's re-centred pivot.
    -> True when the .meta changed"""
    o = sb.by_id.get(pid_sprite)
    if o is None or o.type.name != "Sprite":
        return False
    d = o.read(check_read=False)
    meta_p = png + ".meta"
    text = open(meta_p, encoding="utf-8", newline="").read()
    if not re.search(r"^  spriteMode: 1\r?$", text, re.M):
        return False
    b = d.m_Border
    new = re.sub(r"^  spritePivot: [^\r\n]*", "  spritePivot: {x: %s, y: %s}" % (fmt(d.m_Pivot.x), fmt(d.m_Pivot.y)), text,
                 count=1, flags=re.M)
    new = re.sub(r"^  spriteBorder: [^\r\n]*",
                 "  spriteBorder: {x: %s, y: %s, z: %s, w: %s}" % (fmt(b.x), fmt(b.y), fmt(b.z), fmt(b.w)),
                 new, count=1, flags=re.M)
    new = re.sub(r"^  spritePixelsToUnits: [^\r\n]*", "  spritePixelsToUnits: %s" % fmt(d.m_PixelsToUnits), new, count=1, flags=re.M)
    if new == text:
        return False
    with open(meta_p, "w", encoding="utf-8", newline="") as f:
        f.write(new)
    return True


def fmt(v):
    v = float(v)
    return str(int(v)) if v == int(v) else repr(v)


# ---- renamed objects: a container path with no export because AssetRipper named the file after the object -------------------
CLASS_EXT = {"GameObject": ".prefab", "MonoBehaviour": ".asset", "AnimationClip": ".anim", "Mesh": ".asset",
             "AnimatorController": ".controller", "Material": ".mat"}


def raw_numbers(raw):
    import math
    import struct
    out = collections.Counter()
    for i in range(0, len(raw) - 3, 4):
        v = struct.unpack_from("<f", raw, i)[0]
        if math.isfinite(v) and 1e-4 < abs(v) < 1e6 and v != int(v):
            out[round(v, 3)] += 1
    return out


def object_name(sb, pid):
    o = sb.by_id.get(pid)
    if o is None:
        return None
    try:
        return o.read(check_read=False).m_Name
    except Exception:
        return None


def object_score(sb, cls, pid, cand, guids):
    """similarity of one Switch object with one exported file (0..1, None = no signal)"""
    if cls == "GameObject":
        return score(sb, cls, pid, cand, guids)
    if cls == "Mesh":
        return score(sb, cls, pid, cand, guids)
    o = sb.by_id.get(pid)
    if o is None:
        return None
    try:
        text = open(cand, encoding="utf-8", errors="replace").read()
    except OSError:
        return None
    if cls == "AnimationClip":
        # the clip length: the exported YAML holds decompressed curves, the Switch clip compressed / streamed ones, so their
        # numbers barely overlap - the length does not change (Luminescent's pm0087_12 land clips all export as "waitA01")
        try:
            t = o.read_typetree(check_read=False)
            want = float(t["m_MuscleClip"]["m_StopTime"])
        except Exception:
            return None
        m = re.search(r"^\s*m_StopTime: (\S+)", text, re.M)
        if not m:
            return None
        return 1.0 if abs(float(m.group(1)) - want) < 1e-3 else 0.0
    if cls == "MonoBehaviour":
        # a script object (no type tree on the Switch side): the YAML's integer fields against the raw object's aligned int32s
        y = collections.Counter(int(x) for x in re.findall(r":\s(-?\d+)\s*$", text, re.M))
        raw = o.get_raw_data()
        import struct
        r = collections.Counter(struct.unpack_from("<i", raw, i)[0] for i in range(0, len(raw) - 3, 4))
        if not y:
            return None
        return sum((y & r).values()) / max(sum(y.values()), sum(r.values()))
    nums = collections.Counter()
    try:
        flatten_numbers(o.read_typetree(check_read=False), nums)
    except Exception:
        nums = raw_numbers(o.get_raw_data())
    y = yaml_numbers(text)
    if not y and not nums:
        return None
    return overlap(y, nums)


def clip_features(sb, pid):
    """(length, streamed key count, value multiset) of a Switch AnimationClip: streamed keys hold (index, 4 cubic coefficients),
    the last coefficient being the value at the key; dense frames and constants hold values directly"""
    import struct
    t = sb.by_id[pid].read_typetree(check_read=False)
    c = t["m_MuscleClip"]["m_Clip"]["data"]
    d = c["m_StreamedClip"]["data"]
    raw = struct.pack("<%dI" % len(d), *d)
    vals = collections.Counter()
    i = keys = 0
    while i + 8 <= len(raw):
        _tm, n = struct.unpack_from("<fI", raw, i)
        for k in range(n):
            vals[round(struct.unpack_from("<f", raw, i + 8 + k * 20 + 16)[0], 3)] += 1
        i += 8 + n * 20
        keys += n
    for v in list(c["m_DenseClip"]["m_SampleArray"]) + list(c["m_ConstantClip"]["data"]):
        vals[round(v, 3)] += 1
    return float(t["m_MuscleClip"]["m_StopTime"]), keys, vals


def yaml_clip_features(path):
    text = open(path, encoding="utf-8", errors="replace").read()
    m = re.search(r"^\s*m_StopTime: (\S+)", text, re.M)
    vals = collections.Counter(round(float(x), 3) for x in re.findall(r"^\s+value: (-?[\d.eE+-]+)\s*$", text, re.M))
    return (float(m.group(1)) if m else None), len(re.findall(r" time: ", text)), vals


def best_clip_assignment(sbget, players, cands):
    """clips sharing one exported name: the permutation whose lengths match, whose exported-key / Switch-key ratios agree (a
    clip's export has a near constant number of keys per streamed key) and whose key values overlap most -> (perm, margin)"""
    import math
    sw = [clip_features(sbget(k), pid) for k, _ck, _c, pid in players]
    ex = {c: yaml_clip_features(os.path.join(paths.PROJECT, c)) for c in cands}

    def objective(perm):
        tot, logs = 0.0, []
        for (L, keys, vals), c in zip(sw, perm):
            eL, etimes, evals = ex[c]
            tot += 1.0 if eL is not None and abs(eL - L) < 1e-3 else -1.0
            if keys and etimes:
                logs.append(math.log(etimes / keys))
            tot += 0.5 * overlap(vals, evals)
        if len(logs) > 1:
            mu = sum(logs) / len(logs)
            tot -= 5.0 * sum((x - mu) ** 2 for x in logs) / len(logs)
        return tot
    if math.perm(len(cands), len(players)) > SEARCH_BUDGET:
        return None, 0.0
    # two passes over the permutations (none kept in memory): the first best, then the best runner-up that really differs
    best, top = None, None
    for p in itertools.permutations(cands, len(players)):
        v = objective(p)
        if top is None or v > top:
            best, top = p, v
    raw = [sbget(k).by_id[pid].get_raw_data() for k, _ck, _c, pid in players]
    nxt = None
    for p in itertools.permutations(cands, len(players)):
        if p != best and any(p[i] != best[i] and raw[i] != raw[best.index(p[i])] if p[i] in best else True
                             for i in range(len(players)) if p[i] != best[i]):
            v = objective(p)
            if nxt is None or v > nxt:
                nxt = v
    return best, (float("inf") if nxt is None else top - nxt)


def resolve_renamed(files, recs, bmap, guids, report, errors):
    """bundle key -> {container key (lower): project path} overrides for container paths the map left without a file"""
    key_of = {name: recs[name]["project"] + "/" + name for name in recs}
    owner = {}  # project path (lower) -> (bundle key, container key lower)
    for name, row in bmap.items():
        for dev, pp in row["pairs"]:
            if pp and name in key_of:
                owner[pp.lower()] = (key_of[name], dev.lower())
    clusters = collections.defaultdict(list)  # (dir, object name, ext) -> [(bundle key, container key, cls, pid)]
    sbs = {}

    def bundle(key):
        if key not in sbs:
            sbs[key] = SwitchBundle(os.path.join(paths.AA, key))
        return sbs[key]
    for name, row in sorted(bmap.items()):
        key = key_of.get(name)
        if key is None or key not in files:
            continue
        missing = {dev.lower() for dev, pp in row["pairs"] if not pp}
        if not missing:
            continue
        for ck, cls, _fid, pid in files[key].get("container") or []:
            if ck.lower() not in missing or cls not in CLASS_EXT:
                continue
            on = object_name(bundle(key), pid)
            if not on:
                continue
            d = os.path.dirname(ck)
            clusters[d.lower(), on.lower(), CLASS_EXT[cls]].append((key, ck.lower(), cls, pid))
    out = collections.defaultdict(dict)
    for (d, on, ext), objs in sorted(clusters.items()):
        folder = os.path.join(paths.PROJECT, *d.split("/"))
        real = None
        parent = paths.PROJECT
        for part in d.split("/"):  # the folder's on-disk case
            hit = [x for x in os.listdir(parent) if x.lower() == part] if os.path.isdir(parent) else []
            if not hit:
                parent = None
                break
            parent = os.path.join(parent, hit[0])
        real = parent
        if not real:
            errors.append("renamed: no folder %s for %s" % (d, objs[0][:2]))
            continue
        cands = sorted(os.path.relpath(os.path.join(real, f), paths.PROJECT).replace("\\", "/")
                       for f in os.listdir(real) if f.lower().endswith(ext) and
                       re.fullmatch(re.escape(on) + r"(_\d+)?", os.path.splitext(f)[0].lower()))
        if not cands:
            errors.append("renamed: no export named %s%s in %s (%s)" % (on, ext, d, ", ".join(o[0] for o in objs)))
            continue
        # objects in play: the missing ones + whoever the map gave a candidate to
        players = list(objs)
        for c in cands:
            ow = owner.get(c.lower())
            if ow:
                okey, ock = ow
                for ck, cls, _f, pid in files[okey].get("container") or []:
                    if ck.lower() == ock and (okey, ock, cls, pid) not in players:
                        players.append((okey, ock, cls, pid))
        if len(players) > len(cands):
            errors.append("renamed: %d objects but %d exports for %s/%s%s" % (len(players), len(cands), d, on, ext))
            continue
        if all(p[2] == "AnimationClip" for p in players) and len(players) > 1:
            best, margin = best_clip_assignment(bundle, players, cands)
            if best is None:
                errors.append("renamed: clips %s/%s%s: %d clips over %d exports, too many to search"
                              % (d, on, ext, len(players), len(cands)))
                continue
            for i, (key, ck, cls, pid) in enumerate(players):
                report.append("renamed %s %s -> %s  (clip set of %d, margin %.3f)" % (key, ck, best[i], len(players), margin))
                out[key][ck] = best[i]
            if margin < 0.05:
                errors.append("renamed: clips %s/%s%s not clearly told apart (margin %.3f)" % (d, on, ext, margin))
            continue
        if math.perm(len(cands), len(players)) > SEARCH_BUDGET:
            errors.append("renamed: %d objects over %d exports for %s/%s%s, too many to search"
                          % (len(players), len(cands), d, on, ext))
            continue
        sc = {}
        for i, (key, ck, cls, pid) in enumerate(players):
            for c in cands:
                v = object_score(bundle(key), cls, pid, os.path.join(paths.PROJECT, c), guids)
                sc[i, c] = v if v is not None else 0.0
        raw = [bundle(k).by_id[pid].get_raw_data() for k, _ck, _c, pid in players]
        best = max(itertools.permutations(cands, len(players)), key=lambda p: sum(sc[i, c] for i, c in enumerate(p)))
        for i, (key, ck, cls, pid) in enumerate(players):
            got = sc[i, best[i]]
            others = [sc[i, best[j]] for j in range(len(players)) if j != i and raw[j] != raw[i]]
            others += [sc[i, c] for c in cands if c not in best]
            nxt = max(others) if others else 0.0
            report.append("renamed %s %s -> %s  score %.3f (next %.3f)" % (key, ck, best[i], got, nxt))
            if got < nxt + 0.02 and not (got >= 0.999 and nxt >= 0.999 and len(set(raw)) == 1):
                errors.append("renamed: %s %s is not clearly %s (%.3f vs %.3f)" % (key, ck, best[i], got, nxt))
            out[key][ck] = best[i]
    return out


def main():
    if not paths.CFG.get("dump_layers"):
        print("no dump layers: nothing to do")
        json.dump({}, open(OUT, "w"))
        return
    files = json.load(open(CONTAINERS, encoding="utf-8"))
    recs, _variants = load_manifest()
    bmap = load_map()
    guids = GuidIndex()
    result, errors, report = {}, [], []
    for name, keys in sorted(groups_of(files, recs).items()):
        row = bmap.get(name)
        if row is None:
            errors.append("group %s: no map row" % name)
            continue
        base_of = {}  # container key (lower) -> mapped project path (the "plain" export)
        for dev, pp in row["pairs"]:
            if pp:
                base_of[dev.lower()] = pp
        # the suffix families present on disk, across all keys of the template
        fam = None
        for k, pp in base_of.items():
            sfx = {suffix_of(c, pp) for c in candidates(pp)}
            fam = sfx if fam is None else fam & sfx
        fam = sorted(fam or [""], key=lambda s: (len(s), s))
        if len(fam) < len(keys):
            errors.append("group %s: %d bundles but only %d exported sets (%s)" % (name, len(keys), len(fam), fam))
            continue
        sig = {key: content_signature(os.path.join(paths.AA, key), files[key].get("container") or []) for key in keys}
        if len(set(sig.values())) == 1:
            # every member holds the same objects (Luminescent's Pokedex placeholders from pm0395, contest cw546 = cw545):
            # any one-to-one assignment builds the right content
            assign = dict(zip(keys, fam))
            for key in keys:
                report.append("%s -> %r  (identical content in the whole group)" % (key, assign[key]))
                result[key] = {ck.lower(): os.path.splitext(base_of[ck.lower()])[0] + assign[key] + os.path.splitext(base_of[ck.lower()])[1]
                               for ck, _c, _f, _p in files[key].get("container") or [] if base_of.get(ck.lower())}
            continue
        # score matrix: bundle x suffix
        mat = {}
        for key in keys:
            sb = SwitchBundle(os.path.join(paths.AA, key))
            for sfx in fam:
                tot, n = 0.0, 0
                for ck, cls, _fid, pid in files[key].get("container") or []:
                    pp = base_of.get(ck.lower())
                    if not pp:
                        continue
                    st, ext = os.path.splitext(pp)
                    s = score(sb, cls, pid, os.path.join(paths.PROJECT, st + sfx + ext), guids)
                    if s is not None:
                        tot += s
                        n += 1
                mat[key, sfx] = tot / n if n else None
        if any(v is None for v in mat.values()):
            errors.append("group %s: no content signal for %s" % (name, sorted({k for (k, s), v in mat.items() if v is None})))
            continue
        # one-to-one assignment: exhaustive for small groups, greedy by margin otherwise
        if len(keys) <= 7 and math.perm(len(fam), len(keys)) <= SEARCH_BUDGET:
            best = max(itertools.permutations(fam, len(keys)), key=lambda p: sum(mat[k, s] for k, s in zip(keys, p)))
            assign = dict(zip(keys, best))
        else:
            assign, used = {}, set()
            for key in sorted(keys, key=lambda k: -max(mat[k, s] for s in fam)):
                s = max((s for s in fam if s not in used), key=lambda s: mat[key, s])
                assign[key] = s
                used.add(s)
        for key in keys:
            # competitors = the sets given to bundles with OTHER content (an identical twin's set is as right as this one)
            twins = {assign[k] for k in keys if sig[k] == sig[key]}
            ranked = sorted([mat[key, assign[key]]] + [mat[key, s] for s in fam if s not in twins], reverse=True)
            got = mat[key, assign[key]]
            margin = got - (ranked[1] if len(ranked) > 1 else 0.0)
            report.append("%s -> %r  score %.3f  (next best %.3f)" % (key, assign[key], got, ranked[1] if len(ranked) > 1 else 0))
            # a perfect score is no clearer than any other when a set given to other content scores as well (identical
            # thumbnails, different pivots): the margin applies to it too
            if got < ranked[0] - 1e-9 or (margin < 0.02 and (got < 0.999 or len(ranked) > 1)):
                errors.append("group %s: %s is not clearly %r (score %.3f, best %.3f, next %.3f)"
                              % (name, key, assign[key], got, ranked[0], ranked[1] if len(ranked) > 1 else 0))
            pairs = {}
            for ck, _c, _f, _p in files[key].get("container") or []:
                pp = base_of.get(ck.lower())
                if pp:
                    st, ext = os.path.splitext(pp)
                    pairs[ck.lower()] = st + assign[key] + ext
            result[key] = pairs
    for key, over in resolve_renamed(files, recs, bmap, guids, report, errors).items():
        name = key.split("/", 1)[1]
        pairs = result.get(key) or {dev.lower(): pp for dev, pp in (bmap.get(name) or {"pairs": []})["pairs"] if pp}
        pairs.update(over)
        result[key] = pairs
    with open(paths.work("build", "template_copies_report.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(report + ["ERRORS %d" % len(errors)] + errors) + "\n")
    print("\n".join(report))
    if errors:   # before any sprite .meta changes: an unclear assignment touches nothing
        print("\n".join("ERROR " + e for e in errors))
        sys.exit("template copies: %d errors" % len(errors))
    metas = 0
    for key, pairs in sorted(result.items()):
        sb = None
        for ck, _cls, _fid, pid in files[key].get("container") or []:
            pp = pairs.get(ck.lower())
            if _cls == "Sprite" and pp and pp.lower().endswith(".png"):
                sb = sb or SwitchBundle(os.path.join(paths.AA, key))
                metas += restore_sprite_meta(sb, pid, os.path.join(paths.PROJECT, pp))
    print("template copies: %d sprite import settings set to the shipped pivot / border" % metas)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(result, f, indent=1, sort_keys=True)
    print("template copies: %d bundles in %d groups assigned -> %s" % (len(result), len(groups_of(files, recs)), OUT))


if __name__ == "__main__":
    main()
