#!/usr/bin/env python3
"""Check the committed port (tools/editlayer/ported) for game code: what it may not hold (Lustre, 2026-12-11).

The port is our own source: the hooks and added members carry our and uDPR's (MIT) PC changes only, never the game's code.
This compares every file with the game's own code of the same type - the developer's generated assembly decompiled, which is
private and never committed - and reports each run of at least --min characters (whitespace removed, comments, `global::` and
`this.` ignored) that the file shares with it. Declarations are skipped: a hook must name the method and parameters it attaches to.
The manual hooks (tools/editlayer/manual) are checked the same way. Game texts are refused outright, in all of the edit
layer's code (gametext/literals.py: any literal found in the dump's string literal table, given with --metadata), and in the
rest of tools/ and setup/ (tests, docs, scripts, tables: non-ASCII text, key-shaped names and quoted sentences of the table)
except setup/data/lustre_edits/ (the phone-only base stage's shader edit records).

  python3 -I tools/editlayer/port_check.py --metadata <your dump's global-metadata.dat> --game-view <a source-workspace export of the GENERATED (not grafted) Assembly-CSharp,
      AssetAssistant and nn: Lustre.x86_64 --source-workspace --source-dll <generated dll> ...> [--game-view <another>]
  python3 -I tools/editlayer/port_check.py --metadata <...> --game-lines <tsv: type <tab> decompiled line, one per line>

Every file that shares code must be listed in ported/reviewed_overlap.tsv (stem, the largest shared size reviewed, why it is our
code). A file over its reviewed size, or not listed, fails the check (exit 1): rewrite it so it does not repeat the game's code
(e.g. an exit hook uses the original's value instead of restating its expression), or move it to held_out.tsv and the clean-room
protocol (docs/cleanroom/PROTOCOL.md). Run it after every refresh of the port and after editing a ported file.
"""
import argparse
import collections
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(HERE, "gametext"))
import literals as gametext  # noqa: E402
DECL = re.compile(r'(public|private|internal|protected|static|override|virtual|extern|unsafe|\[|enum |class |struct )')


def strip_comments(text):
    """The text without its // and /* */ comments, found by the C# scanner gametext/literals.py uses (string and char literals
    and block-comment boundaries respected: a // inside a string or a block comment is no comment of its own)."""
    out, state = [], None
    for line in text.split("\n"):
        _found, comments, state = gametext.tokens(line, state)
        last, kept = 0, []
        for start, end in comments:
            kept.append(line[last:start])
            last = end
        kept.append(line[last:])
        out.append("".join(kept))
    return "\n".join(out)


def squash(text):
    return re.sub(r'\s+', '', strip_comments(text).replace("global::", "").replace("this.", ""))


def _executable_part(x, depth=0):
    """(the executable part of a declaration line or None, the bracket depth after it): what follows its expression body's =>
    or its initialiser's = outside parentheses and brackets (not a parameter's default value); `depth` carries the brackets a
    declaration's earlier lines left open. String, char and comment contents are not looked at (a default "(" is no bracket)."""
    found, comments, _state = gametext.tokens(x)
    masked = list(x)
    for a, b in [(f[0], f[1]) for f in found] + list(comments):
        masked[a:b] = " " * (min(b, len(x)) - a)
    masked = re.sub(r"'(?:\\.|[^'\\])*'", lambda m: " " * len(m.group(0)), "".join(masked))
    for i, c in enumerate(masked):
        if c in "([<":
            depth += 1
        elif c in ")]>" and depth:
            depth -= 1
        elif c == "=" and depth == 0 and masked[i - 1:i] not in ("=", "!", "<", ">") and masked[i + 1:i + 2] != "=":
            return (x[i + 2:] if x[i + 1:i + 2] == ">" else x[i + 1:]), 0
    return None, depth


def statements_only(src):
    """The file without usings, namespaces and declarations (a declaration runs until a line ending in { ; } or )). A
    declaration's expression body (=> ...) and initialiser (= ...) stay: they are code, not the signature a hook must name."""
    keep, cont, in_code, depth = [], False, False, 0
    for line in src.splitlines():
        x = line.strip()
        if x.startswith(("using ", "namespace ")):
            continue
        if cont or DECL.match(x):
            if not cont:
                in_code, depth = False, 0
            if in_code:                                # an expression body or initialiser going on
                code = x
            elif x.startswith("["):                    # an attribute
                code = None
            else:
                code, depth = _executable_part(x, depth)
                in_code = code is not None
            if code:
                keep.append(code)
            cont = not x.endswith(("{", ";", "}", ")"))
            continue
        keep.append(line)
    return "\n".join(keep)


def load_game(views, lines):
    per_type = collections.defaultdict(list)
    for view in views:
        for root, _, files in os.walk(view):
            ns = os.path.relpath(root, view).replace(os.sep, ".")
            for f in files:
                if f.endswith(".cs"):
                    t = re.sub(r'_[0-9A-Fa-f]{8}$', '', f[:-3])
                    full = t if ns in (".", "_global") else ns + "." + t
                    text = open(os.path.join(root, f), encoding="utf-8", errors="replace").read()
                    if text.strip():                   # (an empty file is no game code: its type counts as not given)
                        per_type[full].append(text)
    for path in lines:
        for row in open(path, encoding="utf-8", errors="replace"):
            t, _, x = row.rstrip("\n").partition("\t")
            if x.strip():
                per_type[t].append(x)
    return per_type


