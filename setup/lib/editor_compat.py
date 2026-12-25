"""Prepare an owned Unity 7 Editor helper and two local vendor redirects; never changes project assets."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[2]
SOURCES = ROOT / "tools/editor_compat"
VENDOR_ASSET = "Assets/Plugins/Demigiant/DOTween/Editor/DOTweenEditor.dll"
HELPER_ASSET = "Assets/Plugins/LustreEditorCompatibility/Editor/Lustre.EditorCompatibility.dll"
HELPER_GUID = "0da627f714c64b31908a7d870e0e7182"


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def prepare(unity, asmresolver, vendor, work):
    """Return validated private DLL paths and provenance. The caller owns any later asset installation/rollback."""
    unity, asmresolver, work = Path(unity).resolve(), Path(asmresolver).resolve(), Path(work).resolve()
    if "Assets" in work.parts:
        raise ValueError("Keep compatibility preparation outside project Assets")
    if not unity.is_file():
        raise ValueError("Select the installed Unity Editor executable")
    data = unity.parent / "Data"
    sdk = data / "DotNetSdk"
    dotnet = sdk / ("dotnet.exe" if os.name == "nt" else "dotnet")
    compilers = list((sdk / "sdk").glob("*/Roslyn/bincore/csc.dll"))
    refpacks = list((sdk / "packs/Microsoft.NETCore.App.Ref").glob("*/ref/net*"))
    if not dotnet.is_file() or len(compilers) != 1 or len(refpacks) != 1:
        raise ValueError("Expected one installed Unity SDK compiler/reference pack; no tools will be downloaded")
    libraries = sorted(asmresolver.glob("AsmResolver*.dll"))
    if not (asmresolver / "AsmResolver.DotNet.dll").is_file() or not libraries:
        raise ValueError("Run the local generator stage to provide its AsmResolver dependencies")
    references = sorted(refpacks[0].glob("*.dll"))
    editor = sorted((data / "Managed/UnityEngine").glob("*.dll"))
    if not (data / "Managed/UnityEngine/UnityEditor.CoreModule.dll").is_file():
        raise ValueError("Installed Editor managed modules are missing")
    vendor_bytes = Path(vendor).read_bytes() if isinstance(vendor, (Path, str)) else bytes(vendor)
    source_paths = [SOURCES / name for name in ("TweenEditorCompatibility.cs", "RedirectTweenEditor.cs")]
    runtime_config = compilers[0].parents[2] / "dotnet.runtimeconfig.json"
    inputs = {str(p): sha(p) for p in [Path(__file__).resolve(), runtime_config, compilers[0], *references, *editor, *libraries, *source_paths]}
    provenance = {"Format": 1, "VendorSha256": hashlib.sha256(vendor_bytes).hexdigest(), "Inputs": inputs}
    fingerprint = hashlib.sha256(json.dumps(provenance, sort_keys=True).encode()).hexdigest()
    cache = work / fingerprint
    outputs = ("DOTweenEditor.dll", "Lustre.EditorCompatibility.dll", "comparison.json")
    if cache.exists():
        record = json.loads((cache / "complete.json").read_text())
        if record["Inputs"] != provenance or any(sha(cache / name) != record["Outputs"][name] for name in outputs):
            raise ValueError("Changed compatibility cache; preserve it and choose a fresh work folder")
        return {"Vendor": cache / outputs[0], "Helper": cache / outputs[1], "Record": record}
    temporary = work / (".prepare-" + fingerprint + "-" + uuid.uuid4().hex)
    temporary.mkdir(parents=True)
    environment = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")

    def compile(name, source, refs):
        response = temporary / (name + ".rsp")
        flags = ["-nostdlib+", "-langversion:latest", "-deterministic+", "-target:" + ("exe" if name == "RedirectTweenEditor" else "library"),
                 '-out:"' + str(temporary / (name + ".dll")) + '"']
        flags += ['-r:"' + str(path) + '"' for path in refs]
        response.write_text("\n".join(flags + ['"' + str(source) + '"']) + "\n")
        with (temporary / (name + ".compile.log")).open("w") as log:
            result = subprocess.run([str(dotnet), str(compilers[0]), "@" + str(response)], env=environment,
                                    stdout=log, stderr=subprocess.STDOUT)
        if result.returncode:
            raise RuntimeError("Compatibility compilation failed; inspect " + str(temporary))

    # The vendor DLL is read as metadata only. No vendor method or game assembly executes in setup.
    (temporary / "original.dll").write_bytes(vendor_bytes)
    compile("Lustre.EditorCompatibility", source_paths[0], references + editor)
    compile("RedirectTweenEditor", source_paths[1], references + libraries)
    for library in libraries:
        shutil.copy2(library, temporary / library.name)
    framework = json.loads(runtime_config.read_text())["runtimeOptions"]
    (temporary / "RedirectTweenEditor.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": framework}) + "\n")
    with (temporary / "patch.log").open("w") as log:
        result = subprocess.run([str(dotnet), str(temporary / "RedirectTweenEditor.dll"), str(temporary / "original.dll"),
            str(temporary / "Lustre.EditorCompatibility.dll"), str(temporary / "DOTweenEditor.dll"), str(temporary / "comparison.json")],
            env=environment, stdout=log, stderr=subprocess.STDOUT)
    if result.returncode:
        raise RuntimeError("Vendor signature/metadata validation failed before installation; inspect " + str(temporary))
    comparison = json.loads((temporary / "comparison.json").read_text())
    if (len(comparison["ChangedMethods"]) != 2 or not comparison["ShapePreserved"] or not comparison["HelperHasNoGameReference"]):
        raise ValueError("Incomplete compatibility metadata proof")
    if any(sha(path) != value for path, value in inputs.items()):
        raise ValueError("Compiler/helper dependencies changed during preparation")
    record = {"Inputs": provenance, "Outputs": {name: sha(temporary / name) for name in outputs}, "Comparison": comparison}
    (temporary / "complete.json").write_text(json.dumps(record, indent=2) + "\n")
    temporary.rename(cache)
    return {"Vendor": cache / outputs[0], "Helper": cache / outputs[1], "Record": record}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--asmresolver", type=Path, required=True)
    parser.add_argument("--vendor", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    args = parser.parse_args()
    prepared = prepare(args.unity, args.asmresolver, args.vendor, args.work)
    print("EDITOR_VENDOR_COMPAT_PREPARED " + str(prepared["Vendor"]) + "; two metadata redirects; project assets unchanged")


def package_transform(project, unity, work):
    """Prepare all output bytes inside the installer's existing validation/backup transaction."""
    project = Path(project).resolve()

    def transform(files):
        if VENDOR_ASSET not in files:
            raise ValueError("Purchased package lacks its DOTween Editor DLL")
        prepared = prepare(unity, project / "Assets/Plugins/Cpp2IL", files[VENDOR_ASSET], Path(work) / "editor_compat")
        files[VENDOR_ASSET] = prepared["Vendor"].read_bytes()
        files[HELPER_ASSET] = prepared["Helper"].read_bytes()
        meta = project / (HELPER_ASSET + ".meta")
        if meta.is_symlink() or not meta.resolve().is_relative_to(project):
            raise ValueError("Unsafe compatibility helper metadata path")
        files[HELPER_ASSET + ".meta"] = meta.read_bytes() if meta.is_file() else (
            "fileFormatVersion: 2\nguid: " + HELPER_GUID + "\n").encode()
        return {"helper_sha256": sha(prepared["Helper"]), "vendor_sha256": sha(prepared["Vendor"]),
                "cache_key": prepared["Vendor"].parent.name}

    return transform


if __name__ == "__main__":
    main()
