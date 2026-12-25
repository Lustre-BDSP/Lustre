"""Resolve exported MonoScripts from the builder's installed SDK metadata, without a reference GUID table.

Only type names and .meta identities are read from exported/SDK source; no source bodies are copied. Package resolution uses
the version-pinned Editor's built-in packages, so it works before the first project import. The Wwise installer keeps this
project's .meta skeleton while copying the builder's integration sources. DOTween's one serialized settings type is a DLL
MonoScript: its GUID comes from the local plugin .meta, and its fileID is Unity's type-name hash.
"""
import json
from pathlib import Path
import re
import struct

GUID = re.compile(rb"^guid: ([0-9a-f]{32})\s*$", re.M)
REF = re.compile(rb"fileID:\s*(-?\d+),\s*guid:\s*([0-9a-f]{32})")
PACKAGES = {"UnityEngine.UI": "com.unity.ugui", "Unity.TextMeshPro": "com.unity.ugui",
            "Unity.Timeline": "com.unity.timeline"}
# Routes to installed SDK assets, not a map of inherited GUIDs/fileIDs. Unsupported DLL types fail rather than guessing.
DLL_TYPES = {("DOTween", "DG.Tweening.Core.DOTweenSettings"): "Assets/Plugins/Demigiant/DOTween/DOTween.dll"}
CS_NONCODE = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'')
NAMESPACE = re.compile(r"\bnamespace\s+([\w.]+)\s*[{;]")
BLOCKS = re.compile(r"\bnamespace\s+[\w.]+\s*\{|[{}]")


def md4(data):
    """Unity identity-format primitive, not a security hash. Kept local: Python/OpenSSL often disable MD4."""
    length = len(data)
    data += b"\x80" + b"\0" * ((55 - length) % 64) + struct.pack("<Q", length * 8)
    state = [0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476]
    mask = 0xffffffff
    for offset in range(0, len(data), 64):
        words = struct.unpack_from("<16I", data, offset)
        work = state.copy()
        for round_index, (order, shifts, constant) in enumerate((
                (range(16), (3, 7, 11, 19), 0),
                ([i + j for i in range(4) for j in (0, 4, 8, 12)], (3, 5, 9, 13), 0x5a827999),
                ([0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15], (3, 9, 11, 15), 0x6ed9eba1))):
            for step, index in enumerate(order):
                a, b, c, d = ((-step + i) % 4 for i in range(4))
                x, y, z = work[b], work[c], work[d]
                f = ((x & y) | (~x & z)) if round_index == 0 else (
                    ((x & y) | (x & z) | (y & z)) if round_index == 1 else x ^ y ^ z)
                value = (work[a] + f + words[index] + constant) & mask
                shift = shifts[step % 4]
                work[a] = ((value << shift) | (value >> (32 - shift))) & mask
        state = [(a + b) & mask for a, b in zip(state, work)]
    return struct.pack("<4I", *state)


def dll_file_id(full_type):
    namespace, _, name = full_type.rpartition(".")
    return struct.unpack("<i", md4(("s\0\0\0" + namespace + name).encode("utf-8"))[:4])[0]


def meta_guid(path):
    matches = GUID.findall(path.read_bytes())
    if len(matches) != 1 or matches[0] == b"0" * 32:
        raise ValueError("expected one nonzero GUID in " + str(path))
    return matches[0]


def top_level(code, position):
    """Whether `position` in comment- and string-free C# is outside every type body (only namespace blocks enclose it)."""
    scopes = []
    for match in BLOCKS.finditer(code, 0, position):
        if match[0] == "}":
            if scopes:
                scopes.pop()
        else:
            scopes.append(match[0] != "{")          # True: a namespace block
    return all(scopes)


