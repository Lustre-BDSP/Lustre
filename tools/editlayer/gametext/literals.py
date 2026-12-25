#!/usr/bin/env python3
"""The game's own texts in the edit layer: by index only (Lustre, 2026-12-11).

The repository may hold indices and hashes of game content, never the content. A string the edit layer's code uses that is
also in the game's string literal table (label keys, asset paths, log text, a shipped constant) is written as
global::PcPlatform.PcGameText.Lit(<index>). At run time PcGameText reads the texts the player's first start (or, in the Editor,
setup's editor_mode stage) took from the user's own global-metadata.dat; gametext/game_literals.txt lists the indices, with
the metadata's SHA-256.

A game text is a literal found in that table that has a non-ASCII character or at least MIN characters: shorter ASCII ones
are format tokens ("D2", "/", "00"). Checked and converted: the code that compiles into the patch assembly (CODE_DIRS). In
comments a quoted game text loses its quotes when it is one word and is replaced by "<a game text>" otherwise.

  python3 -I tools/editlayer/gametext/literals.py --metadata <the dump's global-metadata.dat>          check (exit 1 on a match)
  python3 -I tools/editlayer/gametext/literals.py --metadata <...> --fix                                 convert, rewrite the list
  python3 -I tools/editlayer/gametext/literals.py --metadata <...> --dir <folder> [--dir ...]            check other C# folders
"""
import argparse
import hashlib
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
EDITLAYER = os.path.dirname(HERE)
CODE_DIRS = ("ported", "manual", "cleanroom", "api_retarget", "dvt")
LIST = os.path.join(HERE, "game_literals.txt")
HASHES = "game_literals_sha256.txt"            # beside the list: <index> <tab> SHA-256 of the text (another edition's metadata)
MIN = 4
LOOKUP = "global::PcPlatform.PcGameText.Lit(%d)"
LIT_CALL = re.compile(r"\bPcGameText\.Lit\((\d+)\)")
ESCAPES = {"n": "\n", "t": "\t", "r": "\r", "0": "\0", "\\": "\\", '"': '"', "'": "'", "a": "\a", "b": "\b", "f": "\f",
           "v": "\v"}
ACCESS = re.compile(r"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|internal|protected|new)\s+)+const\s+string\b")


