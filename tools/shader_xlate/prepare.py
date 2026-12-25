#!/usr/bin/env python3
"""Verify the pinned Ryujinx shader subset, write the patched sources to a new work directory and optionally build
Lustre.ShaderXlate.dll there."""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import sys

PACKAGE = Path(__file__).resolve().parent


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def safe_relative(value):
    path = PurePosixPath(value)
    if not value or path.is_absolute() or ".." in path.parts or "\\" in value or ":" in value:
        raise ValueError("unsafe source path: " + value)
    return path


def read_checked(path, digest):
    path = Path(path)
    if path.is_symlink() or not path.is_file():
        raise ValueError("missing or symbolic source input: " + str(path))
    data = path.read_bytes()
    if sha256(data) != digest:
        raise ValueError("source hash mismatch: " + str(path))
    return data


def verified_sources(package=PACKAGE):
    """Returns the raw upstream bytes and the patched source bytes; raises before anything is written."""
    package = Path(package)
    vendor = package / "vendor/ryujinx"
    manifest = json.loads((vendor / "SOURCE.json").read_text())
    upstream = manifest.get("Upstream", {})
    if (manifest.get("Format") != 1 or not re.fullmatch(r"[0-9a-f]{40}", (upstream.get("Commit") or ""))
            or not re.fullmatch(r"[0-9a-f]{64}", (upstream.get("ArchiveSha256") or ""))
            or not upstream.get("Repository") or not upstream.get("Tag")):
        raise ValueError("vendor/ryujinx/SOURCE.json: upstream commit/archive pin is incomplete")
    if vendor.is_symlink() or (package / "owned").is_symlink() or (package / "patches").is_symlink():
        raise ValueError("symbolic source directory")
    declared, raw = set(), {}
    for row in manifest["Files"]:
        relative = safe_relative(row["Path"])
        if str(relative) in declared:
            raise ValueError("duplicate source input: " + str(relative))
        declared.add(str(relative))
        data = read_checked(vendor / relative, row["Sha256"])
        if len(data) != row["Bytes"]:
            raise ValueError("source size mismatch: " + str(relative))
        blob = hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()
        if blob != row["GitBlobSha1"]:
            raise ValueError("git blob identity mismatch: " + str(relative))
        raw[str(relative)] = data
    actual = set()
    for path in vendor.rglob("*"):
        if path.is_symlink():
            raise ValueError("symbolic vendor input: " + str(path))
        if path.is_file() and path != vendor / "SOURCE.json":
            actual.add(path.relative_to(vendor).as_posix())
    if declared != actual:
        raise ValueError("vendor file list differs from vendor/ryujinx/SOURCE.json")
    if "LICENSE.txt" not in raw or "MIT License" not in raw["LICENSE.txt"].decode():
        raise ValueError("upstream MIT notice is missing")
    profile = json.loads((package / "patches/netstandard21.json").read_text())
    if profile.get("Format") != 1:
        raise ValueError("unknown compatibility profile")
    effective = {name[4:]: data for name, data in raw.items() if name.startswith("src/")}
    patched = set()
    for edit in profile["Edits"]:
        relative = str(safe_relative(edit["Path"]))
        if relative in patched or relative not in effective:
            raise ValueError("duplicate or undeclared compatibility edit: " + relative)
        patched.add(relative)
        before = effective[relative]
        if sha256(before) != edit["BeforeSha256"]:
            raise ValueError("compatibility baseline mismatch: " + relative)
        lines = before.decode("utf-8").splitlines(keepends=True)
        previous = len(lines) + 1
        for change in reversed(edit["Operations"]):
            start, end = change["StartLine"], change["EndLine"]
            if not 0 <= start <= end < previous or end > len(lines):
                raise ValueError("overlapping or invalid compatibility line range: " + relative)
            if "".join(lines[start:end]) != change["Before"]:
                raise ValueError("compatibility text mismatch: " + relative)
            lines[start:end] = [change["After"]]
            previous = start
        after = "".join(lines).encode()
        if sha256(after) != edit["AfterSha256"]:
            raise ValueError("compatibility output mismatch: " + relative)
        effective[relative] = after
    owned = {}
    for entry in profile["OwnedSources"]:
        name = str(safe_relative(entry["Path"]))
        data = read_checked(package / "owned" / name, entry["Sha256"])
        if name in owned:
            raise ValueError("duplicate owned compatibility source")
        owned[name] = data
        if "Destination" in entry:
            target = str(safe_relative(entry["Destination"]))
            if target in effective:
                raise ValueError("owned source would overwrite upstream input")
            effective[target] = data
    if "Shims.cs" not in owned:
        raise ValueError("netstandard compatibility shim is missing")
    return manifest, raw, effective, owned


