#!/usr/bin/env python3
"""Stage atlases: build and check the current spec, preserve existing identities, and give new atlases stable Lustre GUIDs.

This command owns the complete Editor build and identity step. A snapshot taken before Unity starts distinguishes new assets
from user assets; running a separate Editor build first intentionally makes those assets existing identities to preserve.
No reference-project atlas table is needed. GUID changes occur only after the owned Editor closes.

  python -I setup/stages/pin_atlases.py
"""
import sys
from pathlib import Path
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import paths
import unity
from atlas_identity import build
from audit_policy import file_stamp


def main():
    folder = Path(paths.work("atlas", ""))

    def run_editor():
        before = {p: file_stamp(p) for p in folder.glob("atlas_probe_buildall_*.txt")}
        if not unity.run("BdspAtlas.BuildAll", extra=("-job-worker-count", "2")):
            raise RuntimeError("Native atlas build failed")
        fresh = [p for p in folder.glob("atlas_probe_buildall_*.txt") if file_stamp(p) != before.get(p)]
        if len(fresh) != 1:
            raise RuntimeError("The atlas builder did not write exactly one fresh report")
        return fresh[0]

    result = build(paths.PROJECT, folder / "spriteatlas_spec.json",
                   paths.work("atlas", "identities", uuid.uuid4().hex), run_editor,
                   allow_extra=bool(paths.CFG.get("dump_layers")))
    print("atlases: %d checked, %d existing identities preserved, %d stable new identities" %
          (result["Targets"], result["ExistingIdentitiesPreserved"], result["NewIdentities"]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
