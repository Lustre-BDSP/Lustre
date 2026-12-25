#!/usr/bin/env python3
"""Private references in the edit layer's comments and records: find them, and take them out.

The first version of the edit layer was written in a workspace that is not public (the Cpp2IL harness, the clean-room tree, the
records). Its comments cited private paths (work/..., verifier reports), private worktree
names and private commit hashes, which nobody can open from this repository. scrub() removes those citations from COMMENTS only -
`//` comments in .cs, `#` lines in .py/.sh/.tsv/.txt, prose in .md, and the free-text last column of the decision tables - line
by line (it never adds or removes a line, so compiled hook files keep their line numbers); code and data stay byte for byte.
find() lists what is left anywhere, code included (fix those by hand): under tools/editlayer all of the above, and in the
setup and Editor trees (ROOTS) what leaks anywhere - absolute home paths, this machine's login name (read from the
environment, never written here), private repository and worktree names.

  python3 -I tools/editlayer/private_refs.py [--fix]     list the references (exit 1 if any); --fix scrubs tools/editlayer
"""
import getpass
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.dirname(os.path.dirname(HERE))
# other committed trees: checked for leaks only (their own `work/` paths are code, not citations)
ROOTS = ("tools/source_workspace", "setup/lib", "setup/stages/editlayer.py", "setup/setup.py", "setup/editor.py",
         "setup/generated_editor.py", "setup/tests")

# private worktree names: uDPR-<urp|ingen|harness|gen|android|N>... (the public project's own name, uDPR, is fine)
WORKTREE = re.compile(r"\buDPR-(urp|ingen|harness|gen|android|\d)[\w.-]*")
WORKTREE_AS = {"ingen": "the earlier port", "harness": "the harness player"}
HASH = re.compile(r"\b(?:clean|verify|harness|records|cleanroom|at|base|commit)\s+[0-9a-f]{7,40}\b")
PATH = re.compile(r"(?<![<\w/])(?:work|lanes|analysis)/[^\s,;)\]]+")
REPORT = re.compile(r"(?<![<\w/])(?:[\w<>]+/)*(?:feedback|dropped)/[^\s,;)\]]+|\b[\w<>]+_round[\w<>-]*\.md\b|\b\w+/editlayer_notes\.md\b")
# a clean-room spec or interface cited by its private path: batch10/specs/X.spec.md, pilot6/interface/X.interface.md
SPEC = re.compile(r"(?<![<\w/])(batch|pilot|fast)(\d+)/(specs|interface|clean)/(?:[^\s,;)\]]*[^\s,;)\].])?")
# what leaks anywhere: absolute home paths, the login name, private repositories
ABSOLUTE = re.compile(r"(?<![\w<])(?:/var/home/|/home/|/run/media/|/Users/|/mnt/|[A-Za-z]:\\\\?Users\\\\?)(?!<)[^\s'\"`)\],;]+")
REPOS = re.compile(r"\b(?:Lustre-uDPR|cpp2il[-_]harness|lustre_editlayer_private)\b")
try:
    LOGIN = getpass.getuser()
except (KeyError, OSError):                         # no login name (a container's bare uid)
    LOGIN = ""
# a login that is an ordinary word would match prose everywhere: only a distinctive one is looked for (any case)
COMMON_LOGINS = {"root", "user", "admin", "runner", "build", "builder", "ubuntu", "debian", "fedora", "arch", "deck", "steam",
                 "test", "dev", "developer", "guest", "unity", "github", "vagrant", "docker", "jenkins", "ci", "pi"}
LOGIN_PATTERN = [r"(?i:(?<![\w.-])" + re.escape(LOGIN) + r"(?![\w.-]))"] if len(LOGIN) > 3 and LOGIN.lower() not in COMMON_LOGINS else []
LEAK = re.compile("|".join([r"\buDPR-(?:urp|ingen|harness|gen|android|\d)", ABSOLUTE.pattern, REPOS.pattern] + LOGIN_PATTERN))
FIND = re.compile("|".join(p.pattern for p in (LEAK, HASH, PATH, REPORT, SPEC)))

SKIP_DIRS = {"bin", "obj"}
SKIP_FILES = {"private_refs.py", "test_editlayer_private_refs.py"}       # they hold examples
TEXT = (".cs", ".tsv", ".txt", ".md", ".py", ".sh", ".json", ".keys")

CUT = "\x00"
# a run of removed references (joined by + , ;) with what surrounds it: the separator before, a preposition, the one after
AROUND = re.compile(r"(\s*)([,;:(])?(\s*)(?:\b(?:per|see|in|from|of|at)\s+)?\x00(?:\s*[+,;]\s*\x00|\x00)*(\s*)([,;:)+])?([ \t]*)")


def _join(m):
    before, left, right, after = m.group(1), m.group(2), m.group(5), m.group(6)
    rest = m.string[m.end():]
    more = bool(rest) and rest[0] != "\n"            # text follows on this line
    if left == "(" and right == ")":
        return after if more else ""                 # the whole bracket was citations
    if left == "(":
        return before + "("
    if right == ")":
        return ")" + after
    if left and right in (",", ";", ":"):
        return left + " "
    if left:
        return left + " " if more else ""
    if right in (",", ";"):
        return right + " "
    return " " if before and more else ("" if not more else before)


def _spec(m):
    return "its interface" if m.group(3) == "interface" else "the clean-room %s %s %s" % (
        m.group(1), m.group(2), "spec" if m.group(3) == "specs" else "sources")


