#!/usr/bin/env python3
"""Sound for iPhones and iPads: Wwise's own iOS sound engine with your integration's glue, as one static library, and the C# side for it.
Built on any system with clang and llvm-ar (no Apple SDK, no download).

  python3 -I native/ios_sound/build.py --sdk <Wwise 2019.2 SDK> --integration <Wwise/AkSoundEngine of the Mac integration's source>
          --api <Assets/Wwise/Deployment/API of your own integration> --out <folder>

Writes  libAkSoundEngine.a      the glue (your integration's Mac wrapper: iOS has the same functions) and the SDK's iOS libraries in one archive
        API/iOS/*.cs            your integration's Mac C# files for UNITY_IOS, calling the library inside the app (__Internal)
        frameworks.txt          what the app links with it
Audiokinetic's files are only read. Nothing written here is ever committed or shipped apart from your own app."""
import argparse
from pathlib import Path
import re
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "ios_sound_on_mac"))
import build as mac  # noqa: E402  (the glue's sources, the SDK's libraries, the header stand-ins)

TARGET = "arm64-apple-ios15.0"
FRAMEWORKS = ["AVFoundation", "AudioToolbox", "CoreAudio", "Foundation", "UIKit"]
GUARD = "(UNITY_STANDALONE_OSX && !UNITY_EDITOR) || UNITY_EDITOR_OSX"


def csharp(api, out):
    """The Mac files with the guard and the library's name changed; every file must have both ends of the guard."""
    names, made = set(), {}
    for source in sorted((api / "Generated" / "Mac").glob("*_Mac.cs")):
        text = source.read_text(encoding="utf-8-sig")
        if text.count(GUARD) != 2:
            sys.exit("%s: not the platform guard this knows" % source)
        text = text.replace(GUARD, "UNITY_IOS && !UNITY_EDITOR").replace('DllImport("AkSoundEngine"', 'DllImport("__Internal"')
        names |= set(re.findall(r'EntryPoint="(\w+)"', text))
        made[source.name.replace("_Mac.cs", "_iOS.cs")] = text
    if not names:
        sys.exit("no functions for C# in %s: --api is the folder Wwise/Deployment/API of an integration that has the platform Mac" % (api / "Generated" / "Mac"))
    folder = out / "API" / "iOS"
    folder.mkdir(parents=True, exist_ok=True)
    for old in folder.glob("*.cs"):
        old.unlink()
    for name, text in made.items():
        (folder / name).write_text(text, encoding="utf-8", newline="\n")
    return names


def library(a, temp):
    resources = subprocess.run(["clang", "-print-resource-dir"], check=True, capture_output=True, text=True).stdout.strip()
    objects = []
    for source in mac.SOURCES + [HERE.parent / "ios_sound_on_mac" / "paths.cpp"]:
        objects.append(temp / ("lustre_" + Path(source).stem + ".o"))
        mac.run("clang++", "-target", TARGET, "-std=c++11", "-O2", "-nostdinc", "-nostdinc++", "-isystem", HERE.parent / "ios_sound_on_mac" / "include",
                "-isystem", resources + "/include", "-I" + str(a.sdk / "include"), "-I" + str(a.integration / "Mac"), "-I" + str(a.integration / "Common"),
                "-DNDEBUG", "-DAK_OPTIMIZED", "-fvisibility=hidden", "-fvisibility-inlines-hidden", "-Wno-everything", "-c", a.integration / source, "-o", objects[-1])
    libraries = [a.sdk / "iOS" / "Release-iphoneos" / "lib" / ("libAk%s.a" % n) for n in mac.LIBRARIES]
    missing = [str(x) for x in libraries if not x.is_file()]
    if missing:
        sys.exit("not in the Wwise SDK: " + ", ".join(missing))
    out = a.out / "libAkSoundEngine.a"
    if out.exists():
        out.unlink()
    mac.run("llvm-libtool-darwin", "-static", "-arch_only", "arm64", "-no_warning_for_no_symbols", "-o", out, *objects, *libraries)
    return out


def symbols(path, *flags):
    text = subprocess.run(["llvm-nm", *flags, str(path)], check=True, capture_output=True, text=True).stdout
    return {line.split()[-1] for line in text.splitlines() if line and not line.endswith(":")}


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    for name in ("sdk", "integration", "api", "out"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    a.out.mkdir(parents=True, exist_ok=True)
    names = csharp(a.api, a.out)
    with tempfile.TemporaryDirectory(dir=a.out) as temp:
        path = library(a, Path(temp))
    have = symbols(path, "--defined-only", "--extern-only")
    missing = sorted(n for n in names if "_" + n not in have)
    left = sorted(symbols(path, "--undefined-only") - have)
    (a.out / "frameworks.txt").write_text("\n".join(FRAMEWORKS) + "\n", encoding="utf-8")
    (a.out / "undefined.txt").write_text("\n".join(left) + "\n", encoding="utf-8")
    print("%s: %d bytes, %d functions for C#, %d missing%s; %d names left for iOS (undefined.txt)"
          % (path.name, path.stat().st_size, len(names), len(missing), ": " + ", ".join(missing[:5]) if missing else "", len(left)))
    if missing:
        sys.exit(1)


if __name__ == "__main__":
    main()
