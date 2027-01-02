#!/usr/bin/env python3
"""Install the builder's local purchased DOTween Pro package before Unity's first import.

No package is downloaded or committed. Package metadata and known .meta filenames in the local export or existing project
supply compatibility identities; decompiled C# is never inspected. Retired/replaced files are kept outside Assets in
_dotween_aside/<run>. Re-running is safe.
"""
import argparse
import datetime
import gzip
import hashlib
import io
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import sys
import tarfile
import tempfile
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import paths  # noqa: E402
import script_identity  # noqa: E402
import tween_route  # noqa: E402

PLUGIN = "Assets/Plugins/Demigiant"
PRO = PLUGIN + "/DOTweenPro"
SOURCES = "Assets/DOTweenProSources"
GUID = re.compile(rb"^guid: ([0-9a-f]{32})\s*$", re.M)
REF = re.compile(rb"\{fileID:\s*(-?\d+),\s*guid:\s*([0-9a-f]{32}),\s*type:\s*3\s*\}")
MAX_ARCHIVE = 64 * 1024 * 1024
MAX_EXPANDED = 256 * 1024 * 1024
# Serialized component identities already used by this project's normalized assets (not vendor/game source).
SOURCE_GUIDS = {"DOTweenAnimation.cs": "d8042ec113a2f751a8738cc4fee57d8b",
                "DOTweenProShortcuts.cs": "d296a81b381085b829c32b4757953a92"}
# Unity DLL MonoScript fileIDs: signed little-endian first word of MD4("s\0\0\0" + namespace + name).
# Explicit public type names let us read the corresponding legacy .meta, without deriving a map from decompiled C#.
CLASS_IDS = {"DOTweenInspectorMode": 358625700, "DOTweenPath": -333801856, "DOTweenVisualManager": 40306178,
             "HandlesDrawMode": 2139470887, "HandlesType": -2122866686, "SpiralMode": 778213165,
             "Core.ABSAnimationComponent": -700249989, "Core.OnDisableBehaviour": 1702415172,
             "Core.OnEnableBehaviour": 221061667, "Core.VisualManagerPreset": 2098926543,
             "Plugins.SpiralOptions": 1196396608, "Plugins.SpiralPlugin": -1045424664}
LEGACY = ("Assets/Plugins/DOTween", "Assets/Scripts/DOTweenPro",
          "Assets/Scripts/Game/DG/Tweening/DOTweenAnimation.cs",
          "Assets/Scripts/Game/DG/Tweening/DOTweenAnimationExtensions.cs",
          "Assets/Scripts/Game/DG/Tweening/DOTweenProShortcuts.cs")
YAML_EXTENSIONS = {".prefab", ".unity", ".asset", ".controller", ".anim", ".mat", ".overrideController", ".playable", ".mask"}


def relative(text):
    """A portable relative pathname; reject ambiguous Windows spellings even on Linux."""
    if not text or "\\" in text or any(ord(c) < 32 for c in text) or ":" in text or text.startswith("/"):
        raise ValueError("unsafe package pathname: " + repr(text))
    if any(p in ("", ".", "..") or p.rstrip(" .") != p for p in text.split("/")):
        raise ValueError("unsafe package pathname: " + repr(text))
    devices = {"CON", "PRN", "AUX", "NUL", "CLOCK$", *("COM%d" % n for n in range(1, 10)), *("LPT%d" % n for n in range(1, 10))}
    if any(part.split(".", 1)[0].upper() in devices for part in text.split("/")):
        raise ValueError("unsafe Windows device pathname: " + repr(text))
    return PurePosixPath(text).as_posix()


def safe_target(root, rel):
    p = root / relative(rel)
    for parent in (p, *p.parents):
        if parent == root:
            break
        if parent.is_symlink():
            raise ValueError("refusing project symlink: " + str(parent))
    return p


def meta_guid(data, label):
    found = GUID.findall(data)
    if len(found) != 1:
        raise ValueError("expected one GUID in " + label)
    return found[0].decode("ascii")


def set_guid(meta, value):
    match = GUID.search(meta)
    return meta[:match.start(1)] + value.encode("ascii") + meta[match.end(1):]


def is_upgrade(rel):
    name = PurePosixPath(rel).name.lower()
    return name == "dotweenupgrademanager" or name.startswith("dotweenupgrademanager.")


