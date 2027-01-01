"""Plan and reversibly retarget source MonoScript references to imported DLL MonoScripts.

Identities must come from Unity's actual importer, never from a guessed DLL fileID. This module reads asset references only;
it neither reads script bodies nor decides when a project is ready to exclude its source scripts.
"""
import base64
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import stat
import sys
import tempfile

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))
import scene_tween_yaml

GUID = re.compile(r"[0-9a-f]{32}\Z")
REFERENCE = re.compile(rb"(fileID:\s*)11500000(,\s*guid:\s*)([0-9a-f]{32})(?=[,\s}])")
MARKER = ".lustre-script-bindings"
MODE_ROOT = "SetupWork/generated-editor"        # the generated-DLL Editor mode's records (setup/generated_editor.py)


def script_reference(project, type_name, source_guid):
    """(fileID, guid) for an m_Script naming `type_name`, for a setup stage that writes assets after editor_mode: with the
    generated-DLL Editor mode active, the DLL's MonoScript from that mode's Unity catalog (the source is switched off there):
    the catalog of the last finished DLL update ("Update"), else the cutover's ("Workflow"); otherwise the source script
    (fileID 11500000, its .cs.meta GUID)."""
    active = Path(project) / MODE_ROOT / "active.json"
    if not active.is_file():
        return 11500000, source_guid
    record = json.loads(active.read_text())
    folder = Path(record.get("Update") or record["Workflow"])
    if record.get("Pending") or not (folder / "catalog.json").is_file():
        raise ValueError("The generated-DLL Editor mode did not finish (" + str(active) + "): run the setup's editor_mode stage "
                         "again (it rolls the unfinished cutover back first)")
    if record.get("Updating"):
        raise ValueError("A generated DLL update did not finish (" + str(active) + "): run the setup's editor_mode stage again "
                         "(it restores the earlier DLLs first)")
    catalog = json.loads((folder / "catalog.json").read_text())
    rows = [row for row in catalog["Scripts"] if row["Type"] == type_name]
    if catalog.get("Errors") != [] or len(rows) != 1 or not GUID.fullmatch(rows[0]["Guid"]) or not rows[0]["FileId"]:
        raise ValueError("The Editor mode's catalog has no single MonoScript for " + type_name)
    return rows[0]["FileId"], rows[0]["Guid"]


def digest(raw):
    return hashlib.sha256(raw).hexdigest()


def inventory_paths(document):
    """An asset inventory's Files: path strings (setup/generated_editor.py's assets.json) or {"Path": ...} rows."""
    return [row if isinstance(row, str) else row["Path"] for row in document["Files"]]


def asset_path(project, relative, exists=True):
    """An asset's path inside the project, refused when malformed, through a symlink or outside it; and when missing, unless
    exists is False (a rollback limited to the assets an apply wrote: the others may be gone by then)."""
    if not isinstance(relative, str):
        raise ValueError("Invalid asset path")
    parts = PurePosixPath(relative).parts
    if (PurePosixPath(relative).as_posix() != relative or "\\" in relative or ":" in relative or not parts
            or parts[0] != "Assets" or ".." in parts or len(parts) < 2):
        raise ValueError("Invalid asset path: " + str(relative))
    path = project
    for part in parts:
        path = path / part
        if path.is_symlink():
            raise ValueError("Asset path contains a symlink: " + relative)
    if not path.resolve().is_relative_to(project) or (exists and not path.is_file()):
        raise ValueError("Asset is missing or outside the project: " + relative)
    return path


def rewrite(raw, mapping, scene_edits=None):
    count = 0

    def replace(match):
        nonlocal count
        entry = mapping.get(match[3].decode())
        if entry is None:
            return match[0]
        if (not GUID.fullmatch(entry["Guid"]) or type(entry["FileId"]) is not int
                or not -(2**63) <= entry["FileId"] < 2**63 or not entry["FileId"]):
            raise ValueError("Invalid DLL MonoScript identity")
        count += 1
        return match[1] + str(entry["FileId"]).encode() + match[2] + entry["Guid"].encode()

    if scene_edits is None:
        raw = scene_tween_yaml.rewrite(raw, mapping)
    else:
        raw = scene_tween_yaml.apply_edits(raw, ((start, end, base64.b64decode(value, validate=True))
                                               for start, end, value in scene_edits))
    return REFERENCE.sub(replace, raw), count


