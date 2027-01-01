"""Freeze the metadata/provider inputs used to plan fresh asset identities, including directory membership.

Absent candidate SDK folders are recorded rather than required. The script resolver still requires exactly the SDKs/types
that serialized references actually use. Full candidate membership matters: an added same-named source can make a previously
unambiguous provider ambiguous even when the old provider's bytes have not changed.
"""
import json
import os
from pathlib import Path

from identity_transaction import digest, input_roster
from script_identity import GUID, PACKAGES


def absolute(value):
    return str(Path(value).resolve()) if value else None


def context(project, unity, config, recipe):
    return {"format": 1, "project": absolute(project), "unity": absolute(unity),
            "wwise": absolute(config.get("wwise")), "purchase": absolute(config.get("dotween_pro")),
            "dump": absolute(config.get("dump")), "layers": json.loads(json.dumps(config.get("dump_layers") or [])),
            "purchase_search": [{"root": absolute(root), "patterns": list(patterns)}
                                for root, patterns in purchase_candidates(config)],
            "recipe": json.loads(json.dumps(recipe))}


def candidates(project, unity, config, config_path=None):
    """Candidate scans are safe before script resolution and tolerate SDKs that are absent and unused."""
    project, editor = Path(project).resolve(), Path(unity).resolve()
    rosters = [(project / "Assets", ("**/*.meta",)),
               (project / "Packages", ("packages-lock.json",)),
               (project / "ProjectSettings", ("ProjectVersion.txt",)),
               (editor.parent, (editor.name,))]
    package_parents = (editor.parent / "Data/Resources/PackageManager/BuiltInPackages",
                       editor.parent.parent / "Resources/PackageManager/BuiltInPackages")
    for parent in package_parents:
        for package in sorted(set(PACKAGES.values())):
            rosters.append((parent / package, ("package.json", "Runtime/**/*.cs", "Runtime/**/*.meta",
                                               "Runtime/**/*.asmdef", "Runtime/**/*.asmref")))
    if config.get("wwise"):
        rosters.append((Path(config["wwise"]) / "Assets/Wwise/Deployment", ("**/*.cs", "**/*.asmdef", "**/*.asmref")))
    # Without a configured integration the resolver reads canonical project source as its provider. Reserve its full
    # candidate roster too; choosing a configured integration later is separately bound by the transaction context.
    rosters.append((project / "Assets/Wwise/Deployment", ("**/*.cs", "**/*.cs.meta", "**/*.asmdef", "**/*.asmref")))
    for directory in ("Assets/Plugins/DOTween", "Assets/Plugins/Demigiant/DOTween"):
        rosters.append((project / directory, ("DOTween.dll", "DOTween.dll.meta")))
    if config_path:
        path = Path(config_path).resolve(); rosters.append((path.parent, (path.name,)))
    return rosters


def purchase_candidates(config):
    if config.get("dotween_pro"):
        path = Path(config["dotween_pro"]).resolve()
        return [(path.parent, (path.name,))]
    home = Path.home()
    stores = [home / ".local/share/unity3d/Asset Store-5.x", home / "Library/Unity/Asset Store-5.x"]
    if os.environ.get("APPDATA"):
        stores.insert(0, Path(os.environ["APPDATA"]) / "Unity/Asset Store-5.x")
    suffix = Path("Demigiant/Editor ExtensionsVisual Scripting/DOTween Pro.unitypackage")
    return [(store / suffix.parent, (suffix.name,)) for store in stores]


class FrozenInputs:
    def __init__(self, files=(), rosters=()):
        self.files = {str(Path(path).resolve()): digest(path) for path in files}
        combined = {}
        for root, patterns in rosters:
            combined.setdefault(str(Path(root).resolve()), set()).update(patterns)
        self.rosters = [{"root": root, "patterns": sorted(patterns), "snapshot": input_roster(root, sorted(patterns))}
                        for root, patterns in sorted(combined.items())]

    def verify(self):
        for filename, expected in self.files.items():
            path = Path(filename)
            if not path.is_file() or digest(path) != expected:
                raise ValueError("normalise producer/provider input changed: " + filename)
        for row in self.rosters:
            if input_roster(row["root"], row["patterns"]) != row["snapshot"]:
                raise ValueError("normalise SDK/base input roster changed: " + row["root"])

    def all_files(self):
        return sorted(set(self.files) | {str(Path(row["root"]) / rel)
                                       for row in self.rosters for rel in row["snapshot"]["files"]})

    def roster_specs(self):
        return [(row["root"], row["patterns"]) for row in self.rosters]

    def preserved_guids(self):
        """Reserve valid identities in existing base/package metadata without imposing unrelated SDK installation checks."""
        result = set()
        for filename in self.all_files():
            path = Path(filename)
            if path.suffix == ".meta":
                result.update(value for value in GUID.findall(path.read_bytes()) if value != b"0" * 32)
        return result


def combine(states):
    files, rosters, seen = set(), [], {}
    for state in states:
        state.verify()
        files.update(state.all_files())
        for row in state.rosters:
            key = (row["root"], tuple(row["patterns"]))
            if key in seen and seen[key] != row["snapshot"]:
                raise ValueError("normalise input changed between discovery phases")
            if key not in seen:
                seen[key] = row["snapshot"]; rosters.append((row["root"], row["patterns"]))
    return sorted(files), rosters
