"""Source exclusion and plugin installation for the generated-DLL Editor project (rolled back when it fails part way).

The reviewed profile selects source roots, Editor-only definitions and local DLLs. The project holds no game source:
the sources under the roots are this project's own, compiled into the generated game DLL by the edit layer. Unity's importer
catalog of the installed DLLs supplies the script GUID/fileIDs the asset references are bound to; this tool never guesses them.
"""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import stat
import sys
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parent))
import script_bindings as bindings
import script_types
from scene_tween_yaml import SOURCE_SCRIPTS
from script_identity import meta_guid

MARKER = ".lustre-editor-cutover"
DISABLED_DEFINE = "LUSTRE_RESTORED_SOURCE_BUILD"
HASH = re.compile(r"[0-9a-f]{64}\Z")


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def path_at(project, relative):
    if not isinstance(relative, str):
        raise ValueError("Invalid project path")
    parts = PurePosixPath(relative).parts
    if (not parts or PurePosixPath(relative).as_posix() != relative or "\\" in relative or ":" in relative
            or ".." in parts or parts[0] not in ("Assets", "Library", "ProjectSettings") or len(parts) < 2):
        raise ValueError("Invalid project path: " + relative)
    path = project
    for part in parts:
        path /= part
        if path.is_symlink():
            raise ValueError("Project path contains a symlink: " + relative)
    if not path.resolve().is_relative_to(project):
        raise ValueError("Project path escaped its root")
    return path


def current(path):
    if path.is_file():
        return sha(path.read_bytes())
    if path.exists():
        raise ValueError("Expected a file or absent path: " + str(path))
    return None


def closed(project):
    if (project / "Temp/UnityLockfile").exists():
        raise ValueError("Close this project's Unity Editor before cutover")


def scope_roster(project, relative):
    """The sources and assembly definitions under a scope root, or None when the root is absent (e.g. no DOTween Pro sources
    installed): a plan only holds while this stays the same."""
    root = path_at(project, relative)
    if not root.is_dir():
        return None
    return sorted(p.relative_to(project).as_posix() for p in root.rglob("*") if p.suffix in (".cs", ".asmdef", ".asmref"))


def metadata(folder=False):
    return ("fileFormatVersion: 2\nguid: " + uuid.uuid4().hex + "\n" +
            ("folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n" if folder else "")).encode()


