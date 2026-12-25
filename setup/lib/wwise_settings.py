"""Create fresh settings through the local SDK, retaining existing user configuration and stable owned identities.

A creation records itself in the project (PENDING) before Unity starts and clears that record when it finished or rolled back.
A run killed in between leaves the record: the next run moves that run's files aside and creates the settings again, instead of
preserving them as the user's configuration."""
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import uuid

FOLDER = Path("Assets/Wwise/ScriptableObjects")
NAMES = ("AkWwiseInitializationSettings", "Mac", "Windows")
GUID = re.compile(rb"^guid: ([0-9a-f]{32})[ \t\r]*$", re.MULTILINE)
PENDING = Path("SetupWork/.lustre-wwise-settings-pending.json")


def settings_paths(project):
    return [Path(project) / FOLDER / (name + ".asset") for name in NAMES]


def recover(project, assets):
    """An earlier creation that did not finish (its PENDING record is left): its files (whatever it got to write) go to its work
    folder's "interrupted", the metadata the user had before it comes back, and the record goes."""
    record = project / PENDING
    if not record.is_file():
        return
    state = json.loads(record.read_text())
    before = {project / relative: base64.b64decode(raw) for relative, raw in state["Before"].items()}
    work = Path(state["Work"])
    aside = (work if work.is_absolute() else project / work) / "interrupted"     # (inside the project: stored relative to it)
    for asset in assets:
        for path in (asset, asset.with_suffix(".asset.meta")):
            if path.is_file():
                aside.mkdir(parents=True, exist_ok=True)
                shutil.move(str(path), str(aside / path.name))
            if path in before:
                path.write_bytes(before[path])
    record.unlink()
    print("Wwise settings: an earlier creation did not finish; its files are in " + str(aside) + " and the settings are "
          "created again", flush=True)