def read_package(package):
    raw = package.read_bytes() if package.stat().st_size <= MAX_ARCHIVE else None
    if raw is None:
        raise ValueError("DOTween package exceeds the 64 MiB input limit")
    with gzip.GzipFile(fileobj=io.BytesIO(raw)) as zipped:
        unpacked = zipped.read(MAX_EXPANDED + 1)
    if len(unpacked) > MAX_EXPANDED:
        raise ValueError("DOTween package exceeds the 256 MiB expanded limit")
    groups, seen, total = {}, set(), 0
    with tarfile.open(fileobj=io.BytesIO(unpacked), mode="r:") as archive:
        for n, member in enumerate(archive):
            total += member.size
            if n >= 10000 or member.size > MAX_ARCHIVE or total > MAX_EXPANDED:
                raise ValueError("DOTween package member/count limit exceeded")
            name = relative(member.name.rstrip("/") if member.isdir() else member.name)
            # A sparse member expands to its full size from a short stored payload: never a Unity package member.
            if name in seen or member.issparse() or not (member.isfile() or member.isdir()):
                raise ValueError("duplicate or special tar member: " + name)
            seen.add(name)
            if name == ".icon.png" and member.isfile():
                continue
            parts = name.split("/")
            if not re.fullmatch(r"[0-9a-f]{32}", parts[0]) or len(parts) not in (1, 2):
                raise ValueError("unexpected Unity package member: " + name)
            if member.isdir():
                if len(parts) != 1:
                    raise ValueError("unexpected package directory: " + name)
                continue
            if len(parts) != 2 or parts[1] not in ("pathname", "asset", "asset.meta", "preview.png"):
                raise ValueError("unexpected Unity package member: " + name)
            groups.setdefault(parts[0], {})[parts[1]] = archive.extractfile(member).read()
    entries, names = [], set()
    for guid, fields in groups.items():
        if "pathname" not in fields or "asset.meta" not in fields:
            raise ValueError("incomplete Unity package entry: " + guid)
        lines = fields["pathname"].decode("utf-8-sig").splitlines()
        if not lines or any(line not in ("", "00") for line in lines[1:]):
            raise ValueError("invalid Unity pathname record: " + guid)
        rel = relative(lines[0])
        if rel.casefold() in names:
            raise ValueError("duplicate/case-colliding package pathname: " + rel)
        names.add(rel.casefold())
        if meta_guid(fields["asset.meta"], rel) != guid:
            raise ValueError("package GUID directory/meta mismatch: " + rel)
        folder = re.search(rb"^folderAsset:\s*yes\s*$", fields["asset.meta"], re.M) is not None
        if folder == ("asset" in fields):
            raise ValueError("package folder/file mismatch: " + rel)
        entries.append((rel, fields.get("asset"), fields["asset.meta"]))
    return entries, hashlib.sha256(raw).hexdigest()


def existing_guid(root, choices, fallback):
    for rel in choices:
        p = safe_target(root, rel)
        if p.is_file():
            return meta_guid(p.read_bytes(), rel)
    return fallback


def rewrite_refs(data, scripts, guid_map, pro_guid):
    def replace(match):
        file_id, old = match.groups()
        key = old.decode("ascii")
        if key in scripts and file_id == b"11500000":
            return b"{fileID: %d, guid: %s, type: 3}" % (CLASS_IDS[scripts[key]], pro_guid.encode("ascii"))
        if key in guid_map:
            return match.group().replace(old, guid_map[key].encode("ascii"))
        return match.group()
    return REF.sub(replace, data)


# The core DLL identity install() chose, kept until its install completes: an install killed after it moved the old
# metadata aside, but before it wrote the new one, then keeps that identity on the rerun instead of the package's.
PENDING = "pending_core_guid"
CORE_METAS = ("Assets/Plugins/DOTween/DOTween.dll.meta", PLUGIN + "/DOTween/DOTween.dll.meta")


def core_guid(root, entries, pending):
    if pending.is_file() and not any(safe_target(root, rel).is_file() for rel in CORE_METAS):
        guid = pending.read_text().strip()
        if not re.fullmatch(r"[0-9a-f]{32}", guid):
            raise ValueError("invalid pending DOTween core GUID in " + str(pending))
        return guid
    return script_identity.dotween_core_guid(root, lambda: entries).decode("ascii")


