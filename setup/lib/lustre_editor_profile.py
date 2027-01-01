"""Lustre's reviewed Editor scope policy; plugin bytes remain private, supplied by the developer."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import uuid

import tween_route
from tween_inputs import legacy_tween_input

POLICY = Path(__file__).resolve().parents[1] / "data/generated_editor_profile.json"
# Firstpass has two variants: the Editor's compile (with UNITY_EDITOR, so it references UnityEditor) loads only in the
# Editor; the player compile goes into builds. Unity allows one assembly name per platform, so the two never overlap.
FIRSTPASS, PLAYER_FIRSTPASS = "Assembly-CSharp-firstpass.dll", "Player/Assembly-CSharp-firstpass.dll"
PLATFORMS = {
    FIRSTPASS: "    Any:\n      enabled: 0\n      settings: {}\n    Editor:\n      enabled: 1\n      settings:\n"
               "        DefaultValueInitialized: true\n",
    PLAYER_FIRSTPASS: "    Any:\n      enabled: 1\n      settings:\n        Exclude Editor: 1\n    Editor:\n      enabled: 0\n"
                      "      settings:\n        DefaultValueInitialized: true\n"}
ANY_PLATFORM = "    Any:\n      enabled: 1\n      settings: {}\n"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def policy(route):
    """The reviewed policy. It is written for DOTween Pro; with the free DOTween its sources, its Editor assembly and its libraries
    are not there, and the scopes and references that name them are left out."""
    document = json.loads(POLICY.read_text())
    if route == tween_route.FREE:
        pro = lambda path: any(path == folder or path.startswith(folder + "/") for folder in tween_route.PRO_FOLDERS)
        document["Scopes"] = [scope for scope in document["Scopes"] if not pro(scope["Root"])]
        document["EditorDefinitions"] = [row for row in document["EditorDefinitions"] if not pro(row["Path"])]
        for row in document["EditorDefinitions"]:
            row["Document"]["precompiledReferences"] = [n for n in row["Document"]["precompiledReferences"] if not legacy_tween_input(n)]
            row["Document"]["references"].append("Unity.Timeline")
    return document


def local_inputs(generated, switch_module):
    generated, switch_module = Path(generated).resolve(), Path(switch_module).resolve()
    for source in (generated / "Assembly-CSharp.dll", generated / "DebugLog.dll", switch_module):
        if not source.is_file():
            raise ValueError("Need local generated Game/DebugLog and the audited Switch module: " + str(source))
        with source.open("rb") as stream:
            if stream.read(2) != b"MZ":
                raise ValueError("Not a PE assembly input: " + str(source))


def create(project, firstpass, player_firstpass, generated, switch_module, output):
    """Snapshot the local inputs into `output` (outside Assets) and return the profile: the reviewed policy plus the plugins.
    firstpass / player_firstpass: the Editor and player compiles of Assembly-CSharp-firstpass (the product project's, which
    holds the same Plugins sources: setup/stages/product.py)."""
    project, generated, switch_module = Path(project).resolve(), Path(generated).resolve(), Path(switch_module).resolve()
    output = Path(output).absolute()
    if any(p.is_symlink() for p in [output, *output.parents]) or output.resolve().is_relative_to(project / "Assets"):
        raise ValueError("Keep preset snapshots outside Assets and symlink paths")
    if output.exists():
        raise FileExistsError("Refusing existing preset input snapshot")
    local_inputs(generated, switch_module)
    profile = policy(tween_route.of_project(project))
    compiled, player_compiled = Path(firstpass), Path(player_firstpass)
    for path in (compiled, player_compiled):
        if not path.is_file() or path.read_bytes()[:2] != b"MZ":
            raise ValueError("Need the Editor and player compiles of firstpass: " + str(path))
    if re.search(rb"\0UnityEditor[.\0]", player_compiled.read_bytes()):
        raise ValueError("The player firstpass references UnityEditor; it would fail the player build")
    inputs = {"Assembly-CSharp.dll": generated / "Assembly-CSharp.dll", "DebugLog.dll": generated / "DebugLog.dll",
              "UnityEngine.SwitchModule.dll": switch_module, FIRSTPASS: compiled, PLAYER_FIRSTPASS: player_compiled}
    if any(not source.is_file() for source in inputs.values()):
        raise ValueError("Need local generated Game/DebugLog, the audited Switch module, and the captured firstpass DLL")
    hashes = {name: digest(source) for name, source in inputs.items()}
    metadata = {}
    for name in inputs:
        existing = generated / (name + ".meta")
        # Retain a developer's existing identities for the any-platform DLLs; otherwise create stable owned identities.
        # The firstpass variants always get their platform split. FileIDs still come from Unity.
        metadata[name] = existing.read_bytes() if existing.is_file() and name not in PLATFORMS else (
            "fileFormatVersion: 2\nguid: " + uuid.uuid5(uuid.NAMESPACE_OID, "Lustre.Editor.Generated:" + name).hex +
            "\nPluginImporter:\n  serializedVersion: 3\n  isExplicitlyReferenced: 1\n  validateReferences: 1\n  platformData:\n" +
            PLATFORMS.get(name, ANY_PLATFORM)).encode()
    temporary = output.with_name(output.name + ".preparing-" + uuid.uuid4().hex)
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary.mkdir()
    try:
        for name, source in inputs.items():
            (temporary / name).parent.mkdir(exist_ok=True)
            shutil.copy2(source, temporary / name)
            if digest(temporary / name) != hashes[name]:
                raise ValueError("Preset DLL changed while snapshotting: " + name)
            (temporary / (name + ".meta")).write_bytes(metadata[name])
        temporary.rename(output)
    finally:
        if temporary.exists():
            shutil.rmtree(temporary)
    profile["Plugins"] = [{"Path": "Assets/LustreGenerated/" + name, "Source": str(output / name),
                            "Meta": str(output / (name + ".meta")), "Sha256": hashes[name],
                            "MetaSha256": digest(output / (name + ".meta")), "Editor": name != PLAYER_FIRSTPASS} for name in inputs]
    return profile
