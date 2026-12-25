"""Bind a raw export to its checked dump, local exporter, effective settings and exact output bytes.

The receipt is an accidental-mixup/invalidation check, not an authenticity signature. Identity normalisation must not infer
that an arbitrary directory is the validated export merely because a timestamp marker exists beside it.
"""
import ast
import hashlib
import json
from pathlib import Path

import assetripper_settings
from identity_transaction import atomic_bytes, digest, snapshot

RECEIPT = "EXPORT_PROVENANCE.json"
FORMAT = 2


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode()


def fingerprint_definitions():
    check = Path(__file__).resolve().parents[1] / "stages/check.py"
    tree = ast.parse(check.read_text(encoding="utf-8"))
    assignments = [node for node in tree.body if isinstance(node, ast.Assign)
                   and any(isinstance(target, ast.Name) and target.id == "FINGERPRINTS" for target in node.targets)]
    if len(assignments) != 1:
        raise ValueError("cannot resolve the setup dump fingerprint definition")
    return ast.literal_eval(assignments[0].value), check


def relative(value):
    text = str(value).replace("\\", "/")
    path = Path(text)
    if path.is_absolute() or ":" in text or ".." in path.parts:
        raise ValueError("dump layer path leaves the configured dump: " + text)
    return path


def checked_dump(dump, layers=(), fingerprints=None):
    """Use the same base fingerprints and layer-file constraints as setup check; record all validated files."""
    dump = Path(dump).resolve()
    definitions, check_source = fingerprint_definitions()
    wanted, files = {}, {str(check_source): digest(check_source)}
    for layer in layers:
        listing = Path(layer["list"]).resolve()
        entries = json.loads(listing.read_text(encoding="utf-8"))
        files[str(listing)] = digest(listing)
        prefix = relative(layer.get("root", "romfs/Data/"))
        for name, (size, sha1) in entries.items():
            name = (prefix / relative(name)).as_posix()
            expected = (int(size), str(sha1))
            if name in wanted and wanted[name] != expected:
                raise ValueError("dump layer fingerprints disagree for " + name)
            wanted[name] = expected
    for name, sha1, size in definitions if fingerprints is None else fingerprints:
        wanted.setdefault(relative(name).as_posix(), (int(size), str(sha1)))
    for name, (size, expected) in sorted(wanted.items()):
        path = dump / name
        if not path.is_file() or path.stat().st_size != size:
            raise ValueError("dump is missing the checked file/size: " + name)
        value = hashlib.sha1()
        strong = hashlib.sha256()
        with path.open("rb") as source:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                value.update(block); strong.update(block)
        if value.hexdigest() != expected:
            raise ValueError("dump is not the checked version/layer: " + name)
        files[str(path)] = strong.hexdigest()
    return files


def tool_distribution(tool):
    """The local distribution, excluding only AssetRipper's known writable top-level temp scratch directory."""
    tool = Path(tool)
    files = []
    for path in tool.parent.rglob("*"):
        relative = path.relative_to(tool.parent)
        if relative.parts[0] == "temp":
            continue
        if path.is_file():
            files.append(path)
    return sorted(files)


def dump_snapshot(dump):
    root = Path(dump).absolute()
    if any(path.is_symlink() for path in (root, *root.parents)):
        raise ValueError("symbolic dump root or ancestor: " + str(root))
    return snapshot(root)


