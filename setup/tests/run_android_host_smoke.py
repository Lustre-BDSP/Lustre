"""Export, build and verify a stock Unity Android smoke APK on a native Windows host.

The work directory is disposable and must be dedicated to this fixture. The
first invocation may hydrate Gradle explicitly. Later invocations use its
accepted verification metadata and the same cache, with Gradle offline.
"""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import zipfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "lib"))
import android_app  # noqa: E402

APP_ID = "org.lustre.androidhostsmoke"
VERSION = "7000.0.0b2"
REVISION = "60b2a45256de"


def verify(apk, unity):
    base = Path(android_app.player_folder(unity))
    tools = android_app.newest(base / "SDK" / "build-tools")
    badging = android_app.run([android_app.native_tool(tools, "aapt2"), "dump", "badging", apk])
    package = re.search(r"(?m)^package: name='([^']+)'", badging)
    min_sdk = re.search(r"(?m)^(?:minSdkVersion|sdkVersion):'(\d+)'$", badging)
    target_sdk = re.search(r"(?m)^targetSdkVersion:'(\d+)'$", badging)
    actual = tuple(match.group(1) if match else None for match in (package, min_sdk, target_sdk))
    if actual != (APP_ID, "29", "36"):
        raise SystemExit(f"Synthetic APK has unexpected application ID or SDK levels: {actual}")
    native_code = next((line for line in badging.splitlines() if line.startswith("native-code:")), "")
    if re.findall(r"'([^']+)'", native_code) != [android_app.ABI]:
        raise SystemExit("Synthetic APK is not ARM64-only")
    with zipfile.ZipFile(apk) as archive:
        corrupt = archive.testzip()
        if corrupt:
            raise SystemExit(f"APK member failed its ZIP CRC check: {corrupt}")
        members = [item for item in archive.namelist() if item.startswith("lib/") and item.endswith(".so")]
        required = {f"lib/{android_app.ABI}/{name}" for name in ("libunity.so", "libil2cpp.so")}
        if not required.issubset(members):
            raise SystemExit("Missing Unity or IL2CPP ARM64 library")
        for member in members:
            blob = archive.read(member)
            if android_app.METADATA.fullmatch(member.rsplit("/", 1)[-1]):
                continue
            if (not member.startswith(f"lib/{android_app.ABI}/") or blob[:6] != b"\x7fELF\x02\x01"
                    or struct.unpack_from("<H", blob, 18)[0] != 183):
                raise SystemExit(f"Not an AArch64 ELF library: {member}")
            alignment = android_app.segments(blob)
            if not alignment or min(alignment) < 16384:
                raise SystemExit(f"Incompatible 16 KiB ELF load segments: {member}")
    android_app.run([android_app.native_tool(tools, "zipalign"), "-c", "-P", "16", "4", apk])
    signer = android_app.apk_signer(tools, str(base / "OpenJDK"))
    certificate = android_app.run([*signer, "verify", "--print-certs", apk])
    print("APK SHA-256:", android_app.sha256(apk))
    print(certificate.strip())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", required=True, type=Path)
    parser.add_argument("--work", required=True, type=Path)
    parser.add_argument("--apk", required=True, type=Path)
    parser.add_argument("--gradle-home", type=Path, help="Reuse a dedicated, hydrated Windows Gradle cache")
    parser.add_argument("--hydrate", action="store_true", help="Resolve Gradle dependencies online and record checksums")
    reuse = parser.add_mutually_exclusive_group()
    reuse.add_argument("--reuse-export", action="store_true", help="Build an existing export from this workspace")
    reuse.add_argument("--retry-export", action="store_true", help="Retry an initialized project without an export")
    args = parser.parse_args()
    if os.name != "nt":
        parser.error("this fixture is for native Windows")
    unity, work, apk = (p.resolve() for p in (args.unity, args.work, args.apk))
    if not unity.is_file():
        parser.error(f"Unity.exe not found: {unity}")
    if apk.suffix.lower() != ".apk":
        parser.error("--apk must end in .apk")
    android = Path(android_app.player_folder(unity))
    for relative in (
        "OpenJDK/bin/java.exe",
        "NDK/toolchains/llvm/prebuilt/windows-x86_64/bin/clang.exe",
        "SDK/platforms/android-36/android.jar",
        "SDK/build-tools/36.0.0/lib/apksigner.jar",
        "Tools/gradle/lib/gradle-launcher-9.3.1.jar",
    ):
        if not (android / relative).is_file():
            parser.error(f"the pinned Windows Android module is missing {relative}")
    project, export = work / "Unity Project", work / "Gradle Export"
    gradle_home = args.gradle_home.resolve() if args.gradle_home else work / "Gradle Cache"
    metadata = work / "verification-metadata.xml"
    export_metadata = export / "gradle" / metadata.name
    if not args.reuse_export:
        if export.exists():
            parser.error("this workspace already has an export; use --reuse-export or a fresh workspace")
        assets = project / "Assets"
        if args.retry_export:
            if not (assets / "Editor" / "AndroidHostSmokeBuild.cs").is_file():
                parser.error("--retry-export needs an existing synthetic project")
        else:
            if project.exists():
                parser.error("use an unused --work directory, or --retry-export")
            (assets / "Editor").mkdir(parents=True)
            for folder in ("Packages", "ProjectSettings"):
                (project / folder).mkdir()
            (project / "Packages" / "manifest.json").write_text(json.dumps({
                "dependencies": {"com.unity.modules.imgui": "1.0.0"},
            }), encoding="utf-8")
            (project / "ProjectSettings" / "ProjectVersion.txt").write_text(
                f"m_EditorVersion: {VERSION}\nm_EditorVersionWithRevision: {VERSION} ({REVISION})\n", encoding="utf-8")
        shutil.copyfile(HERE / "AndroidHostSmokeBuild.cs", assets / "Editor" / "AndroidHostSmokeBuild.cs")
        shutil.copyfile(HERE / "AndroidHostSmokeMarker.cs", assets / "AndroidHostSmokeMarker.cs")
        env = dict(os.environ, LUSTRE_SMOKE_ANDROID_EXPORT=str(export), UPM_CACHE_ROOT=str(work / "UPM Cache"),
                   ANDROID_USER_HOME=str(work / "Android Home"), GRADLE_USER_HOME=str(gradle_home))
        log = work / "unity_export.log"
        result = subprocess.run([unity, "-batchmode", "-nographics", "-quit", "-projectPath", project, "-buildTarget",
                                 "Android", "-executeMethod", "AndroidHostSmokeBuild.Export", "-logFile", log], env=env)
        if result.returncode:
            raise SystemExit(f"Unity Android export failed ({result.returncode}). See {log}")
    if not (export / "settings.gradle").is_file() or not (export / "unityLibrary").is_dir():
        parser.error(f"No valid Gradle export in {export}")
    if args.hydrate:
        if metadata.exists():
            parser.error("verification metadata already exists; use a fresh work directory to hydrate new inputs")
        android_app.assemble(export, unity, gradle_home=gradle_home, hydrate=True)
        shutil.copyfile(export_metadata, metadata)
    if not metadata.is_file():
        parser.error("verification metadata is missing; hydrate this work directory once")
    shutil.copyfile(metadata, export_metadata)
    signed = work / "verified-smoke.apk"
    android_app.build(export, unity, signed, work / "test.keystore", gradle_home=gradle_home)
    verify(signed, unity)
    apk.parent.mkdir(parents=True, exist_ok=True)
    if signed != apk:
        pending = apk.with_suffix(".apk.pending")
        shutil.copyfile(signed, pending)
        pending.replace(apk)
    print("Verified synthetic APK:", apk)


if __name__ == "__main__":
    main()