def file_types(desc):
    types = set()
    for row in open(desc, encoding="utf-8").read().splitlines():
        c = row.split("\t")
        t = c[1] if c[0] == "type" else (c[1].split("::")[0] if len(c) > 1 else None)
        if t:
            types.add(re.split(r'[/+]', t)[0])
    return types


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--port", default=os.path.join(HERE, "ported"))
    ap.add_argument("--game-view", action="append", default=[])
    ap.add_argument("--game-lines", action="append", default=[])
    ap.add_argument("--min", type=int, default=40)
    ap.add_argument("--report", help="write every file's result here (tsv)")
    ap.add_argument("--metadata", required=True, help="global-metadata.dat of your own dump (the game-text check)")
    a = ap.parse_args()
    literals, _sha = gametext.table(a.metadata)
    if not a.game_view and not a.game_lines:
        sys.exit("port_check: give --game-view or --game-lines (your generated game code, decompiled)")
    k = a.min
    game = load_game(a.game_view, a.game_lines)
    if not any(line.strip() for lines in game.values() for line in lines):
        sys.exit("port_check: no game code loaded from --game-view / --game-lines (an empty or missing folder or file)")
    grams = {}

    def type_grams(t):
        if t not in grams:
            s = squash("\n".join(game.get(t, [])))
            grams[t] = {s[i:i + k] for i in range(len(s) - k + 1)}
        return grams[t]

    reviewed = {}
    rpath = os.path.join(a.port, "reviewed_overlap.tsv")
    if os.path.exists(rpath):
        for row in open(rpath, encoding="utf-8"):
            if row.startswith("#") or not row.strip():
                continue
            c = row.rstrip("\n").split("\t")
            reviewed[c[0]] = int(c[1])
    bad, rows, missing_types = [], [], 0
    parts = [(sub, os.path.join(a.port, sub)) for sub in ("hooks", "added")] + [("manual", os.path.join(HERE, "manual"))]
    for sub, part in parts:
        src_dir, desc_dir = os.path.join(part, "src"), os.path.join(part, "descriptors")
        for f in sorted(os.listdir(src_dir)):
            stem = f[:-3]
            src = open(os.path.join(src_dir, f), encoding="utf-8").read()
            types = file_types(os.path.join(desc_dir, stem + ".tsv"))
            if not any(t in game for t in types):
                missing_types += 1
            g = set().union(*[type_grams(t) for t in types]) if types else set()
            body = squash(statements_only(src))
            cov = [False] * len(body)
            for i in range(len(body) - k + 1):
                if body[i:i + k] in g:
                    for j in range(i, i + k):
                        cov[j] = True
            runs, i = [], 0
            while i < len(body):
                if cov[i]:
                    j = i
                    while j < len(body) and cov[j]:
                        j += 1
                    runs.append(body[i:j])
                    i = j
                else:
                    i += 1
            shared = sum(len(r) for r in runs)
            rows.append((sub, stem, len(body), shared, max((len(r) for r in runs), default=0)))
            if shared and shared > reviewed.get(stem, 0):
                bad.append("%s/%s: shares %d chars of its type's game code (reviewed: %s), e.g. %s" % (
                    sub, stem, shared, reviewed.get(stem, "no"), max(runs, key=len)[:100]))
    if a.report:
        with open(a.report, "w", encoding="utf-8") as w:
            w.write("part\tstem\tchars\tshared\tlongest\n")
            for r in rows:
                w.write("\t".join(map(str, r)) + "\n")
    print("port_check: %d files, %d share code with their type's game code (%d reviewed), %d of their types not in the game code given"
          % (len(rows), sum(1 for r in rows if r[3]), len(reviewed), missing_types))
    for path in gametext.code_files():
        for number, value in gametext.find(open(path, encoding="utf-8").read(), literals):
            bad.append("%s:%d: game text %r (gametext/literals.py --fix)" % (os.path.relpath(path, HERE), number, value[:40]))
    # the rest of tools/ and setup/ (tests, docs, scripts, tables): their own rule (gametext/literals.py find_any)
    code = {os.path.abspath(p) for p in gametext.code_files()}
    # one exemption: the phone-only base stage's edit records (hunks on uDPR's recovered shaders, setup/data/shaders)
    base_records = os.path.join(REPO, "setup", "data", "lustre_edits") + os.sep
    for path, _cs in gametext.text_files(REPO, ("tools", "setup")):
        if os.path.abspath(path) in code or os.path.abspath(path).startswith(base_records):
            continue
        try:
            text = open(path, encoding="utf-8").read()
        except UnicodeDecodeError:
            continue
        for number, value in gametext.find_any(text, literals):
            bad.append("%s:%d: game text %r (rewrite it)" % (os.path.relpath(path, REPO), number, value[:40]))
    for b in bad:
        print("  FAIL " + b)
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
