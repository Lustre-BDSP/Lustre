#!/usr/bin/env python3
"""Exercise Unity 7's serialized-file reader/writer against the editor that writes and imports its files.

  python setup/tests/run_unity_serialized.py --unity <Editor executable> [--work <scratch directory>]

The two editor invocations create binary Texture2D/Cubemap templates, then import the Python-rewritten assets and check their
dimensions, sampler, readability and texels. Only synthetic pixels are used. Python needs its standard library only; the editor
project has no package dependencies. --prepare-only writes that project without running Unity; --rewrite-only runs the Python
middle step on templates already written there. Use the normal host/Unity job locks when running this engine test.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
ASSET_DIR = Path("Assets/SyntheticD7")


def prepare(work):
    project = work / "project"
    marker = work / ".unity-serialized-fixture"
    if (project / "Assets").exists() and not marker.exists():
        raise RuntimeError("Refusing to change an existing project not created by this test: " + str(project))
    (project / "Assets/Editor").mkdir(parents=True, exist_ok=True)
    (project / "ProjectSettings").mkdir(exist_ok=True)
    (project / "Packages").mkdir(exist_ok=True)
    shutil.copyfile(Path(__file__).with_name("UnitySerializedFixture.cs"), project / "Assets/Editor/UnitySerializedFixture.cs")
    shutil.copyfile(ROOT / "ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
    (project / "Packages/manifest.json").write_text('{"dependencies": {}}\n', encoding="utf-8")
    marker.write_text("synthetic serialization fixture\n", encoding="utf-8")


def write_asset(path, data, file_id):
    path.write_bytes(data)
    guid = hashlib.md5(("serialized-fixture:" + path.name).encode("utf-8")).hexdigest()
    Path(str(path) + ".meta").write_text(
        "fileFormatVersion: 2\nguid: " + guid + "\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: "
        + str(file_id) + "\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n", encoding="utf-8")


def rewrite(work):
    spec = importlib.util.spec_from_file_location("unity_serialized_fixture", ROOT / "setup/lib/unity_serialized.py")
    reader = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(reader)
    assets = work / "project" / ASSET_DIR
    texture_bytes = (assets / "texture_template.asset").read_bytes()
    cube_bytes = (assets / "cube_template.asset").read_bytes()
    texture, cube = reader.Template(texture_bytes), reader.Template(cube_bytes)
    assert texture.format == cube.format == 29, "Run this fixture with the project's Unity 7 editor"
    assert (texture.root.type, texture.path_id) == ("Texture2D", 2800000)
    assert (cube.root.type, cube.path_id) == ("Cubemap", 8900000)
    assert texture.build() == texture_bytes and cube.build() == cube_bytes, "Template round-trip changed bytes"
    sampler = {"m_FilterMode": 0, "m_Aniso": 3, "m_MipBias": 0.125, "m_WrapU": 1, "m_WrapV": 0, "m_WrapW": 2}
    rgba = bytes(v for y in range(2) for x in range(4) for v in (20 + x * 40, 30 + y * 60, 50 + x * 3 + y * 7, 255))
    fields = {"m_Name": "SyntheticTextureRewritten", "m_Width": 4, "m_Height": 2, "m_TextureFormat": 4,
              "m_MipCount": 1, "m_CompleteImageSize": len(rgba), "m_IsReadable": True, "image data": rgba,
              "m_StreamData": {"offset": 0, "size": 0, "path": ""}}
    texture_out = texture.build(fields, {"m_TextureSettings": sampler})
    write_asset(assets / "texture_rewritten.asset", texture_out, 2800000)
    raw_faces = bytes(v for f in range(6) for y in range(4) for x in range(4)
                      for v in (10 + f * 35, 20 + x * 15, 30 + y * 20, 255))
    fields = {"m_Name": "SyntheticCubeRewritten", "m_Width": 4, "m_Height": 4, "m_TextureFormat": 4,
              "m_MipCount": 1, "m_ImageCount": 6, "m_CompleteImageSize": 64, "m_IsReadable": True,
              "image data": raw_faces, "m_StreamData": {"offset": 0, "size": 0, "path": ""}}
    cube_out = cube.build(fields, {"m_TextureSettings": sampler})
    write_asset(assets / "cube_rewritten.asset", cube_out, 8900000)
    fields.update(m_Name="SyntheticCubeReadonly", m_IsReadable=False)
    readonly_out = cube.build(fields, {"m_TextureSettings": sampler})
    write_asset(assets / "cube_readonly.asset", readonly_out, 8900000)
    for blob, pixels, source, readable in ((texture_out, rgba, texture, True), (cube_out, raw_faces, cube, True),
                                           (readonly_out, raw_faces, cube, False)):
        out = reader.Template(blob)
        assert out.values["image data"] == pixels
        assert out.values["m_IsReadable"] is readable
        assert out.values["m_ColorSpace"] == source.values["m_ColorSpace"]
        assert all(out.values["m_TextureSettings"][k] == v for k, v in sampler.items())
    control = assets / "cube_control.asset"
    if control.exists():
        native = reader.Template(control.read_bytes()).values["m_TextureSettings"]
        print("UNITY_SERIALIZED_CUBE_RAW_SAMPLER requested/writtenUVW=1/0/2 controlUVW="
              + "/".join(str(native[k]) for k in ("m_WrapU", "m_WrapV", "m_WrapW")))
    print("UNITY_SERIALIZED_PYTHON_DONE: byte-identical templates; rewritten data/sampler/readability preserved")


def editor(unity, work, method, sentinel, timeout):
    log = work / (method + ".log")
    cmd = [str(unity), "-batchmode", "-nographics", "-quit", "-projectPath", str(work / "project"),
           "-executeMethod", "UnitySerializedFixture." + method, "-logFile", str(log)]
    result = subprocess.run(cmd, cwd=work / "project", timeout=timeout)
    with log.open(encoding="utf-8", errors="replace") as stream:
        passed = any(sentinel in line for line in stream)
    if result.returncode != 0 or not passed:
        raise RuntimeError(method + " failed (exit " + str(result.returncode) + "): " + str(log))
    print(method + " passed: " + str(log))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--unity", type=Path, help="the project's installed Unity editor (else SetupWork/config.json's unity)")
    ap.add_argument("--work", type=Path, default=ROOT / "SetupWork/tests/unity_serialized", help="owned synthetic project/logs")
    ap.add_argument("--timeout", type=int, default=600, help="seconds per editor invocation")
    mode = ap.add_mutually_exclusive_group()
    mode.add_argument("--prepare-only", action="store_true")
    mode.add_argument("--rewrite-only", action="store_true")
    a = ap.parse_args()
    work = a.work.resolve()
    if a.timeout <= 0:
        ap.error("--timeout must be positive")
    if a.rewrite_only:
        rewrite(work)
        return 0
    unity = a.unity
    config = ROOT / "SetupWork/config.json"
    if unity is None and config.exists():
        value = json.loads(config.read_text(encoding="utf-8-sig")).get("unity")
        unity = Path(value) if value else None
    if not a.prepare_only and (unity is None or not unity.is_file()):
        ap.error("--unity must name the project's installed editor")
    prepare(work)
    if a.prepare_only:
        print("Prepared synthetic project: " + str(work / "project"))
        return 0
    editor(unity.resolve(), work, "CreateTemplates", "UNITY_SERIALIZED_TEMPLATES_DONE", a.timeout)
    rewrite(work)
    editor(unity.resolve(), work, "Verify", "UNITY_SERIALIZED_VERIFY_DONE", a.timeout)
    print("PASS: Unity-created templates -> Python rewrite -> Unity import and texel verification")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
