"""Build the independent desktop Kraken program offline from two caller-supplied archives and lustre_ooz.cpp beside this script.

--windows on Windows uses Visual Studio; on another system LLVM-MinGW (CXX_WIN: its x86_64-w64-mingw32-clang++), linked statically so that
the program needs only Windows' own DLLs. --macos makes the program for Apple silicon Macs (macOS 12 or later, only libSystem): on a Mac with
its own C++ compiler, elsewhere with clang and lld, libc++'s headers (LUSTRE_LIBCXX_HEADERS: its include/c++/v1, by default LLVM-MinGW's)
and the small system headers in macos_include. The SSE steps become NEON ones by SIMDe, as published. A build carries no timestamp, folder
or symbol names: the same compiler gives the same bytes (TOOLCHAIN.txt, for ooz.exe TOOLCHAIN-windows.txt, for a Mac TOOLCHAIN-macos.txt,
names the one used)."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import tempfile

OOZ = "ooz-ff5aeb9e45e362e8d6bb1199aa82406285dd2a18"
SIMDE = "simde-dd0b662fd8cf4b1617dbbb4d08aa053e512b08e4"
PINS = {
    OOZ: "d5b11a3aaa400fbb260abf83508ff8f285315d3796b3a20d065805fc7f3f1622",
    SIMDE: "66660dff86095de353ba051312d893fbc9576372eb591388d21549ce6518fc9a",
}
FRONT = "lustre_ooz.cpp"
LLVM_MINGW = "/opt/llvm-mingw/bin/x86_64-w64-mingw32-clang++"
# The licences of what LLVM-MinGW links into ooz.exe (native/shader_compiler/notices/llvm-mingw in the checkout).
RUNTIME = "llvm-mingw-notices"
RUNTIME_TEXTS = ("COPYING.MinGW-w64-runtime.txt", "COPYING.winpthreads.txt", "LICENSE.llvm-mingw.txt", "LICENSE.llvm.txt")
LIBCXX = "/opt/llvm-mingw/generic-w64-mingw32/include/c++/v1"
HEADERS = "macos_include"                     # (native/shader_compiler/toolchains/macos_include in the checkout, beside this script in a package)
# What the Mac's program takes from libSystem: anything else stops the link.
MAC_SYSTEM = """--- !tapi-tbd
tbd-version: 4
targets: [ arm64-macos ]
install-name: '/usr/lib/libSystem.B.dylib'
current-version: 1311
exports:
  - targets: [ arm64-macos ]
    symbols: [ dyld_stub_binder, ___stack_chk_fail, ___stack_chk_guard, ___stderrp, ___stdinp, ___stdoutp, __exit, _bzero, _fflush, _fread,
               _free, _fwrite, _malloc, _memcpy, _memmove, _memset, _memset_pattern16, _signal, _strcmp, _write ]