def primary_type(path):
    """Read an unambiguous filename-matching declaration; unsupported C# layouts fail closed when used. A declaration nested in
    another type is not the file's type (its name would be Outer+Name)."""
    code = CS_NONCODE.sub(" ", path.read_text(encoding="utf-8-sig"))
    name = path.stem
    declarations = [m.start() for m in re.finditer(r"\b(?:class|struct|enum|interface)\s+" + re.escape(name) + r"\b", code)]
    if not declarations:
        raise ValueError("no filename-matching type in " + str(path))
    if not any(top_level(code, position) for position in declarations):
        raise ValueError("the filename-matching type is nested in another type in " + str(path))
    namespaces = set(NAMESPACE.findall(code))
    if len(namespaces) > 1:
        raise ValueError("ambiguous namespaces in " + str(path))
    namespace = next(iter(namespaces), "")
    return (namespace + "." if namespace else "") + name


def unity_yaml(prefix):
    """Unity YAML header with an optional UTF-8 BOM: `%YAML` or a document that starts at `--- !u!` (as opaque_audit).
    The one test for "a YAML asset": SDK discovery here, identity rendering (asset_identity) and fix_arrays."""
    return prefix.removeprefix(b"\xef\xbb\xbf").startswith((b"%YAML", b"--- !u!"))


def yaml_references(root):
    """Collect identities only; process one YAML file at a time, skipping the decompiled Scripts subtree."""
    used, files = set(), 0
    for path in Path(root).rglob("*"):
        if not path.is_file() or path.suffix == ".meta" or "Scripts" == path.relative_to(root).parts[0]:
            continue
        with path.open("rb") as stream:
            head = stream.read(16)
            # The same detection as identity rendering, so no YAML form can hide an SDK reference from the resolver.
            if not unity_yaml(head):
                continue
            used.update((guid, file_id) for file_id, guid in REF.findall(head + stream.read()))
            files += 1
    if not files:
        raise ValueError("no YAML assets in export; normalise needs the unmerged export, not a consumed Scripts-only folder")
    return used, files


def builtin_package(project, unity, package):
    lock = json.loads((project / "Packages/packages-lock.json").read_text(encoding="utf-8"))
    expected = lock["dependencies"].get(package, {})
    if expected.get("source") != "builtin" or not expected.get("version"):
        raise ValueError("script identities require a pinned built-in package: " + package)
    exe = Path(unity)
    roots = (exe.parent / "Data/Resources/PackageManager/BuiltInPackages",
             exe.parent.parent / "Resources/PackageManager/BuiltInPackages")
    installed = [root / package for root in roots if (root / package / "package.json").is_file()]
    if len(installed) != 1:
        raise ValueError("cannot find one installed Editor built-in package: " + package)
    actual = json.loads((installed[0] / "package.json").read_text(encoding="utf-8"))
    if actual.get("name") != package or actual.get("version") != expected["version"]:
        raise ValueError("installed Editor package does not match packages-lock.json: " + package)
    return installed[0]


def source_target(full_type, candidates):
    matches = [p for p in candidates if p.is_file() and primary_type(p) == full_type]
    if len(matches) != 1:
        raise ValueError("expected one installed source for %s, found %d" % (full_type, len(matches)))
    target = matches[0]
    return meta_guid(Path(str(target) + ".meta")), b"11500000", str(target)


def dotween_core_guid(project, load_entries=None):
    """Share the installer's identity choice: preserve an existing identity, otherwise use the local purchase's metadata."""
    project = Path(project)
    for relative in ("Assets/Plugins/DOTween/DOTween.dll.meta", "Assets/Plugins/Demigiant/DOTween/DOTween.dll.meta"):
        meta = project / relative
        if meta.is_file():
            return meta_guid(meta)
    entries = load_entries() if load_entries else []
    matches = [(data, meta) for relative, data, meta in entries
               if relative == "Assets/Plugins/Demigiant/DOTween/DOTween.dll"]
    if len(matches) != 1 or not matches[0][0] or not matches[0][0].startswith(b"MZ"):
        raise ValueError("no installed DOTween identity or validated local purchase's core DLL metadata")
    guids = GUID.findall(matches[0][1])
    if len(guids) != 1 or guids[0] == b"0" * 32:
        raise ValueError("invalid DOTween core DLL package GUID")
    return guids[0]


