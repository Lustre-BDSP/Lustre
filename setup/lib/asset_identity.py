"""Plan fresh-export identities from owned path rules, independent of inherited identity tables.

The caller supplies a disposable staging tree. plan() is read-only and captures the complete raw roster, GUID map and exact
output hashes before apply() changes it. The containing TreeTransaction publishes that tree only after its receipt exists.
Finished existing setups are skipped by the stage/transaction layer, not migrated by this fresh-export rule.
"""
import collections
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import stat
import unicodedata
import uuid

from identity_transaction import atomic_bytes, snapshot
from script_identity import GUID, REF, unity_yaml

FORMAT = 1
RULE = "uuid5-oid:Lustre.Asset/Lustre.Folder:v1:nfc-casefold"
ATLAS_PLACEHOLDER = "0000000deadbeef15deadf00d0000000"
BUILTINS = {"0000000000000000e000000000000000", "0000000000000000f000000000000000"}
DEFAULT_META = ("fileFormatVersion: 2\nguid: {guid}\n{folder}DefaultImporter:\n  externalObjects: {{}}\n"
                "  userData: \n  assetBundleName: \n  assetBundleVariant: \n")


def _relative(value):
    if (not isinstance(value, str) or not value or value == "." or value.startswith("/") or "\\" in value or ":" in value
            or ".." in PurePosixPath(value).parts or PurePosixPath(value).as_posix() != value):
        raise ValueError("invalid export-relative path: " + repr(value))
    return value


def _key(value):
    return unicodedata.normalize("NFC", _relative(value)).casefold()


def stable_guid(relative, kind="asset"):
    """Same owned namespace convention as atlas_identity; casing and Unicode normalization do not change identity."""
    if kind not in ("asset", "folder"):
        raise ValueError("unknown identity kind")
    domain = "Lustre.Asset:" if kind == "asset" else "Lustre.Folder:"
    return uuid.uuid5(uuid.NAMESPACE_OID, domain + _key(relative)).hex


def _guid(value):
    value = value.decode("ascii") if isinstance(value, bytes) else value
    if not isinstance(value, str) or not re.fullmatch(r"[0-9a-fA-F]{32}", value) or value == "0" * 32:
        raise ValueError("expected nonzero GUID")
    return value.lower()


def _script_rows(mapping):
    result = []
    for (old_guid, old_file_id), (new_guid, new_file_id) in dict(mapping).items():
        old_file_id, new_file_id = str(int(old_file_id)), str(int(new_file_id))
        if old_file_id == "0" or new_file_id == "0":
            raise ValueError("null script fileID mapping")
        result.append({"old_guid": _guid(old_guid), "old_file_id": old_file_id,
                       "guid": _guid(new_guid), "file_id": new_file_id})
    if len({(r["old_guid"], r["old_file_id"]) for r in result}) != len(result):
        raise ValueError("duplicate normalized script mapping")
    return sorted(result, key=lambda r: (r["old_guid"], int(r["old_file_id"])))


def _skip(relative):
    return relative == "Scripts.meta" or relative.split("/")[0] == "Scripts"


def _sha(data):
    return hashlib.sha256(data).hexdigest()


def _checksum(value):
    return _sha(json.dumps({k: v for k, v in value.items() if k != "sha256"}, sort_keys=True,
                           separators=(",", ":")).encode("utf-8"))


def _meta_guid(data, name):
    matches = GUID.findall(data)
    if len(matches) != 1:
        raise ValueError("expected one metadata GUID: " + name)
    return _guid(matches[0])


def _data_if_text(path, metadata=False):
    with path.open("rb") as source:
        prefix = source.read(16)
        if metadata or unity_yaml(prefix):
            return prefix + source.read()
    return None


def _render(raw, row, remap, scripts):
    if row.get("new_meta"):
        return DEFAULT_META.format(guid=row["meta_guid"], folder="folderAsset: yes\n" if row["folder"] else "").encode()
    if raw is None:
        return None
    if row.get("meta_guid"):
        match = GUID.search(raw)
        if match is None:
            raise ValueError("metadata changed while rendering")
        raw = raw[:match.start(1)] + row["meta_guid"].encode() + raw[match.end(1):]

    def replace(match):
        old_file_id, old_guid = match[1].decode(), match[2].decode()
        script = scripts.get((old_guid, str(int(old_file_id))))
        if script:
            new_guid, new_file_id = script
        else:
            new_guid, new_file_id = remap.get(old_guid, old_guid), old_file_id
        if new_guid == old_guid and new_file_id == old_file_id:
            return match[0]
        return ("fileID: " + new_file_id + ", guid: " + new_guid).encode()
    return REF.sub(replace, raw)


