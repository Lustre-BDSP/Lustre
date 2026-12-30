"""Every native library and function a phone's app calls by name, against what its project really holds. IL2CPP writes each call into the C++ it makes: on
Android by library and name (looked up when it is first called, so a missing library shows only then), on iOS as a plain function the app is linked with.
problems(project, system): project = the exported Gradle or Xcode project; [] when everything is there."""
import os
import re
import struct

# Never called on a phone: the code asks first (most of them which system it runs on), but it is compiled for all.
NOT_HERE = {
    "SDL2": "controllers", "SDL3": "controllers", "lustre_fsr4": "FSR 4 (Windows and Linux)",
    "user32.dll": "Windows", "kernel32.dll": "Windows", "shell32.dll": "Windows", "xinput1_4.dll": "Windows", "xinput9_1_0.dll": "Windows",
    "libc.so.6": "Linux", "libSystem.dylib": "macOS",
    "capstone": "Cpp2IL's reader of 32 bit ARM programs (ArmV7Utils); the game's is 64 bit, and no package holds this library",
}
ANDROID_NOT = {"lustre_shader_msl": "Metal shaders: made for an iPhone and a Mac only (PcTarget.Metal)"}      # (compiled for Android too; an iPhone app has to have it)
SYSTEM = {"android": {"c", "libc", "log", "liblog", "m", "dl", "android", "z", "EGL", "GLESv3", "vulkan"}, "ios": {"libc"}}
IOS_FUNCTIONS = {"_exit"}                                # (of iOS itself, called by our own code)
OURS = re.compile(r"^(Lustre\.|AkWwise|AK\.|Assembly-CSharp)")       # (the C++ of these assemblies: what the others call is Unity's and .NET's business)
BY_NAME = re.compile(r'il2cpp_codegen_resolve_pinvoke<[^>]*>\(IL2CPP_NATIVE_STRING\("([^"]+)"\), "([^"]+)"')
OTHERWISE = re.compile(r"^[ \t]*#[ \t]*if [^\n]*FORCE_PINVOKE.*?^[ \t]*#[ \t]*endif", re.M | re.S)        # (the same calls again, as a build without the lookup would make them)
LINKED = re.compile(r"^IL2CPP_EXTERN_C [^\n;]*?\b(?:DEFAULT_CALL|CDECL|STDCALL) (\w+)\([^\n]*\);", re.M)


def calls(project):
    """({library: {function}} called by name, {function} our own assemblies are linked with, C++ files read), out of the generated C++."""
    named, linked, seen = {}, set(), 0
    for root, _, files in os.walk(project):
        if "il2cppOutput" not in root:
            continue
        for f in files:
            if not f.endswith(".cpp"):
                continue
            seen += 1
            with open(os.path.join(root, f), encoding="utf-8", errors="replace") as x:
                text = x.read()
            for library, function in BY_NAME.findall(text):
                named.setdefault(library, set()).add(function)
            if OURS.match(f):
                linked.update(LINKED.findall(OTHERWISE.sub("", text)))
    return named, linked, seen


def elf_functions(data):
    """What a 64 bit ELF library offers to others."""
    if data[:6] != b"\x7fELF\2\1":
        return set()
    sections, wide, count = struct.unpack_from("<Q", data, 40)[0], struct.unpack_from("<H", data, 58)[0], struct.unpack_from("<H", data, 60)[0]
    table = [struct.unpack_from("<IIQQQQIIQQ", data, sections + i * wide) for i in range(count)]
    out = set()
    for t in table:
        if t[1] != 11:                                   # (SHT_DYNSYM)
            continue
        names = table[t[6]][4]
        for at in range(t[4], t[4] + t[5], 24):
            name, _, _, section = struct.unpack_from("<IBBH", data, at)
            if section:
                out.add(data[names + name:data.index(b"\0", names + name)].decode("ascii", "replace"))
    return out


def archive_functions(data):
    """What the objects of a static library offer, out of its own table (Apple's __.SYMDEF, or the plain ar table)."""
    if data[:8] != b"!<arch>\n":
        return set()
    size, start = int(data[56:66]), 68
    name = data[8:24].decode("ascii").strip()
    if name.startswith("#1/"):
        extra = int(name[3:])
        name, start, size = data[start:start + extra].rstrip(b"\0").decode("ascii"), start + extra, size - extra
    if name == "/":                                      # (big-endian count, that many places, the names)
        found = data[start + 4 + 4 * struct.unpack_from(">I", data, start)[0]:start + size].split(b"\0")
    elif name.startswith("__.SYMDEF"):
        word, n = ("<Q", 8) if "_64" in name else ("<I", 4)
        at = start + n + struct.unpack_from(word, data, start)[0]
        found = data[at + n:at + n + struct.unpack_from(word, data, at)[0]].split(b"\0")
    else:
        return set()
    return {f.decode("ascii", "replace")[1:] for f in found if f.startswith(b"_")}


def read(path):
    with open(path, "rb") as x:
        return x.read()


def problems(project, system):
    named, linked, seen = calls(project)
    if not seen:
        return ["no C++ of IL2CPP in %s" % project]
    libraries, sources = {}, []
    for root, _, files in os.walk(project):
        if system == "android" and "build" in os.path.relpath(root, project).split(os.sep):
            continue                                     # (Gradle's own copies)
        for f in files:
            path = os.path.join(root, f)
            if f.endswith(".so") and os.path.basename(root) == "arm64-v8a" if system == "android" else f.endswith(".a"):
                libraries[f] = path
            elif system == "ios" and f.endswith((".m", ".mm")):
                sources.append(path)
    bad = []
    for library in sorted(named):
        if library in NOT_HERE or (system == "android" and library in ANDROID_NOT) or library in SYSTEM[system] or library.startswith(("libSystem.", "/System/Library/", "/usr/lib/")):      # (.NET's own are part of IL2CPP)
            continue
        path = libraries.get("lib%s.so" % re.sub(r"^lib|\.so$", "", library)) if system == "android" else None
        if not path:
            bad.append("library not in the project: %s (%s)" % (library, ", ".join(sorted(named[library])[:4])))
            continue
        missing = named[library] - elf_functions(read(path))
        if missing:
            bad.append("%s has no %s" % (library, ", ".join(sorted(missing)[:8])))
    if system == "ios":
        have = set().union(*(archive_functions(read(p)) for p in libraries.values()))
        text = re.sub(r"//[^\n]*", "", "\n".join(read(p).decode("utf-8", "replace") for p in sources))
        bad += ["function in no library of the project: " + f for f in sorted(linked - have - IOS_FUNCTIONS)
                if not re.search(r"\b%s\s*\([^;{]*\)\s*\{" % re.escape(f), text)]
    return bad


if __name__ == "__main__":
    import sys
    found = problems(sys.argv[1], sys.argv[2])
    print("\n".join(found) or "every library and function is there")
    sys.exit(1 if found else 0)
