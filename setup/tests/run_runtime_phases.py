#!/usr/bin/env python3
"""Compile the production metadata phase editor with authored callbacks and local AsmResolver; no Unity or game inputs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "asmresolver", "work"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--player", type=Path, help="also check phase-record integrity in the actual compiled player graft entry point")
    parser.add_argument("--managed", type=Path, help="the compiled player's local dependency directory")
    args = parser.parse_args()
    if bool(args.player) != bool(args.managed):
        parser.error("--player and --managed must be supplied together")
    dotnet, libraries, work = (p.resolve() for p in (args.dotnet, args.asmresolver, args.work))
    source = ROOT / "Assets/Scripts/_Ours/Player/Graft/RuntimePhases.cs"
    dependencies = [libraries / name for name in ("AsmResolver.dll", "AsmResolver.DotNet.dll", "AsmResolver.PE.dll", "AsmResolver.PE.File.dll")]
    if not dotnet.is_file() or any(not p.is_file() for p in dependencies):
        raise FileNotFoundError("Need installed SDK and all four local AsmResolver DLLs")
    if work.exists():
        raise RuntimeError("Refusing existing fixture output: " + str(work))
    version = lambda p: tuple(int(n) for n in p.name.split(".") if n.isdigit())
    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    if pack.name.split(".")[0] != runtime.split(".")[0]:
        raise RuntimeError("SDK reference/runtime major versions differ")
    refs = list(next((pack / "ref").iterdir()).glob("*.dll"))
    work.mkdir(parents=True)
    before = hashlib.sha256(source.read_bytes()).hexdigest()

    def compile_file(name, sources, extra=(), executable=False):
        output = work / name
        response = output.with_suffix(".rsp")
        lines = ["-nologo", "-nostdlib", "-target:" + ("exe" if executable else "library"), '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in refs + list(extra)]
        lines += ['"' + str(p) + '"' for p in sources]
        response.write_text("\n".join(lines) + "\n")
        with output.with_suffix(".compile.log").open("w") as log:
            subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)], stdout=log, stderr=subprocess.STDOUT, check=True)
        return output

    stub = work / "AuthoredUnity.cs"
    stub.write_text("namespace UnityEngine { public enum RuntimeInitializeLoadType { AfterSceneLoad=0, BeforeSceneLoad=1, AfterAssembliesLoaded=2, BeforeSplashScreen=3, SubsystemRegistration=4 } [System.AttributeUsage(System.AttributeTargets.Method)] public sealed class RuntimeInitializeOnLoadMethodAttribute:System.Attribute { public RuntimeInitializeOnLoadMethodAttribute(){} public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType phase){} } }\n")
    unity = compile_file("AuthoredUnity.dll", [stub])
    fixture = compile_file("Callbacks.dll", [Path(__file__).with_name("RuntimePhasesFixture.cs")], [unity])
    runner = compile_file("RuntimePhasesChecks.dll", [source, Path(__file__).with_name("RuntimePhasesChecks.cs")], dependencies, True)
    for dependency in dependencies:
        shutil.copy2(dependency, work / dependency.name)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    with (work / "run.log").open("w") as log:
        subprocess.run([str(dotnet), str(runner), str(fixture), str(work)], stdout=log, stderr=subprocess.STDOUT, check=True)
    assert hashlib.sha256(source.read_bytes()).hexdigest() == before, "Production phase editor changed during fixture"
    print((work / "run.log").read_text(), end="")
    if args.player:
        player = args.player.resolve()
        player_before = hashlib.sha256(player.read_bytes()).hexdigest()
        manifest = compile_file("EditLayerPhaseManifestChecks.dll", [Path(__file__).with_name("EditLayerPhaseManifestChecks.cs")], executable=True)
        manifest.with_suffix(".runtimeconfig.json").write_bytes(runner.with_suffix(".runtimeconfig.json").read_bytes())
        with (work / "manifest.log").open("w") as log:
            subprocess.run([str(dotnet), str(manifest), str(player), str(args.managed.resolve()), str(work / "manifest-cases")],
                           stdout=log, stderr=subprocess.STDOUT, check=True)
        assert hashlib.sha256(player.read_bytes()).hexdigest() == player_before, "Compiled player changed during fixture"
        print((work / "manifest.log").read_text(), end="")


if __name__ == "__main__":
    main()
