#!/usr/bin/env python3
"""Setup stage `base` (phone builds only - setup config `phones: true`): the recovered shaders the phone shader pack is built from.

Desktop players convert the game's shaders themselves and need none of this. Phones still read the pack the `shaders` stage
builds from setup/data/shaders, which this repository does not carry: those files come from pkdec's uDPR
(github.com/Manurocker95/uDPR, MIT) at the commit setup/data/lustre_base.json pins - downloaded, every file checked against its
SHA-256, and where this project changed one, its edit applied (setup/data/lustre_edits/<path>.json: line ranges replaced by this
project's lines - no line of the original is stored) and the result checked against its SHA-256 as well.

  python setup/stages/lustre_base.py [--project <root>] [--tar <uDPR tarball>] [--git <uDPR repository>] [--check]

Default: download https://codeload.github.com/<repo>/tar.gz/<commit>. --tar / --git: from a tarball / a local clone that has the
commit (offline). --check: only report what is missing or different. A file already present with its final hash is left alone,
so a second run only verifies.
"""
import argparse
import hashlib
import io
import json
import os
import subprocess
import sys
import tarfile
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def sha256(b):
    return hashlib.sha256(b).hexdigest()


def load_manifest(root):
    with open(os.path.join(root, "setup", "data", "lustre_base.json"), encoding="utf-8") as f:
        return json.load(f)


def edit_path(root, rel):
    return os.path.join(root, "setup", "data", "lustre_edits", rel + ".json")


def apply_edit(base, edit):
    """base (bytes) + the edit's hunks -> the result (bytes). Hunks: [start line, lines removed, [lines inserted]] on the base's
    lines (0-based, line ends kept), applied from the last one back."""
    lines = base.splitlines(keepends=True)
    for start, removed, inserted in sorted(edit["hunks"], key=lambda h: h[0], reverse=True):
        if start < 0 or start + removed > len(lines):
            raise ValueError("edit out of range")
        lines[start:start + removed] = [s.encode("utf-8") if isinstance(s, str) else bytes.fromhex(s["hex"]) for s in inserted]
    return b"".join(lines)


def read_tar_members(tar_bytes_or_path, wanted):
    """{relative path: bytes} for the wanted paths of a tarball whose entries sit under one top folder (GitHub's / git archive's)."""
    got = {}
    mode = "r:gz"
    src = tarfile.open(tar_bytes_or_path, mode) if isinstance(tar_bytes_or_path, str) else tarfile.open(fileobj=io.BytesIO(tar_bytes_or_path), mode=mode)
    with src as t:
        for m in t:
            if not m.isfile():
                continue
            rel = m.name.split("/", 1)[1] if "/" in m.name else m.name
            if rel in wanted:
                got[rel] = t.extractfile(m).read()
    return got


def fetch(man, args, wanted):
    if args.git:
        tar = subprocess.run(["git", "-C", args.git, "archive", "--format=tar.gz", "--prefix=uDPR/", man["commit"]],
                             capture_output=True, check=True).stdout
        return read_tar_members(tar, wanted)
    if args.tar:
        return read_tar_members(args.tar, wanted)
    url = f"https://codeload.github.com/{man['repo']}/tar.gz/{man['commit']}"
    print(f"downloading {url} ...", flush=True)
    req = urllib.request.Request(url, headers={"User-Agent": "lustre-setup"})
    with urllib.request.urlopen(req, timeout=600) as r:
        data = r.read()
    print(f"  {len(data) / 1048576:.1f} MB", flush=True)
    return read_tar_members(data, wanted)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--project", default=ROOT)
    ap.add_argument("--tar")
    ap.add_argument("--git")
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args()
    root = os.path.abspath(args.project)
    man = load_manifest(root)
    files = man["files"]                       # path -> {"base": sha256, "result": sha256 (when edited)}
    todo = {}
    for rel, h in files.items():
        p = os.path.join(root, rel)
        want = h.get("result", h["base"])
        if os.path.isfile(p):
            with open(p, "rb") as f:
                if sha256(f.read()) == want:
                    continue
        todo[rel] = h
    print(f"base: {len(files)} files from {man['repo']} @ {man['commit'][:10]}; {len(todo)} to bring in", flush=True)
    if args.check or not todo:
        for rel in list(todo)[:20]:
            print("  missing or different:", rel)
        return 1 if (args.check and todo) else 0
    got = fetch(man, args, set(todo))
    bad = []
    for rel, h in sorted(todo.items()):
        b = got.get(rel)
        if b is None or sha256(b) != h["base"]:
            bad.append((rel, "not in the download" if b is None else "the download's file differs"))
            continue
        if "result" in h:
            with open(edit_path(root, rel), encoding="utf-8") as f:
                b = apply_edit(b, json.load(f))
            if sha256(b) != h["result"]:
                bad.append((rel, "the edit did not give the expected file"))
                continue
        p = os.path.join(root, rel)
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p + ".part", "wb") as f:
            f.write(b)
        os.replace(p + ".part", p)
    for rel, why in bad[:30]:
        print(f"  FAILED {rel}: {why}")
    print(f"base: {len(todo) - len(bad)} written, {len(bad)} failed", flush=True)
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
