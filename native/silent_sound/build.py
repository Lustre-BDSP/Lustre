#!/usr/bin/env python3
"""Build the silent stand-in for Wwise's library (silent.c) for test players without a Wwise library.

  python3 -I native/silent_sound/build.py --api <Assets/Wwise/Deployment/API of your own Wwise integration> --target macos|linux64 --out <folder>

The names the integration's C# calls are read from your own copy of it (Generated/<Mac|Linux>/AkSoundEnginePINVOKE_*.cs); those silent.c
does not answer become functions that do nothing: an AKRESULT is "success", a new object is an empty block of memory, all else is 0.
The generated C and the library are not committed. Needs clang and lld (macos: also from Linux - no Apple SDK, no download).
Writes libAkSoundEngine.dylib (arm64, ad-hoc signed by the linker) or libAkSoundEngine.so.
"""
import argparse
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
FOLDER = {"macos": "Mac", "linux64": "Linux"}
# our own description of the one system library every Mac library names; nothing in it is used
SYSTEM = """--- !tapi-tbd
tbd-version: 4
targets: [ arm64-macos ]
install-name: '/usr/lib/libSystem.B.dylib'
exports:
  - targets: [ arm64-macos ]
    symbols: [ dyld_stub_binder ]
...
"""


CODES = {"uint": "u", "ulong": "U", "int": "i", "bool": "b", "float": "f", "IntPtr": "p", "string": "s"}


def code(parameters):
    """The parameters of a C# declaration as letters (silent.c's overload names): out / ref o, an array a, anything else x."""
    letters = ""
    for p in filter(None, (p.strip() for p in re.sub(r"\[[^\]]*\](?!\s*jarg)", "", parameters).split(","))):
        words = p.split()
        kind = words[-2].split(".")[-1].split(":")[-1]
        letters += "o" if words[0] in ("out", "ref") else "a" if kind.endswith("[]") else CODES.get(kind, "x")
    return letters


def declared(api, target):
    """{function: (C# return type, parameter letters)} the integration's C# declares for this system."""
    files = list((api / "Generated" / FOLDER[target]).glob("AkSoundEnginePINVOKE_*.cs"))
    if len(files) != 1:
        sys.exit("silent_sound: %d AkSoundEnginePINVOKE files in %s" % (len(files), api / "Generated" / FOLDER[target]))
    text = files[0].read_text(encoding="utf-8-sig")
    found = re.findall(r'EntryPoint="(\w+)"\)\]\s*(?:\[return:[^\]]*\]\s*)?public static extern ([\w.:]+) \w+\((.*)\);', text)
    if len(found) != text.count("DllImport("):
        sys.exit("silent_sound: %d of %d declarations understood in %s" % (len(found), text.count("DllImport("), files[0]))
    return {name: (kind, code(parameters)) for name, kind, parameters in found}


def narrow(api, target, answered):
    """Whether this integration's strings are 8-bit (Linux) or 16-bit (Mac, Windows) in the functions silent.c answers."""
    text = next((api / "Generated" / FOLDER[target]).glob("AkSoundEnginePINVOKE_*.cs")).read_text(encoding="utf-8-sig")
    widths = {w for name, w in re.findall(r"extern [\w.:]+ (CSharp_\w+)\([^\n]*?UnmanagedType\.(LPW?Str)\)", text) if name in answered}
    if len(widths) != 1:
        sys.exit("silent_sound: this integration mixes string kinds in the functions silent.c answers (%s)" % ", ".join(sorted(widths)))
    return widths == {"LPStr"}


def numbered(source, names):
    """silent.c with its overloads under the integration's names. An overload this integration does not have is left out; a function it
    does not have at all means another Wwise version."""
    overloads = {name.split("__SWIG_")[0] + "__" + letters: name for name, (_, letters) in names.items()}
    families = {o.split("__")[0] for o in overloads}
    out, unknown = [], []
    for line in source.splitlines():
        m = re.match(r"API [\w *]*?(CSharp_\w+)\(", line)
        if m and "__" in m.group(1):
            name = m.group(1)
            if name in overloads:
                line = line.replace(name + "(", overloads[name] + "(")
            elif name.split("__")[0] in families:
                line = line.replace("API ", "__attribute__((unused)) static ", 1)
            else:
                unknown.append(name)
        elif m and m.group(1) not in names:
            unknown.append(m.group(1))
        out.append(line)
    if unknown:
        sys.exit("silent_sound: this integration does not declare %s - another Wwise version?" % ", ".join(unknown))
    return "\n".join(out) + "\n"