def prepare(root, package, manifest_path, export_assets=None, package_transform=None):
    entries, digest = read_package(package)  # Complete archive/metadata validation precedes any project mutation.
    previous = json.loads(manifest_path.read_text()) if manifest_path.is_file() else {}
    scripts = {g: cls for g, cls in previous.get("script_guids", {}).items()
               if re.fullmatch(r"[0-9a-f]{32}", g) and cls in CLASS_IDS}
    # A fresh base does not contain the retired Pro source/meta files. The local
    # export still supplies their component identities; read metadata only and
    # retarget those components to the builder's purchased DLL.
    if export_assets is not None:
        export_root = Path(export_assets).resolve()
        folder = safe_target(export_root, "Scripts/DOTweenPro")
        for cls in CLASS_IDS:
            matches = list(folder.rglob(cls.rsplit(".", 1)[-1] + ".cs.meta")) if folder.is_dir() else []
            if len(matches) > 1:
                raise ValueError("ambiguous exported class metadata: " + cls)
            if matches:
                rel = matches[0].relative_to(export_root).as_posix()
                guid = meta_guid(safe_target(export_root, rel).read_bytes(), rel)
                if guid in scripts and scripts[guid] != cls:
                    raise ValueError("conflicting exported class metadata: " + cls)
                scripts[guid] = cls
    retire, unknown_scripts = set(), {}
    for base in ("Assets/Scripts/DOTweenPro", "_dotween_aside/Scripts_DOTweenPro"):
        folder = safe_target(root, base)
        for cls in CLASS_IDS:
            matches = list(folder.rglob(cls.rsplit(".", 1)[-1] + ".cs.meta")) if folder.is_dir() else []
            if len(matches) > 1:
                raise ValueError("ambiguous legacy class metadata: " + cls)
            if matches:
                rel = matches[0].relative_to(root).as_posix()
                scripts[meta_guid(safe_target(root, rel).read_bytes(), rel)] = cls
                if base.startswith("Assets/"):
                    retire.update((rel, rel[:-5]))
        if base.startswith("Assets/") and folder.is_dir():
            for meta in folder.rglob("*.cs.meta"):
                rel = meta.relative_to(root).as_posix()
                guid = meta_guid(safe_target(root, rel).read_bytes(), rel)
                if guid not in scripts and meta.name != "AssemblyInfo.cs.meta":
                    unknown_scripts[guid] = rel
    dll_guid = core_guid(root, entries, manifest_path.parent / PENDING)
    source_guids = {name: existing_guid(root, ["Assets/Scripts/Game/DG/Tweening/" + name + ".meta", SOURCES + "/" + name + ".meta"], guid)
                    for name, guid in SOURCE_GUIDS.items()}
    files, folders, relocated, guid_map, pro_guid = {}, set(), set(), {}, None
    # Keep ownership files in the old folders. Only matching vendor filenames and known script/meta pairs are retired.
    # Preserve legacy folder identities too; if a package reuses one, give its new destination folder a stable local identity.
    legacy_folders = set()
    for base in LEGACY[:2]:
        folder = safe_target(root, base)
        metas = list(folder.rglob("*.meta")) if folder.is_dir() else []
        metas.append(safe_target(root, base + ".meta"))
        for meta in metas:
            if meta.is_file() and (meta == root / (base + ".meta") or Path(str(meta)[:-5]).is_dir()):
                rel = meta.relative_to(root).as_posix()
                legacy_folders.add(meta_guid(safe_target(root, rel).read_bytes(), rel))
    for rel, data, meta in entries:
        if not (rel == PLUGIN or rel.startswith(PLUGIN + "/")):
            continue
        if rel.startswith(PLUGIN + "/DOTweenPro Examples") or is_upgrade(rel):
            continue
        dest = rel
        if rel.startswith(PRO + "/") and rel.endswith(".cs"):
            dest = SOURCES + rel[len(PRO):]
            relocated.update((rel, rel + ".meta"))
        old_guid = meta_guid(meta, rel)
        if data is None and old_guid in legacy_folders:
            meta = set_guid(meta, hashlib.md5(("Lustre installed folder " + dest).encode()).hexdigest())
        if data is not None and rel.startswith(PLUGIN + "/DOTween/"):
            old = "Assets/Plugins/DOTween/" + rel[len(PLUGIN + "/DOTween/"):]
            retire.update((old, old + ".meta"))
        if rel == PLUGIN + "/DOTween/DOTween.dll":
            guid_map[old_guid] = dll_guid
            meta = set_guid(meta, dll_guid)
        if PurePosixPath(dest).name in source_guids and dest.startswith(SOURCES + "/"):
            fixed = source_guids[PurePosixPath(dest).name]
            guid_map[old_guid] = fixed
            meta = set_guid(meta, fixed)
        if rel == PRO + "/DOTweenPro.dll":
            pro_guid = old_guid
        if dest == SOURCES + "/DOTweenAnimation.cs":
            declaration = b"public bool optionalBool0, optionalBool1;"
            if data is None or data.count(declaration) != 1:
                raise ValueError("unsupported DOTweenAnimation optionalBool1 declaration; check the purchased package version")
            data = data.replace(declaration, b"public bool optionalBool0, optionalBool1 = true; // Lustre: omitted serialized shake fadeOut keeps its original true default")
        if data is None:
            folders.add(dest)
        else:
            files[dest] = data
        files[dest + ".meta"] = meta
    required = (PLUGIN + "/DOTween/DOTween.dll", PRO + "/DOTweenPro.dll", SOURCES + "/DOTweenAnimation.cs", SOURCES + "/DOTweenProShortcuts.cs")
    if any(rel not in files for rel in required) or not pro_guid:
        raise ValueError("package lacks required DOTween/DOTweenPro DLLs or Pro sources")
    for rel in required[:2]:
        if not files[rel].startswith(b"MZ"):
            raise ValueError("package DLL has no PE header: " + rel)
    old_pro_meta = safe_target(root, PRO + "/DOTweenPro.dll.meta")
    if old_pro_meta.is_file():
        guid_map[meta_guid(old_pro_meta.read_bytes(), str(old_pro_meta))] = pro_guid
    folders.add(SOURCES)
    source_meta = safe_target(root, SOURCES + ".meta")
    files[SOURCES + ".meta"] = source_meta.read_bytes() if source_meta.is_file() else (
        "fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n" %
        hashlib.md5(b"Lustre DOTweenProSources folder").hexdigest()).encode()
    # The compatibility compiler/metadata editor writes only private work outputs. Include its completed bytes in the same
    # validation and backup transaction as the purchase; a failure here must precede every Assets mutation.
    compatibility = package_transform(files) if package_transform is not None else None
    # Validate all destinations/collisions before touching Assets. Preserve unrelated local files (including assembly definitions).
    folded = set()
    for rel in (*files, *folders):
        safe_target(root, rel)
        if rel.casefold() in folded:
            raise ValueError("colliding install destination: " + rel)
        folded.add(rel.casefold())
    for rel in files:
        if any(parent.as_posix() in files for parent in PurePosixPath(rel).parents):
            raise ValueError("file/directory collision in package: " + rel)
        dst = safe_target(root, rel)
        if dst.exists() and not dst.is_file():
            raise ValueError("install file destination is a directory: " + rel)
        for parent in dst.parents:
            if parent == root:
                break
            if parent.exists() and not parent.is_dir():
                raise ValueError("install parent is a file: " + str(parent))
    for rel in folders:
        dst = safe_target(root, rel)
        if dst.exists() and not dst.is_dir():
            raise ValueError("install directory destination is a file: " + rel)
    identities = [meta_guid(data, rel) for rel, data in files.items() if rel.endswith(".meta")]
    if len(identities) != len(set(identities)):
        raise ValueError("GUID collision after applying compatibility identities")
    files = {rel: rewrite_refs(data, scripts, guid_map, pro_guid) if PurePosixPath(rel).suffix in YAML_EXTENSIONS else data
             for rel, data in files.items()}
    package_files = {rel: hashlib.sha256(data).hexdigest() for rel, data in files.items()}
    retire.update(rel for p in LEGACY[2:] for rel in (p, p + ".meta"))
    retire.update(relocated)
    for base in (PLUGIN, "Assets/Plugins/DOTween"):
        plugin = safe_target(root, base)
        if plugin.is_dir():
            retire.update(p.relative_to(root).as_posix() for p in plugin.rglob("*") if is_upgrade(p.name))
    changed_assets = 0
    for directory, dirs, names in os.walk(root / "Assets", followlinks=False):
        parent = Path(directory).relative_to(root).as_posix()
        dirs[:] = [d for d in dirs if not (Path(directory) / d).is_symlink() and parent + "/" + d != PLUGIN]
        for name in names:
            p = Path(directory) / name
            if p.suffix not in YAML_EXTENSIONS:
                continue
            rel = p.relative_to(root).as_posix()
            safe_target(root, rel)
            with p.open("rb") as stream:
                head = stream.read(64)
                if not head.lstrip(b"\xef\xbb\xbf").startswith((b"%YAML", b"--- !u!")):
                    continue
                old = head + stream.read()
            new = rewrite_refs(old, scripts, guid_map, pro_guid)
            for match in REF.finditer(old):
                unknown = unknown_scripts.get(match.group(2).decode("ascii")) if match.group(1) == b"11500000" else None
                if unknown:
                    raise ValueError("referenced legacy class has no reviewed DOTween DLL mapping: %s (in %s)" % (unknown, rel))
            if new != old:
                files[rel] = new
                changed_assets += 1
    retire = {rel for rel in retire if safe_target(root, rel).exists()}
    # Never retire a parent and its child independently; the one moved parent preserves both.
    retire = {rel for rel in retire if not any(parent.as_posix() in retire for parent in PurePosixPath(rel).parents)}
    changed = {rel: data for rel, data in files.items() if not safe_target(root, rel).is_file() or safe_target(root, rel).read_bytes() != data}
    manifest = {"schema": 1, "package": str(package), "package_sha256": digest, "files": package_files, "script_guids": scripts}
    if compatibility is not None:
        manifest["editor_compatibility"] = compatibility
    return changed, folders, retire, manifest, changed_assets, dll_guid