def input_state(dump, tool, settings_file, recipe, layers=(), fingerprints=None, driver=None):
    # The three version sentinels and explicit mod lists establish the supported game/layers, not all bytes the exporter
    # reads. Freeze the entire original dump before those checks, including arbitrary nested files and membership.
    # Snapshot before resolve so a symlink supplied as the dump root is refused rather than silently followed.
    dump_tree = dump_snapshot(dump)
    tool, settings_file = Path(tool).resolve(), Path(settings_file).resolve()
    if not tool.is_file() or not settings_file.is_file():
        raise ValueError("export tool or effective settings snapshot is missing")
    settings = assetripper_settings.parse(settings_file)
    bad = [name for name, value in recipe.items() if name in settings and not settings[name].endswith("LOCKED")
           and settings[name].split()[0] != (value if not isinstance(value, bool) else "checked" if value else "off")]
    if bad:
        raise ValueError("export settings do not match the checked recipe: " + ", ".join(bad))
    if not settings:
        raise ValueError("empty effective exporter settings snapshot")
    files = checked_dump(dump, layers, fingerprints)
    files[str(tool)] = digest(tool)
    if driver is not None:
        files[str(Path(driver).resolve())] = digest(driver)
    files[str(settings_file)] = digest(settings_file)
    files[str(Path(__file__).resolve())] = digest(__file__)
    files[str(Path(assetripper_settings.__file__).resolve())] = digest(assetripper_settings.__file__)
    # Apphosts, native decoders and nested runtime companions all affect export bytes. The exact temp scratch subtree is
    # writable during a valid export and is deliberately not treated as distribution code/configuration.
    tool_files = tool_distribution(tool)
    files.update((str(path), digest(path)) for path in tool_files)
    state = {"dump": str(Path(dump).resolve()), "dump_tree": dump_tree, "tool": str(tool), "settings": str(settings_file),
            "recipe": json.loads(json.dumps(recipe)), "layers": json.loads(json.dumps(list(layers))), "inputs": files,
            "driver": str(Path(driver).resolve()) if driver is not None else None,
            "tool_files": [str(path) for path in tool_files]}
    verify_inputs(state)
    return state


def verify_inputs(state):
    for name, expected in state["inputs"].items():
        path = Path(name)
        if not path.is_file() or digest(path) != expected:
            raise ValueError("export provenance input changed: " + name)
    tool = Path(state["tool"])
    current = [str(path) for path in tool_distribution(tool)]
    if current != state["tool_files"]:
        raise ValueError("export tool assembly/configuration roster changed")
    if "dump_tree" not in state:
        raise ValueError("export provenance has no complete dump roster; export into a new work folder")
    try:
        current_dump = dump_snapshot(state["dump"])
    except ValueError as error:
        raise ValueError("export dump input tree is missing or unsafe: " + str(error)) from error
    if current_dump != state["dump_tree"]:
        raise ValueError("export dump input tree contents/roster changed")


def output_state(assets):
    tree = snapshot(assets)
    return {"sha256": hashlib.sha256(canonical(tree)).hexdigest(), "files": len(tree["files"]),
            "bytes": sum(row["size"] for row in tree["files"].values())}


def complete(export, state):
    """Called only after the export operation reports success; write the receipt before EXPORT_DONE."""
    export = Path(export)
    verify_inputs(state)
    output = output_state(export / "ExportedProject/Assets")
    verify_inputs(state)
    if output["files"] == 0:
        raise ValueError("export completed without any asset files")
    record = {"format": FORMAT, "source": state, "output": output}
    record["checksum"] = hashlib.sha256(canonical(record)).hexdigest()
    atomic_bytes(export / RECEIPT, canonical(record) + b"\n")
    return record


def validate(export, assets, recipe, dump, layers=(), driver=None):
    """Check a fresh raw export before planning any identities. Completed normalise receipts bypass this raw-only gate."""
    export = Path(export)
    if (export / "EXPORT_DONE").is_symlink():
        raise ValueError("symbolic export completion marker")
    if not (export / "EXPORT_DONE").is_file():
        raise ValueError("raw export is incomplete (EXPORT_DONE is missing)")
    path = export / RECEIPT
    if path.is_symlink():
        raise ValueError("symbolic export provenance receipt")
    if not path.is_file():
        raise ValueError("raw export has no input/output provenance receipt; export into a new work folder")
    record = json.loads(path.read_text(encoding="utf-8"))
    saved = {key: value for key, value in record.items() if key != "checksum"}
    if record.get("format") != FORMAT or record.get("checksum") != hashlib.sha256(canonical(saved)).hexdigest():
        raise ValueError("foreign or corrupt export provenance receipt")
    state = record["source"]
    if (state["dump"] != str(Path(dump).resolve()) or state["recipe"] != recipe
            or state["layers"] != json.loads(json.dumps(list(layers)))
            or (driver is not None and state.get("driver") != str(Path(driver).resolve()))):
        raise ValueError("export provenance does not match the configured dump/recipe/layers")
    verify_inputs(state)
    if output_state(assets) != record["output"]:
        raise ValueError("raw export contents/roster changed since export completed")
    verify_inputs(state)
    return record