def read_table(raw, where="global-metadata.dat"):
    """The texts of an IL2CPP v24 global-metadata.dat's string literal table, by index."""
    sanity, version, offset, size, data, _ = struct.unpack_from("<IiIIII", raw, 0)
    if sanity != 0xFAB11BAF or version != 24:
        raise ValueError("%s is not an IL2CPP v24 global-metadata.dat" % where)
    texts = []
    for i in range(size // 8):
        length, at = struct.unpack_from("<Ii", raw, offset + 8 * i)
        texts.append(raw[data + at:data + at + length].decode("utf-8"))
    return texts


def text_hash(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def table(path):
    """{text: first index} of an IL2CPP v24 global-metadata.dat's string literal table, and the file's SHA-256."""
    with open(path, "rb") as stream:
        raw = stream.read()
    first = {}
    for i, text in enumerate(read_table(raw, path)):
        first.setdefault(text, i)
    return first, hashlib.sha256(raw).hexdigest()


def write_texts(metadata, list_path, out):
    """The texts of the listed indices from the user's own metadata -> `out` (`<index> <tab> <escaped text>` per line, the
    format PcGameText reads; what the player's first start writes as <data>/code/game_texts.txt). The indices are the
    listed metadata's (Brilliant Diamond's); another edition's metadata (Shining Pearl) is matched through each text's
    SHA-256 (HASHES beside the list). Returns (texts written, listed texts the metadata does not have)."""
    with open(metadata, "rb") as stream:
        raw = stream.read()
    with open(list_path, encoding="utf-8") as stream:
        rows = stream.read().split()
    if rows[:1] != ["metadata"]:
        raise ValueError("%s is not a game text list" % list_path)
    texts = read_table(raw, metadata)
    indices = [int(i) for i in rows[2:]]
    if rows[1] == hashlib.sha256(raw).hexdigest():
        found = {i: texts[i] for i in indices}
    else:                                              # another edition: the same texts at other indices
        by_hash = {}
        for text in texts:
            by_hash.setdefault(text_hash(text), text)
        with open(os.path.join(os.path.dirname(list_path), HASHES), encoding="utf-8") as stream:
            wanted = dict(line.rstrip("\n").split("\t") for line in stream if line.strip())
        found = {i: by_hash[wanted[str(i)]] for i in indices if wanted.get(str(i)) in by_hash}
    lines = ["%d\t%s\n" % (i, t.replace("\\", "\\\\").replace("\n", "\\n").replace("\r", "\\r")) for i, t in sorted(found.items())]
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out + ".part", "w", encoding="utf-8", newline="") as stream:
        stream.write("".join(lines))
    os.replace(out + ".part", out)
    return len(found), len(indices) - len(found)


def unescape(s):
    out, i = [], 0
    while i < len(s):
        if s[i] == "\\" and i + 1 < len(s):
            c = s[i + 1]
            if c == "u":
                out.append(chr(int(s[i + 2:i + 6], 16))); i += 6; continue
            if c == "U":
                out.append(chr(int(s[i + 2:i + 10], 16))); i += 10; continue
            if c == "x":
                j = i + 2
                while j < len(s) and j < i + 6 and s[j] in "0123456789abcdefABCDEF":
                    j += 1
                out.append(chr(int(s[i + 2:j], 16))); i = j; continue
            out.append(ESCAPES.get(c, c)); i += 2; continue
        out.append(s[i]); i += 1
    return "".join(out)


def game_text(value, literals):
    """In the game's table and not a short ASCII format token: any text with a non-ASCII character counts at any length."""
    return value in literals and (len(value) >= MIN or any(ord(c) > 127 for c in value))


WORD = re.compile(r"[A-Za-z_][A-Za-z0-9_]*\Z")


def unquote(match, literals):
    """A game text quoted in a comment: a single word loses its quotes (prose naming a word), any other text is replaced."""
    value = match.group(1)
    if not game_text(value, literals):
        return match.group(0)
    return value if WORD.match(value) else '"<a game text>"'


def _verbatim_end(line, j):
    """The index of a verbatim string's closing quote at or after j, or -1 (it goes on to the next line)."""
    n = len(line)
    while j < n:
        if line[j] == '"':
            if line[j + 1:j + 2] == '"':
                j += 2
                continue
            return j
        j += 1
    return -1


def _interpolated_end(line, j, verbatim, found):
    """The index of an interpolated string's closing quote at or after j, or -1 (it goes on to the next line). The string
    literals inside its holes ({...}) are appended to `found` as literals of their own (a nested interpolated one too)."""
    n, depth = len(line), 0
    nested = []
    while j < n:
        c = line[j]
        if depth == 0:
            if c == '"':
                if verbatim and line[j + 1:j + 2] == '"':
                    j += 2
                    continue
                found.extend(nested)
                return j
            if c == "\\" and not verbatim:
                j += 2
                continue
            if c == "{":
                if line[j + 1:j + 2] == "{":
                    j += 2
                    continue
                depth = 1
            j += 1
            continue
        # in a hole: code, with literals of its own
        if c == "'":
            j += 1
            while j < n and line[j] != "'":
                j += 2 if line[j] == "\\" else 1
            j += 1
            continue
        if c in '@$"':
            k = j
            while k < n and line[k] in "@$":
                k += 1
            if k < n and line[k] == '"':
                prefix = line[j:k]
                if "$" in prefix:
                    e = _interpolated_end(line, k + 1, "@" in prefix, nested)
                    kind = "verbatim" if "@" in prefix else "interpolated"
                elif "@" in prefix:
                    e, kind = _verbatim_end(line, k + 1), "verbatim"
                else:
                    e, kind = k + 1, "regular"
                    while e < n and line[e] != '"':
                        e += 2 if line[e] == "\\" else 1
                    e = e if e < n else -1
                if e < 0:
                    return -1
                nested.append((j, e + 1, kind, line[k + 1:e]))
                j = e + 1
                continue
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
        j += 1
    if verbatim and depth == 0:                        # a $@ string going on to the next line: its holes so far are done
        found.extend(nested)
    return -1


def tokens(line, state=None):
    """One line's string literals and comments, given the state the previous line left (None, "block": inside /* */,
    "verbatim": inside a multi-line verbatim string). Returns (literals, comments, state after the line): literals are
    (start, end, kind, body) - kind "regular", "verbatim" (@ / $@ / @$) or "interpolated" ($) - and comments (start, end)
    spans of // and /* */ comments. Char literals are skipped."""
    found, comments, i, n = [], [], 0, len(line)
    if state == "block":
        e = line.find("*/")
        if e < 0:
            return found, [(0, n)], "block"
        comments.append((0, e + 2))
        i = e + 2
    elif state == "verbatim":
        e = _verbatim_end(line, 0)
        if e < 0:
            return [(0, n, "verbatim", line)], comments, "verbatim"
        found.append((0, e + 1, "verbatim", line[:e]))
        i = e + 1
    while i < n:
        c = line[i]
        if c == "/" and line[i + 1:i + 2] == "/":
            comments.append((i, n))
            return found, comments, None
        if c == "/" and line[i + 1:i + 2] == "*":
            e = line.find("*/", i + 2)
            if e < 0:
                comments.append((i, n))
                return found, comments, "block"
            comments.append((i, e + 2))
            i = e + 2
            continue
        if c == "'":
            j = i + 1
            while j < n and line[j] != "'":
                j += 2 if line[j] == "\\" else 1
            i = j + 1
            continue
        if c in '@$"':
            k = i
            while k < n and line[k] in "@$":
                k += 1
            if k < n and line[k] == '"' and (k == i or not (line[i - 1:i].isalnum() or line[i - 1:i] == "_")):
                prefix = line[i:k]
                j = _interpolated_end(line, k + 1, "@" in prefix, found) if "$" in prefix else -1
                if j >= 0:
                    found.append((i, j + 1, "verbatim" if "@" in prefix else "interpolated", line[k + 1:j]))
                elif "@" in prefix and "$" in prefix:   # an interpolated verbatim string going on to the next line (its holes'
                    found.append((i, n, "verbatim", line[k + 1:]))     # quotes are no end; its later lines are verbatim text)
                    return found, comments, "verbatim"
                elif "@" in prefix:
                    j = _verbatim_end(line, k + 1)
                    if j < 0:
                        found.append((i, n, "verbatim", line[k + 1:]))
                        return found, comments, "verbatim"
                    found.append((i, j + 1, "verbatim", line[k + 1:j]))
                else:
                    j = k + 1
                    while j < n and line[j] != '"':
                        j += 2 if line[j] == "\\" else 1
                    found.append((i, j + 1, "interpolated" if prefix else "regular", line[k + 1:j]))
                i = j + 1
                continue
        i += 1
    return found, comments, None


def value_of(kind, body):
    return body.replace('""', '"') if kind == "verbatim" else unescape(body)


QUOTED = re.compile(r'"([^"\n]*)"')
# a bare game key in a comment: a label, sequence, asset or shader name has an inner _ or / (AB_menu_12, Fx/Glow); a plain
# word or a .NET type name the table also holds (Int32, sha256, .ctor) is prose, not a game text
TOKEN = re.compile(r"[\w./:-]+")
KEY = re.compile(r"[A-Za-z0-9][_/][A-Za-z0-9]")


def comment_keys(comment, literals):
    """[(start, end, text)] of the bare game keys in a comment."""
    found = []
    for m in TOKEN.finditer(comment):
        token = m.group(0)
        text = token.strip(".:/-")
        # the whole token, else its dotted parts (a key followed by a member: `<key>.Length`)
        for part in [text] + (text.split(".") if "." in text else []):
            if KEY.search(part) and game_text(part, literals):
                start = m.start() + token.index(part)
                found.append((start, start + len(part), part))
                break
    return found


def replace_keys(comment, literals):
    for start, end, _text in reversed(comment_keys(comment, literals)):
        comment = comment[:start] + "<a game text>" + comment[end:]
    return comment


TYPE_HEAD = re.compile(r"\b(?:class|struct|interface|record)\s+@?[A-Za-z_]")


class Braces:
    """Which braces a C# file is inside, line by line (code only: literals and comments blanked): a type's body or any other
    block. A declaration whose innermost brace is a type's body is a field."""

    def __init__(self):
        self.stack, self.head = [], ""

    def feed(self, code, upto=None):
        """Follow `code` (one line, literals and comments blanked) up to `upto`; returns True when that point is in a type's
        body. Without `upto` the whole line is taken in."""
        stack, head = list(self.stack), self.head
        for c in code[:upto]:
            if c == "{":
                stack.append("type" if TYPE_HEAD.search(head) else "block")
                head = ""
            elif c == "}":
                if stack:
                    stack.pop()
                head = ""
            elif c == ";":
                head = ""
            else:
                head += c
        if upto is None:
            self.stack, self.head = stack, head[-200:]
        return bool(stack) and stack[-1] == "type"


CHAR = re.compile(r"'(?:\\.|[^'\\])*'")


def _blank(line, spans):
    chars = list(line)
    for a, b in spans:
        chars[a:b] = " " * (min(b, len(line)) - a)
    return "".join(chars)


def to_lookups(text, literals, used):
    """Every regular string literal that is a game text -> PcGameText.Lit(<index>); a `const string` that held one becomes a
    static readonly field (or a plain local); a game text quoted in a comment is unquoted or replaced. Returns the new text."""
    lines, state = [], None
    braces = Braces()
    for line in text.split("\n"):
        found, comments, state = tokens(line, state)
        code_only = _blank(line, [(a, b) for a, b, _k, _b in found] + list(comments))
        code_only = CHAR.sub(lambda m: " " * len(m.group(0)), code_only)   # ('}' is no brace: tokens skips char literals)
        const = re.search(r"\bconst\s+string\b", code_only)
        field = braces.feed(code_only, const.start()) if const else False
        braces.feed(code_only)
        spans = sorted([(a, b, "literal", (kind, body)) for a, b, kind, body in found] + [(a, b, "comment", None) for a, b in comments])
        out, last, changed, first_comment = [], 0, False, None
        for start, end, what, payload in spans:
            if start < last:                           # a literal in an interpolation hole: done with its string below
                continue
            out.append(line[last:start])
            piece = line[start:end]
            if what == "comment":
                if first_comment is None:
                    first_comment = sum(map(len, out))
                piece = replace_keys(QUOTED.sub(lambda m: unquote(m, literals), piece), literals)
            elif payload[0] == "regular" and game_text(value_of(*payload), literals):
                value = value_of(*payload)
                used.add(literals[value])
                piece, changed = LOOKUP % literals[value], True
            else:                                      # the regular literals in this string's holes, at any depth
                inner = [(a, b, p) for a, b, w, p in spans if w == "literal" and start < a and b <= end]
                for a, b, p in reversed(inner):            # (regular literals never nest, so the spans do not overlap)
                    if p[0] == "regular" and game_text(value_of(*p), literals):
                        used.add(literals[value_of(*p)])
                        piece, changed = piece[:a - start] + LOOKUP % literals[value_of(*p)] + piece[b - start:], True
            out.append(piece)
            last = end
        new = "".join(out) + line[last:]
        if changed:
            code_end = len(new) if first_comment is None else first_comment
            code = new[:code_end]
            if re.search(r"\bconst\s+string\b", code):
                code = re.sub(r"\bconst\s+string\b", "static readonly string" if field or ACCESS.match(code) else "string", code,
                              count=1)
            new = code + new[code_end:]
        lines.append(new)
    return "\n".join(lines)


def find(text, literals):
    """[(line number, text)] of every game text still in the file: in a literal of any kind, or quoted or a bare key
    (comment_keys) in a comment."""
    hits, state = [], None
    open_parts = None                                  # a multi-line verbatim string so far: (first line, [its lines])
    for number, line in enumerate(text.split("\n"), 1):
        before = state
        found, comments, state = tokens(line, state)
        for index, (_start, _end, kind, body) in enumerate(found):
            if game_text(value_of(kind, body), literals):
                hits.append((number, value_of(kind, body)))
            # the whole value of a verbatim string that spans lines (each line is also checked on its own, above)
            continues = index == 0 and before == "verbatim"
            goes_on = index == len(found) - 1 and state == "verbatim"
            if continues and open_parts is not None:
                open_parts[1].append(body)
            elif goes_on:
                open_parts = (number, [body])
            if open_parts is not None and continues and not goes_on:
                whole = value_of("verbatim", "\n".join(open_parts[1]))
                for value in dict.fromkeys((whole, whole.replace("\r\n", "\n"))):
                    if game_text(value, literals):
                        hits.append((open_parts[0], value))
                open_parts = None
        for start, end in comments:
            hits += [(number, m.group(1)) for m in QUOTED.finditer(line[start:end]) if game_text(m.group(1), literals)]
            hits += [(number, text) for _s, _e, text in comment_keys(line[start:end], literals)]
    return hits


SINGLE = re.compile(r"'([^'\n]{2,})'")
NON_ASCII = re.compile(r"[^\x00-\x7f]+")
OTHER_FILES = (".py", ".md", ".txt", ".tsv", ".json", ".sh", ".ps1", ".cmd", ".yml", ".yaml", ".xml", ".asmdef", ".props",
               ".targets", ".csproj", ".shader", ".hlsl", ".cginc", ".uss", ".uxml", ".ini", ".cfg", ".toml")


def _value(quoted):
    try:
        return unescape(quoted)
    except ValueError:                                 # not an escape (a Windows path in a doc)
        return quoted


# Unity's own names the game's table also holds: no game content (find_any only)
ENGINE_NAMES = {"unity_GUIZTestMode", "Library/ScriptAssemblies/Assembly-CSharp-Editor.dll"}


def scrub_text(text, literals):
    """A table or doc copied from elsewhere (not C#): every game text find_any sees -> "<a game text>"."""
    lines = []
    for line in text.split("\n"):
        found = sorted({v for _n, v in find_any(line, literals)}, key=len, reverse=True)
        for value in found:
            line = line.replace(value, "<a game text>")
        lines.append(line)
    return "\n".join(lines)


def find_any(text, literals):
    """find() for a file that is not C# (a test, doc or script), where quoted short words ('utf-8', 'origin') are the file's
    own: a game text there is non-ASCII text, a key-shaped name (comment_keys) or a quoted sentence (three words or more)."""
    hits = []
    for number, line in enumerate(text.split("\n"), 1):
        values = [m.group(0) for m in NON_ASCII.finditer(line)]
        values += [v for v in (_value(m.group(1)) for pattern in (QUOTED, SINGLE) for m in pattern.finditer(line))
                   if len(v.split()) >= 3 or any(ord(c) > 127 for c in v)]
        values += [t for _s, _e, t in comment_keys(line, literals)]
        hits += [(number, v) for v in dict.fromkeys(values) if game_text(v, literals) and v not in ENGINE_NAMES]
    return hits


def text_files(root, dirs):
    """Every text file of these folders: (path, is C#)."""
    for d in dirs:
        for dirpath, subdirs, names in os.walk(os.path.join(root, d)):
            subdirs[:] = [x for x in subdirs if x not in ("__pycache__", ".git")]
            for name in sorted(names):
                if name.endswith(".cs") or name.endswith(OTHER_FILES):
                    yield os.path.join(dirpath, name), name.endswith(".cs")


def code_files(root=EDITLAYER, dirs=CODE_DIRS):
    for d in dirs:
        for dirpath, _dirs, names in os.walk(os.path.join(root, d)):
            for name in sorted(names):
                if name.endswith(".cs"):
                    yield os.path.join(dirpath, name)


def write_list(sha, literals, root=EDITLAYER):
    """gametext/game_literals.txt: the metadata's SHA-256, then every index the code looks up; and beside it HASHES, each
    index's text as its SHA-256 (no text): how another edition's metadata finds the same texts."""
    used = set()
    for path in code_files(root):
        used.update(int(i) for i in LIT_CALL.findall(open(path, encoding="utf-8").read()))
    by_index = {i: t for t, i in literals.items()}
    with open(os.path.join(root, "gametext", "game_literals.txt"), "w", encoding="utf-8", newline="\n") as stream:
        stream.write("metadata %s\n" % sha + "".join("%d\n" % i for i in sorted(used)))
    with open(os.path.join(root, "gametext", HASHES), "w", encoding="utf-8", newline="\n") as stream:
        stream.write("".join("%d\t%s\n" % (i, text_hash(by_index[i])) for i in sorted(used)))
    return len(used)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--metadata", required=True, help="global-metadata.dat of your own dump")
    ap.add_argument("--fix", action="store_true", help="convert in place and rewrite gametext/game_literals.txt")
    ap.add_argument("--dir", action="append", help="check these folders' text files (C#, tests, docs, scripts) instead of "
                    "the edit layer's code (no --fix)")
    a = ap.parse_args()
    if a.dir and a.fix:
        ap.error("--fix converts the edit layer's code only")
    literals, sha = table(a.metadata)
    first = open(LIST, encoding="utf-8").readline().split()
    if first[1:] and first[1] != sha:
        sys.exit("gametext: game_literals.txt is for another metadata (%s...) - give the dump it was made from" % first[1][:12])
    left, changed = [], 0
    files = text_files(os.getcwd(), a.dir) if a.dir else ((p, True) for p in code_files())
    for path, _csharp in files:
        try:
            text = open(path, encoding="utf-8").read()
        except UnicodeDecodeError:
            continue
        if a.dir:                                      # outside the game code: tests, docs, tools (find_any's rule)
            left += [(os.path.relpath(path, os.getcwd()), n, v) for n, v in find_any(text, literals)]
            continue
        if a.fix:
            new = to_lookups(text, literals, set())
            if new != text:
                with open(path, "w", encoding="utf-8", newline="") as stream:
                    stream.write(new)
                changed, text = changed + 1, new
        left += [(os.path.relpath(path, os.getcwd() if a.dir else EDITLAYER), n, v) for n, v in find(text, literals)]
    if a.fix:
        print("gametext: %d files converted, %d indices listed" % (changed, write_list(sha, literals)))
    for path, number, value in left[:40]:
        print("  game text: %s:%d %r" % (path, number, value[:60]))
    where = ", ".join(a.dir) if a.dir else "the edit layer's code"
    if left:
        print("gametext: %d game texts in %s%s" % (len(left), where, "" if a.dir else " (rewrite them by hand)"))
        raise SystemExit(1)
    print("gametext: no game text in " + where)


if __name__ == "__main__":
    main()