def plan(project, profile, types):
    """Read only. The project's own sources under the profile's scopes (no game source: the game comes from the generated DLL)
    are disabled; the generated DLLs are installed; the asset references are later bound to them from `types` (the game's
    per-type table from the export, setup/lib/script_types.py) and the disabled sources' own GUID/type rows."""
    project = Path(project).resolve()
    if not (project / "ProjectSettings/ProjectVersion.txt").is_file():
        raise ValueError("Not a Unity project")
    closed(project)
    guards, operations = {}, {}

    def guard(relative):
        value = current(path_at(project, relative))
        if value is None:
            raise ValueError("Cutover input missing: " + relative)
        guards[relative] = value

    def create(relative, raw, mode=0o644):
        if not relative.startswith("Assets/") or relative in operations or current(path_at(project, relative)) is not None:
            raise ValueError("Conflicting cutover destination: " + relative)
        operations[relative] = {"Path": relative, "Before": None, "After": sha(raw),
                                "Payload": base64.b64encode(raw).decode(), "Mode": stat.S_IMODE(mode)}

    planned_editor_roots, editor_definitions, names = set(), [], set()
    absent = [path_at(project, scope["Root"]) for scope in profile.get("Scopes", [])
              if not path_at(project, scope["Root"]).is_dir()]
    for definition in profile.get("EditorDefinitions", []):
        relative, document = definition["Path"], definition["Document"]
        if (not relative.startswith("Assets/") or not relative.endswith(".asmdef")
                or document.get("includePlatforms") != ["Editor"] or not document.get("name", "").startswith("Lustre.")):
            raise ValueError("Only reviewed named Editor-only definitions are accepted")
        root = path_at(project, relative).parent
        if root in planned_editor_roots or document["name"] in names:
            raise ValueError("Duplicate Editor assembly scope")
        if root.exists() and (list(root.glob("*.asmdef")) or list(root.glob("*.asmref"))):
            raise ValueError("Editor root already has an assembly scope")
        planned_editor_roots.add(root)
        names.add(document["name"])
        if not any(root.is_relative_to(missing) for missing in absent):     # (its scope's sources are not installed)
            editor_definitions.append((relative, document))
    rows = {}                                   # the disabled sources: path -> {Path, Guid, Targets}
    roots = []
    for scope in profile.get("Scopes", []):
        relative, name = scope["Root"], scope["Name"]
        path = path_at(project, relative)
        if (not relative.startswith("Assets/") or not re.fullmatch(r"Lustre\.[A-Za-z0-9_.]+", name)
                or name in names or path in planned_editor_roots):
            raise ValueError("Invalid reviewed exclusion scope")
        names.add(name)
        if not path.is_dir():                   # (e.g. no DOTween Pro sources installed): nothing to disable there
            continue
        if any(path.is_relative_to(old) or old.is_relative_to(path) for old in roots):
            raise ValueError("Overlapping exclusion roots")
        roots.append(path)
        if list(path.glob("*.asmdef")) or list(path.glob("*.asmref")):
            raise ValueError("Root already has an assembly scope: " + relative)
        for source in sorted(path.rglob("*.cs")):
            if source.is_symlink():
                raise ValueError("Source symlink in exclusion root")
            source_relative = source.relative_to(project).as_posix()
            guard(source_relative)
            if source.with_name(source.name + ".meta").is_file():
                guard(source_relative + ".meta")
            nested = False
            for parent in [source.parent, *source.parent.parents]:
                if parent == path:
                    break
                definitions = [*parent.glob("*.asmdef"), *parent.glob("*.asmref")]
                for definition in definitions:
                    guard(definition.relative_to(project).as_posix())
                nested |= bool(definitions) or parent in planned_editor_roots
            if nested:
                continue                        # its own assembly (e.g. Lustre.Player): stays as it is
            if "Editor" in source.relative_to(path).parts[:-1]:
                raise ValueError("Editor source inside an exclusion scope would be disabled: " + source_relative)
            meta = path_at(project, source_relative + ".meta")
            match = re.search(r"(?m)^guid: ([0-9a-f]{32})$", meta.read_text()) if meta.is_file() else None
            if match is None:
                raise ValueError("Source without a .meta GUID: " + source_relative)
            try:
                targets = [script_types.primary_type(source)]
            except ValueError:                  # no type named like the file: no MonoScript can bind to it
                targets = []
            rows[source_relative] = {"Path": source_relative, "Guid": match[1], "Targets": targets}
        document = {"name": name, "references": [], "autoReferenced": False, "allowUnsafeCode": True,
                    "defineConstraints": [DISABLED_DEFINE]}
        target = relative + "/" + name + ".asmdef"
        create(target, (json.dumps(document, indent=2) + "\n").encode())
        create(target + ".meta", metadata())
    if len({row["Guid"] for row in rows.values()}) != len(rows):
        raise ValueError("Duplicate source GUID")
    # Include assembly definitions outside the replaced roots in name collision checks and provenance.
    for existing in (project / "Assets").rglob("*.asmdef"):
        if existing.is_symlink():
            raise ValueError("Assembly definition symlink")
        relative = existing.relative_to(project).as_posix()
        guard(relative)
        if json.loads(existing.read_text()).get("name") in names:
            raise ValueError("Planned assembly name already exists: " + relative)
    for relative, document in editor_definitions:
        create(relative, (json.dumps(document, indent=2) + "\n").encode())
        create(relative + ".meta", metadata())
    for plugin in profile.get("Plugins", []):
        relative, source, meta = plugin["Path"], Path(plugin["Source"]).absolute(), Path(plugin["Meta"]).absolute()
        if not relative.startswith("Assets/") or not relative.endswith(".dll"):
            raise ValueError("Plugin destination is not a DLL asset")
        raw, metadata_raw = source.read_bytes(), meta.read_bytes()
        if (sha(raw) != plugin["Sha256"] or sha(metadata_raw) != plugin["MetaSha256"] or not raw.startswith(b"MZ")
                or not re.search(rb"(?m)^guid: [a-f0-9]{32}$", metadata_raw)
                or b"PluginImporter:" not in metadata_raw
                or re.findall(rb"(?m)^  isExplicitlyReferenced: ([01])\s*$", metadata_raw) != [b"1"]):
            raise ValueError("Plugin provenance or explicit-reference importer settings differ")
        # Staged payloads are independent of future external input changes. They stay in the private plan/backup.
        create(relative, raw)
        create(relative + ".meta", metadata_raw)
    directories = set()
    for relative in list(operations):
        path = path_at(project, relative).parent
        while path != project / "Assets":
            if not path.exists():
                directories.add(path.relative_to(project).as_posix())
            path = path.parent
    for relative in sorted(directories):
        if relative + ".meta" not in operations:
            create(relative + ".meta", metadata(folder=True))
    created_guids = {}
    for row in operations.values():
        if row["Path"].endswith(".meta") and row["After"] is not None:
            match = re.search(rb"(?m)^guid: ([a-f0-9]{32})$", base64.b64decode(row["Payload"]))
            if match is None or match[1] in created_guids:
                raise ValueError("Missing or duplicate planned asset GUID")
            created_guids[match[1]] = row["Path"]
    for existing in (project / "Assets").rglob("*.meta"):
        match = re.search(rb"(?m)^guid: ([a-f0-9]{32})$", existing.read_bytes())
        if match is not None and match[1] in created_guids:
            raise ValueError("Planned GUID already belongs to another asset: " + str(existing.relative_to(project)))
    binding_sources = script_types.binding_sources(list(rows.values()), types)
    return {"Format": 1, "Root": str(project), "Guards": guards,
            "ScopeRosters": {scope["Root"]: scope_roster(project, scope["Root"]) for scope in profile.get("Scopes", [])},
            "BindingSources": binding_sources,
            # The Editor catalogs only the DLLs it loads; a player-only variant is installed but never loaded there.
            "Plugins": [p["Path"] for p in profile.get("Plugins", []) if p.get("Editor", True)],
            "Operations": list(operations.values()), "Directories": sorted(directories)}


