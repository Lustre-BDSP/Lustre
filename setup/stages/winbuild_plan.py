"""The Windows AssetBundle build PLAN. Read-only on every input; writes SetupWork/build/.

The plan is what Assets/Editor/BdspWinBuild/BdspWinBuild.cs builds, one AssetBundleBuild per row:
  - one row per SHIPPED manifest record (romfs .../AssetAssistant/Dpr.bin, dumped by setup/bin/DprManifestDump.exe)
    whose bundle file shipped (13,651 of 13,660 - the 9 others are debug / tool scenes that never shipped as files; the Windows
    Dpr.bin carries their shipped records unchanged, as the shipped one did);
  - bundle name / variant exactly as shipped (variant = the manifest's _assetBundleNamesWithVariant split at the last '.');
  - assetNames = the project files the proxy map (project/Assets/Editor/EditorAssetAssistant/bundle_map.tsv) gives for the
    bundle's shipped container paths; addressableNames = the SHIPPED container key of each (lower case, as the Switch bundle's
    m_Container had it), so AssetBundle.LoadAsset("assets/....png") keeps matching although AssetRipper renamed some files
    (.png -> .asset sprites, .mesh -> .asset, .fbx -> .prefab); a key that AssetRipper split into N files gives all N the same key
    (the shipped container had N entries with that key, one per sub-asset);
  - scene bundles: assetNames = the scene files, no addressable names (scenes register by path = SceneDatabase's _scenePath).
Bundles that are NOT in the shipped manifest (383 files + 18 sub-project manifest bundles) are unreachable through AssetManager
and are not built.

Outputs:
  SetupWork/build/bundle_plan.tsv   #bdsp-winbuild-plan<TAB>1<TAB><rows>  then
                                    project \t bundle \t variant \t isScene \t n \t (projectPath \t addressableName) x n
  SetupWork/build/bundle_plan_report.txt
  --subset a,b,c   additionally SetupWork/build/bundle_plan_subset.tsv = those bundles + their shipped dependency closure
                   (a small dependency-closed build to measure time / RAM / disk before the full one)
usage: python -I setup/stages/winbuild_plan.py [--subset name,name,...]
exit 0 = plan written with 0 errors (warnings listed in the report).
"""
import collections, json, os, re, sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402  (setup: dump / project / work folder from the setup config)
W = paths.work("build", "")
PROJ = paths.PROJECT
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from winbuild_survey import load_manifest, load_map, CONTAINERS  # noqa: E402

EXCLUDED_SEGMENTS = {"editor"}  # Unity never puts anything under an Editor folder into a build


LAYERED = bool(paths.CFG.get("dump_layers"))


def meta_guid(path):
    """the GUID in path's .meta, or None (no .meta, unreadable, no GUID line)"""
    try:
        m = re.search(r"(?m)^guid: ([0-9a-f]{32})", open(path + ".meta", encoding="utf-8").read())
    except OSError:
        return None
    return m.group(1) if m else None


def same_bytes(a, b):
    import filecmp
    return os.path.isfile(a) and os.path.isfile(b) and filecmp.cmp(a, b, shallow=False)


def duplicate_path(pp, bundle):
    stem, ext = os.path.splitext(pp)
    return "%s__%s%s" % (stem, re.sub(r"[^A-Za-z0-9]+", "_", bundle), ext)


