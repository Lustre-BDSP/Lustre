"""Build atlases with stable new identities while retaining the identities of existing user assets."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import uuid

from identity_transaction import exclusive

GUID = re.compile(rb"^guid: ([0-9a-f]{32})[ \t\r]*$", re.MULTILINE)


def target_at(project, relative):
    if not isinstance(relative, str):
        raise ValueError("Invalid atlas target")
    parts = PurePosixPath(relative).parts
    if (not relative.startswith("Assets/") or not relative.endswith(".spriteatlas") or ".." in parts
            or "\\" in relative or ":" in relative or PurePosixPath(relative).as_posix() != relative):
        raise ValueError("Invalid atlas target: " + relative)
    path = project / relative
    if any(p.is_symlink() for p in [path, *path.parents]):
        raise ValueError("Atlas paths must not contain symlinks")
    return path


def stable_guid(relative):
    return uuid.uuid5(uuid.NAMESPACE_OID, "Lustre.SpriteAtlas:" + relative.casefold()).hex


def build(project, spec_path, work, run_editor, allow_extra=False):
    """run_editor() returns a fresh native BuildAll report after its owned Editor has closed.

    One atlas build per project at a time: the lock is held from the snapshot through publication or rollback, so a
    second run cannot roll a finished build back to its own older snapshot. Library/ is Unity's local, untracked cache.
    """
    project = Path(project).resolve()
    with exclusive(project / "Library/LustreAtlasIdentity.lock"):   # refuses: "another identity transaction is running"
        return _build(project, spec_path, work, run_editor, allow_extra)


def _build(project, spec_path, work, run_editor, allow_extra):
    spec_path, work = Path(spec_path), Path(work).absolute()
    if work.exists() or work.resolve().is_relative_to(project / "Assets") or any(p.is_symlink() for p in [work, *work.parents]):
        raise ValueError("Select a fresh private atlas work directory outside Assets")
    lock = project / "Temp/UnityLockfile"
    if lock.exists():
        raise ValueError("Close this project's Unity Editor before building atlases")
    spec_bytes = spec_path.read_bytes()
    spec = json.loads(spec_bytes)
    targets = [a["target"] for a in spec["atlases"]]
    if not targets or len({p.casefold() for p in targets}) != len(targets):
        raise ValueError("Atlas targets must be nonempty and distinct, including case")
    assets = {rel: target_at(project, rel) for rel in targets}
    before, identities = {}, {}
    for rel, path in assets.items():
        meta = path.with_suffix(".spriteatlas.meta")
        for item in (path, meta):
            if item.is_symlink() or (item.exists() and not item.is_file()):
                raise ValueError("Atlas assets and metadata must be regular files")
            before[item] = item.read_bytes() if item.exists() else None
        raw = before[meta]
        if raw is not None:
            matches = GUID.findall(raw)
            if len(matches) != 1:
                raise ValueError("Existing atlas metadata must have exactly one valid GUID")
            identities[rel] = matches[0]
        elif before[path] is not None:
            raise ValueError("An existing atlas has no metadata; preserve its identity before repairing it")
        else:
            identities[rel] = stable_guid(rel).encode()
    if len(set(identities.values())) != len(identities):
        raise ValueError("Atlas identities must be distinct")
    work.mkdir(parents=True)
    backup = work / "backup"; backup.mkdir()
    for i, (path, raw) in enumerate(before.items()):
        if raw is not None:
            (backup / str(i)).write_bytes(raw)
    (work / "before.json").write_text(json.dumps({"SpecSha256": hashlib.sha256(spec_bytes).hexdigest(),
        "Files": [{"Path": p.relative_to(project).as_posix(), "Backup": str(i) if raw is not None else None}
                  for i, (p, raw) in enumerate(before.items())]}, indent=2) + "\n")
    try:
        report = Path(run_editor())
        if lock.exists():
            raise RuntimeError("The atlas Editor must close before updating identities")
        if spec_path.read_bytes() != spec_bytes:
            raise ValueError("Atlas specification changed while the Editor ran")
        for rel, path in assets.items():
            target_at(project, rel)
            if not path.is_file() or path.is_symlink() or not path.with_suffix(".spriteatlas.meta").is_file() or path.with_suffix(".spriteatlas.meta").is_symlink():
                raise ValueError("The atlas builder did not produce regular asset and metadata files")
        lines = report.read_text().splitlines()
        summary = "BUILT %d atlases, %d valid sprite lists with textures" % (len(targets), len(targets))
        checks = [m[1] for line in lines if (m := re.fullmatch(r"CHECK (Assets/.+\.spriteatlas): (?:packed metadata|spriteCount)=.*", line))]
        if (not lines or lines[-1] != "BDSP_ATLAS_BUILD_DONE" or lines.count(summary) != 1
                or len(checks) != len(targets) or set(checks) != set(targets)):
            raise ValueError("Incomplete or mismatched native atlas build report")
        found = {p.relative_to(project).as_posix() for p in (project / "Assets").rglob("*.spriteatlas")
                 if not {"Scripts", "StreamingAssets"}.intersection(p.relative_to(project / "Assets").parts[:1])}
        if set(targets) - found or (found - set(targets) and not allow_extra):
            raise ValueError("Built atlases differ from the current specification")
        remap, outputs = {}, {}
        for rel, path in assets.items():
            meta = path.with_suffix(".spriteatlas.meta")
            raw = meta.read_bytes(); matches = GUID.findall(raw)
            if len(matches) != 1:
                raise ValueError("Built atlas metadata has no unique GUID")
            current, preferred = matches[0], identities[rel]
            if before[path] is not None and current != preferred:
                raise ValueError("The Editor changed an existing atlas identity")
            if current != preferred:
                remap[current] = preferred
                match = GUID.search(raw)
                outputs[meta] = raw[:match.start(1)] + preferred + raw[match.end(1):]
        if len({GUID.search(p.with_suffix(".spriteatlas.meta").read_bytes())[1] for p in assets.values()}) != len(targets):
            raise ValueError("The Editor produced duplicate atlas identities")
        # Only new SDK identities can change; existing serialized references remain valid. Keep any new inter-atlas links too.
        for path in assets.values():
            raw = path.read_bytes()
            changed = re.sub(rb"guid: ([0-9a-f]{32})", lambda m: b"guid: " + remap.get(m[1], m[1]), raw)
            if changed != raw:
                outputs[path] = changed
        for path, raw in outputs.items():
            path.write_bytes(raw)
        record = {"Targets": len(targets), "ExistingIdentitiesPreserved": sum(before[p.with_suffix(".spriteatlas.meta")] is not None for p in assets.values()),
                  "NewIdentities": sum(before[p.with_suffix(".spriteatlas.meta")] is None for p in assets.values()),
                  "Guids": {p: g.decode() for p, g in identities.items()}, "Report": str(report)}
        (work / "complete.json").write_text(json.dumps(record, indent=2) + "\n")
        return record
    except BaseException as error:
        if lock.exists() or any(any(p.is_symlink() for p in [a.parent, *a.parent.parents]) for a in assets.values()):
            raise RuntimeError("The atlas Editor or asset paths changed; outputs preserved for review")
        failed = []
        for path, raw in before.items():
            # Each file is restored on its own, so one failure does not leave the later ones unrestored. A directory
            # in a file's place is left for manual recovery, never deleted.
            try:
                if path.is_symlink():
                    path.unlink()
                if raw is not None:
                    path.write_bytes(raw)
                elif path.is_file():
                    path.unlink()
            except OSError as restore_error:
                failed.append("%s (%s)" % (path, restore_error))
        if failed:
            raise RuntimeError("Atlas rollback could not restore: " + "; ".join(failed) + "; backups in " + str(work)) from error
        raise
