#!/usr/bin/env python3
"""Validate local Editor compatibility preparation using authored vendor-shaped metadata and the installed SDK."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("lustre_editor_compat", ROOT / "setup/lib/editor_compat.py")
compat = importlib.util.module_from_spec(spec)
spec.loader.exec_module(compat)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--asmresolver", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--vendor", type=Path, help="Optional builder-owned Editor DLL; never committed")
    args = parser.parse_args()
    work = args.work.resolve()
    if work.exists():
        raise RuntimeError("Refusing existing compatibility fixture")
    work.mkdir(parents=True)
    data = args.unity.resolve().parent / "Data"
    sdk = data / "DotNetSdk"
    dotnet = sdk / ("dotnet.exe" if __import__("os").name == "nt" else "dotnet")
    compiler, = (sdk / "sdk").glob("*/Roslyn/bincore/csc.dll")
    refpack, = (sdk / "packs/Microsoft.NETCore.App.Ref").glob("*/ref/net*")
    references = list(refpack.glob("*.dll")) + list((data / "Managed/UnityEngine").glob("*.dll"))

    def fixture(name, wrong_signature=False):
        source = work / (name + ".cs")
        source.write_text("using System.Reflection; using UnityEditor; namespace DG.DOTweenEditor { public static class EditorUtils { " +
            ("public static int GetAssemblyFilePath(Assembly value) => 7; " if wrong_signature else
             'public static string GetAssemblyFilePath(Assembly value) => "authored before"; ') +
            "public static bool IsValidBuildTargetGroup(BuildTargetGroup group) => false; public static int Untouched() => 42; } }\n")
        output = work / (name + ".dll")
        response = work / (name + ".rsp")
        response.write_text("\n".join(["-nostdlib+", "-target:library", '-out:"' + str(output) + '"'] +
            ['-r:"' + str(p) + '"' for p in references] + ['"' + str(source) + '"']) + "\n")
        with (work / (name + ".compile.log")).open("w") as log:
            subprocess.run([str(dotnet), str(compiler), "@" + str(response)], check=True, stdout=log, stderr=subprocess.STDOUT)
        return output

    vendor = fixture("AuthoredVendor")
    before = hashlib.sha256(vendor.read_bytes()).hexdigest()
    prepared = compat.prepare(args.unity, args.asmresolver, vendor, work / "cache")
    comparison = prepared["Record"]["Comparison"]
    assert len(comparison["ChangedMethods"]) == 2 and comparison["OtherMethodRecordsPreserved"] == 1
    assert comparison["ShapePreserved"] and comparison["HelperHasNoGameReference"]
    manifest = prepared["Vendor"].parent / "complete.json"
    stamp = manifest.stat().st_mtime_ns
    repeated = compat.prepare(args.unity, args.asmresolver, vendor, work / "cache")
    assert repeated["Vendor"] == prepared["Vendor"] and manifest.stat().st_mtime_ns == stamp
    prepared["Vendor"].write_bytes(prepared["Vendor"].read_bytes() + b"authored cache corruption")
    refused = False
    try:
        compat.prepare(args.unity, args.asmresolver, vendor, work / "cache")
    except ValueError:
        refused = True
    assert refused, "Changed cache accepted"
    negatives = [(args.unity, args.asmresolver, b"MZ authored invalid metadata", work / "invalid", RuntimeError),
                 (args.unity, args.asmresolver, fixture("WrongSignature", True), work / "signature", RuntimeError),
                 (args.unity, work / "missing", vendor, work / "missing-libraries", ValueError),
                 (work / "missing-unity", args.asmresolver, vendor, work / "missing-sdk", ValueError),
                 (args.unity, args.asmresolver, vendor, work / "Assets/refused", ValueError)]
    for unity, resolver, payload, output, error in negatives:
        refused = False
        try:
            compat.prepare(unity, resolver, payload, output)
        except error:
            refused = True
        assert refused, "Unsupported compatibility input accepted: " + str(output)
        assert not list(output.glob("*/complete.json")), "Failed preparation produced a complete cache"
    assert hashlib.sha256(vendor.read_bytes()).hexdigest() == before
    if args.vendor:
        original = hashlib.sha256(args.vendor.read_bytes()).hexdigest()
        actual = compat.prepare(args.unity, args.asmresolver, args.vendor, work / "actual-vendor")
        assert hashlib.sha256(args.vendor.read_bytes()).hexdigest() == original
        (work / "actual-comparison.json").write_text(json.dumps(actual["Record"]["Comparison"], indent=2) + "\n")
    (work / "EDITOR_COMPAT_PREPARATION_PASS").touch()
    print("EDITOR_COMPAT_PREPARATION_PASS authored two-method redirects, untouched method/declarations, cache repeat/corruption and five refusals; inputs unchanged")


if __name__ == "__main__":
    main()