def plan(project, sources, catalog, paths):
    """Read only: join source GUID/type records with Unity's DLL GUID/fileID catalog."""
    project = Path(project).resolve()
    by_source, by_type = {}, {}
    for row in sources:
        guid = row["Guid"]
        if not GUID.fullmatch(guid) or guid in by_source:
            raise ValueError("Invalid or duplicate source GUID")
        types = row.get("Targets", row.get("EditorTypes", []))
        if not isinstance(types, list) or any(not isinstance(t, str) or not t for t in types):
            raise ValueError("Invalid source type identities")
        migration = row.get("Migration")
        if migration is not None and (migration not in scene_tween_yaml.SOURCE_SCRIPTS or types != [migration]):
            raise ValueError("Invalid scene animation migration")
        by_source[guid] = (types, migration)
    script_roles = {guid.encode(): (migration, True) for guid, (_, migration) in by_source.items() if migration}
    for row in catalog:
        if (not GUID.fullmatch(row["Guid"]) or type(row["FileId"]) is not int
                or not -(2**63) <= row["FileId"] < 2**63 or not row["FileId"]):
            raise ValueError("Invalid DLL MonoScript identity")
        by_type.setdefault(row["Type"], set()).add((row["Guid"], row["FileId"]))
        if row["Type"] in scene_tween_yaml.SOURCE_SCRIPTS and row["FileId"] == 11500000:
            script_roles.setdefault(row["Guid"].encode(), (row["Type"], False))
    changes, missing, pending = [], [], []
    graph = scene_tween_yaml.PrefabGraph()
    scene_inputs = {}
    for relative in sorted(set(paths)):
        raw = asset_path(project, relative).read_bytes()
        mapping = {}
        guids = {m[3] for m in REFERENCE.finditer(raw)}
        # (without a migration, as with DOTween Pro, prefabs and callbacks are left as they are)
        has_scene_data = bool(script_roles) and bool(guids.intersection(script_roles) or b"!u!1001 " in raw or b" stripped" in raw)
        if has_scene_data:
            meta = asset_path(project, relative + ".meta", exists=False)
            guid = None
            scene_inputs[relative + ".meta"] = None
            if meta.is_file():
                metadata = meta.read_bytes()
                id_line = re.search(rb"(?m)^guid:[ \t]*([0-9a-f]{32})[ \t]*\r?$", metadata)
                guid = id_line[1] if id_line else None
                scene_inputs[relative + ".meta"] = digest(metadata)
            scene_inputs[relative] = digest(raw)
            graph.add(relative, raw, script_roles, guid)
        for guid in sorted({key.decode() for key in guids} & by_source.keys()):
            types, migration = by_source[guid]
            choices = by_type.get(types[0], set()) if len(types) == 1 else set()
            if len(choices) != 1:
                missing.append({"Path": relative, "SourceGuid": guid, "Types": types})
                continue
            new_guid, file_id = next(iter(choices))
            mapping[guid] = {"Guid": new_guid, "FileId": file_id}
            if migration:
                mapping[guid]["Migration"] = migration
        if mapping or has_scene_data:
            pending.append((relative, mapping, has_scene_data))
    for relative, mapping, has_scene_data in pending:
        raw = asset_path(project, relative).read_bytes()
        before = digest(raw)
        if has_scene_data and scene_inputs[relative] != before:
            raise ValueError(f"{relative}: scene asset changed during planning")
        try:
            edits = scene_tween_yaml.plan_edits(raw, mapping, graph, relative) if has_scene_data else []
            stored = [(start, end, base64.b64encode(value).decode("ascii")) for start, end, value in edits]
            after, count = rewrite(raw, mapping, stored)
        except ValueError as error:
            raise ValueError(f"{relative}: {error}") from error
        if count or edits:
            changes.append({"Path": relative, "Before": before, "After": digest(after), "Count": count,
                            "Map": mapping, "Scene": stored})
    return {"Format": 1, "Root": str(project), "References": sum(r["Count"] for r in changes),
            "Missing": missing, "Changes": changes, "SceneInputs": scene_inputs}


def _atomic(path, raw, mode=0o600):
    handle = tempfile.NamedTemporaryFile(dir=path.parent, prefix="." + path.name + ".", delete=False)
    temporary = Path(handle.name)
    try:
        with handle:
            handle.write(raw)
            handle.flush()
            os.fsync(handle.fileno())
        os.chmod(temporary, stat.S_IMODE(mode))
        os.replace(temporary, path)
    finally:
        if temporary.exists():
            temporary.unlink()


def _validate_plan(record, project, only=None):
    """The plan's structure, for every row; that its assets exist, for the rows in `only` when given (else every row)."""
    project = Path(project).resolve()
    if record["Format"] != 1 or Path(record["Root"]).resolve() != project:
        raise ValueError("Incomplete plan or different project")
    if record["Missing"]:
        first = record["Missing"][0]
        raise ValueError(f"Incomplete plan: {len(record['Missing'])} unresolved bindings; first in {first['Path']}"
                         f" ({first['SourceGuid']}: {first['Types']})")
    paths = [r["Path"] for r in record["Changes"]]
    if len(set(paths)) != len(paths) or record["References"] != sum(r["Count"] for r in record["Changes"]):
        raise ValueError("Invalid plan counts or duplicate paths")
    for row in record["Changes"]:
        if type(row["Count"]) is not int or row["Count"] < 0 or (row["Count"] == 0 and not row.get("Scene")):
            raise ValueError("Invalid plan reference count")
        asset_path(project, row["Path"], exists=only is None or row["Path"] in only)
    return project


