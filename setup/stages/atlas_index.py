"""setup/stages/atlas_index.py - write the sprite index of every SpriteAtlas (<atlas>.spriteatlas.pcatlas.asset).

Why: the rebuilt atlases (stage atlases) list their packed sprites in m_PackedSprites + m_PackedSpriteNamesToIndex and the packer is
off; every sprite keeps its own page texture (stage untag). Unity 6.7 dropped those two fields from the SpriteAtlas format: it loads
such an atlas without sprites and builds it into its bundle alone, so SpriteAtlas.GetSprite finds nothing. This stage copies the
list into a PcPlatform.PcSpriteAtlasIndex asset next to each atlas; the build (winbuild_plan.py) puts it into the atlas's bundle and
PcPlatform.PcAtlas.GetSprite reads it (Unity 6.7 and newer; older versions keep using the atlas). Reads the .spriteatlas text, so
it works in any editor version and needs no Unity run. Writes only *.pcatlas.asset (+ .meta); an unchanged index is not rewritten.

usage: python -I setup/stages/atlas_index.py
"""
import hashlib, os, re, sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402
from script_bindings import script_reference  # noqa: E402

SUFFIX = ".pcatlas.asset"
SCRIPT_GUID = "58380710c37a4e259757d0c622ad5b69"     # Assets/Scripts/_Ours/PcPlatform/PcSpriteAtlasIndex.cs.meta
REF = re.compile(r"^  - (\{fileID: -?\d+, guid: [0-9a-f]{32}, type: \d+\})\s*$")


def block(lines, key):
    """the '  - ' items of the top-level list `  key:` (empty for `  key: []` or a missing key)"""
    out, inside = [], False
    for ln in lines:
        if ln.startswith("  " + key + ":"):
            inside = ln.rstrip().endswith(":")
            continue
        if inside:
            if ln.startswith("  - "):
                out.append(ln)
            else:
                break
    return out


ESCAPES = {"0": "\0", "a": "\a", "b": "\b", "t": "\t", "\t": "\t", "n": "\n", "v": "\v", "f": "\f", "r": "\r", "e": "\x1b",
           " ": " ", '"': '"', "/": "/", "\\": "\\", "N": "\x85", "_": "\xa0", "L": "\u2028", "P": "\u2029"}
DQ_ESCAPE = re.compile(r"\\(x[0-9a-fA-F]{2}|u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8}|.)", re.S)


def unquote(s):
    s = s.strip()
    if len(s) >= 2 and s[0] == s[-1] == "'":
        return s[1:-1].replace("''", "'")
    if len(s) >= 2 and s[0] == s[-1] == '"':
        # decode the YAML escapes only; every other character (a literal UTF-8 name) stays as it is
        return DQ_ESCAPE.sub(lambda m: chr(int(m.group(1)[1:], 16)) if len(m.group(1)) > 1 else ESCAPES.get(m.group(1), m.group(0)),
                             s[1:-1])
    return s


def needs_escape(c):
    return ord(c) < 0x20 or 0x7f <= ord(c) <= 0x9f or c in "\u2028\u2029"


def quote(s):
    """single-quoted YAML scalar; a name with control characters (a raw newline would break the line) is double-quoted with
    escapes instead"""
    if not any(needs_escape(c) for c in s):
        return "'%s'" % s.replace("'", "''")
    return '"%s"' % "".join("\\u%04x" % ord(c) if needs_escape(c) else "\\" + c if c in '"\\' else c for c in s)


def write_if_changed(path, text):
    """write through a temporary file and os.replace: a crash leaves the old index, and a link at `path` is replaced, never
    followed"""
    data = text.encode("utf-8")
    if os.path.isfile(path) and not os.path.islink(path):
        with open(path, "rb") as f:
            if f.read() == data:
                return False
    tmp = path + ".tmp"
    if os.path.lexists(tmp):
        os.remove(tmp)
    with open(tmp, "xb") as f:
        f.write(data)
    os.replace(tmp, path)
    return True


def main():
    written = same = empty = 0
    # after the setup's editor_mode the source is switched off: the index names the generated DLL's PcSpriteAtlasIndex
    script = "{fileID: %d, guid: %s, type: 3}" % script_reference(paths.PROJECT, "PcPlatform.PcSpriteAtlasIndex", SCRIPT_GUID)
    for dp, dn, fn in os.walk(paths.ASSETS):
        for f in sorted(fn):
            if not f.endswith(".spriteatlas"):
                continue
            p = os.path.join(dp, f)
            rel = os.path.relpath(p, paths.PROJECT).replace("\\", "/")
            lines = open(p, encoding="utf-8").read().split("\n")
            refs = block(lines, "m_PackedSprites")
            names = block(lines, "m_PackedSpriteNamesToIndex")
            if not refs:
                empty += 1
                continue
            if len(refs) != len(names):
                sys.exit("%s: %d packed sprites but %d names" % (rel, len(refs), len(names)))
            out = ["%YAML 1.1", "%TAG !u! tag:unity3d.com,2011:", "--- !u!114 &11400000", "MonoBehaviour:",
                   "  m_ObjectHideFlags: 0", "  m_CorrespondingSourceObject: {fileID: 0}", "  m_PrefabInstance: {fileID: 0}",
                   "  m_PrefabAsset: {fileID: 0}", "  m_GameObject: {fileID: 0}", "  m_Enabled: 1", "  m_EditorHideFlags: 0",
                   "  m_Script: " + script,
                   "  m_Name: %s" % (f + SUFFIX[:-len(".asset")]), "  m_EditorClassIdentifier: ", "  names:"]
            for n in names:
                out.append("  - " + quote(unquote(n[4:])))
            out.append("  sprites:")
            for r in refs:
                m = REF.match(r)
                if not m:
                    sys.exit("%s: unexpected m_PackedSprites item %r" % (rel, r))
                out.append("  - " + m.group(1))
            dst = p + SUFFIX
            guid = hashlib.md5(("bdsp-pcatlas:" + rel).encode("utf-8")).hexdigest()
            meta = ("fileFormatVersion: 2\nguid: %s\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 11400000\n"
                    "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % guid)
            changed = write_if_changed(dst, "\n".join(out) + "\n")
            changed = write_if_changed(dst + ".meta", meta) or changed
            if changed:
                written += 1
            else:
                same += 1
    print("atlas indexes: %d written, %d unchanged, %d atlases without packed sprites" % (written, same, empty))
    if written + same == 0:
        sys.exit("no atlas with packed sprites found under " + paths.ASSETS)
    print("atlas_index OK")


if __name__ == "__main__":
    main()
