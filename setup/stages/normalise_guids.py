#!/usr/bin/env python3
"""Stage normalise: prepare deterministic fresh-export asset identities and publish them as one resumable transaction.

The inherited GUID lookup is not an input. A validated raw export is copied into an independent staging tree; array repairs,
asset/folder identities and SDK script references are rewritten there. The complete GUID map and before/after hashes are
recorded before publication. Existing completed setups retain their IDs, including exports already consumed by merge.

  python -I setup/stages/normalise_guids.py [--export <ExportedProject/Assets>] [--dry]
"""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import asset_identity  # noqa: E402
import export_provenance  # noqa: E402
import identity_transaction  # noqa: E402
import normalise_inputs  # noqa: E402
import paths  # noqa: E402
import script_identity  # noqa: E402
import tween_route  # noqa: E402

DONE = "NORMALISED"
JOURNAL = "normalise-identity"


def load_stage(name):
    spec = importlib.util.spec_from_file_location("normalise_" + name, Path(__file__).with_name(name + ".py"))
    stage = importlib.util.module_from_spec(spec); spec.loader.exec_module(stage)
    return stage


def local_dotween_entries(frozen_states=None):
    """Read the local purchase through the installer's validator; never install it or require an unused purchase."""
    if tween_route.current() == tween_route.FREE:       # (its identity is the installed library's: script_identity.dotween_core_guid)
        raise ValueError("the free DOTween is not installed yet: run the stage dotween_standard first")
    stage = load_stage("dotween_pro")
    frozen = normalise_inputs.FrozenInputs([stage.__file__], normalise_inputs.purchase_candidates(paths.CFG))
    package = paths.CFG.get("dotween_pro") or stage.default_package()
    if not package:
        raise ValueError("no local DOTween Pro purchase found; configure setup.py --dotween-pro")
    frozen.verify()
    entries = stage.read_package(Path(package))[0]
    frozen.verify()
    if frozen_states is not None:
        frozen_states.append(frozen)
    return entries


def script_plan(root, unity, purchase_states):
    try:
        return script_identity.build_map(root, paths.PROJECT, unity, paths.CFG.get("wwise"),
                                         lambda: local_dotween_entries(purchase_states))
    except (OSError, ValueError, KeyError) as error:
        raise ValueError("script identity preflight: " + str(error)) from error


