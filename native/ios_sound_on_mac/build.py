#!/usr/bin/env python3
"""Sound for Apple-silicon Macs from Wwise's iOS sound engine, built on any system with clang and ld64.lld (no Apple SDK, no download).

  python3 -I native/ios_sound_on_mac/build.py --sdk <Wwise 2019.2 SDK> --integration <Wwise/AkSoundEngine of the Mac integration's
          source> --api <Assets/Wwise/Deployment/API of your own integration> --out <folder>

Writes  libLustreSound.dylib    your Wwise SDK's iOS libraries, your integration's Mac wrapper and shim.m in one library
        libAkSoundEngine.dylib  what the game opens: passes calls on to it, or to the silent stand-in when it cannot (relay.c)
Audiokinetic's files are only read. The first library is linked for iOS as its parts are; then the system OUR result names in its
header is changed from iOS to macOS, and it is signed ad hoc. Nothing of Audiokinetic's, and neither library, is committed."""
import argparse
import hashlib
from pathlib import Path
import re
import struct
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path[:0] = [str(ROOT / "setup" / "lib"), str(HERE.parent / "silent_sound")]
import macsign  # noqa: E402
import build as silent  # noqa: E402  (native/silent_sound/build.py)

SOURCES = ["Mac/SoundEngine_wrap.cxx", "Common/AkSoundEngineStubs.cpp", "Common/AkCallbackSerializer.cpp", "Common/AkFileLocationBase.cpp",
           "Common/AkMultipleFileLocation.cpp", "Common/AkFilePackage.cpp", "Common/AkFilePackageLUT.cpp", "Mac/AkDefaultIOHookBlocking.cpp"]
# the libraries the integration's own Mac project links
LIBRARIES = ("MusicEngine SpatialAudio MemoryMgr StreamMgr SoundEngine SilenceSource SineSource ToneSource SynthOneSource VorbisDecoder OpusDecoder "
             "AudioInputSource CompressorFX DelayFX ExpanderFX FlangerFX GainFX GuitarDistortionFX HarmonizerFX MatrixReverbFX MeterFX ParametricEQFX "
             "PeakLimiterFX PitchShifterFX RecorderFX ReflectFX RoomVerbFX StereoDelayFX TimeStretchFX TremoloFX AACDecoder").split()
# loaded with the library, so that every symbol the engine leaves open is there. The symbols are looked up in all that is loaded: which of
# Apple's libraries holds a class differs between macOS versions.
SYSTEM = {"AudioToolbox": "/System/Library/Frameworks/AudioToolbox.framework/Versions/A/AudioToolbox",
          "Foundation": "/System/Library/Frameworks/Foundation.framework/Versions/C/Foundation",
          "CoreFoundation": "/System/Library/Frameworks/CoreFoundation.framework/Versions/A/CoreFoundation",
          "objc": "/usr/lib/libobjc.A.dylib", "cxx": "/usr/lib/libc++.1.dylib", "System": "/usr/lib/libSystem.B.dylib"}
LC_BUILD_VERSION, IOS, MACOS = 0x32, 2, 1


def to_macos(data):
    """A library's bytes with the system it names changed from iOS to macOS 12."""
    out = bytearray(data)
    if struct.unpack_from("<I", out, 0)[0] != 0xFEEDFACF:
        raise ValueError("not a 64-bit Mach-O file")
    at, done = 32, 0
    for _ in range(struct.unpack_from("<I", out, 16)[0]):
        command, size = struct.unpack_from("<2I", out, at)
        if command == LC_BUILD_VERSION:
            if struct.unpack_from("<I", out, at + 8)[0] != IOS:
                raise ValueError("not a library for iOS")
            struct.pack_into("<3I", out, at + 8, MACOS, 12 << 16, 12 << 16)
            done += 1
        at += size
    if done != 1:
        raise ValueError("%d system marks, not one" % done)
    return rehash(out)


def rehash(data):
    """A linker-signed library after a change of its bytes: the page hashes in its (ad-hoc) signature made again."""
    for at, command, _ in macsign.commands(data):
        if command == macsign.LC_CODE_SIGNATURE:
            blob = struct.unpack_from("<I", data, at + 8)[0]
            break
    else:
        raise ValueError("not signed by the linker")
    directory = blob + struct.unpack_from(">I", data, blob + 16)[0]         # (SuperBlob: magic, length, count, then type + offset)
    magic, _, _, _, hashes, _, _, count, limit = struct.unpack_from(">9I", data, directory)
    size, kind, _, page = struct.unpack_from(">4B", data, directory + 36)
    if magic != 0xFADE0C02 or (size, kind) != (32, 2):
        raise ValueError("not a SHA-256 code directory")
    for i in range(count):
        data[directory + hashes + 32 * i:directory + hashes + 32 * i + 32] = hashlib.sha256(data[i << page:min((i + 1) << page, limit)]).digest()
    return bytes(data)


def stubs(folder, target):
    out = []
    for name, path in SYSTEM.items():
        stub = folder / (name + "." + target + ".tbd")
        stub.write_text("--- !tapi-tbd\ntbd-version: 4\ntargets: [ arm64-%s ]\ninstall-name: '%s'\nexports:\n  - targets: [ arm64-%s ]\n    symbols: [ %s ]\n...\n"
                        % (target, path, target, "dyld_stub_binder" if name == "System" else "_lustre_none_" + name), encoding="utf-8")
        out += ["-needed_library", str(stub)]
    return out


