#!/usr/bin/env python3
"""Stage verify: the finished project, checked in the Unity editor.

1. BdspAudit.ImportReport: scripts compile; every project shader loads, none with errors (85 recovered + package shaders).
2. BdspAudit.FullAudit: paths (by their sha256), missing-component counts and types must match the reviewed audit_allowances.json.
   New, changed or removed findings require review. Fresh complete reports are required even when project logging is disabled.
3. BdspPlay.Run: level0 in Play mode for 60 s; the summary's error / exception counts are reported (not yet a gate).

  python -I setup/stages/verify.py [--no-play]
"""
import argparse
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "lib"))
import paths  # noqa: E402
import unity  # noqa: E402
import audit_policy  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-play", action="store_true")
    a = ap.parse_args()
    with open(os.path.join(paths.SETUP_DATA, "audit_allowances.json"), encoding="utf-8") as f:
        policy = json.load(f)
    audit_dir = paths.work("audit", "")
    import_path = os.path.join(audit_dir, "import_report.txt")
    import_before = audit_policy.file_stamp(import_path)
    if not unity.run("BdspAudit.ImportReport", quit_after=True) or audit_policy.file_stamp(import_path) == import_before:
        sys.exit("ImportReport failed")
    with open(import_path, encoding="utf-8") as f:
        rep = f.read()
    m = re.search(r"^SHADERS (\d+) loaded, (\d+) with errors", rep, re.M)
    if (not rep.splitlines() or rep.splitlines()[-1] != "BDSP_IMPORT_REPORT_DONE" or
            "scriptCompilationFailed False" not in rep or not m or int(m.group(2)) or int(m.group(1)) < 85):
        sys.exit("import report: compilation or shaders not OK (%s)" % (m.group(0) if m else "no SHADERS line"))
    print("import report OK: %s" % m.group(0), flush=True)
    before = {p: audit_policy.file_stamp(p) for p in glob.glob(os.path.join(audit_dir, "audit_*.txt"))}
    if not unity.run("BdspAudit.FullAudit", quit_after=True):
        sys.exit("FullAudit failed")
    new = [p for p in glob.glob(os.path.join(audit_dir, "audit_*.txt")) if audit_policy.file_stamp(p) != before.get(p)]
    if len(new) != 1:
        sys.exit("FullAudit did not write exactly one fresh report")
    try:
        with open(new[0], encoding="utf-8") as f:
            result = audit_policy.check_report(f.read(), policy, allow_variable_prefabs=bool(paths.CFG.get("dump_layers")))
    except ValueError as error:
        sys.exit(str(error))
    print("full audit = reviewed allowances (%d findings)" % result["Findings"], flush=True)
    if not a.no_play:
        play_dir = paths.work("play", "")
        seconds = os.path.join(play_dir, "play_seconds.txt")       # (BdspPlay's input, not a summary)
        with open(seconds, "w", encoding="utf-8") as f:
            f.write("60")

        def summaries():
            return [p for p in glob.glob(os.path.join(play_dir, "play_*.txt"))
                    if not p.endswith("_log.txt") and os.path.normcase(p) != os.path.normcase(seconds)]
        play_before = {p: audit_policy.file_stamp(p) for p in summaries()}
        if not unity.run("BdspPlay.Run", "BDSP_PLAY_DONE"):
            sys.exit("play smoke did not finish")
        # counts only from this run's own summary (Play errors stay advisory)
        line = None
        for p in sorted((p for p in summaries() if audit_policy.file_stamp(p) != play_before.get(p)), key=os.path.getmtime,
                        reverse=True):
            with open(p, encoding="utf-8") as f:
                line = next((l for l in f if l.startswith("messages:")), None)
            if line:
                break
        print("play smoke: " + (line.strip() if line else "no complete summary from this run (counts not reported)"), flush=True)
    print("verify OK")


if __name__ == "__main__":
    main()