def results(api):
    """The functions whose value the integration reads as an AKRESULT."""
    names = set()
    for path in api.rglob("*.cs"):
        names.update(re.findall(r"\(AKRESULT\)\s*AkSoundEnginePINVOKE\.(CSharp_\w+)", path.read_text(encoding="utf-8-sig", errors="replace")))
    return names


def rest(api, target, answered):
    """C for every declared function silent.c does not have."""
    akresult = results(api)
    out = ["typedef struct { float x, y, z; } Vector; extern char lustre_silent_block[];", "#define API __attribute__((visibility(\"default\")))"]
    for name, (kind, _) in sorted(declared(api, target).items()):
        if name in answered:
            continue
        kind = kind.split(".")[-1].split(":")[-1]
        if kind == "void":
            out.append("API void %s(void) { }" % name)
        elif kind == "float":
            out.append("API float %s(void) { return 0; }" % name)
        elif kind == "Vector3":
            out.append("API Vector %s(void) { Vector v = { 0, 0, 0 }; return v; }" % name)
        elif kind == "IntPtr":
            out.append("API void *%s(void) { return %s; }" % (name, "lustre_silent_block" if name.startswith("CSharp_new_") else "0"))
        else:
            out.append("API unsigned long long %s(void) { return %d; }" % (name, 1 if name in akresult else 0))
    return "\n".join(out) + "\n"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--api", type=Path, required=True)
    ap.add_argument("--target", choices=sorted(FOLDER), required=True)
    ap.add_argument("--out", type=Path, required=True)
    a = ap.parse_args()
    names = declared(a.api, a.target)
    source = numbered((HERE / "silent.c").read_text(encoding="utf-8"), names)
    answered = set(re.findall(r"^API [\w *]*?(CSharp_\w+)\(", source, re.M))
    strings = ["-DNARROW_STRINGS"] if narrow(a.api, a.target, answered) else []
    clang = shutil.which("clang")
    if not clang:
        sys.exit("silent_sound: clang is not installed")
    a.out.mkdir(parents=True, exist_ok=True)
    flags = ["-O2", "-ffreestanding", "-fno-stack-protector", "-fvisibility=hidden", "-fPIC", "-Wall", "-Wno-unused-parameter", "-Werror"]
    with tempfile.TemporaryDirectory() as temp:
        temp = Path(temp)
        (temp / "silent.c").write_text(source, encoding="utf-8")
        (temp / "rest.c").write_text(rest(a.api, a.target, answered), encoding="utf-8")
        triple = ["--target=arm64-apple-macos12.0"] if a.target == "macos" else []
        objects = []
        for c in (temp / "silent.c", temp / "rest.c"):
            o = temp / (c.stem + ".o")
            subprocess.run([clang, *triple, *flags, *strings, "-c", str(c), "-o", str(o)], check=True)
            objects.append(str(o))
        if a.target == "macos":
            (temp / "libSystem.tbd").write_text(SYSTEM, encoding="utf-8")
            library = a.out / "libAkSoundEngine.dylib"
            subprocess.run(["ld64.lld", "-dylib", "-arch", "arm64", "-platform_version", "macos", "12.0", "12.0", "-adhoc_codesign",
                            "-install_name", "@rpath/libAkSoundEngine.dylib", "-L" + str(temp), "-lSystem", *objects, "-o", str(library)], check=True)
        else:
            library = a.out / "libAkSoundEngine.so"
            subprocess.run([clang, "-shared", "-nostdlib", "-Wl,-soname,libAkSoundEngine.so", *objects, "-o", str(library)], check=True)
    print("silent_sound: %s (%d functions, %d of them with an answer of their own)" % (library, len(names), len(answered)))


if __name__ == "__main__":
    main()