def build_map(export, project, unity, wwise=None, dotween_entries=None):
    """Preflight all *used* external scripts before normalise changes any asset/meta. Returns GUID/fileID pair mappings."""
    export, project = Path(export), Path(project)
    used, yaml_count = yaml_references(export)
    file_ids = {}                                   # guid -> the fileIDs the assets use with it
    for guid, file_id in used:
        file_ids.setdefault(guid, set()).add(file_id)
    used_guids = set(file_ids)
    package_roots, package_sources = {}, {}
    wwise_root = project / "Assets/Wwise/Deployment"
    wwise_metas = {}
    for meta in wwise_root.rglob("*.cs.meta"):
        wwise_metas.setdefault(meta.name[:-8], []).append(meta)
    wwise_names = set(wwise_metas)
    if wwise:
        wwise_names.update(p.stem for p in (Path(wwise) / "Assets/Wwise/Deployment").rglob("*.cs"))
    mapping, rows, selected = {}, [], {}
    scripts = export / "Scripts"
    if not scripts.is_dir():
        raise ValueError("export has no Scripts metadata; cannot resolve external script references")
    for meta in scripts.rglob("*.cs.meta"):
        guid = meta_guid(meta)
        if guid not in used_guids:
            continue
        if guid in selected:
            raise ValueError("duplicate exported script GUID: %s and %s" % (selected[guid], meta))
        selected[guid] = meta
    for guid, meta in sorted(selected.items()):
        source = meta.with_suffix("")
        assembly = source.relative_to(scripts).parts[0]
        # Switch-only game types can also start with Ak (for example AkSwitchSettings). A name prefix is not SDK provenance.
        is_wwise = assembly == "Assembly-CSharp" and source.stem in wwise_names
        if assembly not in PACKAGES and assembly != "DOTween" and not is_wwise:
            continue  # Game classes retain their existing class-derived IDs; DOTween Pro has its own installer.
        if file_ids[guid] != {b"11500000"}:
            raise ValueError("unexpected exported MonoScript fileID in " + str(source))
        full_type = primary_type(source)
        if assembly in PACKAGES:
            package = PACKAGES[assembly]
            if package not in package_roots:
                package_roots[package] = builtin_package(project, unity, package)
                package_sources[package] = {}
                for candidate in (package_roots[package] / "Runtime").rglob("*.cs"):
                    package_sources[package].setdefault(candidate.stem, []).append(candidate)
            target_guid, file_id, provider = source_target(full_type, package_sources[package].get(source.stem, []))
        elif is_wwise:
            matches, other_types = [], 0
            candidates = wwise_metas.get(source.stem, [])
            for target_meta in candidates:
                target_source = target_meta.with_suffix("")
                sdk_source = (Path(wwise) / "Assets/Wwise/Deployment" / target_source.relative_to(wwise_root)) if wwise else None
                # Read the configured integration when available; it is what the later installer copies over Main's source.
                definition = sdk_source if sdk_source else target_source
                if definition.is_file():
                    if primary_type(definition) == full_type:
                        matches.append(target_meta)
                    else:
                        other_types += 1
            if candidates and not matches and other_types == len(candidates):
                continue  # a game class named like an SDK file, not the SDK type: it keeps its class-derived ID
            if len(matches) != 1:
                raise ValueError("expected one Wwise SDK source and canonical .meta for " + full_type)
            target_guid, file_id, provider = meta_guid(matches[0]), b"11500000", str(matches[0])
        else:
            relative = DLL_TYPES.get((assembly, full_type))
            if not relative:
                raise ValueError("unsupported serialized DLL script type: " + full_type)
            plugin = project / relative
            target_guid = dotween_core_guid(project, dotween_entries)
            file_id, provider = str(dll_file_id(full_type)).encode(), str(plugin)
        mapping[(guid, b"11500000")] = (target_guid, file_id)
        rows.append({"type": full_type, "export_guid": guid.decode(), "guid": target_guid.decode(),
                     "file_id": int(file_id), "provider": provider})
    return mapping, {"yaml_files": yaml_count, "types": sorted(rows, key=lambda row: row["type"])}