def source_package_hashes(package):
    """Hashes of every file in this folder (build wiring, patches, notices), skipping build outputs and caches."""
    package = Path(package)
    return {p.relative_to(package).as_posix(): sha256(p.read_bytes()) for p in package.rglob("*")
            if p.is_file() and not any(part in ("bin", "obj", "__pycache__") for part in p.relative_to(package).parts)}


def prepare(output, package=PACKAGE):
    package = Path(package).resolve()
    output = Path(output).absolute()
    if output.exists() or output.is_symlink():
        raise ValueError("work directory already exists; choose a new path")
    # checked as given and resolved (a linked parent folder or `..` can lead into this folder or an Assets folder); the
    # resolved path is the one written
    resolved = output.resolve()
    if any(package in p.parents or any(part.casefold() == "assets" for part in p.parts) for p in (output, resolved)):
        raise ValueError("work directory must be outside this folder and any Unity Assets folder")
    output = resolved
    before = source_package_hashes(package)
    manifest, raw, effective, owned = verified_sources(package)
    output.mkdir(parents=True)
    for relative, data in effective.items():
        target = output / "source" / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    (output / "Shims.cs").write_bytes(owned["Shims.cs"])
    for name in ("ShaderXlate.csproj", "NuGet.Config"):
        shutil.copyfile(package / name, output / name)
    notices = output / "notices"; notices.mkdir()
    (notices / "Ryujinx-LICENSE.txt").write_bytes(raw["LICENSE.txt"])
    (notices / "Spv.Generator-LICENSE").write_bytes(raw["src/Spv.Generator/LICENSE"])
    shutil.copyfile(package / "THIRD_PARTY.md", notices / "THIRD_PARTY.md")
    inputs = {"source/" + name: sha256(data) for name, data in effective.items()}
    inputs["Shims.cs"] = sha256(owned["Shims.cs"])
    for name in ("ShaderXlate.csproj", "NuGet.Config"):
        inputs[name] = sha256((output / name).read_bytes())
    # ShaderXlate.csproj refuses to build without this file, so only prepared work directories build.
    record = {"Format": 1, "Upstream": manifest["Upstream"], "TargetFramework": "netstandard2.1",
              "InputHashes": inputs, "SourcePackageHashes": before}
    (output / "source-inputs.json").write_text(json.dumps(record, indent=2) + "\n")
    if source_package_hashes(package) != before:
        raise ValueError("source folder changed during preparation")
    return record


def verify_work(output, package=PACKAGE):
    output, package = Path(output), Path(package)
    if output.is_symlink() or (output / "source").is_symlink() or (output / "source-inputs.json").is_symlink():
        raise ValueError("symbolic link in the prepared work directory")
    record = json.loads((output / "source-inputs.json").read_text())
    if source_package_hashes(package) != record["SourcePackageHashes"]:
        raise ValueError("source folder changed since preparation")
    manifest, _raw, effective, owned = verified_sources(package)
    if (record.get("Format") != 1 or record.get("Upstream") != manifest["Upstream"]
            or record.get("TargetFramework") != "netstandard2.1"):
        raise ValueError("source-inputs.json does not match the pinned upstream/target framework")
    expected = {"source/" + name: sha256(data) for name, data in effective.items()}
    expected["Shims.cs"] = sha256(owned["Shims.cs"])
    for name in ("ShaderXlate.csproj", "NuGet.Config"):
        expected[name] = sha256((package / name).read_bytes())
    if expected != record["InputHashes"]:
        raise ValueError("source-inputs.json differs from the verified sources")
    actual = set()
    for path in (output / "source").rglob("*"):
        if path.is_symlink():
            raise ValueError("symbolic prepared source")
        if path.is_file():
            actual.add(path.relative_to(output).as_posix())
    if actual != {name for name in expected if name.startswith("source/")}:
        raise ValueError("prepared source file list changed")
    for relative, digest in expected.items():
        read_checked(output / safe_relative(relative), digest)
    return record


