#!/usr/bin/env python3
"""The code map: docs/map/, one line for each source file with what it is for, taken from the file's own first description.

    python3 tools/code_map.py            write docs/map/
    python3 tools/code_map.py --check    exit 1 when it is not up to date (tools/tests/test_code_map.py)

To change a line, change the description in the file."""
import ast
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs" / "map"
CODE = "Assets/Scripts/_Ours"
# page: (title, folder, with its subfolders)
PAGES = {
    "platform": ("The game's PC and phone layer", CODE + "/PcPlatform", True),
    "player": ("The player around the game: first start, data files, settings", CODE + "/Player/PcPlatform", True),
    "graft": ("Joining our code to the game's generated code", CODE + "/Player/Graft", True),
    "converter": ("The converter that reads the user's own game files", CODE + "/Player/Converter", True),
    "features": ("Game features", CODE, True),
    "editor": ("Unity Editor tools and builders", "Assets/Editor", True),
    "setup": ("The setup and the release", "setup", True),
    "tools": ("Tools and their tests", "tools", True),
}
LEFT_OUT = ("setup/tests/", "tools/tests/", "tools/editlayer/ported/", "tools/editlayer/manual/", "tools/editlayer/cleanroom/", "tools/water/", "Assets/Editor/BdspProbe/")
LONGEST = 170


def sentence(text):
    text = re.sub(r"<see(?:also)?\s+c?ref=\"(?:[A-Z]:)?([^\"]+)\"\s*/>", r"\1", text)
    text = re.sub(r"<[^>]+>", "", text).replace("&lt;", "<").replace("&gt;", ">").replace("&amp;", "&")
    text = " ".join(text.split())
    # (what every file of a folder says about itself is no description)
    text = re.sub(r"^PC platform layer( \([^)]*\))?\s*[:.,-]?\s*|\s*\bNOT shipped code\.?", lambda m: (m[1] or "").strip() + " " if m[1] else "", text).strip()
    # the first sentence that says something: a few words ("Multiplayer.") take the next one along
    for end in re.finditer(r"(?<!e\.g)(?<!i\.e)[.:;](?= [A-Z(\"]|$)", text):
        if end.start() >= 36:
            text = text[:end.start()]
            break
    return text if len(text) <= LONGEST else text[:LONGEST].rsplit(" ", 1)[0] + " ..."


def described(path):
    text = path.read_text(encoding="utf-8-sig", errors="replace")
    if path.suffix == ".py":
        try:
            return sentence(ast.get_docstring(ast.parse(text)) or "")
        except SyntaxError:
            return ""
    # the comment above the file's own type (or its first type), else the first comment of the file
    types = list(re.finditer(r"^[ \t]*(?:(?:public|internal|private|static|sealed|abstract|partial|unsafe|readonly|new) )*(?:class|struct|interface|enum|record) (\w+)", text, re.M))
    own = [t for t in types if t[1] == path.name.split(".")[0]] or types[:1]
    if own:
        above = []
        for line in reversed(text[:own[0].start()].splitlines()):
            line = line.strip()
            if line.startswith("//"):
                above.insert(0, line.lstrip("/"))
            elif above or not (line.startswith("[") or line.startswith("#")):
                break
        if above:
            return sentence("\n".join(above))
    found = re.search(r"((?:^[ \t]*//.*\n)+)", text, re.M)
    return sentence(re.sub(r"^[ \t]*//+", "", found[1], flags=re.M)) if found and (not types or found.start() < types[0].end() + 200) else ""


def files(folder, deep):
    taken = [p + "/" for _, p, _ in PAGES.values() if p != folder and p.startswith(folder + "/")]
    found = (ROOT / folder).rglob("*") if deep else (ROOT / folder).iterdir()
    for path in sorted(found, key=lambda p: p.as_posix()):          # (Windows paths compare without regard to case)
        name = path.relative_to(ROOT).as_posix()
        if path.suffix in (".cs", ".py") and not name.startswith(LEFT_OUT) and not any(name.startswith(t) for t in taken) \
                and not {"vendor", "__pycache__", "bin", "obj"} & set(name.split("/")) and path.is_file():
            yield path, name


def pages():
    made, index = {}, ["# Code map", "", "One line for each source file, made by `tools/code_map.py` from the files' own descriptions. Search here before the source.", "",
                       "| Page | Folder | Files |", "|---|---|---|"]
    for page, (title, folder, deep) in PAGES.items():
        lines, last, count = ["# " + title, "", "`%s`" % folder], None, 0
        for path, name in files(folder, deep):
            inside = path.parent.relative_to(ROOT / folder).as_posix()
            if inside != last:
                lines += ["", "## " + ("(this folder)" if inside == "." else inside), ""]
                last = inside
            what = described(path)
            size = path.stat().st_size // 1024
            lines.append("- `%s`%s%s" % (path.name, " (%d kB)" % (size // 10 * 10) if size >= 60 else "", ": " + what if what else ""))
            count += 1
        made[page + ".md"] = "\n".join(lines) + "\n"
        index.append("| [%s](%s.md) | `%s` | %d |" % (title, page, folder, count))
    index += ["", "Not in the map: the tests (`setup/tests`, `tools/tests`: named after what they check), the changes to the game's code",
              "(`tools/editlayer`: one file for each method or type, named after it) and other people's code (`Packages`, `vendor` folders)."]
    made["README.md"] = "\n".join(index) + "\n"
    return made


def main():
    made = pages()
    if "--check" in sys.argv[1:]:
        old = [n for n, t in made.items() if not (OUT / n).is_file() or (OUT / n).read_text(encoding="utf-8") != t]
        if old:
            print("docs/map is not up to date (%s): run python3 tools/code_map.py" % ", ".join(old))
        return 1 if old else 0
    OUT.mkdir(parents=True, exist_ok=True)
    for name, text in made.items():
        (OUT / name).write_text(text, encoding="utf-8", newline="\n")
    print("%d pages, %d bytes" % (len(made), sum(map(len, made.values()))))
    return 0


if __name__ == "__main__":
    sys.exit(main())
