"""The native (binary) serialized assets of a project, checked to hold no script reference: the input the generated-DLL Editor
cutover needs before it rewrites script references (setup/generated_editor.py, OpaqueAssets).

The cutover rewrites references to game scripts in every YAML asset. A binary serialized asset (Unity writes some large assets,
such as textures, in its binary format) cannot be rewritten that way, so it must be shown to hold no script reference at all.
This audit reads only each file's metadata: the header and the type tree of its one object (setup/lib/unity_serialized.py, Unity
7's format 29 with shared sub-trees expanded). It accepts the object types that cannot refer to a script (TYPES) and checks
that no node of the expanded tree is a script, MonoBehaviour or managed-reference field. The object data itself (pixels and the
like) is only streamed through SHA-256, never interpreted. Anything else - another format, another type, more than one object,
a script field - is refused with the file's path, so a project that differs is never passed silently.

  python -I setup/lib/opaque_audit.py --project <Unity project> --out <private json> [--summary <json>]
"""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import struct
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
import unity_serialized  # noqa: E402

# the extensions the cutover treats as serialized assets (setup/generated_editor.py SERIALIZED)
SERIALIZED = {".prefab", ".unity", ".asset", ".controller", ".anim", ".mat", ".overridecontroller", ".playable", ".mask",
              ".guiskin", ".rendertexture", ".physicmaterial", ".physicsmaterial2d", ".terrainlayer", ".flare"}
TYPES = ("Texture2D", "Cubemap", "LightingDataAsset")
FORMAT = 29


def text_asset(header):
    return header.lstrip(b"\xef\xbb\xbf").startswith((b"%YAML", b"--- !u!"))


def parse_blob(metadata, position):
    """unity_serialized._parse_blob for one format-29 type tree, once its declared node, string and dependency counts are shown
    to fit in the metadata (a malformed count must not allocate before the audit can name the file)."""
    if position + 16 > len(metadata):
        raise ValueError("type tree at %#x is cut off" % position)
    _magic, _version, nodes, strings = struct.unpack_from("<4sIII", metadata, position)
    table = position + 16 + nodes * 32 + strings
    if table + 4 > len(metadata) or table + 4 + 16 * struct.unpack_from("<I", metadata, table)[0] > len(metadata):
        raise ValueError("type tree at %#x overruns the metadata" % position)
    return unity_serialized._parse_blob(metadata, position, True)


class _Tree(unity_serialized.Template):
    """The type tree only (no object data), its shared sub-trees parsed with the bounds above."""
    def __init__(self, metadata, offset):
        self.blob, self.data_offset, self.modern, self._subs = metadata, offset, True, {}

    def _sub(self, h):
        if h not in self._subs:
            q = self.blob.find(h, 0x30, self.data_offset)
            while q >= 0 and self.blob[q + 20:q + 24] != b"mhtt":
                q = self.blob.find(h, q + 1, self.data_offset)
            if q < 0:
                raise ValueError("shared type tree %s not found" % h.hex())
            flat, deps = parse_blob(self.blob, q + 20)[:2]
            self._subs[h] = self._expand(flat, deps)
        return self._subs[h]


def check_file(path):
    """(root type, sha256) of one native asset, or ValueError naming what is not accepted."""
    before = path.stat()
    with path.open("rb") as stream:
        header = stream.read(64)
        if len(header) < 48 or struct.unpack_from(">I", header, 8)[0] != FORMAT:
            raise ValueError("not a format %d serialized file" % FORMAT)
        size, offset = struct.unpack_from(">QQ", header, 0x18)
        if header[0x10] != 0 or size != before.st_size or not 48 <= offset <= 1024 * 1024 or offset > size:
            raise ValueError("unexpected header (endianness, size or metadata length)")
        stream.seek(0)
        metadata = stream.read(offset)
        if len(metadata) != offset:
            raise ValueError("short metadata")
        position = metadata.index(b"mhtt", 0x30)
        flat, deps, end = parse_blob(metadata, position)
        # exactly one object, which spans the whole data part
        if not any(struct.unpack_from("<qqI", metadata, q)[0] != 0 and struct.unpack_from("<qqI", metadata, q)[1:] == (0, size - offset)
                   for q in range(end, len(metadata) - 24)):
            raise ValueError("not a single-object file")
        root = flat[0].type
        if root not in TYPES:
            raise ValueError("object type %s is not one the audit accepts (%s)" % (root, ", ".join(TYPES)))
        stack = [_Tree(metadata, offset)._expand(flat, deps)]
        while stack:
            node = stack.pop()
            if (node.name == "m_Script" or "MonoScript" in node.type or node.type == "MonoBehaviour"
                    or "managedreference" in (node.name + node.type).lower()):
                raise ValueError("type tree has a script field: %s %s" % (node.type, node.name))
            stack.extend(node.children)
        stream.seek(0)
        value = hashlib.file_digest(stream, "sha256").hexdigest()
    after = path.stat()
    if (before.st_size, before.st_mtime_ns, before.st_ino) != (after.st_size, after.st_mtime_ns, after.st_ino):
        raise ValueError("changed while it was read")
    return root, value


def audit(project):
    """{project-relative path: {"Sha256", "NoScriptReferences": True}} for every native serialized asset under Assets, and a
    summary. Raises ValueError for the first file the audit cannot accept."""
    project = Path(project).resolve()
    opaque, counts, started = {}, collections.Counter(), time.monotonic()
    for path in sorted((project / "Assets").rglob("*")):
        if path.is_symlink():
            raise ValueError("Asset inventory contains a symlink: " + str(path))
        if not path.is_file() or path.suffix.lower() not in SERIALIZED:
            continue
        with path.open("rb") as stream:
            if text_asset(stream.read(64)):
                continue
        relative = path.relative_to(project).as_posix()
        try:
            root, value = check_file(path)
        except (ValueError, struct.error) as error:
            raise ValueError("native asset %s: %s - the generated-DLL Editor cannot prove it holds no script reference"
                             % (relative, error)) from None
        opaque[relative] = {"Sha256": value, "NoScriptReferences": True}
        counts[root] += 1
    summary = {"Project": str(project), "Files": len(opaque), "Types": dict(sorted(counts.items())),
               "Seconds": round(time.monotonic() - started, 1),
               "Limit": "format %d single-object %s metadata only, shared trees expanded; object data only hashed"
                        % (FORMAT, "/".join(TYPES))}
    return opaque, summary


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--project", required=True)
    ap.add_argument("--out", required=True, help="the audit (path -> hash); private, game-derived file list")
    ap.add_argument("--summary")
    a = ap.parse_args()
    try:
        opaque, summary = audit(a.project)
    except ValueError as error:
        sys.exit("[opaque audit] " + str(error))
    Path(a.out).write_text(json.dumps(opaque, indent=1) + "\n")
    if a.summary:
        Path(a.summary).write_text(json.dumps(summary, indent=1) + "\n")
    print("opaque audit: %d native assets, %s (%.1f s)" % (summary["Files"], summary["Types"], summary["Seconds"]), flush=True)


if __name__ == "__main__":
    main()
