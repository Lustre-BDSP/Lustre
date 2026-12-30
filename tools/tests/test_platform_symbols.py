"""The game side of Lustre is compiled once (the edit layer, with tools/editlayer/player_defines.txt) and goes into every desktop
package. A compile-time platform symbol there means the system the bundle was compiled for, not the one the game runs on: Windows
players lost XInput, the native keyboard dialog and more that way (2026-12-11 to 2026-12-23). Game-side code asks PcSystem at run time,
and what it uses of Lustre.Player (compiled for each system) must exist on all of them.
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
OURS = ROOT / "Assets/Scripts/_Ours"
PLAYER = OURS / "Player"
EDITLAYER = ROOT / "tools/editlayer"
# UNITY_STANDALONE alone and UNITY_EDITOR stay allowed. The phones get the same compiled code as the desktops (2026-12-28: Android's multicast lock
# was never taken, because its code stood under UNITY_ANDROID here).
SYMBOL = re.compile(r"\b(?:UNITY|PLATFORM)_STANDALONE_(?:WIN|LINUX|OSX)\w*|\bUNITY_EDITOR_(?:WIN|LINUX|OSX)\w*|\bPLATFORM_SUPPORTS_\w+")
PHONE = re.compile(r"\bUNITY_(?:ANDROID|IOS|IPHONE)\b")
ALLOWED = {}            # path relative to the repository -> why this file needs a symbol (none does)
SYSTEMS = {"Linux": "LINUX", "Windows": "WIN", "macOS": "OSX"}


def game_side():
    """The sources of the edit layer: EditLayerBuild's _Ours files and the hooks, added members and clean-room methods."""
    ours = [p for p in OURS.rglob("*.cs") if not re.search(r"/_Ours/(Player|Wwise|DevTools)/|/Editor/", p.as_posix())]
    return sorted(ours + [p for p in EDITLAYER.rglob("*.cs") if "devtools" not in p.relative_to(EDITLAYER).parts])


def read(path):
    return path.read_text(encoding="utf-8-sig", errors="replace")


def conditions(text):
    """(line number, expression) of every #if / #elif."""
    for number, line in enumerate(text.splitlines(), 1):
        m = re.match(r"\s*#\s*(?:if|elif)\b(.*)", line)
        if m:
            yield number, m.group(1).split("//")[0]


def holds(expression, symbols):
    words = re.sub(r"[A-Za-z_]\w*", lambda m: " True " if m.group() == "true" or m.group() in symbols else " False ", expression)
    return bool(eval(words.replace("&&", " and ").replace("||", " or ").replace("!=", " is not ").replace("==", " is ")
                     .replace("!", " not ").strip(), {"__builtins__": {}}))


def preprocess(text, symbols):
    """The lines the compiler sees with these symbols."""
    out, stack = [], []             # stack: [this branch is on, a branch was taken, the outer region is on]
    for line in text.splitlines():
        m = re.match(r"\s*#\s*(if|elif|else|endif)\b(.*)", line)
        if not m:
            if all(s[0] for s in stack) and not re.match(r"\s*#", line):
                out.append(line)
            continue
        word, expression = m.group(1), m.group(2).split("//")[0]
        if word == "if":
            on = holds(expression, symbols)
            stack.append([on, on])
        elif word == "elif":
            stack[-1][0] = not stack[-1][1] and holds(expression, symbols)
            stack[-1][1] |= stack[-1][0]
        elif word == "else":
            stack[-1][0] = not stack[-1][1]
            stack[-1][1] = True
        else:
            stack.pop()
    return "\n".join(out)


def declared(code):
    """Names of the types and of the public / internal members in this code."""
    code = re.sub(r'//.*|"(?:\\.|[^"\\\n])*"', "", code)
    code = re.sub(r"(?m)^[ \t]*(?:private\s+)?struct\s+\w+\s*\{[^{}]*\}", "", code)      # (a private native layout: its fields are its own)
    names = set(re.findall(r"\b(?:class|struct|enum|interface)\s+(\w+)", code))
    for m in re.finditer(r"^[ \t]*(?:\[[^\n]*?\]\s*)?(?:public|internal)\b([^;={(\n]*)", code, re.M):
        words = re.findall(r"\w+", re.sub(r"<[^>]*>", "", m.group(1)))
        if words:
            names.add(words[-1])
    return names


class PlatformSymbolTests(unittest.TestCase):
    def test_the_game_side_names_no_platform(self):
        files = game_side()
        self.assertGreater(len(files), 1000)                         # (the lists above still find the sources)
        for name in ("PcBindings.cs", "PcSwkbd.cs", "PcWwiseOutput.cs", "PcSoundOptions.cs", "PcFsr4.cs", "PcSystem.cs"):
            self.assertIn(name, {f.name for f in files})
        found = ["%s:%d: %s" % (f.relative_to(ROOT).as_posix(), n, e.strip()) for f in files
                 if f.relative_to(ROOT).as_posix() not in ALLOWED for n, e in conditions(read(f)) if SYMBOL.search(e) or PHONE.search(e)]
        self.assertEqual(found, [], "compiled once for every system: ask PcSystem at run time")

    def test_the_player_offers_the_game_side_the_same_everywhere(self):
        views = {system: set() for system in SYSTEMS}
        for path in PLAYER.rglob("*.cs"):
            text = read(path)
            platform = any(SYMBOL.search(e) for _, e in conditions(text))
            for system, word in SYSTEMS.items():
                symbols = {"UNITY_STANDALONE", "UNITY_STANDALONE_" + word, "PC_UNLOCKED_FPS", "ENABLE_CORECLR", "UNITY_6000_0_OR_NEWER"}
                views[system] |= declared(preprocess(text, symbols) if platform else text)
        partial = set.union(*views.values()) - set.intersection(*views.values())
        words = {}
        for path in game_side():
            code = re.sub(r"//.*", "", read(path))
            for name in partial.intersection(re.findall(r"\w+", code)):
                if not re.search(r"\b(?:class|struct|enum|void|int|bool|string)\s+" + name + r"\b", code):     # (its own of that name)
                    words.setdefault(name, path.relative_to(ROOT).as_posix())
        self.assertEqual(words, {}, "in Lustre.Player on some systems only; missing on: " + "; ".join(
            "%s: %s" % (s, ", ".join(sorted(set(words) - v))) for s, v in views.items()))

    def test_the_checks_see_a_violation(self):
        text = "#if !SWITCH && UNITY_STANDALONE_WIN\npublic static class OnlyWindows { }\n#elif UNITY_STANDALONE_LINUX\n" \
               "public static class OnlyLinux { }\n#else\npublic static int Other() { }\n#endif\npublic bool Both => true;\n"
        self.assertEqual([bool(SYMBOL.search(e)) for _, e in conditions(text)], [True, True])
        self.assertEqual(declared(preprocess(text, {"UNITY_STANDALONE_WIN"})), {"OnlyWindows", "Both"})
        self.assertEqual(declared(preprocess(text, {"UNITY_STANDALONE_LINUX"})), {"OnlyLinux", "Both"})
        self.assertEqual(declared(preprocess(text, {"UNITY_STANDALONE_OSX"})), {"Other", "Both"})
        self.assertFalse(SYMBOL.search("UNITY_STANDALONE && !UNITY_EDITOR"))
        self.assertTrue(PHONE.search("UNITY_ANDROID && !UNITY_EDITOR"))


if __name__ == "__main__":
    unittest.main()