def atomic_write(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent, prefix=".lustre-dotween-", delete=False) as stream:
        temp = Path(stream.name)
        try:
            stream.write(data)
            stream.close()
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)


def install(project, package, work, package_transform=None):
    root, package, work = Path(project).resolve(), Path(package).expanduser().resolve(), Path(work).resolve()
    manifest_path = work / "dotween_pro" / "install.json"
    changed, folders, retire, manifest, asset_count, dll_guid = prepare(
        root, package, manifest_path, work / "export" / "ExportedProject" / "Assets", package_transform)
    manifest_data = (json.dumps(manifest, indent=1, sort_keys=True) + "\n").encode()
    if not changed and not retire and all(safe_target(root, rel).is_dir() for rel in folders) and manifest_path.is_file() and manifest_path.read_bytes() == manifest_data:
        print("DOTween Pro already installed; package SHA-256 " + manifest["package_sha256"])
        return
    run = datetime.datetime.now().strftime("%Y%m%d_%H%M%S") + "_" + uuid.uuid4().hex[:8]
    backup = root / "_dotween_aside" / run
    created, written, moved, saved = [], [], [], []
    def directory(path):
        if path.is_dir():
            return
        directory(path.parent)
        path.mkdir()
        created.append(path)
    pending = manifest_path.parent / PENDING
    directory(pending.parent)
    atomic_write(pending, (dll_guid + "\n").encode())
    try:
        for rel in sorted(retire):
            src, dst = safe_target(root, rel), backup / rel
            directory(dst.parent)
            shutil.move(str(src), str(dst))
            moved.append((src, dst))
        for rel, data in sorted(changed.items()):
            dst = safe_target(root, rel)
            if dst.exists():
                if not dst.is_file():
                    raise ValueError("install file destination is a directory: " + rel)
                before = backup / rel
                directory(before.parent)
                shutil.copy2(dst, before)
                saved.append((dst, before))
            directory(dst.parent)
            written.append(dst)
            atomic_write(dst, data)
        for rel in sorted(folders):
            directory(safe_target(root, rel))
        directory(manifest_path.parent)
        atomic_write(manifest_path, manifest_data)
        pending.unlink()
    except BaseException:
        for p in reversed(written):
            p.unlink(missing_ok=True)
        for dst, src in saved:
            shutil.copy2(src, dst)
        for p in reversed(created):
            if p.exists() and not any(p.iterdir()):
                p.rmdir()
        for dst, src in reversed(moved):
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.move(str(src), str(dst))
        pending.unlink(missing_ok=True)  # only once the old metadata is back: a rollback cut short keeps it for the rerun
        raise
    print("DOTween Pro installed: %d files changed; %d assets repointed; package SHA-256 %s" % (len(changed), asset_count, manifest["package_sha256"]))
    if moved or saved:
        print("DOTween before-images retained in " + str(backup))


def default_package():
    home = Path.home()
    candidates = [home / ".local/share/unity3d/Asset Store-5.x", home / "Library/Unity/Asset Store-5.x"]
    if os.environ.get("APPDATA"):
        candidates.insert(0, Path(os.environ["APPDATA"]) / "Unity/Asset Store-5.x")
    suffix = Path("Demigiant/Editor ExtensionsVisual Scripting/DOTween Pro.unitypackage")
    return next((p / suffix for p in candidates if (p / suffix).is_file()), None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", default=paths.PROJECT)
    parser.add_argument("--package", default=paths.CFG.get("dotween_pro") or default_package())
    parser.add_argument("--work", default=paths.WORK)
    args = parser.parse_args()
    if not args.package:
        parser.error("no local DOTween Pro purchase found; set setup.py --dotween-pro <DOTween Pro.unitypackage>")
    if Path(args.project).resolve() == Path(paths.PROJECT).resolve():
        tween_route.need(tween_route.PRO, "dotween_pro")
    import editor_compat
    install(args.project, args.package, args.work,
            editor_compat.package_transform(args.project, paths.unity(), args.work))


if __name__ == "__main__":
    main()