...
"""
# Only ooz's decoder. OOZ_BUILD_DLL leaves its command line out of kraken.cpp.
CMAKE = """cmake_minimum_required(VERSION 3.15)
project(lustre_ooz CXX)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_MSVC_RUNTIME_LIBRARY MultiThreaded)
add_executable(ooz lustre_ooz.cpp ${OOZ}/kraken.cpp ${OOZ}/bitknit.cpp ${OOZ}/lzna.cpp)
target_include_directories(ooz PRIVATE ${OOZ} ${SIMDE})
target_compile_definitions(ooz PRIVATE OOZ_BUILD_DLL=1)
"""


def toolchain(windows, macos=False):
    return "TOOLCHAIN-windows.txt" if windows else "TOOLCHAIN-macos.txt" if macos else "TOOLCHAIN.txt"


def mac_headers():
    here = Path(__file__).resolve().parent
    beside = here / HEADERS
    return beside if beside.is_dir() else here.parent / "shader_compiler" / "toolchains" / HEADERS


def build_mac(root, dist):
    """The Mac's program (dist/ooz) from the unpacked sources in root. The linker signs it ad hoc."""
    # (ooz reads numbers through pointers of other types, which clang may otherwise take for different memory)
    flags = ["-std=c++17", "-O3", "-DNDEBUG", "-DOOZ_BUILD_DLL=1", "-fno-exceptions", "-fno-rtti", "-fno-strict-aliasing", "-w",
             "-ffile-prefix-map=%s=/_/ooz" % root, "-I" + str(root / OOZ), "-I" + str(root / SIMDE)]
    sources = [str(root / FRONT)] + [str(root / OOZ / name) for name in ("kraken.cpp", "bitknit.cpp", "lzna.cpp")]
    link = ["-Wl,-dead_strip", "-Wl,-x", "-Wl,-S", "-Wl,-exported_symbol,_main"]
    env = {k: v for k, v in os.environ.items() if k not in ("CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "CPATH", "CPLUS_INCLUDE_PATH")}
    if sys.platform == "darwin":
        compiler = "c++"
        target = ["-target", "arm64-apple-macos12.0"]
    else:
        compiler = "clang++"
        library = Path(os.environ.get("LUSTRE_LIBCXX_HEADERS") or LIBCXX)
        if not (library / "__config").is_file():
            raise FileNotFoundError("Set LUSTRE_LIBCXX_HEADERS to libc++'s include/c++/v1 (%s)" % library)
        headers = root / HEADERS
        shutil.copytree(mac_headers(), headers)
        shutil.copytree(headers, dist / HEADERS)
        (root / "libSystem.tbd").write_text(MAC_SYSTEM, encoding="utf-8")
        own = subprocess.run([compiler, "-print-resource-dir"], check=True, capture_output=True, text=True, env=env).stdout.strip()
        target = ["--target=arm64-apple-macos12.0", "-nostdinc", "-nostdinc++", "-isystem", str(headers / "libcxx"), "-isystem", str(library),
                  "-isystem", str(headers), "-isystem", own + "/include"]
        link += ["-fuse-ld=lld", "-nostdlib", "-Wl,-adhoc_codesign", str(root / "libSystem.tbd")]
    version = subprocess.run([compiler, "--version"], check=True, capture_output=True, text=True, env=env).stdout
    (dist / toolchain(False, True)).write_text(version.splitlines()[0] + "\n", encoding="utf-8")
    subprocess.run([compiler] + target + flags + sources + link + ["-o", str(dist / "ooz")], check=True, env=env)


def cross():
    """The compiler, and CMake's options for it, that make ooz.exe on another system than Windows."""
    compiler = Path(os.environ.get("CXX_WIN") or LLVM_MINGW)
    if not compiler.is_file() or not compiler.name.endswith("clang++"):
        raise FileNotFoundError("Set CXX_WIN to LLVM-MinGW's x86_64-w64-mingw32-clang++ (%s)" % compiler)
    return compiler, ["-DCMAKE_SYSTEM_NAME=Windows", "-DCMAKE_SYSTEM_PROCESSOR=AMD64", "-DCMAKE_CXX_COMPILER=" + str(compiler),
                      "-DCMAKE_RC_COMPILER=" + str(compiler)[:-len("clang++")] + "windres"]


def build(archives, license_file, output, windows, macos=False):
    """Output is a new Resources/ooz folder outside the checkout."""
    # The copy distributed beside the executable must also work outside a checkout.
    here = Path(__file__).resolve().parent
    if here.parent.name == "native" and any(
            path.resolve().is_relative_to(here.parent.parent) for path in (archives, output)):
        raise ValueError("Use a separate directory outside the Lustre checkout")
    if output.exists():
        raise FileExistsError(output)
    license_text = license_file.read_text(encoding="utf-8")
    if "Version 3, 29 June 2007" not in license_text or "END OF TERMS AND CONDITIONS" not in license_text:
        raise ValueError("Supply the GNU GPL v3 text")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
        root = Path(tmp).resolve()
        dist = root / "dist"
        dist.mkdir()
        for name, digest in PINS.items():
            archive = dist / (name + ".tar.gz")
            shutil.copyfile(archives / archive.name, archive)
            if hashlib.sha256(archive.read_bytes()).hexdigest() != digest:
                raise ValueError("Unexpected archive for " + name)
            with tarfile.open(archive) as t:
                t.extractall(root, filter="data")
        shutil.copyfile(here / FRONT, root / FRONT)
        shutil.copyfile(here / FRONT, dist / FRONT)
        shutil.copyfile(license_file, dist / "GPL-3.0.txt")
        shutil.copyfile(root / SIMDE / "COPYING", dist / "SIMDe-MIT.txt")
        shutil.copyfile(__file__, dist / "build.py")
        if macos:
            build_mac(root, dist)
            dist.rename(output)
            return
        (root / "CMakeLists.txt").write_text(CMAKE, encoding="utf-8")
        configure = ["cmake", "-S", str(root), "-B", str(root / "build"), "-DCMAKE_BUILD_TYPE=Release",
                     "-DOOZ=" + OOZ, "-DSIMDE=" + SIMDE]
        env = dict(os.environ)
        visual_studio = windows and os.name == "nt"
        if visual_studio:
            configure += ["-A", "x64"]
        else:
            for name in ("CFLAGS", "CXXFLAGS", "CPPFLAGS", "LDFLAGS", "CMAKE_GENERATOR"):
                env.pop(name, None)
            compiler, link = "c++", "-static-libstdc++ -static-libgcc -s -Wl,--build-id=none"
            if windows:
                compiler, options = cross()
                configure += options
                link = "-static -s -mconsole -Wl,--no-insert-timestamp"
            configure += ["-DCMAKE_CXX_FLAGS=-march=x86-64 -mtune=generic -fno-exceptions -fno-rtti -ffile-prefix-map=" + str(root) + "=/_/ooz",
                          "-DCMAKE_EXE_LINKER_FLAGS=" + link]
            version = subprocess.run([str(compiler), "--version"], check=True, capture_output=True, text=True, env=env).stdout
            (dist / toolchain(windows)).write_text(version.splitlines()[0] + "\n", encoding="utf-8")
        if windows and not visual_studio:
            texts = archives / RUNTIME
            if not texts.is_dir():
                texts = here.parent / "shader_compiler" / "notices" / "llvm-mingw"
            (dist / RUNTIME).mkdir()
            for name in RUNTIME_TEXTS:
                shutil.copyfile(texts / name, dist / RUNTIME / name)
        subprocess.run(configure, check=True, env=env)
        subprocess.run(["cmake", "--build", str(root / "build"), "--config", "Release",
                        "--target", "ooz", "--parallel", "4"], check=True, env=env)
        exe = root / "build" / ("Release/ooz.exe" if visual_studio else "ooz.exe" if windows else "ooz")
        shutil.copy2(exe, dist / exe.name)
        dist.rename(output)


def stage(source, destination, windows, macos=False):
    """Include corresponding source and notices even in a cross-platform package."""
    source, destination = Path(source), Path(destination)
    here = Path(__file__).resolve().parent
    files = ["ooz.exe" if windows else "ooz", toolchain(windows, macos), "GPL-3.0.txt", "SIMDe-MIT.txt", "build.py", FRONT]
    if windows:                                   # (the packages' ooz.exe is the LLVM-MinGW build)
        files += [RUNTIME + "/" + name for name in RUNTIME_TEXTS]
    if macos:                                     # (with what our build has instead of Apple's SDK)
        files += [path.relative_to(source).as_posix() for path in sorted((source / HEADERS).rglob("*")) if path.is_file()]
    for name, digest in PINS.items():
        archive = name + ".tar.gz"
        if hashlib.sha256((source / archive).read_bytes()).hexdigest() != digest:
            raise ValueError("Unexpected archive for " + name)
        files.append(archive)
    for name in ("build.py", FRONT):
        if not (source / name).is_file() or (source / name).read_bytes() != (here / name).read_bytes():
            raise ValueError("Rebuild the helper with the current " + name)
    for name in files:
        file = source / name
        if not file.is_file() or file.is_symlink() or not file.stat().st_size:
            raise ValueError("Missing or invalid helper file " + name)
    destination.mkdir(parents=True)
    for name in files:
        (destination / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source / name, destination / name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archives", type=Path)
    parser.add_argument("license", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--windows", action="store_true", help="ooz.exe: Visual Studio x64 on Windows, LLVM-MinGW elsewhere")
    parser.add_argument("--macos", action="store_true", help="the program for Apple silicon Macs: the Mac's own compiler there, clang and lld elsewhere")
    args = parser.parse_args()
    if args.windows and args.macos:
        parser.error("--windows or --macos")
    build(args.archives, args.license, args.output, args.windows, args.macos)
