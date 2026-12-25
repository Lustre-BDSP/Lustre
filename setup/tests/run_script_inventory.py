#!/usr/bin/env python3
"""Verify the production Unity catalog of imported DLLs' MonoScripts; authored local fixtures only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
MARKER = ".lustre-script-inventory-fixture"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--cli", type=Path)
    parser.add_argument("--prepare-only", action="store_true")
    parser.add_argument("--prepared", action="store_true")
    args = parser.parse_args()
    work = args.work.resolve()
    inputs = (ROOT / "Assets/Editor/LustreSetup/GeneratedScriptInventory.cs", Path(__file__).with_name("UnityScriptInventoryFixture.cs"))
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    if not args.prepared:
        if work.exists():
            raise RuntimeError("Refusing existing inventory fixture: " + str(work))
        for name in ("source", "plugin"):
            project = work / name
            for directory in ("Assets/Editor", "Packages", "ProjectSettings"):
                (project / directory).mkdir(parents=True, exist_ok=True)
            (project / "Packages/manifest.json").write_text('{"dependencies": {}}\n')
            shutil.copy2(ROOT / "ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
            for source in inputs:
                shutil.copy2(source, project / "Assets/Editor" / source.name)
        source = work / "source"
        for directory in ("Assets/Scripts", "Assets/ExternalVendor", "Assets/Extra"):
            (source / directory).mkdir(parents=True)
        (source / "Assets/Scripts/MainBehaviour.cs").write_text("namespace InventoryFixture { public class MainBehaviour : UnityEngine.MonoBehaviour { public int Value; public class RuntimeOnlyChild : UnityEngine.MonoBehaviour {} } }\n")
        (source / "Assets/ExternalVendor/ExternalTween.cs").write_text("namespace InventoryFixture { public class ExternalTween : UnityEngine.MonoBehaviour { public float Duration; } }\n")
        (source / "Assets/Extra/LustreFixture.Extra.asmdef").write_text('{"name":"LustreFixture.Extra"}\n')
        (source / "Assets/Extra/Extra.cs").write_text("namespace InventoryExtra { public static class Extra {} }\n")
        (work / MARKER).write_text("Lustre authored script inventory v1\n")
        (work / "input-hashes.json").write_text(json.dumps({str(p.resolve()): digest(p) for p in inputs}, indent=2) + "\n")
    elif not (work / MARKER).is_file() or (work / MARKER).read_text() != "Lustre authored script inventory v1\n":
        raise RuntimeError("Missing inventory fixture ownership marker")
    if args.prepare_only:
        print("Prepared authored script inventories: " + str(work))
        return
    if args.cli is None or not args.cli.is_file():
        parser.error("--cli must name the installed Unity CLI")
    before = json.loads((work / "input-hashes.json").read_text())

    def unchanged():
        return (all(digest(Path(path)) == value for path, value in before.items()) and
                all(digest(work / name / "Assets/Editor" / Path(path).name) == value
                    for name in ("source", "plugin") for path, value in before.items()))

    if not unchanged():
        raise RuntimeError("Script inventory fixture inputs changed since preparation")

    def run(project, method, marker, log):
        with log.with_suffix(".stdout").open("w") as stream:
            result = subprocess.run([str(args.cli), "run", str(project), "--timeout", "300", "--", "-nographics",
                                     "-executeMethod", "UnityScriptInventoryFixture." + method, "-job-worker-count", "2", "-logFile", str(log)],
                                    env=dict(os.environ, DO_NOT_TRACK="1"), stdout=stream, stderr=subprocess.STDOUT)
        with log.open(errors="replace") as stream:
            passed = any(marker in line for line in stream)
        if result.returncode or not passed:
            raise RuntimeError(method + " failed; inspect " + str(log))
        print(marker, flush=True)

    run(work / "source", "Compiled", "SCRIPT_SOURCE_COMPILED", work / "source.log")
    generated = work / "plugin/Assets/Generated"
    generated.mkdir()
    for name in ("Assembly-CSharp.dll", "LustreFixture.Extra.dll"):
        shutil.copy2(work / "source/Library/ScriptAssemblies" / name, generated / name)
    run(work / "plugin", "VerifyCatalog", "SCRIPT_DLL_INVENTORY_PASS", work / "plugin.log")
    if not unchanged():
        raise RuntimeError("Script inventory fixture inputs changed during validation")


if __name__ == "__main__":
    main()
