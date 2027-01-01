#!/usr/bin/env python3
"""Stage the pinned, unmodified standard DOTween runtime and its notice."""

import argparse
import hashlib
import io
from pathlib import Path
import sys
from urllib.request import urlopen
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
from identity_transaction import atomic_bytes
from paths import CFG, PROJECT, WORK
from script_identity import meta_guid
from tween_inputs import STANDARD_ARCHIVE as ARCHIVE, reject_legacy_tween_inputs, standard_archive
import tween_route
ARCHIVE_SHA256 = "be66a54805935f18b5c862d9eb1a79cbc8cf372d0c0d4b27ad0cb415441a7c6d"
ARCHIVE_URL = "https://dotween.demigiant.com/downloads/" + ARCHIVE
MAX_ARCHIVE_BYTES = 16 * 1024 * 1024
DESTINATION = Path("Assets/Plugins/Demigiant/DOTween")
MEMBERS = (
    "DOTween.dll",
    "DOTween.XML",
    "readme.txt",
    "Modules/DOTweenModuleAudio.cs",
    "Modules/DOTweenModuleEPOOutline.cs",
    "Modules/DOTweenModulePhysics.cs",
    "Modules/DOTweenModulePhysics2D.cs",
    "Modules/DOTweenModuleSprite.cs",
    "Modules/DOTweenModuleUI.cs",
    "Modules/DOTweenModuleUIToolkit.cs",
    "Modules/DOTweenModuleUnityVersion.cs",
    "Modules/DOTweenModuleUtils.cs",
)


def verify_archive(content, name):
    if hashlib.sha256(content).hexdigest() != ARCHIVE_SHA256:
        raise ValueError(f"{name}: expected the official {ARCHIVE} (SHA-256 {ARCHIVE_SHA256})")


def local_archive(configured, work, download=False):
    """The builder's own copy of the archive. It is fetched only when that was asked for (download)."""
    archive = standard_archive({"dotween": configured})
    if configured or archive.exists():
        return archive
    cache = Path(work) / "downloads" / ARCHIVE
    if not cache.exists():
        if not download:
            raise ValueError(f"no {ARCHIVE} here. Get it from https://dotween.demigiant.com/download.php and name it with "
                             "setup.py --dotween <file>, or let setup fetch it: setup.py --download-dotween")
        with urlopen(ARCHIVE_URL, timeout=60) as response:
            content = response.read(MAX_ARCHIVE_BYTES + 1)
        if len(content) > MAX_ARCHIVE_BYTES:
            raise ValueError(f"{ARCHIVE_URL}: download exceeds the archive size limit")
        verify_archive(content, ARCHIVE_URL)
        atomic_bytes(cache, content)
    return cache


def standard_entries(archive):
    content = Path(archive).read_bytes()
    verify_archive(content, archive)
    with zipfile.ZipFile(io.BytesIO(content)) as package:
        for member in MEMBERS:
            target = DESTINATION / member
            identity = hashlib.sha256(target.as_posix().encode()).hexdigest()[:32]
            yield target.as_posix(), package.read("DOTween/" + member), f"fileFormatVersion: 2\nguid: {identity}\n".encode()


def install(project, archive):
    root = Path(project).resolve()
    if not (root / "ProjectSettings/ProjectVersion.txt").is_file():
        raise ValueError(f"{root} is not a Unity project")
    legacy = ("Assets/Plugins/DOTween", "Assets/Plugins/Demigiant/DOTweenPro", "Assets/DOTweenProSources")
    if any((root / relative).exists() for relative in legacy):
        raise ValueError("this checkout has DOTween Pro or an older plugin layout: use a fresh checkout for the free DOTween")

    reject_legacy_tween_inputs(root / "Assets/Plugins")

    changes = []
    for relative, data, default_meta in standard_entries(archive):
        target = root / relative
        meta = target.with_name(target.name + ".meta")
        for path in (target, meta):
            if path.is_symlink() or not path.resolve().is_relative_to(root):
                raise ValueError(f"plugin path escapes the Unity project: {path}")
        if target.exists():
            if not target.is_file() or target.read_bytes() != data:
                raise ValueError(f"existing file differs from the official standard package: {target}")
        else:
            changes.append((target, data))
        if meta.exists():
            meta_guid(meta)
        else:
            changes.append((meta, default_meta))

    for path, data in changes:
        atomic_bytes(path, data)
    return len(changes)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", default=PROJECT)
    parser.add_argument("--dotween", default=CFG.get("dotween"))
    parser.add_argument("--download", action="store_true", help="fetch the archive when there is no copy of it here")
    args = parser.parse_args()
    if Path(args.project).resolve() == Path(PROJECT).resolve():
        tween_route.need(tween_route.FREE, "dotween_standard")
    try:
        changed = install(args.project, local_archive(args.dotween, WORK, args.download))
    except (OSError, ValueError, zipfile.BadZipFile) as error:
        parser.exit(1, f"DOTween: {error}\n")
    print(f"Standard DOTween {ARCHIVE} staged ({changed} files written)")


if __name__ == "__main__":
    main()
