#!/usr/bin/env python3
"""Check the AstOptimizer Call-argument fix, or the embedded GLSL helper resources, in a built Lustre.ShaderXlate.dll.

The host in tests/semantic interprets small ASTs before and after AstOptimizer.Optimize: a constant Call argument
stays addressable, the caller's local is not aliased by the callee's writable parameter, and ordinary non-call
propagation still happens. `--resources-only` instead reads the three embedded GLSL helpers through the library's
resource reader and compares them with the pinned vendor files. `--expect-baseline-bug` expects the original bug.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

HOST = Path(__file__).resolve().parent / "semantic"
PACKAGE = HOST.parent.parent


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def check(library, dotnet, output, expect_baseline_bug=False, resources_only=False, package_cache=None):
    library, dotnet = Path(library).resolve(), Path(dotnet).resolve()
    output = Path(output).absolute()
    if not library.is_file() or not dotnet.is_file():
        raise ValueError("--library and --dotnet must be existing files")
    if output.exists() or output.is_symlink():
        raise ValueError("work directory already exists; choose a new path")
    if PACKAGE in output.parents:
        raise ValueError("work directory must be outside the shader_xlate folder")
    output.mkdir(parents=True)
    host = output / "host"
    shutil.copytree(HOST, host)
    # DOTNET_CLI_HOME moves NuGet's default cache into the work directory, so name the real cache explicitly.
    cache = Path(package_cache or os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages").resolve()
    env = dict(os.environ, NUGET_PACKAGES=str(cache), DOTNET_CLI_HOME=str(output / ".dotnet-home"),
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DO_NOT_TRACK="1", DOTNET_NOLOGO="1",
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
    result_path = output / "semantic.json"
    commands = [
        ([str(dotnet), "build", "Semantic.csproj", "-c", "Release", "-m:1", "--disable-build-servers",
          "--configfile", "NuGet.Config", "-p:UseSharedCompilation=false"], "host-build.log"),
        ([str(dotnet), str(host / "bin/Release/net10.0/Semantic.dll"), str(library),
          "resources" if resources_only else "baseline" if expect_baseline_bug else "fixed",
          str(result_path)], "semantic.log"),
    ]
    for command, name in commands:
        with (output / name).open("x") as log:
            result = subprocess.run(command, cwd=host, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=180)
        if result.returncode:
            raise ValueError(name[:-4] + " failed; see " + str(output / name))
    result = json.loads(result_path.read_text())
    if resources_only:
        helpers = PACKAGE / "vendor/ryujinx/src/Ryujinx.Graphics.Shader/CodeGen/Glsl/HelperFunctions"
        expected = {path.name: digest(path) for path in helpers.glob("*.glsl")}
        if not expected or result.get("ResourceSha256") != expected:
            raise ValueError("embedded GLSL helpers differ from the vendor files")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--library", required=True, type=Path, help="built Lustre.ShaderXlate.dll")
    parser.add_argument("--dotnet", required=True, type=Path, help="dotnet executable (.NET 10 SDK)")
    parser.add_argument("--work", required=True, type=Path, help="a new work directory outside the repository")
    parser.add_argument("--package-cache", type=Path, help="NuGet package cache (default: $NUGET_PACKAGES or ~/.nuget/packages)")
    parser.add_argument("--expect-baseline-bug", action="store_true", help="expect the pre-fix optimizer's bug")
    parser.add_argument("--resources-only", action="store_true", help="only compare the embedded GLSL helper resources")
    args = parser.parse_args()
    if args.resources_only and args.expect_baseline_bug:
        parser.error("--resources-only cannot be combined with --expect-baseline-bug")
    try:
        check(args.library, args.dotnet, args.work, args.expect_baseline_bug, args.resources_only, args.package_cache)
    except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print("semantic check: FAIL: " + str(error), file=sys.stderr)
        raise SystemExit(1)
    print("semantic check: PASS (" + ("GLSL helper resources" if args.resources_only else
          "baseline bug reproduced" if args.expect_baseline_bug else "Call argument fix") + ")")


if __name__ == "__main__":
    main()