def duplicate_for(pp, bundle):
    """a copy of project file pp (and its .meta, with a GUID derived from the copy's path) for bundle; -> the copy's path.
    Each file is written beside its place and moved there, so an interrupted run never leaves a partial copy; a copy whose
    .meta is missing or carries another GUID (an interrupted run, or Unity's own .meta) gets its .meta again - but only when it
    is this copy: a file already at that path with other bytes and without this copy's GUID is another asset (an exported
    foo__b.mat), whose identity is never replaced."""
    import hashlib, shutil
    dup = duplicate_path(pp, bundle)
    src, dst = os.path.join(PROJ, pp), os.path.join(PROJ, dup)
    guid = hashlib.md5(("uDPR layered duplicate " + dup).encode("utf-8")).hexdigest()
    ok = meta_guid(dst) == guid
    if os.path.isfile(dst) and not ok and not same_bytes(src, dst):
        sys.exit("winbuild_plan: %s already holds another asset than the copy of %s for bundle %s - rename or remove it"
                 % (dup, pp, bundle))
    if not os.path.isfile(dst) or not same_bytes(src, dst):
        shutil.copyfile(src, dst + ".tmp")       # (this copy's own path, by its GUID: the source changed since)
        os.replace(dst + ".tmp", dst)
    if not ok:
        meta = open(src + ".meta", encoding="utf-8").read()
        meta = re.sub(r"^guid: [0-9a-f]{32}", "guid: " + guid, meta, count=1, flags=re.M)
        with open(dst + ".meta.tmp", "w", encoding="utf-8", newline="\n") as f:
            f.write(meta)
        os.replace(dst + ".meta.tmp", dst + ".meta")
    return dup


def fix_case_twins():
    """layered projects: files under Assets/ whose paths differ only in letter case (a mod's Bag.mat next to the game's
    bag.mat) - Unity ignores such files; every later twin is renamed (its .meta, and with it the GUID, goes along)"""
    seen, renamed = {}, []
    for dp, dn, fn in os.walk(os.path.join(PROJ, "Assets")):
        dn.sort()
        taken = {f.lower() for f in fn}         # (the new name must not be another file's, nor its twin in letter case)
        for f in sorted(fn):
            if f.endswith(".meta"):
                continue
            full = os.path.join(dp, f)
            key = full.lower()
            if key in seen:
                stem, ext = os.path.splitext(full)
                n = 2
                while True:
                    dst = "%s__case%d%s" % (stem, n, ext)
                    name = os.path.basename(dst).lower()
                    if name not in taken and name + ".meta" not in taken:
                        break
                    if same_bytes(full, dst) and meta_guid(full) == meta_guid(dst):
                        # an earlier run's rename of this same file (the export put it back): replaced. Same bytes AND the
                        # same GUID - equal bytes alone can be an independent asset, whose identity a replace would drop
                        break
                    n += 1
                taken.update((name, name + ".meta"))
                os.replace(full, dst)
                if os.path.exists(full + ".meta"):
                    os.replace(full + ".meta", dst + ".meta")
                renamed.append(os.path.relpath(dst, PROJ))
            else:
                seen[key] = full
    return renamed