# (-S at the linker: no debug notes, which name the folders of the machine that built it)
def run(*command):
    subprocess.run([str(c) for c in command], check=True)


def sound(a, temp):
    resources = subprocess.run(["clang", "-print-resource-dir"], check=True, capture_output=True, text=True).stdout.strip()
    objects = [temp / "shim.o"]
    run("clang", "-target", "arm64-apple-ios14.0", "-O2", "-fvisibility=hidden", "-fno-objc-arc", "-Wall", "-Werror", "-Wno-objc-root-class",
        "-c", HERE / "shim.m", "-o", objects[0])
    for source in SOURCES + [HERE / "paths.cpp"]:
        objects.append(temp / (Path(source).stem + ".o"))
        run("clang++", "-target", "arm64-apple-ios14.0", "-std=c++11", "-O2", "-nostdinc", "-nostdinc++", "-isystem", HERE / "include", "-isystem", resources + "/include",
            "-I" + str(a.sdk / "include"), "-I" + str(a.integration / "Mac"), "-I" + str(a.integration / "Common"), "-DNDEBUG", "-DAK_OPTIMIZED",
            "-fvisibility=hidden", "-fvisibility-inlines-hidden", "-Wno-everything", "-c", a.integration / source, "-o", objects[-1])
    libraries = [a.sdk / "iOS" / "Release-iphoneos" / "lib" / ("libAk%s.a" % n) for n in LIBRARIES]
    missing = [str(x) for x in libraries if not x.is_file()]
    if missing:
        sys.exit("not in the Wwise SDK: " + ", ".join(missing))
    linked, out = temp / "ios.dylib", a.out / "libLustreSound.dylib"
    run("ld64.lld", "-dylib", "-arch", "arm64", "-platform_version", "ios", "14.0", "14.0", "-adhoc_codesign", "-undefined", "dynamic_lookup", "-ObjC", "-dead_strip", "-S",
        "-install_name", "@rpath/libLustreSound.dylib", "-o", linked, *objects, *libraries, *stubs(temp, "ios"))
    out.write_bytes(to_macos(linked.read_bytes()))
    return out


def relay(a, temp):
    names = silent.declared(a.api, "macos")
    source = silent.numbered((HERE.parent / "silent_sound" / "silent.c").read_text(encoding="utf-8"), names)
    answered = set(re.findall(r"^API [\w *]*?(CSharp_\w+)\(", source, re.M))
    rest = silent.rest(a.api, "macos", answered)
    # the silent functions under names of their own, inside this library only
    parts = {"silent": source, "rest": rest}
    for name in parts:
        text = re.sub(r"\bCSharp_", "silent_CSharp_", parts[name])
        (temp / (name + ".c")).write_text(re.sub(r"#define API .*", "#define API", text), encoding="utf-8")
    order = sorted(names)
    table = ["extern char %s[];" % ("silent_" + n) for n in order]
    table += ["const int lustre_count = %d;" % len(order), "const char *const lustre_names[] = { %s };" % ", ".join('"%s"' % n for n in order),
              "void *lustre_slots[] = { %s };" % ", ".join("silent_" + n for n in order), "__asm__("]
    for i, n in enumerate(order):
        table.append('".globl _%s\\n.p2align 2\\n_%s:\\n adrp x16, _lustre_slots+%d@PAGE\\n ldr x16, [x16, _lustre_slots+%d@PAGEOFF]\\n br x16\\n"' % (n, n, i * 8, i * 8))
    (temp / "table.c").write_text("\n".join(table) + ");\n", encoding="utf-8")
    objects = []
    strings = ["-DNARROW_STRINGS"] if silent.narrow(a.api, "macos", answered) else []
    for c in (temp / "silent.c", temp / "rest.c", temp / "table.c", HERE / "relay.c"):
        objects.append(temp / ("relay_" + c.stem + ".o"))
        run("clang", "-target", "arm64-apple-macos12.0", "-O2", "-ffreestanding", "-fno-stack-protector", "-fvisibility=hidden", "-Wall", "-Wno-unused-parameter", *strings,
            "-c", c, "-o", objects[-1])
    out = a.out / "libAkSoundEngine.dylib"
    run("ld64.lld", "-dylib", "-arch", "arm64", "-platform_version", "macos", "12.0", "12.0", "-adhoc_codesign", "-undefined", "dynamic_lookup", "-S",
        "-install_name", "@rpath/libAkSoundEngine.dylib", "-o", out, *objects, *stubs(temp, "macos"))
    return out, order


def exported(path):
    text = subprocess.run(["llvm-nm", "--defined-only", "--extern-only", str(path)], check=True, capture_output=True, text=True).stdout
    return {line.split()[-1].lstrip("_") for line in text.splitlines() if line}


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("sdk", "integration", "api", "out"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    a.out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=a.out) as temp:
        engine = sound(a, Path(temp))
        front, names = relay(a, Path(temp))
    for path in (engine, front):
        missing = sorted(set(names) - exported(path))
        print("%s: %d bytes, %d functions, %d missing%s" % (path.name, path.stat().st_size, len(names), len(missing), ": " + ", ".join(missing[:5]) if missing else ""))
        if missing:
            sys.exit(1)


if __name__ == "__main__":
    main()