def _reference_kind(guid, file_id, owners, scripts, script_guids, reserved):
    if (guid, str(int(file_id))) in scripts:
        return "script-remapped"
    if guid in owners:
        return owners[guid]
    if guid == "0" * 32:
        return "null"
    if guid in BUILTINS:
        return "builtin"
    if guid == ATLAS_PLACEHOLDER:
        return "atlas-placeholder"
    if guid in script_guids:
        return "script-preserved"
    if guid in reserved:
        return "provider-preserved"
    return "missing-script" if int(file_id) == 11500000 else "external-preserved"


def plan(root, script_map=(), preserved_guids=()):
    """Return a JSON-safe complete plan without writing the input tree or consulting a reference table.

    Folder spelling is retained when unambiguous. Case-twin directory components choose the ordinal-smallest existing
    spelling after grouping complete relative prefixes. A case-insensitive filesystem has already collapsed such twins;
    UUID keys still agree because they use NFC+casefold. Case-colliding asset files are never merged.
    """
    root = Path(root)
    before = snapshot(root)
    for relative in [*before["directories"], *before["files"]]:
        _relative(relative)
        if relative.split("/")[0].casefold() == "scripts" and not _skip(relative):
            raise ValueError("unexpected spelling of excluded Scripts subtree")
    script_rows = _script_rows(script_map)
    scripts = {(r["old_guid"], r["old_file_id"]): (r["guid"], r["file_id"]) for r in script_rows}
    script_old_guids = {r["old_guid"] for r in script_rows}
    preserved = {_guid(g) for g in preserved_guids}
    reserved = set(preserved)
    reserved.update(r["guid"] for r in script_rows)
    script_guids = set()
    for relative in before["files"]:
        if _skip(relative) and relative.endswith(".meta"):
            matches = GUID.findall((root / relative).read_bytes())
            script_guids.update(g.decode() for g in matches if g != b"0" * 32)
    reserved.update(script_guids)
    reserved.update(script_old_guids)

    directory_groups = collections.defaultdict(list)
    for relative in before["directories"]:
        if not _skip(relative):
            directory_groups[_key(relative)].append(relative)
    canonical_dirs = {}
    for key in sorted(directory_groups, key=lambda k: (k.count("/"), k)):
        sample = min(directory_groups[key])
        parent = str(PurePosixPath(sample).parent)
        name = min(PurePosixPath(p).name for p in directory_groups[key])
        canonical_dirs[key] = name if parent == "." else canonical_dirs[_key(parent)] + "/" + name

    def canonical(relative):
        parent = str(PurePosixPath(relative).parent)
        return PurePosixPath(relative).name if parent == "." else canonical_dirs[_key(parent)] + "/" + PurePosixPath(relative).name

    assets = {}
    for relative in before["files"]:
        if _skip(relative) or relative.endswith(".meta"):
            continue
        key = _key(relative)
        if key in assets or key in directory_groups:
            raise ValueError("case-colliding file/directory: " + relative)
        assets[key] = {"source": relative, "path": canonical(relative), "meta_sources": []}
    if not assets:
        raise ValueError("fresh export has no asset files; it may already have been consumed")
    for key in directory_groups:
        if key in assets:
            raise ValueError("case-colliding file/directory: " + key)
    folders = {key: {"path": canonical_dirs[key], "sources": sorted(names), "meta_sources": []}
               for key, names in directory_groups.items()}
    originals, owners = {}, {}
    for relative in sorted(before["files"]):
        if _skip(relative) or not relative.endswith(".meta"):
            continue
        owner_key = _key(relative[:-5])
        owner = assets.get(owner_key) or folders.get(owner_key)
        if owner is None:
            raise ValueError("orphan metadata: " + relative)
        guid = _meta_guid((root / relative).read_bytes(), relative)
        if guid in preserved:
            raise ValueError("raw GUID aliases a preserved SDK/base identity: " + relative)
        if guid in originals or guid in script_guids or guid in script_old_guids:
            raise ValueError("duplicate or script-colliding raw GUID: " + relative)
        originals[guid] = relative
        owners[guid] = "asset" if owner_key in assets else "folder"
        owner["meta_sources"].append({"path": relative, "guid": guid})
    for asset in assets.values():
        if len(asset["meta_sources"]) > 1:
            raise ValueError("multiple metadata files for one asset: " + asset["source"])

    counts, unknown, unresolved = collections.Counter(), {}, set()
    for relative in sorted(before["files"]):
        if _skip(relative):
            continue
        raw = _data_if_text(root / relative, relative.endswith(".meta"))
        if raw is None:
            continue
        for file_id, raw_guid in REF.findall(raw):
            guid, file_id = raw_guid.decode(), file_id.decode()
            kind = _reference_kind(guid, file_id, owners, scripts, script_guids, reserved)
            counts[kind] += 1
            if kind in ("builtin", "null", "atlas-placeholder", "missing-script", "external-preserved", "provider-preserved"):
                key = (guid, str(int(file_id)), kind)
                item = unknown.setdefault(key, {"guid": guid, "file_id": str(int(file_id)), "kind": kind, "count": 0, "examples": []})
                item["count"] += 1
                if len(item["examples"]) < 4 and relative not in item["examples"]:
                    item["examples"].append(relative)
                unresolved.add(guid)
    reserved.update(unresolved)

    targets, remap = {}, {}
    for kind, entries in (("asset", assets.values()), ("folder", folders.values())):
        for entry in sorted(entries, key=lambda r: r["path"]):
            guid = stable_guid(entry["path"], kind)
            if guid in reserved or guid in BUILTINS or guid == ATLAS_PLACEHOLDER or guid == "0" * 32 or guid in targets:
                raise ValueError("generated identity collides with reserved/export identity: " + entry["path"])
            targets[guid] = entry["path"]
            entry["guid"] = guid
            for source in entry["meta_sources"]:
                remap[source["guid"]] = guid

    rows = []
    meta_targets = {}
    for kind, entries in (("asset", assets.values()), ("folder", folders.values())):
        for entry in entries:
            destination = entry["path"] + ".meta"
            sources = entry["meta_sources"]
            selected = min(sources, key=lambda r: (r["path"] != destination, r["path"])) if sources else None
            hashes = set()
            for source in sources:
                row = {"source": source["path"], "path": destination, "meta_guid": entry["guid"], "folder": kind == "folder"}
                hashes.add(_sha(_render((root / source["path"]).read_bytes(), row, remap, scripts)))
                meta_targets[source["path"]] = dict(row, drop=source is not selected)
            if len(hashes) > 1:
                raise ValueError("case-twin folder metadata has conflicting content: " + entry["path"])
            if selected is None:
                rows.append({"source": None, "path": destination, "meta_guid": entry["guid"],
                             "folder": kind == "folder", "new_meta": True})
    for relative in sorted(before["files"]):
        if _skip(relative):
            continue
        row = meta_targets.get(relative, {"source": relative, "path": canonical(relative)})
        if row.get("drop"):
            row["path"] = None
        rows.append(row)
    for row in rows:
        source = row["source"]
        if source is None:
            raw = _render(None, row, remap, scripts)
            row.update(after_sha256=_sha(raw), after_size=len(raw), mode=0o666 if os.name == "nt" else 0o644, write=True)
        elif row["path"] is not None:
            raw = _data_if_text(root / source, source.endswith(".meta"))
            rendered = _render(raw, row, remap, scripts)
            original = before["files"][source]
            row.update(after_sha256=_sha(rendered) if rendered is not None else original["sha256"],
                       after_size=len(rendered) if rendered is not None else original["size"], mode=original["mode"])
            row["write"] = row["after_sha256"] != original["sha256"]
    output_keys = [_key(row["path"]) for row in rows if row["path"] is not None]
    if len(set(output_keys)) != len(output_keys):
        raise ValueError("planned output files collide")
    after_files = {rel: data for rel, data in before["files"].items() if _skip(rel)}
    after_files.update({row["path"]: {"size": row["after_size"], "sha256": row["after_sha256"], "mode": row["mode"]}
                        for row in rows if row["path"] is not None})
    after_dirs = sorted(set(canonical_dirs.values()) | {rel for rel in before["directories"] if _skip(rel)})
    result = {"format": FORMAT, "rule": RULE, "before": before, "after": {"directories": after_dirs, "files": after_files},
              "assets": sorted(assets.values(), key=lambda r: r["path"]), "folders": sorted(folders.values(), key=lambda r: r["path"]),
              "guid_map": [{"before": g, "after": remap[g], "kind": owners[g], "source": originals[g][:-5],
                            "path": targets[remap[g]]} for g in sorted(remap)],
              "scripts": script_rows, "files": sorted(rows, key=lambda r: (r["source"] or "", r["path"] or "")),
              "case_moves": [{"source": source, "path": canonical_dirs[key]} for key, names in sorted(directory_groups.items())
                             for source in sorted(names) if source != canonical_dirs[key]],
              "preserved_references": sorted(unknown.values(), key=lambda r: (r["guid"], int(r["file_id"]), r["kind"])),
              "counts": {"assets": len(assets), "folders": len(folders), "new_asset_metas": sum(not r["meta_sources"] for r in assets.values()),
                         "new_folder_metas": sum(not r["meta_sources"] for r in folders.values()),
                         "file_writes": sum(bool(r.get("write")) for r in rows), "references": dict(sorted(counts.items()))}}
    result["sha256"] = _checksum(result)
    return result


