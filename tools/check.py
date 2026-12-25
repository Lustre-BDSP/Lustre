#!/usr/bin/env python3
"""Run Lustre's lightweight setup and maintenance checks without Unity or game inputs."""
import argparse
from pathlib import Path
import subprocess
import sys


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--group", choices=("all", "setup", "maintenance"), default="all")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    groups = (("setup", "setup/tests"), ("maintenance", "tools/tests"))
    failed = []
    for name, directory in groups:
        if args.group not in ("all", name):
            continue
        print("\n=== " + name + " checks ===", flush=True)
        result = subprocess.run([sys.executable, "-I", "-m", "unittest", "discover",
                                 "-s", str(root / directory), "-p", "test_*.py"], cwd=root)
        if result.returncode:
            failed.append(name)
    if failed:
        print("FAILED: " + ", ".join(failed), file=sys.stderr)
        raise SystemExit(1)
    print("PASS: selected lightweight checks; Unity/build/gameplay checks are separate.")
