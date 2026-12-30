#!/usr/bin/env python3
"""lustre_kraken.cpp as the library each system's Lustre loads.

  python3 -I native/kraken/build.py --out <new folder> [--mingw <LLVM-MinGW 23>] [--ndk <NDK 27>] [--only linux|windows|macos|android|ios ...]
  python3 -I native/kraken/build.py --test [--seconds N]      the made-up cases, then the fuzz test, both under the address and undefined-behaviour checker

Everything is made on Linux: clang and LLVM's tools (23 for the committed files) for Linux, Mac and iPhone, LLVM-MinGW for Windows, Google's NDK for Android.
The source needs four C headers and neither C++'s library nor its runtime, so nothing but the system's C library is asked for; the build stops when a file
exports or needs anything else. No paths, dates or build numbers get into the files: the same compiler gives the same bytes.
Writes <out>/Assets/Plugins/... as they lie in the repository, and <out>/kraken.json (setup/data/kraken.json: sizes, SHA-256, compilers).
Taking new files over: copy both, nothing else. setup/lib/kraken.py checks a player, a package and an app against that file."""
import argparse
import hashlib
import json
import lzma
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
SOURCE, OWN = HERE / "lustre_kraken.cpp", "lustre_kraken"
MAC_HEADERS = HERE.parent / "shader_compiler" / "toolchains" / "macos_include"
PLACES = {
    "linux64": "Assets/Plugins/Linux/x86_64/liblustre_kraken.so",
    "win64": "Assets/Plugins/Windows/x86_64/lustre_kraken.dll",
    "macos": "Assets/Plugins/macOS/liblustre_kraken.dylib",
    "android": "Assets/Plugins/Android/arm64-v8a/liblustre_kraken.so",
    "android-x86_64": "Assets/Plugins/Android/x86_64/liblustre_kraken.so",
    "ios": "Assets/Plugins/iOS/liblustre_kraken.a",
}
SYSTEMS = {"linux": ["linux64"], "windows": ["win64"], "macos": ["macos"], "android": ["android", "android-x86_64"], "ios": ["ios"]}
C_LIBRARY = {"malloc", "calloc", "realloc", "free", "memcpy", "memmove", "memset", "memcmp"}
APPLE = {"dyld_stub_binder", "_bzero", "___bzero", "___stack_chk_fail", "___stack_chk_guard"}
NEWEST_GLIBC = (2, 17)
UNSET = ("CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "CPATH", "C_INCLUDE_PATH", "CPLUS_INCLUDE_PATH", "SDKROOT", "CC", "CXX")
ENV = {k: v for k, v in os.environ.items() if k not in UNSET}
FLAGS = ["-std=c++17", "-O2", "-DNDEBUG", "-Wall", "-Wextra", "-Werror", "-fno-exceptions", "-fno-rtti", "-fvisibility=hidden", "-ffile-prefix-map=%s=/_/kraken" % HERE]
MAC_SYSTEM = """--- !tapi-tbd
tbd-version: 4
targets: [ arm64-macos, x86_64-macos ]
install-name: '/usr/lib/libSystem.B.dylib'
current-version: 1311
exports:
  - targets: [ arm64-macos, x86_64-macos ]
    symbols: [ dyld_stub_binder, _bzero, ___bzero, ___stack_chk_fail, ___stack_chk_guard, %s ]
...
""" % ", ".join("_" + n for n in sorted(C_LIBRARY))


def run(*command):
    r = subprocess.run([str(c) for c in command], env=ENV, capture_output=True, text=True, errors="replace")
    if r.returncode:
        sys.exit("%s failed (%d)\n%s" % (Path(str(command[0])).name, r.returncode, "\n".join((r.stdout + r.stderr).splitlines()[-40:])))
    return r.stdout


def version(compiler):
    return run(compiler, "--version").splitlines()[0]


def names(*command):
    """The symbols llvm-nm lists, without the version behind an @."""
    return {line.split()[-1].split("@")[0] for line in run(*command).splitlines() if line.strip() and not line.endswith(":")}


def expect(path, exports, needs, allowed=frozenset(), prefix=""):
    if exports != {prefix + OWN}:
        sys.exit("%s exports %s" % (path, sorted(exports)))
    if needs - {prefix + n for n in C_LIBRARY} - set(allowed):
        sys.exit("%s needs %s" % (path, sorted(needs - {prefix + n for n in C_LIBRARY} - set(allowed))))


def visible(temp):
    """The source with its one function visible: the file itself says nothing about libraries."""
    entry = temp / "entry.cpp"
    entry.write_text('#include <stdint.h>\nextern "C" __attribute__((visibility("default"))) int32_t lustre_kraken(const uint8_t *, uint32_t, uint8_t *, uint32_t);\n'
                     '#include "lustre_kraken.cpp"\n', encoding="utf-8")
    return ["-I" + str(HERE), "-ffile-prefix-map=%s=/_/kraken" % temp, entry]


def elf(out, temp, compiler, nm, readelf, strip, start, flags):
    run(compiler, *FLAGS, *flags, "-fPIC", "-shared", "-Wl,-soname,liblustre_kraken.so", "-Wl,--build-id=none", "-Wl,--gc-sections", "-Wl,-z,relro,-z,now",
        "-Wl,-z,noexecstack", *visible(temp), "-nodefaultlibs", "-lc", "-o", out)
    run(strip, "--strip-unneeded", "-R", ".comment", out)
    expect(out, names(nm, "-D", "--defined-only", out), names(nm, "-D", "--undefined-only", out), start)
    needed = set(re.findall(r"\(NEEDED\).*\[(.+)\]", run(readelf, "-d", out)))
    if needed - {"libc.so", "libc.so.6", "libdl.so", "libm.so"}:
        sys.exit("%s needs %s" % (out, sorted(needed)))


def linux(out, temp, a):
    start = {"__cxa_finalize", "__gmon_start__", "_ITM_deregisterTMCloneTable", "_ITM_registerTMCloneTable", "__stack_chk_fail"}
    elf(out["linux64"], temp, "clang++", "llvm-nm", "llvm-readelf", "llvm-strip", start, ["--target=x86_64-linux-gnu", "-march=x86-64", "-mtune=generic", "-fuse-ld=lld", "-fcf-protection=none"])
    asked = [tuple(map(int, v.split("."))) for v in re.findall(r"GLIBC_([0-9.]+)", run("llvm-readelf", "-V", out["linux64"]))]
    if max(asked) > NEWEST_GLIBC:
        sys.exit("the Linux library asks for glibc %d.%d" % max(asked)[:2])
    return version("clang++")


def android(out, temp, a):
    tools = next((a.ndk / "toolchains" / "llvm" / "prebuilt").iterdir()) / "bin"
    for place, machine in (("android", "aarch64"), ("android-x86_64", "x86_64")):
        elf(out[place], temp, tools / (machine + "-linux-android29-clang++"), tools / "llvm-nm", tools / "llvm-readelf", tools / "llvm-strip",
            {"__cxa_finalize", "__cxa_atexit", "__register_atfork", "__stack_chk_fail"}, ["-Wl,-z,max-page-size=16384"])
    return version(tools / "clang++")


def windows(out, temp, a):
    tools = a.mingw / "bin"
    run(tools / "x86_64-w64-mingw32-clang++", *FLAGS, "-march=x86-64", "-mtune=generic", "-shared", "-static", "-nostdlib++", "-Wl,--no-insert-timestamp", "-Wl,--exclude-all-symbols",
        *visible(temp), "-Wl,-s", exports_file(temp), "-o", out["win64"])
    text = run(tools / "llvm-readobj", "--coff-exports", "--coff-imports", out["win64"])
    exported = set(re.findall(r"Export \{[^}]*?Name: (\S+)", text))
    if exported != {OWN}:
        sys.exit("%s exports %s" % (out["win64"], sorted(exported)))
    for dll in re.findall(r"Import \{\s*Name: (\S+)", text):
        if not re.fullmatch(r"(?i)kernel32\.dll|api-ms-win-crt-[a-z]+-l1-1-0\.dll|ucrtbase\.dll", dll):
            sys.exit("%s needs %s" % (out["win64"], dll))
    return version(tools / "clang++")


def exports_file(temp):
    path = temp / "lustre_kraken.def"
    path.write_text("LIBRARY lustre_kraken.dll\nEXPORTS\n  lustre_kraken\n", encoding="utf-8")
    return path


def apple():
    own = run("clang", "-print-resource-dir").strip()
    return ["-nostdinc", "-nostdinc++", "-isystem", MAC_HEADERS, "-isystem", own + "/include"]


def macos(out, temp, a):
    (temp / "libSystem.tbd").write_text(MAC_SYSTEM, encoding="utf-8")
    parts = []
    for machine, least in (("arm64", "12.0"), ("x86_64", "12.0")):
        parts.append(temp / (machine + ".dylib"))
        run("clang++", "--target=%s-apple-macos%s" % (machine, least), *apple(), *FLAGS, "-shared", "-fuse-ld=lld", "-nostdlib", "-Wl,-dead_strip", "-Wl,-x", "-Wl,-S", "-Wl,-adhoc_codesign",
            "-Wl,-install_name,@rpath/liblustre_kraken.dylib", "-Wl,-exported_symbol,_lustre_kraken", *visible(temp), temp / "libSystem.tbd", "-o", parts[-1])
        expect(parts[-1], names("llvm-nm", "--defined-only", "--extern-only", parts[-1]), names("llvm-nm", "--undefined-only", parts[-1]), APPLE, "_")
    run("llvm-lipo", "-create", "-output", out["macos"], *parts)
    return version("clang++")


def ios(out, temp, a):
    single = temp / "lustre_kraken.o"
    run("clang++", "--target=arm64-apple-ios15.0", *apple(), *FLAGS, "-c", *visible(temp), "-o", temp / "whole.o")
    run("llvm-objcopy", "--keep-global-symbol=_lustre_kraken", temp / "whole.o", single)
    run("llvm-libtool-darwin", "-static", "-D", "-arch_only", "arm64", "-o", out["ios"], single)
    expect(out["ios"], names("llvm-nm", "--defined-only", "--extern-only", out["ios"]), names("llvm-nm", "--undefined-only", out["ios"]), APPLE, "_")
    return version("clang++")


def build(a):
    a.out.mkdir(parents=True)
    made = {"about": "Lustre's own Kraken decoder (native/kraken, MIT), as committed for each system; made by native/kraken/build.py. setup/lib/kraken.py checks players, "
                     "packages and apps against `files`.",
            "source": {n: hashlib.sha256((HERE / n).read_bytes()).hexdigest() for n in ("lustre_kraken.cpp", "lustre_kraken.h")}, "files": {}}
    with tempfile.TemporaryDirectory() as temp:
        for system in a.only:
            out = {p: a.out / PLACES[p] for p in SYSTEMS[system]}
            for path in out.values():
                path.parent.mkdir(parents=True, exist_ok=True)
            compiler = globals()[system](out, Path(temp), a)
            for place, path in out.items():
                path.chmod(0o644)
                made["files"][place] = {"path": PLACES[place], "size": path.stat().st_size, "sha256": hashlib.sha256(path.read_bytes()).hexdigest(), "compiler": compiler}
    text = json.dumps(made, indent=1) + "\n"
    (a.out / "kraken.json").write_text(text, encoding="utf-8")
    print(text, end="")


def test(seconds):
    with tempfile.TemporaryDirectory() as temp:
        for f in (HERE / "test").glob("*.test.xz"):
            Path(temp, f.name[:-3]).write_bytes(lzma.decompress(f.read_bytes()))
        for name in ("real_lists.test", "real_blocks.test"):                     # (both programs also take blocks from games, which are never in the repository)
            Path(temp, name).write_bytes(b"TEST1")
        for compiler in [c for c in ("clang++", "g++") if shutil.which(c)] or sys.exit("no C++ compiler"):
            for name, arguments in (("cases", []), ("fuzz", [str(seconds), "1"])):
                program = Path(temp, name + "." + compiler)
                run(compiler, "-std=c++17", "-Wall", "-Wextra", "-O1", "-g", "-fsanitize=address,undefined", "-fno-sanitize-recover=all", HERE / "test" / (name + ".cpp"), SOURCE, "-o", program)
                print(compiler, run(program, temp, *arguments), sep="\n", end="", flush=True)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--out", type=Path)
    p.add_argument("--mingw", type=Path, default=Path("/opt/llvm-mingw"))
    p.add_argument("--ndk", type=Path)
    p.add_argument("--only", nargs="+", choices=list(SYSTEMS), default=list(SYSTEMS))
    p.add_argument("--test", action="store_true")
    p.add_argument("--seconds", type=int, default=20)
    a = p.parse_args()
    if a.test:
        test(a.seconds)
    elif not a.out or "android" in a.only and not a.ndk:
        p.error("--test, or --out with --ndk for Android")
    else:
        build(a)


if __name__ == "__main__":
    main()