def validate(record, project):
    project = Path(project).resolve()
    if record.get("Format") != 1 or record.get("Root") != str(project):
        raise ValueError("Unrecognized cutover plan or different project")
    seen = set()
    for row in record["Operations"]:
        relative = row["Path"]
        if relative in seen or not relative.startswith("Assets/"):
            raise ValueError("Duplicate or non-asset operation")
        seen.add(relative)
        path_at(project, relative)
        if row["Before"] is None and row["After"] is None:
            raise ValueError("Empty cutover operation")
        if any(value is not None and (not isinstance(value, str) or not HASH.fullmatch(value)) for value in [row["Before"], row["After"]]):
            raise ValueError("Invalid cutover file hash")
        if row["After"] is not None and (type(row.get("Mode")) is not int or not 0 <= row["Mode"] <= 0o777):
            raise ValueError("Invalid cutover file mode")
        if row["After"] is not None and sha(base64.b64decode(row["Payload"], validate=True)) != row["After"]:
            raise ValueError("Cutover payload changed")
    return project


def apply(record, project, backup):
    project = validate(record, project)
    closed(project)
    backup = Path(backup).absolute()
    if backup.exists() or backup.is_symlink():
        raise FileExistsError("Refusing existing cutover backup")
    if backup.resolve().is_relative_to(project / "Assets") or project.is_relative_to(backup.resolve()):
        raise ValueError("Cutover backup must be outside Assets and cannot contain the project")
    for relative, expected in record["Guards"].items():
        if current(path_at(project, relative)) != expected:
            raise ValueError("Cutover input changed since planning: " + relative)
    if not isinstance(record.get("ScopeRosters"), dict):
        raise ValueError("Cutover plan lacks its source-scope rosters; plan again")
    for relative, expected in record["ScopeRosters"].items():
        if scope_roster(project, relative) != expected:     # (a scope installed, or sources added or removed, since planning)
            raise ValueError("Cutover source scope changed since planning: " + relative)
    for row in record["Operations"]:
        if current(path_at(project, row["Path"])) != row["Before"]:
            raise ValueError("Cutover destination changed since planning: " + row["Path"])
    backup.mkdir(parents=True)
    (backup / MARKER).write_text("Lustre Editor cutover v1\n")
    (backup / "plan.json").write_text(json.dumps(record) + "\n")
    for row in record["Operations"]:
        if row["Before"] is not None:
            source = path_at(project, row["Path"])
            raw = source.read_bytes()
            if sha(raw) != row["Before"]:
                raise ValueError("Cutover source changed before backup; no assets replaced")
            saved = backup / row["Path"]
            saved.parent.mkdir(parents=True, exist_ok=True)
            bindings._atomic(saved, raw, source.stat().st_mode)
    (backup / "PREPARED").touch()
    try:
        for row in record["Operations"]:
            path = path_at(project, row["Path"])
            if current(path) != row["Before"]:
                raise ValueError("Cutover path changed during apply: " + row["Path"])
            if row["After"] is None:
                path.unlink()
            else:
                path.parent.mkdir(parents=True, exist_ok=True)
                bindings._atomic(path, base64.b64decode(row["Payload"]), row["Mode"])
        (backup / "COMPLETE").touch()
    except BaseException as error:
        try:
            rollback(backup, project)
        except Exception as recovery:
            raise RuntimeError("Cutover stopped; preserve backup " + str(backup) + ": " + str(recovery)) from error
        raise