def scrub_line(line):
    s = WORKTREE.sub(lambda m: WORKTREE_AS.get(m.group(1), "our uDPR port"), line)
    s = SPEC.sub(_spec, s)
    s = re.sub(r"\bwork/cleanroom/(\w+)/clean\b", r"the \1 clean sources", s)
    cut = HASH.sub(CUT, s)
    cut = PATH.sub(CUT, cut)
    cut = REPORT.sub(CUT, cut)
    if CUT in cut:
        s = AROUND.sub(_join, cut).replace(CUT, "")
    return s


# decision tables whose last column is a free-text reason (the build reads their first columns only)
FREE_TEXT = {"closed_edits.tsv", "held_out.tsv", "reviewed_overlap.tsv", "cleanroom_shipped.tsv",
             "inline_exclude.tsv", "phase2_keys.tsv", "known_unapplied.tsv"}


def _cs_comments(lines):
    """Per line, the comment spans of a C# file: the scanner gametext/literals.py uses (string state, verbatim strings across
    lines included, and /* */ comments), so text inside a string is never taken for a comment."""
    sys.path.insert(0, os.path.join(HERE, "gametext"))
    import literals as gametext
    spans, state = [], None
    for body in lines:
        _found, comments, state = gametext.tokens(body, state)
        spans.append(comments)
    return spans


def _py_comment_lines(text):
    """The lines (1-based) whose first token is a # comment in a Python file, or None when it does not tokenize (then nothing
    is scrubbed: find() reports what is left). A # line inside a string is no comment."""
    import io
    import tokenize
    lines = set()
    try:
        for tok in tokenize.generate_tokens(io.StringIO(text).readline):
            if tok.type == tokenize.COMMENT and not tok.line[:tok.start[1]].strip():
                lines.add(tok.start[0])
    except (tokenize.TokenError, IndentationError, SyntaxError):
        return None
    return lines


# a here-document operator (<< or <<-, never the here-string <<<) and its delimiter word, quoted or not
HEREDOC = re.compile(r"(?<!<)<<(?!<)(-?)\s*(['\"]?)([A-Za-z_]\w*)\2")


def scrub(text, name):
    """Scrub the comments of one file's text (name: its file name, which says what is comment)."""
    base, ext = os.path.basename(name), os.path.splitext(name)[1]
    out = []
    lines = text.splitlines(keepends=True)
    bodies = [line.rstrip("\r\n") for line in lines]
    cs = _cs_comments(bodies) if ext == ".cs" else None
    py = _py_comment_lines(text) if ext == ".py" else None
    heredoc = None                                   # a shell here-document's end marker while inside one: data, not comments
    for number, line in enumerate(lines):
        body = bodies[number]
        end = line[len(body):]
        if ext == ".md":
            body = scrub_line(body)
        elif ext == ".cs":
            for start, stop in reversed(cs[number]):
                # the /* and */ delimiters stay outside the scrubbed text (a path running into */ must not take it along)
                if body.startswith("/*", start):
                    start += 2
                if stop - start >= 2 and body.endswith("*/", 0, stop):
                    stop -= 2
                inner = scrub_line(body[start:stop])
                if inner != body[start:stop] and not inner.strip() and body.startswith("/*", start - 2):
                    inner = " "                        # (an emptied block comment reads /* */)
                body = body[:start] + inner + body[stop:]
        elif ext == ".py":
            if py is not None and number + 1 in py:
                body = scrub_line(body)
        elif ext == ".sh":
            if heredoc is not None:
                # the delimiter alone on its line, exactly (<<- also allows leading tabs)
                if (body.lstrip("\t") if heredoc[0] else body) == heredoc[1]:
                    heredoc = None
            elif body.lstrip().startswith("#"):
                body = scrub_line(body)
            else:
                m = HEREDOC.search(body)
                heredoc = (m.group(1) == "-", m.group(3)) if m else None
        elif ext in (".tsv", ".txt") and body.lstrip().startswith("#"):
            body = scrub_line(body)
        elif ext == ".tsv" and base in FREE_TEXT and "\t" in body:
            head, _, last = body.rpartition("\t")
            body = head + "\t" + scrub_line(last)
        out.append(body + end)
    return "".join(out)


def files(root=HERE):
    for d, dirs, names in os.walk(root):
        dirs[:] = [x for x in dirs if x not in SKIP_DIRS]
        for n in sorted(names):
            if n.endswith(TEXT) and n not in SKIP_FILES:
                yield os.path.join(d, n)


def find(root=HERE, roots=ROOTS):
    """(path, line, match) of every reference: all kinds under `root`, leaks only in `roots` (relative to the repository)."""
    hits = []
    others = []
    for r in roots:
        path = os.path.join(REPO_ROOT, r)
        others += [path] if os.path.isfile(path) else list(files(path))
    for pattern, paths in ((FIND, files(root)), (LEAK, others)):
        for f in paths:
            with open(f, encoding="utf-8", errors="replace") as fh:
                for i, line in enumerate(fh, 1):
                    for m in pattern.finditer(line):
                        hits.append((os.path.relpath(f, REPO_ROOT), i, m.group(0)))
    return hits


def main():
    if "--fix" in sys.argv[1:]:
        for f in files():
            with open(f, encoding="utf-8", newline="") as fh:
                text = fh.read()
            new = scrub(text, f)
            if new != text:
                with open(f, "w", encoding="utf-8", newline="") as fh:
                    fh.write(new)
                print("scrubbed " + os.path.relpath(f, HERE))
    hits = find()
    for f, i, m in hits:
        print("%s:%d: %s" % (f, i, m))
    print("%d private reference(s)" % len(hits))
    return 1 if hits else 0


if __name__ == "__main__":
    sys.exit(main())
