#!/usr/bin/env python3
"""Check that the owned compiler fixes (AST snapshot guard, transitive raw-call register summaries) still behave.

Builds the shipping library with prepare.py, checks that no test or research types ship in it, then builds a copy of
the same sources plus the test classes from tests/compiler_regressions and runs them through a small host.
`--mode baseline` with `--package` pointing at an older shader_xlate folder expects the original bugs instead.
"""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

TOOL = Path(__file__).resolve().parents[1]
FIXTURES = TOOL / "tests/compiler_regressions"
FIXTURE_NAMES = {"AstSnapshotCpuTests.cs", "CallSummaryCpuTests.cs", "RegressionHost.cs"}
# Names of test classes and research-only code that must never be compiled into the shipping library.
EXCLUDED_SOURCE_TOKENS = ("DeclaredC2", "PackedHighIsolation", "CpuMemoryObserver", "AstMotionDiagnostics",
                          "AstSnapshotCpuTests", "CallSummaryCpuTests", "MetadataGpuAccessor", "NvnProgramMetadataReader")


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def need(ok, why):
    if not ok:
        raise ValueError(why)


def assert_shipping_sources(root, hashes):
    """The prepared shipping sources match their hashes and contain no test/research classes."""
    for name, expected in hashes.items():
        path = Path(root) / name
        need(sha(path) == expected, "shipping source hash changed: " + name)
        if name.startswith("source/") and name.endswith(".cs"):
            text = path.read_text()
            need(not any(token in text for token in EXCLUDED_SOURCE_TOKENS),
                 "test/research source in the shipping sources: " + name)


def check(package, dotnet, output, mode="candidate", package_cache=None):
    package, dotnet = Path(package).resolve(), Path(dotnet).resolve()
    output = Path(output).absolute()
    need(mode in ("baseline", "candidate"), "mode must be baseline or candidate")
    need(not output.exists() and not output.is_symlink(), "work directory already exists; choose a new path")
    resolved = output.resolve()
    need(all(root != resolved and root not in resolved.parents for root in (package, TOOL.resolve())),
         "work directory must be outside the shader_xlate folder")
    need({p.name for p in FIXTURES.iterdir()} == FIXTURE_NAMES, "unexpected files in tests/compiler_regressions")
    spec = importlib.util.spec_from_file_location("compiler_regression_prepare", package / "prepare.py")
    prepare = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(prepare)
    cache = Path(package_cache or os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget/packages").resolve()

    output.mkdir(parents=True)
    shipping = output / "shipping"
    prepare.prepare(shipping, package)
    built = prepare.build(shipping, dotnet, cache, package)
    shipping_dll = shipping / "bin/Release/netstandard2.1/Lustre.ShaderXlate.dll"
    shipping_inputs = dict(built["InputHashes"])
    assert_shipping_sources(shipping, shipping_inputs)

    # A separate test library: the same sources plus the test classes. It is never the shipping library.
    test_lib = output / "test-library"
    test_lib.mkdir()
    for name in shipping_inputs:
        target = test_lib / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(shipping / name, target)
    # ShaderXlate.csproj only builds next to a source-inputs.json.
    (test_lib / "source-inputs.json").write_text(json.dumps({"Format": 1, "TestLibrary": True}) + "\n")
    for name in ("AstSnapshotCpuTests.cs", "CallSummaryCpuTests.cs"):
        shutil.copy2(FIXTURES / name, test_lib / "source" / name)
    helper_path = test_lib / "source/Ryujinx.Graphics.Shader/Translation/RawCallSummaries.cs"
    if not helper_path.exists():
        # An older package without the helper: add it so the test classes compile against the baseline.
        need(mode == "baseline", "the shipping sources must include RawCallSummaries.cs")
        helper_path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(TOOL / "owned/RawCallSummaries.cs", helper_path)

    host = output / "host"
    host.mkdir()
    shutil.copy2(FIXTURES / "RegressionHost.cs", host / "Program.cs")
    (host / "NuGet.Config").write_text("<configuration><packageSources><clear /></packageSources></configuration>\n")
    (host / "Host.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="Program.cs"/></ItemGroup></Project>\n')
    env = dict(os.environ, NUGET_PACKAGES=str(cache), DOTNET_CLI_HOME=str(output / ".dotnet-home"), DOTNET_PROCESSOR_COUNT="2",
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DO_NOT_TRACK="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
    flags = ["-c", "Release", "-m:1", "--disable-build-servers", "--configfile", "NuGet.Config", "-p:UseSharedCompilation=false",
             "-p:ImportDirectoryBuildProps=false", "-p:ImportDirectoryBuildTargets=false"]

    def run(label, command, cwd):
        with (output / (label + ".stdout")).open("x") as out, (output / (label + ".stderr")).open("x") as err:
            result = subprocess.run([str(v) for v in command], cwd=cwd, env=env, stdout=out, stderr=err, timeout=180)
        need(result.returncode == 0, label + " failed; see " + str(output / (label + ".stderr")))
        return (output / (label + ".stdout")).read_text()

    run("test-library-build", [dotnet, "build", "ShaderXlate.csproj", *flags], test_lib)
    run("host-build", [dotnet, "build", "Host.csproj", *flags], host)
    host_dll = host / "bin/Release/net10.0/Host.dll"
    test_dll = test_lib / "bin/Release/netstandard2.1/Lustre.ShaderXlate.dll"
    results = {}
    for role, library in (("shipping", shipping_dll), ("authored", test_dll)):
        results[role] = json.loads(run(role + "-checks", [dotnet, host_dll, library, sha(library), role, mode], host))
    need(prepare.verify_work(shipping, package)["InputHashes"] == shipping_inputs, "shipping sources changed during the checks")
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--package", type=Path, default=TOOL, help="shader_xlate folder to test (default: this one)")
    parser.add_argument("--dotnet", type=Path, required=True, help="dotnet executable (.NET 10 SDK)")
    parser.add_argument("--work", type=Path, required=True, help="a new work directory outside the repository")
    parser.add_argument("--package-cache", type=Path, help="NuGet package cache (default: $NUGET_PACKAGES or ~/.nuget/packages)")
    parser.add_argument("--mode", choices=("baseline", "candidate"), default="candidate")
    args = parser.parse_args()
    try:
        results = check(args.package, args.dotnet, args.work, args.mode, args.package_cache)
    except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print("compiler regressions: FAIL: " + str(error), file=sys.stderr)
        raise SystemExit(1)
    tests = results["authored"]
    print("compiler regressions: PASS (" + args.mode + "): " + tests["Ast"] + "; " + tests["Calls"]
          + "; shipping library has " + str(results["shipping"]["Types"]) + " types and no test classes")


if __name__ == "__main__":
    main()