def recovery(backup, project):
    backup = Path(backup).resolve()
    if ((backup / MARKER).read_text() != "Lustre Editor cutover v1\n" or not (backup / "PREPARED").is_file()):
        raise ValueError("Incomplete or unrecognized cutover backup")
    record = json.loads((backup / "plan.json").read_text())
    project = validate(record, project)
    for row in record["Operations"]:
        if current(path_at(project, row["Path"])) not in (row["Before"], row["After"]):
            raise ValueError("Preserving later edits to cutover path: " + row["Path"])
        if row["Before"] is not None and current(path_at(backup, row["Path"])) != row["Before"]:
            raise ValueError("Cutover backup changed: " + row["Path"])
    return record, project, backup


def bind(backup, project, catalog, assets):
    record, project, backup = recovery(backup, project)
    closed(project)
    if not (backup / "COMPLETE").is_file() or (backup / "ROLLED_BACK").exists():
        raise ValueError("Source exclusion has not completed")
    if any(current(path_at(project, r["Path"])) != r["After"] for r in record["Operations"]):
        raise ValueError("Cutover paths changed before script binding")
    if catalog.get("Errors") != []:
        raise ValueError("DLL importer catalog has errors")
    if catalog.get("ProjectRoot") != str(project) or not catalog.get("Plugins"):
        raise ValueError("DLL catalog lacks this project's input provenance")
    imported = {}
    for plugin in catalog["Plugins"]:
        relative = plugin["Path"]
        if relative in imported or relative not in record["Plugins"]:
            raise ValueError("Catalog DLL is not an installed cutover input")
        if current(path_at(project, relative)) != plugin["Sha256"]:
            raise ValueError("Catalog DLL hash differs from installed input")
        raw = path_at(project, relative + ".meta").read_text()
        if not bindings.GUID.fullmatch(plugin["Guid"]) or re.search(r"(?m)^guid: " + plugin["Guid"] + r"$", raw) is None:
            raise ValueError("Catalog DLL GUID differs from installed input")
        imported[relative] = plugin
    guids = {p["Guid"] for p in imported.values()}
    if len(guids) != len(imported) or any(r["Guid"] not in guids for r in catalog["Scripts"]):
        raise ValueError("Catalog script is outside the selected DLL inputs")
    sources, seen_sources = catalog.get("SourceScripts", []), set()
    for row in sources:
        name = row["Type"]
        path = SOURCE_SCRIPTS.get(name)
        if path is None or name in seen_sources or row["Assembly"] != "Lustre.Player" or row["FileId"] != 11500000:
            raise ValueError("Unexpected source MonoScript in the catalog: " + name)
        meta = path_at(project, path + ".meta")
        if meta_guid(meta).decode() != row["Guid"] or row["Guid"] in guids:
            raise ValueError("Catalog source MonoScript GUID differs from the project: " + name)
        seen_sources.add(name)
    migration = bindings.plan(project, record["BindingSources"], catalog["Scripts"] + sources, assets)
    bindings.apply(migration, project, backup / "bindings")
    (backup / "BINDINGS_COMPLETE").touch()
    return migration


