#!/usr/bin/env python3
"""Run the generated-DLL cutover (and its rollback) in an authored Unity project; no game inputs or downloads."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[2]
MARKER = ".lustre-editor-cutover-fixture"
INPUTS = [ROOT / "Assets/Editor/LustreSetup/GeneratedScriptInventory.cs",
          Path(__file__).with_name("UnityEditorCutoverFixture.cs"), ROOT / "setup/lib/editor_cutover.py",
          ROOT / "setup/lib/script_bindings.py", Path(__file__).resolve()]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def prepare(work):
    if work.exists():
        raise FileExistsError("Refusing an existing authored fixture")
    project = work / "project"
    sources = {
        "Assets/Scripts/MainBehaviour.cs": "namespace CutoverFixture { public class MainBehaviour : UnityEngine.MonoBehaviour { public int Number; public ExternalTween Other; public int ModuleValue() => RuntimeModule.Value; public class RuntimeOnlyChild : UnityEngine.MonoBehaviour {} } }\n",
        "Assets/ExternalVendor/ExternalTween.cs": "namespace CutoverFixture { public class ExternalTween : UnityEngine.MonoBehaviour { public float Duration; } }\n",
        "Assets/ExternalVendor/Empty.cs": "// Authored unresolved source row: no component identity may be invented.\n",
        "Assets/Plugins/FixtureModules/RuntimeModule.cs": "namespace CutoverFixture { public static class RuntimeModule { public static int Value => 17; } }\n",
        "Assets/Plugins/FixtureModules/Editor/ModuleInspector.cs": "namespace CutoverFixture { public static class ModuleInspector { public static int Value => RuntimeModule.Value; } }\n",
        "Assets/Scripts/Kept/KeptBehaviour.cs": "namespace CutoverFixture { public class KeptBehaviour : UnityEngine.MonoBehaviour {} }\n",
        "Assets/Scripts/Wwise/KeptFacade.cs": "namespace CutoverFixture { public class KeptFacade : UnityEngine.MonoBehaviour {} }\n",
    }
    kept_guid = uuid.uuid4().hex
    sources["Assets/Scripts/Kept/Lustre.Fixture.Kept.asmdef"] = '{"name":"Lustre.Fixture.Kept"}\n'
    sources["Assets/Scripts/Kept/Lustre.Fixture.Kept.asmdef.meta"] = 'fileFormatVersion: 2\nguid: ' + kept_guid + '\n'
    sources["Assets/Scripts/Wwise/Kept.asmref"] = json.dumps({"reference": "GUID:" + kept_guid}) + "\n"
    sources["Packages/manifest.json"] = '{"dependencies":{}}\n'
    for relative, text in sources.items():
        path = project / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
    for source in INPUTS[:2]:
        destination = project / "Assets/Editor" / source.name
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, destination)
    (project / "ProjectSettings").mkdir()
    shutil.copy2(ROOT / "ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
    (work / MARKER).write_text("Lustre authored Editor cutover fixture v1\n")
    (work / "inputs.json").write_text(json.dumps({str(p): sha(p) for p in INPUTS}, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--cli", type=Path)
    parser.add_argument("--prepare-only", action="store_true")
    parser.add_argument("--prepared", action="store_true")
    args = parser.parse_args()
    work = args.work.resolve()
    if not args.prepared:
        prepare(work)
    if (work / MARKER).read_text() != "Lustre authored Editor cutover fixture v1\n":
        raise ValueError("Unrecognized fixture ownership marker")
    if args.prepare_only:
        print("Prepared authored Editor cutover fixture: " + str(work))
        return
    if args.cli is None or not args.cli.is_file():
        parser.error("--cli must name the installed Unity CLI")
    inputs = json.loads((work / "inputs.json").read_text())
    if any(sha(Path(p)) != h for p, h in inputs.items()):
        raise ValueError("Fixture source inputs changed after preparation")
    project = work / "project"

    def run(method, marker, phase):
        log = work / (phase + ".log")
        with log.with_suffix(".stdout").open("w") as stream:
            result = subprocess.run([str(args.cli), "run", str(project), "--timeout", "300", "--", "-nographics",
                                     "-executeMethod", "UnityEditorCutoverFixture." + method, "-job-worker-count", "2", "-logFile", str(log)],
                                    env=dict(os.environ, DO_NOT_TRACK="1"), stdout=stream, stderr=subprocess.STDOUT)
        with log.open(errors="replace") as stream:
            passed = any(marker in line for line in stream)
        if result.returncode or not passed:
            raise RuntimeError(method + " failed; inspect bounded log " + str(log))
        print(marker, flush=True)

    run("Capture", "EDITOR_CUTOVER_SOURCE_PASS", "source")
    # Unity 7 writes compiler-generated .gen.csproj files beside asmdefs. Their references track the current assembly
    # graph; they are not imported assets and can change while all authored inputs restore exactly.
    before = {str(p.relative_to(project)): sha(p) for p in (project / "Assets").rglob("*")
              if p.is_file() and not p.name.endswith(".gen.csproj")}
    (work / "before-assets.json").write_text(json.dumps(before, indent=2) + "\n")
    private = project / "SetupWork/cutover-fixture"
    artifacts = work / "artifacts"
    artifacts.mkdir()
    plugins = []
    for name in ["Assembly-CSharp", "Assembly-CSharp-firstpass"]:
        source = artifacts / (name + ".dll")
        shutil.copy2(project / "Library/ScriptAssemblies" / source.name, source)
        meta = source.with_name(source.name + ".meta")
        meta.write_text("fileFormatVersion: 2\nguid: " + uuid.uuid4().hex + "\nPluginImporter:\n  serializedVersion: 3\n  isExplicitlyReferenced: 1\n  validateReferences: 1\n  platformData:\n    Any:\n      enabled: 1\n      settings: {}\n")
        plugins.append({"Path": "Assets/Generated/" + source.name, "Source": str(source), "Meta": str(meta),
                        "Sha256": sha(source), "MetaSha256": sha(meta)})
    profile = {"Scopes": [{"Root": root, "Name": name} for root, name in
                           [("Assets/Scripts", "Lustre.Fixture.RestoredSources"),
                            ("Assets/ExternalVendor", "Lustre.Fixture.VendorSources"),
                            ("Assets/Plugins/FixtureModules", "Lustre.Fixture.ModuleSources")]],
               "EditorDefinitions": [{"Path": "Assets/Plugins/FixtureModules/Editor/Lustre.Fixture.Modules.Editor.asmdef",
                                      "Document": {"name": "Lustre.Fixture.Modules.Editor", "includePlatforms": ["Editor"],
                                                   "overrideReferences": True, "precompiledReferences": ["Assembly-CSharp-firstpass.dll"]}}],
               "Plugins": plugins}
    spec = importlib.util.spec_from_file_location("editor_cutover", INPUTS[2])
    driver = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(driver)
    record = driver.plan(project, profile, [])          # no game table: the fixture's own sources bind the prefab
    backup = work / "backup"
    driver.apply(record, project, backup)
    run("Catalog", "EDITOR_CUTOVER_IMPORT_PASS", "import")
    catalog = json.loads((private / "catalog.json").read_text())
    migration = driver.bind(backup, project, catalog, ["Assets/Authored.prefab"])
    if migration["References"] != 2 or migration["Missing"]:
        raise ValueError("Authored component-reference migration is incomplete")
    run("VerifyBound", "EDITOR_CUTOVER_BINDING_PASS", "binding")
    driver.rollback(backup, project)
    changed = [relative for relative, value in before.items()
               if not (project / relative).is_file() or sha(project / relative) != value]
    if changed:
        (work / "rollback-input-differences.json").write_text(json.dumps(changed, indent=2) + "\n")
        raise ValueError("Original authored Assets inputs did not restore byte-for-byte: " + repr(changed))
    run("VerifyRollback", "EDITOR_CUTOVER_ROLLBACK_PASS", "rollback")
    if any(sha(Path(p)) != h for p, h in inputs.items()):
        raise ValueError("Production/fixture source inputs changed during validation")
    (work / "EDITOR_CUTOVER_ENGINE_PASS").touch()
    print("EDITOR_CUTOVER_ENGINE_PASS source scopes, explicit DLL imports, prefab data/reference binding and full rollback", flush=True)


if __name__ == "__main__":
    main()
