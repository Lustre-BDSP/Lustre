#!/usr/bin/env python3
"""Compile the actual Editor proxy wrappers with authored API doubles; no Unity, game inputs or downloads."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    args = parser.parse_args()
    dotnet, work = args.dotnet.resolve(), args.work.resolve()
    if not dotnet.is_file():
        raise FileNotFoundError(dotnet)
    if work.exists():
        raise RuntimeError("Refusing existing fixture output: " + str(work))

    def version(path):
        return tuple(int(v) for v in path.name.split(".") if v.isdigit())

    sdk = max((dotnet.parent / "sdk").iterdir(), key=version)
    pack = max((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").iterdir(), key=version)
    runtime = max((dotnet.parent / "shared/Microsoft.NETCore.App").iterdir(), key=version).name
    if pack.name.split(".")[0] != runtime.split(".")[0]:
        raise RuntimeError("SDK reference/runtime major versions differ")
    refs = list(next((pack / "ref").iterdir()).glob("*.dll"))
    work.mkdir(parents=True)
    source = ROOT / "tools/editlayer/manual/src/m085_Sequencer_get_editorProxy.cs"
    before = hashlib.sha256(source.read_bytes()).hexdigest()
    shutil.copy2(source, work / "ProductionWrappers.cs")
    shutil.copy2(Path(__file__).with_name("EditorProxyChecks.cs"), work / "EditorProxyChecks.cs")

    def compile_file(output, sources, extra=(), executable=False):
        response = work / (output.stem + ".rsp")
        lines = ["-nologo", "-nostdlib", "-target:" + ("exe" if executable else "library"), '-out:"' + str(output) + '"']
        lines += ['-r:"' + str(p) + '"' for p in refs + list(extra)]
        lines += ['"' + str(p) + '"' for p in sources]
        response.write_text("\n".join(lines) + "\n")
        with (work / (output.stem + ".compile.log")).open("w") as log:
            subprocess.run([str(dotnet), str(sdk / "Roslyn/bincore/csc.dll"), "@" + str(response)],
                           stdout=log, stderr=subprocess.STDOUT, check=True)

    runner = work / "EditorProxyChecks.dll"
    compile_file(runner, [work / "EditorProxyChecks.cs", work / "ProductionWrappers.cs"], executable=True)
    runner.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + runtime.split(".")[0] + ".0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}) + "\n")
    (work / "legacy directory").mkdir()
    payloads = [
        (work / "legacy directory/fallback.dll", "public static class AuthoredFallback {}", []),
        (work / "wrong.dll", "namespace SmartPoint.EditorAssetAssistant { public sealed class UnityEditorProxy {} }", []),
        (work / "right.dll", "namespace SmartPoint.EditorAssetAssistant { public sealed class UnityEditorProxy : global::SmartPoint.AssetAssistant.IUnityEditorProxy {} }", [runner]),
    ]
    for output, text, extra in payloads:
        authored = work / (output.stem + ".cs")
        authored.write_text(text + "\n")
        compile_file(output, [authored], extra)
    with (work / "run.log").open("w") as log:
        subprocess.run([str(dotnet), str(runner)] + [str(row[0]) for row in payloads],
                       stdout=log, stderr=subprocess.STDOUT, check=True)
    assert hashlib.sha256(source.read_bytes()).hexdigest() == before, "Production wrapper source changed during fixture"
    (work / "input-sha256.txt").write_text(before + "\n")
    print((work / "run.log").read_text(), end="")


if __name__ == "__main__":
    main()