def main():
    subset = None
    if "--subset" in sys.argv:
        subset = [s for s in sys.argv[sys.argv.index("--subset") + 1].split(",") if s]
        if not subset:
            sys.exit("--subset names no bundle")
    recs, variants = load_manifest()
    order = list(recs.keys())  # shipped record order (dict keeps insertion order)
    files = json.load(open(CONTAINERS, encoding="utf-8"))
    bmap = load_map()
    variant_set = set(variants)

    errors, warns, rows = [], [], []
    template_copies = {}
    if LAYERED:
        tc_path = os.path.join(W, "template_copies.json")
        if not os.path.isfile(tc_path):
            errors.append("dump layers: no %s - run setup/stages/template_copies.py first" % tc_path)
        else:
            template_copies = json.load(open(tc_path, encoding="utf-8"))
    if LAYERED:
        for p in fix_case_twins():
            warns.append("dump layers: case twin renamed to %s" % p)
    owner = {}
    n_assets = n_addr_changed = 0
    for name in order:
        r = recs[name]
        key = r["project"] + "/" + name
        f = files.get(key)
        if f is None:
            continue  # never shipped as a file (carried in Dpr.bin as shipped)
        row = bmap.get(name)
        if key in template_copies:
            # a mod bundle made from another bundle as a template (Luminescent: fc_rowan from fc2028_00, arenas g070-g075 from
            # g078, Pokedex pictures from pm0395...) or such a template itself: AssetRipper exported each one's assets under the
            # same paths with collision suffixes in its own order; template_copies.py matched every set to its bundle by
            # content - the map row (one set for all of them) is not used
            row = dict(flag="", pairs=sorted(template_copies[key].items()))
        elif row is None and LAYERED and f.get("assetBundleName") and f["assetBundleName"] != name:
            inner = f["assetBundleName"]
            if bmap.get(inner) is not None and sum(1 for v in files.values() if v.get("assetBundleName") == inner) == 1:
                # a mod bundle whose internal name lacks part of its file path (Luminescent's gimmick/obj_darkgreenhand holds
                # "obj_darkgreenhand"): the only bundle with that name, so the map row under the internal name is its own
                row = bmap[inner]
            else:
                # a template copy template_copies.py did not assign: left out (it would show another bundle's content)
                warns.append("dump layers: %s carries bundle name %s (template copy, not assigned) - left out" % (key, inner))
                continue
        if row is None:
            if LAYERED:
                # a mod bundle the container scan could not read (Luminescent 2.2F: field/camera/chapter111) - not built
                warns.append("dump layers: no map row for %s - bundle left out" % key)
                continue
            errors.append("no map row for %s" % key)
            continue
        # container keys are lower case for asset bundles, as authored (mixed case) for scene bundles: match case-insensitively,
        # keep the shipped spelling
        shipped_keys = [c[0] for c in (f.get("container") or [])]
        shipped_set = set(k.lower() for k in shipped_keys)
        by_dev = collections.defaultdict(list)
        for dev, pp in row["pairs"]:
            if not pp:
                continue  # a container path AssetRipper never exported (bundle_map_report "missing") - warned below
            by_dev[dev.lower()].append(pp)
        if name in variant_set:
            base, var = name.rsplit(".", 1)
        else:
            base, var = name, ""
        assets = []
        n_at_key = collections.Counter(shipped_keys)
        for k in dict.fromkeys(shipped_keys):  # unique, shipped order
            pps = by_dev.get(k.lower())
            if not pps:
                warns.append("shipped container key with no project file (not exported): %s %s" % (key, k))
                continue
            pps = list(dict.fromkeys(pps))
            # a key AssetRipper split into <stem>_0..N-1.asset (N sprites, no texture): the map names only _0 (the proxy's main
            # asset); the shipped container held all N under the key - list every sibling under it. With _0 not exported the
            # map names the first sibling on disk (bundle_containers.py), so a later one names the family too.
            split = re.match(r"(.*)_(\d+)\.asset$", pps[0]) if len(pps) == 1 and n_at_key[k] > 1 else None
            if split and split.group(2) != "0" and not (
                    os.path.basename(split.group(1)).lower() == os.path.splitext(os.path.basename(k))[0].lower()
                    and not os.path.isfile(os.path.join(PROJ, split.group(1) + "_0.asset"))):
                split = None            # (a file of its own whose name ends in _<n>, not a split key)
            if split:
                stem, at = split.group(1), int(split.group(2))
                sib = [stem + "_%d.asset" % i for i in range(n_at_key[k]) if i != at]
                have = [s for s in sib if os.path.isfile(os.path.join(PROJ, s))]
                if len(have) != len(sib):
                    warns.append("split key %s %s: %d of %d siblings on disk" % (key, k, len(have) + 1, n_at_key[k]))
                pps += have
            for pp in pps:
                assets.append((pp, k))
        for dev_l in by_dev:
            if dev_l not in shipped_set:
                errors.append("map dev path not in the shipped container of %s: %s" % (key, dev_l))
        if not assets:
            if LAYERED:
                # a mod bundle none of whose assets AssetRipper exported under their container path (Luminescent's
                # pm0087_12_* copies of form 00, contest cw622 / cw731) - left out, listed as a known gap
                warns.append("dump layers: bundle with no exported assets: %s - left out" % key)
                continue
            errors.append("bundle with no assets: %s" % key)
            continue
        is_scene = r["scene"]
        in_row = set()
        for pp, k in list(assets):
            orig_pp = pp
            if LAYERED and pp.lower() in in_row:
                # the same project file under two container keys of one bundle (Luminescent's pm0058_12 animations):
                # Unity takes an asset once per bundle - the second key gets its own copy (a third its own, and so on)
                n_key = 2
                while duplicate_path(pp, name + " key%d" % n_key).lower() in in_row:
                    n_key += 1
                pp = duplicate_for(pp, name + " key%d" % n_key)
                assets[assets.index((orig_pp, k))] = (pp, k)
                orig_pp = pp
            in_row.add(pp.lower())
            full = os.path.join(PROJ, pp)
            if not os.path.isfile(full):
                errors.append("missing project file %s (%s)" % (pp, key))
            segs = [s.lower() for s in pp.replace("\\", "/").split("/")]
            if EXCLUDED_SEGMENTS & set(segs[:-1]):
                errors.append("asset under an Editor folder (never built): %s (%s)" % (pp, key))
            if pp.lower().endswith((".cs", ".js", ".dll")):
                errors.append("script / assembly in a bundle: %s (%s)" % (pp, key))
            if is_scene != pp.lower().endswith(".unity"):
                errors.append("scene / non-scene mix: %s in %s (scene bundle=%s)" % (pp, key, is_scene))
            prev = owner.get(pp.lower())
            if prev and prev != name and LAYERED:
                # a mod ships the same asset in two bundles (Luminescent: pokemons/common/* and pokemons/*/animations/*); a
                # Unity build cannot, so this bundle gets its own copy of the file (path-derived GUID, same addressable key)
                pp = duplicate_for(pp, name)
                assets[assets.index((orig_pp, k))] = (pp, k)
                prev = owner.get(pp.lower())
            if prev and prev != name:
                errors.append("project file in two bundles: %s -> %s, %s" % (pp, prev, name))
            owner[pp.lower()] = name
            n_assets += 1
            if k != ("assets/" + pp[len("Assets/"):]).lower():
                n_addr_changed += 1
        rows.append(dict(project=r["project"], name=name, base=base, variant=var, scene=is_scene, assets=assets))

    # variant groups: Unity swaps variants by asset NAME - every member must hold the same file names
    groups = collections.defaultdict(dict)
    for row in rows:
        if row["variant"]:
            groups[row["base"]][row["variant"]] = sorted(os.path.basename(a[0]).lower() for a in row["assets"])
    for base, members in groups.items():
        if len({tuple(v) for v in members.values()}) != 1:
            errors.append("variant group %s: members differ in asset names" % base)
    built_variants = sorted(r["name"] for r in rows if r["variant"])
    if built_variants != sorted(variants):
        errors.append("variant list differs from the shipped manifest: built %d, shipped %d" % (len(built_variants), len(variants)))

    # duplicate addressable keys inside one bundle (split multi-object paths)
    dup = []
    for row in rows:
        c = collections.Counter(k for _, k in row["assets"])
        for k, n in c.items():
            if n > 1:
                dup.append("%s: '%s' x%d" % (row["name"], k, n))

    # each SpriteAtlas's sprite index (stage atlas_index: <atlas>.spriteatlas.pcatlas.asset) goes into the bundle that holds the atlas -
    # from Unity 6.7 on the game finds the atlas's sprites through it (PcPlatform.PcAtlas). An atlas of no bundle of its own rides in
    # the bundle of the asset that references it (a prefab's SpriteAtlas field): its index goes there.
    indexed = 0
    explicit = {}
    for row in rows:
        for pp, k in row["assets"]:
            explicit[pp] = row
    for row in rows:
        for pp, k in list(row["assets"]):
            if pp.lower().endswith(".spriteatlas") and os.path.isfile(os.path.join(PROJ, pp + ".pcatlas.asset")):
                row["assets"].append((pp + ".pcatlas.asset", k + ".pcatlas.asset"))
                indexed += 1
    loose = {}
    for dp, dn, fn in os.walk(os.path.join(PROJ, "Assets")):
        for f in fn:
            if f.endswith(".spriteatlas"):
                pp = os.path.relpath(os.path.join(dp, f), PROJ).replace("\\", "/")
                if pp not in explicit and os.path.isfile(os.path.join(PROJ, pp + ".pcatlas.asset")):
                    g = re.search(r"(?m)^guid: ([0-9a-f]{32})", open(os.path.join(PROJ, pp + ".meta"), encoding="utf-8").read())
                    loose[g.group(1).encode()] = pp
    refs = collections.defaultdict(set)
    if loose:
        pat = re.compile(rb"guid: (" + b"|".join(loose) + rb")")
        for pp, row in explicit.items():
            if pp.lower().endswith((".prefab", ".asset", ".unity")):
                try:
                    data = open(os.path.join(PROJ, pp), "rb").read()
                except OSError:
                    continue
                for g in set(pat.findall(data)):
                    refs[loose[g]].add(id(row))
    by_id = {id(r): r for r in rows}
    for pp in sorted(loose.values()):
        holders = refs.get(pp, set())
        if len(holders) == 1:
            by_id[next(iter(holders))]["assets"].append((pp + ".pcatlas.asset", pp.lower() + ".pcatlas.asset"))
            indexed += 1
        elif len(holders) > 1:
            errors.append("sprite atlas %s is referenced from %d bundles: its index can go into one only" % (pp, len(holders)))
    print("sprite atlas indexes added to their bundles: %d (atlases referenced by no bundle: %d)" % (
        indexed, sum(1 for pp in loose.values() if not refs.get(pp))))

    def write_plan(path, plan_rows):
        with open(path, "w", encoding="utf-8", newline="\n") as fh:
            fh.write("#bdsp-winbuild-plan\t1\t%d\n" % len(plan_rows))
            for row in plan_rows:
                cells = [row["project"], row["base"], row["variant"], "1" if row["scene"] else "0", str(len(row["assets"]))]
                for pp, k in row["assets"]:
                    cells += [pp, "" if row["scene"] else k]
                fh.write("\t".join(cells) + "\n")

    out = os.path.join(W, "bundle_plan.tsv")
    write_plan(out, rows)

    rep = []
    rep.append("shipped manifest records %d; plan rows %d; assets %d (addressable name differs from the project path: %d)"
               % (len(recs), len(rows), n_assets, n_addr_changed))
    rep.append("scene bundles %d; variant bundles %d in %d groups" % (sum(r["scene"] for r in rows), len(built_variants), len(groups)))
    per = collections.Counter(r["project"] for r in rows)
    rep.append("rows per project: " + ", ".join("%s %d" % kv for kv in sorted(per.items())))
    rep.append("records carried without a build (no shipped file): %s" % [n for n in order if (recs[n]["project"] + "/" + n) not in files])
    rep.append("bundles holding one key several times (split multi-object paths): %d" % len(dup))
    rep += ["  " + d for d in dup]
    rep.append("ERRORS %d" % len(errors))
    rep += ["  " + e for e in errors[:200]]
    rep.append("WARNINGS %d" % len(warns))
    rep += ["  " + w for w in warns[:200]]

    if subset:
        want, stack = set(), list(subset)
        while stack:
            n = stack.pop()
            if n in want:
                continue
            if n not in recs:
                errors.append("subset name not in the manifest: %s" % n)
                rep.append("subset name not in the manifest: %s" % n)
                continue
            want.add(n)
            stack += recs[n]["deps"]
        sub_rows = [r for r in rows if r["name"] in want]
        planned = {r["name"] for r in sub_rows}
        for n in subset:
            if n in recs and n not in planned:
                # (a bundle the plan leaves out - see the warnings - cannot be built on its own either)
                errors.append("subset name has no plan row: %s" % n)
                rep.append("subset name has no plan row: %s" % n)
        rep += ["subset dependency with no plan row (left out of the full plan too): %s" % n
                for n in sorted(want - planned - set(subset))]
        write_plan(os.path.join(W, "bundle_plan_subset.tsv"), sub_rows)
        rep.append("subset: %s -> closure %d bundles, %d assets, shipped size %.1f MiB"
                   % (subset, len(sub_rows), sum(len(r["assets"]) for r in sub_rows),
                      sum(recs[r["name"]]["size"] for r in sub_rows) / 2**20))

    txt = "\n".join(rep) + "\n"
    open(os.path.join(W, "bundle_plan_report.txt"), "w", encoding="utf-8").write(txt)
    sys.stdout.write(txt)
    print("plan -> %s" % out)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
