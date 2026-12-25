#!/usr/bin/env python3
"""Create fresh Wwise settings through the builder's installed SDK; preserve existing audio configuration."""
import os
from pathlib import Path
import sys
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "lib"))
import paths
import unity
from wwise_settings import create


def main():
    def run_editor(report):
        previous = os.environ.get("LUSTRE_WWISE_SETTINGS_REPORT")
        os.environ["LUSTRE_WWISE_SETTINGS_REPORT"] = str(report)
        try:
            # A project's log filter can suppress Debug.Log. The transaction checks the SDK receipt and actual files instead.
            return unity.run("Lustre.Editor.Setup.WwiseSettingsCreator.Create", quit_after=True,
                             extra=("-job-worker-count", "2"))
        finally:
            if previous is None:
                os.environ.pop("LUSTRE_WWISE_SETTINGS_REPORT", None)
            else:
                os.environ["LUSTRE_WWISE_SETTINGS_REPORT"] = previous

    result = create(paths.PROJECT, paths.work("wwise-settings", uuid.uuid4().hex), run_editor)
    print("Wwise settings: " + ("existing configuration preserved" if result["Preserved"] else "three SDK defaults created"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