def create(project, work, run_editor):
    """run_editor(report) must own and close its Editor; never invoke this on a user's open project."""
    project, work = Path(project).resolve(), Path(work).absolute()
    folder = project / FOLDER
    if any(p.is_symlink() for p in [folder, *folder.parents, work, *work.parents]):
        raise ValueError("Wwise settings paths must not contain symlinks")
    if work.resolve().is_relative_to(project / "Assets") or work.exists():
        raise ValueError("Select a fresh private settings work directory outside Assets")
    assets = settings_paths(project)
    lock = project / "Temp/UnityLockfile"
    if lock.exists():
        raise ValueError("Close this project's Unity Editor before creating Wwise settings")
    for path in assets:
        if path.is_symlink() or path.with_suffix(".asset.meta").is_symlink():
            raise ValueError("Wwise settings must be regular local files")
        meta = path.with_suffix(".asset.meta")
        if meta.exists() and not meta.is_file():
            raise ValueError("Wwise metadata must be regular local files")
    recover(project, assets)
    if all(p.is_file() for p in assets):
        return {"Preserved": True, "Created": []}
    if any(p.exists() for p in assets):
        raise ValueError("Incomplete existing Wwise settings set; preserve it before repairing missing assets")

    # Preserve orphaned identities too. Fresh projects receive our GUIDs without copying a reference project's settings.
    before = {str(p): p.read_bytes() for p in (a.with_suffix(".asset.meta") for a in assets) if p.is_file()}
    if any(len(GUID.findall(raw)) != 1 for raw in before.values()):
        raise ValueError("Existing Wwise metadata must have exactly one valid GUID")
    preferred = [GUID.search(before[str(p.with_suffix(".asset.meta"))])[1]
                 if str(p.with_suffix(".asset.meta")) in before else
                 uuid.uuid5(uuid.NAMESPACE_OID, "Lustre.Wwise.Settings:" + p.name).hex.encode() for p in assets]
    if len(set(preferred)) != len(assets):
        raise ValueError("Wwise settings identities must be distinct")
    work.mkdir(parents=True)
    report = work / "sdk-settings.json"
    # SDK editor initialization may create these assets before executeMethod. Only this fresh preflight permits adopting them.
    (work / "request.json").write_text(json.dumps({"Project": str(project), "Nonce": uuid.uuid4().hex,
        "FreshAssets": [p.relative_to(project).as_posix() for p in assets]}, indent=2) + "\n")
    pending = project / PENDING
    pending.parent.mkdir(parents=True, exist_ok=True)
    temporary = pending.with_name(pending.name + ".new")
    # the work folder relative to the project when inside it, so a moved (portable) project still recovers into its own folder
    stored = work.relative_to(project).as_posix() if work.is_relative_to(project) else str(work)
    temporary.write_text(json.dumps({"Work": stored, "Before": {
        Path(path).relative_to(project).as_posix(): base64.b64encode(raw).decode() for path, raw in before.items()}}) + "\n")
    os.replace(temporary, pending)
    try:
        if run_editor(report) is False:
            raise RuntimeError("SDK settings creation failed")
        if lock.exists():
            raise RuntimeError("The settings Editor must close before updating asset identities")
        if any(p.is_symlink() for p in [folder, *folder.parents]):
            raise RuntimeError("Wwise settings folder changed during creation")
        for asset in assets:
            for path in (asset, asset.with_suffix(".asset.meta")):
                if path.is_symlink() or not path.is_file():
                    raise ValueError("SDK settings outputs must be regular local files")
        result = json.loads(report.read_text())
        rows = {row["Path"]: row["Guid"] for row in result["Assets"]}
        expected = {p.relative_to(project).as_posix() for p in assets}
        if set(rows) != expected or len(rows) != len(result["Assets"]):
            raise ValueError("SDK settings report differs from the requested three assets")
        if len(set(rows.values())) != len(assets):
            raise ValueError("SDK settings identities must be distinct")
        remap, contents = {}, {}
        for path, new in zip(assets, preferred):
            meta = path.with_suffix(".asset.meta")
            raw, meta_bytes = path.read_bytes(), meta.read_bytes()
            match = GUID.search(meta_bytes)
            old = rows[path.relative_to(project).as_posix()]
            if not re.fullmatch(r"[0-9a-f]{32}", old) or match is None or match[1].decode() != old:
                raise ValueError("SDK settings identity does not match its actual metadata")
            remap[old.encode()] = new
            contents[path] = raw
            contents[meta] = meta_bytes[:match.start(1)] + new + meta_bytes[match.end(1):]
        # Only references between these freshly created settings change. User assets outside this set are never rewritten.
        for path, raw in contents.items():
            if path.suffix == ".asset":
                raw = re.sub(rb"guid: ([0-9a-f]{32})", lambda m: b"guid: " + remap.get(m[1], m[1]), raw)
            path.write_bytes(raw)
        record = {"Preserved": False, "Created": sorted(expected), "SdkUnityVersion": result["UnityVersion"],
                  "Outputs": {str(p.relative_to(project)): hashlib.sha256(p.read_bytes()).hexdigest() for p in contents}}
        (work / "complete.json").write_text(json.dumps(record, indent=2) + "\n")
    except BaseException:
        if lock.exists():
            raise RuntimeError("The settings Editor is still open; created files were preserved for review")
        if any(p.is_symlink() for p in [folder, *folder.parents]):
            raise RuntimeError("Wwise settings folder changed; outputs preserved for review")
        # The preflight proved all three assets absent. Roll back only this set, retaining unrelated SDK/editor outputs.
        for asset in assets:
            for path in (asset, asset.with_suffix(".asset.meta")):
                if path.is_symlink():
                    path.unlink()
                if str(path) in before:
                    path.write_bytes(before[str(path)])
                elif path.is_file() and not path.is_symlink():
                    path.unlink()
        pending.unlink(missing_ok=True)
        raise
    pending.unlink()
    return record
