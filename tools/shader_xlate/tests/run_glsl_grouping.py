#!/usr/bin/env python3
"""Check the GLSL Negate grouping fix in a built Lustre.ShaderXlate.dll.

The host in tests/glsl_grouping calls the library's InstGen.GetExpression on FP32/FP64/S32 ASTs (unary, multiply with
a negated left or right operand, negated add, nested negate) and compares the 15 GLSL strings with the grouped forms.
`--baseline-library` additionally runs an older library and expects all 15 cases to fail.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

HOST = Path(__file__).resolve().parent / "glsl_grouping"
PACKAGE = HOST.parents[1]
CASES = 15


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def need(ok, why):
    if not ok:
        raise ValueError(why)


def newest_sdk(dotnet):
    """The highest installed stable .NET 10+ SDK, pinned in the host's global.json."""
    listed = subprocess.run([str(dotnet), "--list-sdks"], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=20)
    need(listed.returncode == 0, "dotnet --list-sdks failed")
    versions = []
    for line in listed.stdout.splitlines():
        match = re.fullmatch(r"(\d+)\.(\d+)\.(\d+) \[.+\]", line.strip())
        if match and int(match[1]) >= 10:
            versions.append(tuple(map(int, match.groups())))
    need(versions, "no stable .NET 10 or later SDK is installed")
    return ".".join(map(str, max(versions)))


def check(library, dotnet, output, baseline_library=None, package_cache=None):
    library, dotnet = Path(library).resolve(), Path(dotnet).resolve()
    output = Path(output).absolute()
    need(library.is_file() and dotnet.is_file(), "--library and --dotnet must be existing files")
    need(not output.exists() and not output.is_symlink(), "work directory already exists; choose a new path")
    need(PACKAGE.resolve() not in output.resolve().parents, "work directory must be outside the shader_xlate folder")
    if baseline_library:
        baseline_library = Path(baseline_library).resolve()
        need(baseline_library.is_file() and baseline_library != library, "--baseline-library must be another existing file")
    version = newest_sdk(dotnet)
    output.mkdir(parents=True)
    host = output / "host"
    shutil.copytree(HOST, host)
    (host / "global.json").write_text(json.dumps({"sdk": {"version": version, "rollForward": "disable"}}) + "\n")
    # DOTNET_CLI_HOME moves NuGet's default cache into the work directory, so name the real cache explicitly.
    cache = Path(package_cache or os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages").resolve()
    env = dict(os.environ, NUGET_PACKAGES=str(cache), DOTNET_CLI_HOME=str(output / ".dotnet-home"), DOTNET_PROCESSOR_COUNT="2",
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DO_NOT_TRACK="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")

    def run(label, args, expected):
        with (output / (label + ".stdout")).open("x") as log:
            result = subprocess.run([str(x) for x in args], cwd=host, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=90)
        need(result.returncode == expected, label + " exited " + str(result.returncode) + "; see " + str(output / (label + ".stdout")))

    run("host-build", [dotnet, "build", "Grouping.csproj", "-c", "Release", "-m:1", "--disable-build-servers",
                       "--configfile", "NuGet.Config", "-p:UseSharedCompilation=false",
                       "-p:ImportDirectoryBuildProps=false", "-p:ImportDirectoryBuildTargets=false"], 0)
    dll = host / "bin/Release/net10.0/Grouping.dll"
    results = {}
    for role, lib, expected in [("candidate", library, 0)] + ([("baseline", baseline_library, 1)] if baseline_library else []):
        target = output / (role + "-cases.json")
        run(role, [dotnet, dll, lib, sha(lib), target], expected)
        row = json.loads(target.read_text())
        need(row["Library"] == str(lib) and row["Sha256"] == sha(lib) and row["CaseCount"] == CASES,
             role + ": unexpected library or case count")
        need(row["Failed"] == (CASES if role == "baseline" else 0), role + ": " + str(row["Failed"]) + " cases failed")
        results[role] = row
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--library", type=Path, required=True, help="built Lustre.ShaderXlate.dll")
    parser.add_argument("--dotnet", type=Path, required=True, help="dotnet executable (.NET 10 SDK)")
    parser.add_argument("--work", type=Path, required=True, help="a new work directory outside the repository")
    parser.add_argument("--package-cache", type=Path, help="NuGet package cache (default: $NUGET_PACKAGES or ~/.nuget/packages)")
    parser.add_argument("--baseline-library", type=Path, help="older library expected to fail every case")
    args = parser.parse_args()
    try:
        check(args.library, args.dotnet, args.work, args.baseline_library, args.package_cache)
    except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print("GLSL grouping check: FAIL: " + str(error), file=sys.stderr)
        raise SystemExit(1)
    print("GLSL grouping check: PASS (" + str(CASES) + " cases)")


if __name__ == "__main__":
    main()