def build(output, dotnet, package_cache=None, package=PACKAGE):
    output, package = Path(output), Path(package)
    dotnet = Path(dotnet).resolve()
    record = verify_work(output, package)
    cache = Path(package_cache or os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages").resolve()
    dependency = cache / "system.runtime.compilerservices.unsafe/6.0.0/system.runtime.compilerservices.unsafe.6.0.0.nupkg"
    if not dependency.is_file():
        raise ValueError("System.Runtime.CompilerServices.Unsafe 6.0.0 is not in the NuGet package cache "
                         "(package feeds are cleared, so it is never downloaded)")
    dependency_lock = json.loads((package / "dependencies.json").read_text())
    dependency_root = dependency.parent
    for relative, expected in dependency_lock["Files"].items():
        read_checked(dependency_root / safe_relative(relative), expected)
    env = dict(os.environ, NUGET_PACKAGES=str(cache), DOTNET_CLI_HOME=str(output / ".dotnet-home"),
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DO_NOT_TRACK="1", DOTNET_NOLOGO="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
    command = [str(dotnet), "build", "ShaderXlate.csproj", "-c", "Release", "-m:1", "--disable-build-servers",
               "--configfile", "NuGet.Config", "-p:UseSharedCompilation=false"]
    with (output / "build.log").open("x") as log:
        result = subprocess.run(command, cwd=output, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=300)
    if result.returncode:
        raise ValueError("dotnet build failed; see " + str(output / "build.log"))
    verify_work(output, package)
    for relative, expected in dependency_lock["Files"].items():
        read_checked(dependency_root / safe_relative(relative), expected)
    assembly = output / "bin/Release/netstandard2.1/Lustre.ShaderXlate.dll"
    if not assembly.is_file():
        raise ValueError("dotnet build did not produce " + str(assembly))
    record.update({"AssemblySha256": sha256(assembly.read_bytes()),
                   "UnsafePackageSha256": sha256(dependency.read_bytes())})
    (output / "build.json").write_text(json.dumps(record, indent=2) + "\n")
    return record


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify", action="store_true", help="only verify the source pin and patches")
    parser.add_argument("--work", type=Path, help="a new work directory outside the repository")
    parser.add_argument("--dotnet", type=Path, help="build with this dotnet executable (.NET 10 SDK)")
    parser.add_argument("--package-cache", type=Path, help="NuGet package cache (default: $NUGET_PACKAGES or ~/.nuget/packages)")
    args = parser.parse_args()
    if args.verify:
        manifest, _raw, effective, _owned = verified_sources()
        print("verified Ryujinx " + manifest["Upstream"]["Commit"] + ", " + str(len(effective)) + " source files")
        return
    if not args.work:
        parser.error("--work is required unless --verify is used")
    record = prepare(args.work)
    work = args.work.absolute().resolve()              # the folder prepare() wrote (a `..` past a missing folder resolves away)
    print("prepared " + str(len(record["InputHashes"])) + " files in " + str(work))
    if args.dotnet:
        before = source_package_hashes(PACKAGE)
        record = build(work, args.dotnet, args.package_cache)
        if source_package_hashes(PACKAGE) != before:
            raise ValueError("source folder changed during the build")
        print("built " + str(work / "bin/Release/netstandard2.1/Lustre.ShaderXlate.dll")
              + " sha256=" + record["AssemblySha256"])


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print("prepare.py: " + str(error), file=sys.stderr)
        raise SystemExit(1)