def receipt(prepared, scripts, arrays):
    # TreeTransaction already records the complete raw/published file rosters. Retain the full raw GUID/path map here,
    # rather than nesting two more full rosters and all file operations into its durable receipt on large exports.
    fields = ("format", "rule", "sha256", "guid_map", "scripts", "case_moves", "preserved_references", "counts")
    return dict({key: prepared[key] for key in fields}, script_identities=scripts, array_repairs=arrays)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--export", default=paths.EXPORT_ASSETS)
    parser.add_argument("--dry", action="store_true")
    args = parser.parse_args()
    root = Path(args.export).absolute(); export = root.parent.parent
    marker, journal = export / DONE, export / JOURNAL
    manifest = journal / "manifest.json"
    if marker.is_symlink() or (marker.exists() and not marker.is_file()):
        sys.exit("normalise: completion marker is not a regular file")
    if marker.is_file() and not manifest.exists():
        print("already normalised (%s); existing identities kept" % marker)
        return
    try:
        if manifest.is_symlink():
            raise ValueError("symbolic normalise transaction receipt")
        existing = json.loads(manifest.read_text(encoding="utf-8")) if manifest.exists() else None
        if existing is not None and not isinstance(existing, dict):
            raise ValueError("foreign normalise transaction receipt")
        if existing is not None and existing.get("state") == "complete" and marker.is_file():
            # A later merge moves assets out of the export. A valid completed receipt/marker is the established skip;
            # it must not require SDKs or a raw export to remain installed after successful setup.
            transaction = identity_transaction.TreeTransaction(root, journal, marker, existing.get("context"),
                                                               keep_backup=getattr(paths, "KEEP_BACKUPS", False))
            if args.dry:
                if existing.get("format") != identity_transaction.FORMAT or existing.get("root") != str(transaction.root):
                    raise ValueError("foreign completed normalise transaction receipt")
                if existing.get("_checksum") != transaction.checksum(existing):
                    raise ValueError("corrupt completed normalise receipt")
                expected = ("Lustre identity transaction v1\nreceipt-sha256: " + identity_transaction.digest(manifest) + "\n").encode()
                if marker.read_bytes() != expected:
                    raise ValueError("completion marker differs from transaction receipt")
                print("already normalised (%s); dry run kept completed identities" % marker)
            else:
                transaction.run(lambda _stage: (_ for _ in ()).throw(ValueError("completed receipt must not rebuild")))
                print("already normalised (%s); completed identities kept" % marker)
            return
        unity = paths.unity()
        exporter, arrays = load_stage("ar_export"), load_stage("fix_arrays")
        context = normalise_inputs.context(paths.PROJECT, unity, paths.CFG, exporter.SETTINGS)
        context["rule"] = asset_identity.RULE
        states, resolved, expected_output, recorded_source = [], None, None, None
        def validate_external(_record):
            export_provenance.verify_inputs(recorded_source)
        if existing is None:
            provenance = export_provenance.validate(export, root, exporter.SETTINGS, paths.CFG.get("dump"),
                                                    paths.CFG.get("dump_layers") or (), driver=exporter.__file__)
            recorded_source = provenance["source"]
            producer_files = [__file__, asset_identity.__file__, script_identity.__file__, normalise_inputs.__file__,
                              identity_transaction.__file__, export_provenance.__file__, exporter.__file__, arrays.__file__]
            # The receipt's files include the checked dump/tool/settings/driver inputs; capture the receipt itself too.
            producer_files.extend(provenance["source"]["inputs"])
            producer_files.append(export / export_provenance.RECEIPT)
            config_path = getattr(paths, "CONFIG_PATH", Path(paths.PROJECT) / "SetupWork/config.json")
            frozen = normalise_inputs.FrozenInputs(producer_files,
                                                   normalise_inputs.candidates(paths.PROJECT, unity, paths.CFG, config_path))
            if any(frozen.files[str(Path(name).resolve())] != expected
                   for name, expected in provenance["source"]["inputs"].items()):
                raise ValueError("export producer input changed after provenance validation")
            if json.loads((export / export_provenance.RECEIPT).read_text(encoding="utf-8")) != provenance:
                raise ValueError("export receipt changed after provenance validation")
            frozen.verify()
            expected_output = provenance["output"]
            states.append(frozen)
            purchases = []
            resolved = script_plan(root, unity, purchases)
            states.extend(purchases)
            for state in states:state.verify()
        else:
            # The engine checks this receipt's recorded file hash before calling validate_external. No raw root is needed
            # to recheck the exporter distribution's complete membership when resuming a prepared publication.
            recorded_source = json.loads((export / export_provenance.RECEIPT).read_text(encoding="utf-8"))["source"]
        if existing is not None and args.dry:
            # Recovery may require directory renames, and the original root may currently be absent. --dry only validates
            # its recorded dependencies and reports that it left the owned transaction untouched.
            transaction = identity_transaction.TreeTransaction(root, journal, marker, context,
                                                               keep_backup=getattr(paths, "KEEP_BACKUPS", False),
                                                               validate_external=validate_external)
            if (existing.get("format") != identity_transaction.FORMAT or existing.get("root") != str(transaction.root)
                    or existing.get("state") not in ("preparing", "prepared", "complete")):
                raise ValueError("foreign normalise transaction receipt")
            if existing.get("_checksum") != transaction.checksum(existing):
                raise ValueError("corrupt pending normalise receipt")
            transaction.validate_inputs(existing)
            print("pending normalise transaction (%s); dry run did not recover or write" % journal)
            return
        if args.dry:
            for state in states:state.verify()
            validate_external(None)
            if export_provenance.output_state(root) != expected_output:
                raise ValueError("raw export changed after provenance validation")
            preserved = set().union(*(state.preserved_guids() for state in states))
            preview = asset_identity.plan(root, resolved[0], preserved)
            array_report = arrays.process(root, dry=True)
            for state in states:state.verify()
            validate_external(None)
            print("normalise preview: %d assets, %d folders, %d metadata/YAML writes (DRY RUN)" % (
                preview["counts"]["assets"], preview["counts"]["folders"], preview["counts"]["file_writes"]))
            return
        inputs, rosters = normalise_inputs.combine(states) if states else ([], [])

        def build(staged):
            active_states = list(states)
            current = resolved
            # The transaction snapshots its own raw before-state after provenance validation. Bind that later clone to
            # the checked exporter output too, so a change in the intervening interval cannot become a new accepted raw.
            expected = expected_output
            if expected is None:
                expected = json.loads((export / export_provenance.RECEIPT).read_text(encoding="utf-8"))["output"]
            if export_provenance.output_state(staged) != expected:
                raise ValueError("raw export changed after provenance validation")
            if current is None:
                # Only an incomplete preparation invokes this callback on recovery. Its clone is still the exact raw
                # before-state; a prepared/published recovery never recomputes its recorded map from rewritten metadata.
                # Freeze candidates before re-reading even this raw map, not after resolving its SDK identities.
                frozen = normalise_inputs.FrozenInputs(rosters=normalise_inputs.candidates(paths.PROJECT, unity, paths.CFG,
                    getattr(paths, "CONFIG_PATH", Path(paths.PROJECT) / "SetupWork/config.json")))
                active_states.append(frozen)
                purchases = []
                current = script_plan(staged, unity, purchases)
                active_states.extend(purchases)
            for state in active_states:state.verify()
            preserved = set().union(*(state.preserved_guids() for state in active_states))
            array_report = arrays.process(staged)
            prepared = asset_identity.prepare(staged, current[0], preserved)
            for state in active_states:state.verify()
            return receipt(prepared, current[1], array_report)

        transaction = identity_transaction.TreeTransaction(root, journal, marker, context, inputs,
            keep_backup=getattr(paths, "KEEP_BACKUPS", False), input_rosters=rosters, validate_external=validate_external)
        result = transaction.run(build)
        print("normalised: %d assets, %d folders, %d used external script identities; receipt %s" % (
            result["counts"]["assets"], result["counts"]["folders"], len(result["script_identities"]["types"]), manifest))
    except (OSError, ValueError, KeyError, TypeError) as error:
        sys.exit("normalise: " + str(error))


if __name__ == "__main__":
    main()