def apply(record, project, backup):
    """Validate every input first; save all originals before the first asset replacement."""
    project = _validate_plan(record, project)
    backup = Path(backup).absolute()
    if backup.exists() or backup.is_symlink():
        raise FileExistsError("Refusing existing migration backup")
    resolved = backup.resolve()
    if project.is_relative_to(resolved) or resolved.is_relative_to(project / "Assets"):
        raise ValueError("Backup must be outside Assets and cannot contain the project")
    for relative, expected in record.get("SceneInputs", {}).items():
        path = asset_path(project, relative, exists=False)
        actual = digest(path.read_bytes()) if path.is_file() else None
        if actual != expected:
            raise ValueError("Prefab or callback input changed since planning: " + relative)
    for row in record["Changes"]:
        raw = asset_path(project, row["Path"]).read_bytes()
        after, count = rewrite(raw, row["Map"], row.get("Scene"))
        if digest(raw) != row["Before"] or digest(after) != row["After"] or count != row["Count"]:
            raise ValueError("Asset changed since planning: " + row["Path"])
    backup.mkdir(parents=True)
    (backup / MARKER).write_text("Lustre script bindings v1\n")
    (backup / "plan.json").write_text(json.dumps(record, indent=2) + "\n")
    for row in record["Changes"]:
        source = asset_path(project, row["Path"])
        raw = source.read_bytes()
        if digest(raw) != row["Before"]:
            raise ValueError("Asset changed before backup; no assets replaced: " + row["Path"])
        saved = backup / row["Path"]
        saved.parent.mkdir(parents=True, exist_ok=True)
        _atomic(saved, raw, source.stat().st_mode)
    (backup / "PREPARED").touch()
    written = set()                         # the assets this apply may have replaced (added before each write)
    try:
        for row in record["Changes"]:
            path = asset_path(project, row["Path"])
            raw = path.read_bytes()
            if digest(raw) != row["Before"]:
                raise ValueError("Asset changed during migration: " + row["Path"])
            written.add(row["Path"])
            _atomic(path, rewrite(raw, row["Map"], row.get("Scene"))[0], path.stat().st_mode)
        (backup / "COMPLETE").touch()
    except BaseException as error:
        try:
            rollback(backup, project, written)
        except Exception as recovery:
            raise RuntimeError("Migration stopped; automatic rollback refused. Preserve backup " + str(backup)
                               + ": " + str(recovery)) from error
        raise


def rollback(backup, project, only=None):
    """Recover complete or interrupted migrations. Refuse all writes if any asset has later edits. `only`: a failed apply's own
    rollback, limited to the assets it may have written (an asset edited before the apply reached it was never replaced)."""
    backup = Path(backup).resolve()
    if ((backup / MARKER).read_text() != "Lustre script bindings v1\n" or not (backup / "PREPARED").is_file()):
        raise ValueError("Incomplete or unrecognized migration backup")
    record = json.loads((backup / "plan.json").read_text())
    project = _validate_plan(record, project, only)
    restore = []
    for row in record["Changes"]:
        if only is not None and row["Path"] not in only:
            continue
        path = asset_path(project, row["Path"])
        saved = asset_path(backup, row["Path"])
        if digest(saved.read_bytes()) != row["Before"]:
            raise ValueError("Backup changed: " + row["Path"])
        current = digest(path.read_bytes())
        if current not in (row["Before"], row["After"]):
            raise ValueError("Asset edited after migration; preserving user changes: " + row["Path"])
        if current == row["After"]:
            restore.append((row, path, saved))
    for row, path, saved in restore:
        if digest(path.read_bytes()) != row["After"]:
            raise ValueError("Asset changed during rollback: " + row["Path"])
        _atomic(path, saved.read_bytes(), saved.stat().st_mode)
    (backup / "ROLLED_BACK").touch()


def main():
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("plan", "apply", "rollback"))
    parser.add_argument("--project", type=Path, required=True)
    for name in ("sources", "catalog", "assets", "out", "plan", "backup"):
        parser.add_argument("--" + name, type=Path)
    args = parser.parse_args()
    required = {"plan": ("sources", "catalog", "assets", "out"), "apply": ("plan", "backup"),
                "rollback": ("backup",)}[args.action]
    if any(getattr(args, name) is None for name in required):
        parser.error(args.action + " requires " + ", ".join("--" + name for name in required))
    if args.action == "plan":
        catalog = json.loads(args.catalog.read_text())
        if catalog.get("Errors") != []:
            raise ValueError("DLL catalog must have an empty Errors list from the Unity import check")
        record = plan(args.project, json.loads(args.sources.read_text())["Rows"], catalog["Scripts"],
                      inventory_paths(json.loads(args.assets.read_text())))
        with args.out.open("x") as stream:
            stream.write(json.dumps(record, indent=2) + "\n")
        print("Plan: %d references in %d files; %d unresolved identities; no assets changed" %
              (record["References"], len(record["Changes"]), len(record["Missing"])))
        return 1 if record["Missing"] else 0
    if args.action == "apply":
        apply(json.loads(args.plan.read_text()), args.project, args.backup)
        print("Applied script binding plan; backup: " + str(args.backup))
    else:
        rollback(args.backup, args.project)
        print("Restored original script references")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