def apply(root, prepared):
    """Apply an unchanged plan only to its unchanged caller-owned staging tree; return the complete receipt data."""
    root = Path(root)
    if prepared.get("format") != FORMAT or prepared.get("rule") != RULE or prepared.get("sha256") != _checksum(prepared):
        raise ValueError("identity plan format/checksum changed")
    rows = prepared["files"]
    for row in rows:
        if row["source"] is not None:
            _relative(row["source"])
        if row["path"] is not None:
            _relative(row["path"])
    for relative in prepared["after"]["directories"]:
        _relative(relative)
    if snapshot(root) != prepared["before"]:
        raise ValueError("export changed after identity planning")
    remap = {r["before"]: r["after"] for r in prepared["guid_map"]}
    scripts = {(r["old_guid"], r["old_file_id"]): (r["guid"], r["file_id"]) for r in prepared["scripts"]}
    for relative in sorted(prepared["after"]["directories"], key=lambda p: (p.count("/"), p)):
        (root / relative).mkdir(parents=True, exist_ok=True)
    for row in rows:
        if row["path"] is None:
            (root / row["source"]).unlink()
    for row in rows:
        if row["path"] is None:
            continue
        source = root / row["source"] if row["source"] is not None else None
        destination = root / row["path"]
        if source is not None and row["source"] != row["path"]:
            if destination.exists():
                if not source.samefile(destination):
                    raise ValueError("case-merge destination unexpectedly exists")
            else:
                os.replace(source, destination)
        if row.get("write"):
            raw = None if row["source"] is None else _data_if_text(destination, bool(row.get("meta_guid")))
            rendered = _render(raw, row, remap, scripts)
            if rendered is None or _sha(rendered) != row["after_sha256"]:
                raise ValueError("prepared output no longer matches planned bytes")
            atomic_bytes(destination, rendered)
    after_dirs = set(prepared["after"]["directories"])
    folded = {}
    for relative in prepared["after"]["directories"]:
        folded.setdefault(_key(relative), relative)
    for relative in sorted(prepared["before"]["directories"], key=lambda p: (-p.count("/"), p), reverse=False):
        if relative in after_dirs:
            continue
        path = root / relative
        if path.exists():
            # Case-insensitive filesystems can expose the canonical directory through an older spelling.
            equivalent = folded.get(_key(relative))
            if equivalent is not None and path.samefile(root / equivalent):
                continue
            path.rmdir()
    if snapshot(root) != prepared["after"]:
        raise ValueError("normalised staging tree does not match complete planned output")
    return prepared


def prepare(root, script_map=(), preserved_guids=()):
    """Convenience callback for TreeTransaction: only its independent staging tree may be passed here."""
    prepared = plan(root, script_map, preserved_guids)
    return apply(root, prepared)
