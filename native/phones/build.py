#!/usr/bin/env python3
"""The native parts of a conversion on a phone, as libraries: the GLSL compiler (native/shader_compiler) and for iPhones the translator to
Metal (native/shader_msl). The Kraken decoder has a build of its own for all systems: native/kraken/build.py.

  python3 -I native/phones/build.py --sources <folder> --out <new folder> [--android <NDK 27>] [--ios <libc++'s include/c++/v1>] [--only shader|metal ...]

--sources holds the pinned sources, each checked before it is used; nothing is downloaded:
  shaderc.tar.gz  glslang.tar.gz  SPIRV-Tools.tar.gz  SPIRV-Headers.tar.gz    native/shader_compiler/SOURCE_PIN.json
  SPIRV-Cross/                                                                a checkout or export of the commit in native/shader_msl/README.md
--android: liblustre_*.so for arm64, Android 10 or later, pages of 16 KB, C++'s runtime inside, only our own functions exported.
--ios: liblustre_*.a for arm64, iOS 15 or later, made with clang and LLVM's tools on any system (no Apple SDK). Each holds one object file in which
only our own functions have names: nothing in Unity's or another library of the app can meet a function of ours.
Writes <out>/android-arm64, <out>/ios-arm64 and <out>/libraries.json (sizes, SHA-256, the compiler). The same compiler gives the same bytes."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile

HERE = Path(__file__).resolve().parent
COMPILER, METAL = HERE.parent / "shader_compiler", HERE.parent / "shader_msl"
CROSS_TREE = "85495d43955e3764051db37c9c974e298583de21"      # (git's name for the whole content of the pinned SPIRV-Cross commit)
IOS, ANDROID_API = "arm64-apple-ios15.0", 29
SHADER = ["lc_abi_version", "lc_create", "lc_destroy", "lc_compile", "lc_result_destroy", "lc_result_status", "lc_result_length", "lc_result_bytes",
          "lc_result_errors", "lc_result_warnings", "lc_result_diagnostic_length", "lc_result_diagnostic_bytes"]
TRANSLATOR = ["lm_abi_version", "lm_translate", "lm_result_ok", "lm_result_text", "lm_result_length", "lm_result_destroy"]
PARTS = {"shader": ("lustre_shader_compiler", SHADER), "metal": ("lustre_shader_msl", TRANSLATOR)}
UNSET = ("CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "CPATH", "C_INCLUDE_PATH", "CPLUS_INCLUDE_PATH", "SDKROOT", "CC", "CXX")
ENV = {k: v for k, v in os.environ.items() if k not in UNSET}


def run(*command, **more):
    r = subprocess.run([str(c) for c in command], env=ENV, capture_output=True, text=True, errors="replace", **more)
    if r.returncode:
        sys.exit("%s failed (%d)\n%s" % (Path(str(command[0])).name, r.returncode, "\n".join((r.stdout + r.stderr).splitlines()[-40:])))
    return r.stdout


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def unpack(archive, digest, to):
    if sha256(archive) != digest:
        sys.exit("%s is not the pinned archive" % archive)
    with tarfile.open(archive) as t:
        t.extractall(to, filter="data")


def get_sources(folder, root, parts):
    """The pinned sources in root, checked."""
    found = {}
    if "shader" in parts:
        for source in json.loads((COMPILER / "SOURCE_PIN.json").read_text(encoding="utf-8"))["Sources"]:
            unpack(folder / (source["Name"] + ".tar.gz"), source["ArchiveSha256"], root)
            found[source["Name"]] = root / source["ArchiveSourceRoot"]
    if "metal" in parts:
        cross = root / "SPIRV-Cross"
        shutil.copytree(folder / "SPIRV-Cross", cross, ignore=shutil.ignore_patterns(".git"))
        git = ["git", "-c", "core.autocrlf=false", "-c", "core.fileMode=true", "--git-dir", root / "tree.git", "--work-tree", cross]
        run("git", "init", "-q", "--bare", root / "tree.git")
        run(*git, "add", "-f", "-A", cwd=cross)
        if run(*git, "write-tree", cwd=cross).strip() != CROSS_TREE:
            sys.exit("%s is not the pinned SPIRV-Cross" % (folder / "SPIRV-Cross"))
        found["cross"] = cross
    return found


def cmake(source, build, target, *options):
    run("cmake", "-S", source, "-B", build, "-G", "Ninja", "-DCMAKE_BUILD_TYPE=Release", "-DPYTHON_EXECUTABLE=" + sys.executable, *options)
    run("cmake", "--build", build, "--target", target, "--parallel", os.environ.get("LUSTRE_BUILD_JOBS", "4"))


def project(part, found):
    """The CMake project of a shader library, and where its sources are."""
    if part == "metal":
        return METAL, ["-DLUSTRE_SPIRV_CROSS_ROOT=%s" % found["cross"]]
    return COMPILER, ["-DLUSTRE_%s_ROOT=%s" % (n, found[s]) for n, s in (("SHADERC", "shaderc"), ("GLSLANG", "glslang"), ("TOOLS", "SPIRV-Tools"), ("HEADERS", "SPIRV-Headers"))]


def android(parts, found, root, out, ndk):
    tools = next((ndk / "toolchains" / "llvm" / "prebuilt").iterdir()) / "bin"
    out.mkdir()
    pages = "-Wl,-z,max-page-size=16384 -Wl,--build-id=none"
    for part in parts:
        name, exports = PARTS[part]
        built = root / ("android_" + part) / ("lib%s.so" % name)
        source, roots = project(part, found)
        cmake(source, built.parent, name, "-DCMAKE_TOOLCHAIN_FILE=%s" % (ndk / "build" / "cmake" / "android.toolchain.cmake"), "-DANDROID_ABI=arm64-v8a",
              "-DANDROID_PLATFORM=android-%d" % ANDROID_API, "-DANDROID_STL=c++_static", "-DCMAKE_SHARED_LINKER_FLAGS=" + pages, *roots)
        run(tools / "llvm-strip", "--strip-unneeded", "-o", out / built.name, built)
        have = {line.split()[-1].split("@")[0] for line in run(tools / "llvm-nm", "-D", "--defined-only", out / built.name).splitlines() if " A " not in line}
        if have != set(exports):
            sys.exit("%s exports %s" % (built.name, sorted(have ^ set(exports))))
        needs = {line.split("[")[1].rstrip("]") for line in run(tools / "llvm-readelf", "-d", out / built.name).splitlines() if "(NEEDED)" in line}
        if needs - {"libc.so", "libm.so", "libdl.so", "liblog.so"}:
            sys.exit("%s needs %s" % (built.name, sorted(needs)))
    return run(tools / "clang", "--version").splitlines()[0]


def ios(parts, found, root, out, headers):
    if not (headers / "__config").is_file():
        sys.exit("--ios: libc++'s include/c++/v1, e.g. of LLVM-MinGW")
    out.mkdir()
    for part in parts:
        name, exports = PARTS[part]
        folder = root / ("ios_" + part)
        source, roots = project(part, found)
        cmake(source, folder, name, "-DCMAKE_TOOLCHAIN_FILE=%s" % (COMPILER / "toolchains" / "ios_arm64.cmake"), "-DLUSTRE_LIBCXX_HEADERS=%s" % headers,
              "-DLUSTRE_LIBRARY=STATIC", *roots)
        objects = sorted(p for p in folder.rglob("*.o") if "CMakeFiles" in p.parts)
        # one module, everything but our functions made its own; then one object file of it
        whole, single = folder / "whole.bc", folder / (name + ".o")
        run("llvm-link", "-o", whole, *[p for p in objects])
        run("opt", "-passes=internalize,globaldce", "-internalize-public-api-list=" + ",".join(exports), whole, "-o", folder / "own.bc")
        run("clang", "--target=" + IOS, "-O2", "-Wno-override-module", "-c", folder / "own.bc", "-o", single)
        library = out / ("lib%s.a" % name)
        run("llvm-libtool-darwin", "-static", "-D", "-arch_only", "arm64", "-o", library, single)
        have = {line.split()[-1] for line in run("llvm-nm", "--defined-only", "--extern-only", library).splitlines() if len(line.split()) == 3}
        if have != {"_" + e for e in exports}:
            sys.exit("%s defines %s" % (library.name, sorted(have ^ {"_" + e for e in exports})[:20]))
        needs = sorted({line.split()[-1] for line in run("llvm-nm", "--undefined-only", library).splitlines() if line.strip() and not line.endswith(":")})
        (out / (name + ".needs.txt")).write_text("\n".join(needs) + "\n", encoding="utf-8")
    return run("clang", "--version").splitlines()[0]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--sources", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--android", type=Path, metavar="NDK")
    p.add_argument("--ios", type=Path, metavar="LIBCXX")
    p.add_argument("--only", nargs="+", choices=list(PARTS), default=list(PARTS))
    a = p.parse_args()
    if not a.android and not a.ios:
        p.error("--android, --ios or both")
    a.out.mkdir(parents=True)
    made = {}
    with tempfile.TemporaryDirectory(dir=a.out) as temp:
        root = Path(temp).resolve()
        found = get_sources(a.sources.resolve(), root, a.only)
        if a.android:                                        # (Metal is Apple's)
            made["android-arm64"] = android([x for x in a.only if x != "metal"], found, root, a.out / "android-arm64", a.android.resolve())
        if a.ios:
            made["ios-arm64"] = ios(a.only, found, root, a.out / "ios-arm64", a.ios.resolve())
    text = {place: {"compiler": compiler, "files": {f.name: {"size": f.stat().st_size, "sha256": sha256(f)} for f in sorted((a.out / place).iterdir()) if f.suffix in (".so", ".a")}}
            for place, compiler in made.items()}
    (a.out / "libraries.json").write_text(json.dumps(text, indent=1) + "\n", encoding="utf-8")
    print(json.dumps(text, indent=1))


if __name__ == "__main__":
    main()