def rollback(backup, project):
    record, project, backup = recovery(backup, project)
    closed(project)
    if (backup / "bindings/PREPARED").is_file() and not (backup / "bindings/ROLLED_BACK").exists():
        bindings.rollback(backup / "bindings", project)    # (a failed bind already rolled its own writes back)
    for row in reversed(record["Operations"]):
        path = path_at(project, row["Path"])
        value = current(path)
        if value == row["Before"]:
            continue
        if value != row["After"]:
            raise ValueError("Cutover path changed during rollback")
        if row["Before"] is None:
            path.unlink()
        else:
            saved = path_at(backup, row["Path"])
            path.parent.mkdir(parents=True, exist_ok=True)
            bindings._atomic(path, saved.read_bytes(), saved.stat().st_mode)
    for relative in sorted(record["Directories"], key=lambda p: len(PurePosixPath(p).parts), reverse=True):
        directory = path_at(project, relative)
        if directory.is_dir() and not any(directory.iterdir()):
            directory.rmdir()
    (backup / "ROLLED_BACK").touch()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("plan", "apply", "bind", "rollback"))
    parser.add_argument("--project", type=Path, required=True)
    for name in ("types", "profile", "out", "plan", "backup", "catalog", "assets"):
        parser.add_argument("--" + name, type=Path)
    args = parser.parse_args()
    required = {"plan": ("types", "profile", "out"), "apply": ("plan", "backup"),
                "bind": ("backup", "catalog", "assets"), "rollback": ("backup",)}[args.action]
    if any(getattr(args, name) is None for name in required):
        parser.error(args.action + " requires " + ", ".join("--" + n for n in required))
    read = lambda p: json.loads(p.read_text())
    if args.action == "plan":
        record = plan(args.project, read(args.profile), read(args.types)["Rows"])
        if args.out.resolve().is_relative_to(args.project.resolve() / "Assets"):
            parser.error("Keep cutover plans containing private DLL bytes outside Assets")
        args.out.parent.mkdir(parents=True, exist_ok=True)
        with args.out.open("x") as stream:
            json.dump(record, stream)
        print("Planned " + str(len(record["Operations"])) + " source-scope/plugin operations; no project assets changed")
    elif args.action == "apply":
        apply(read(args.plan), args.project, args.backup)
        print("Applied source exclusion; import DLLs and capture their actual catalog before binding assets")
    elif args.action == "bind":
        migration = bind(args.backup, args.project, read(args.catalog), bindings.inventory_paths(read(args.assets)))
        print("Bound " + str(migration["References"]) + " script references; a final engine import/Play check is still required")
    else:
        rollback(args.backup, args.project)
        print("Restored source scopes, plugins and migrated references")


if __name__ == "__main__":
    main()
