#!/usr/bin/env python3
"""Check the owned setup window in its tiny generated project, using the installed Unity CLI."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("setup_editor", ROOT / "setup/editor.py")
entry = importlib.util.module_from_spec(spec)
spec.loader.exec_module(entry)
MARKER = "Lustre owned setup editor fixture v1\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--cli", type=Path)
    parser.add_argument("--prepare-only", action="store_true")
    parser.add_argument("--prepared", action="store_true")
    args = parser.parse_args()
    work = args.work.resolve()
    probe = Path(__file__).with_name("UnitySetupEditorFixture.cs")
    inputs = [ROOT / p for p in entry.SOURCES] + [probe, ROOT / "setup/editor.py", ROOT / "ProjectSettings/ProjectVersion.txt"]
    if not args.prepared:
        if work.exists():
            raise RuntimeError("Refusing existing setup editor fixture: " + str(work))
        project = entry.prepare(ROOT, work, sys.executable)
        shutil.copy2(probe, project / "Assets/Editor" / probe.name)
        record = {"Project": str(project), "Inputs": {str(p): entry.sha(p) for p in inputs}}
        (work / "fixture.json").write_text(json.dumps(record, indent=2) + "\n")
        (work / ".lustre-setup-editor-fixture").write_text(MARKER)
        stub = work / "authored checkout with 'quotes' $(literal)"
        for folder in ("setup", "Assets/Editor/LustreSetup", "local inputs"):
            (stub / folder).mkdir(parents=True)
        (stub / "Assets/Editor/LustreSetup/LustreSetupWindow.cs").write_text("// Authored target marker only; never compiled.\n")
        body = ("import json, os, sys\nfrom pathlib import Path\nPath(" + repr(str(stub / "ran.json")) + ").write_text("
                "json.dumps({'Arguments':sys.argv[1:],'ConfigPath':os.environ['BDSP_SETUP_CONFIG']}))\n")
        (stub / "setup/setup.py").write_text(body)
        (stub / "setup.sh").write_text("#!/usr/bin/env python3\n" + body)
        (stub / "setup.sh").chmod(0o755)
    if (work / ".lustre-setup-editor-fixture").read_text() != MARKER:
        raise RuntimeError("Missing setup editor fixture ownership marker")
    record = json.loads((work / "fixture.json").read_text())
    project = Path(record["Project"])

    def unchanged():
        return (all(entry.sha(Path(p)) == digest for p, digest in record["Inputs"].items()) and
                all(entry.sha(project / "Assets/Editor" / p.name) == entry.sha(p)
                    for p in [*[ROOT / name for name in entry.SOURCES], probe]))

    if not unchanged():
        raise RuntimeError("Setup editor fixture inputs changed")
    if args.prepare_only:
        print("Prepared owned setup editor fixture: " + str(work))
        return
    if args.cli is None or not args.cli.is_file():
        parser.error("--cli must name the installed Unity CLI")
    log = work / "editor.log"
    stub = work / "authored checkout with 'quotes' $(literal)"
    session = uuid.uuid4().hex
    handoff = work / "handoff"
    handoff.mkdir()
    request = handoff / "request.json"
    with (work / "editor.stdout").open("w") as stream:
        result = subprocess.run([str(args.cli), "run", str(project), "--timeout", "300", "--", "-nographics",
                                 "-executeMethod", "UnitySetupEditorFixture.Verify", "-job-worker-count", "2", "-logFile", str(log)],
                                env=dict(os.environ, DO_NOT_TRACK="1", LUSTRE_SETUP_TARGET=str(ROOT),
                                         LUSTRE_SETUP_STUB_TARGET=str(stub), LUSTRE_SETUP_STUB_TOOL=sys.executable,
                                         LUSTRE_SETUP_HANDOFF_SESSION=session, LUSTRE_SETUP_HANDOFF_PATH=str(request),
                                         BDSP_SETUP_CONFIG=str(work / "not-written-config.json")),
                                stdout=stream, stderr=subprocess.STDOUT)
    with log.open(errors="replace") as stream:
        passed = any("SETUP_EDITOR_ENTRY_PASS" in line for line in stream)
    if result.returncode or not passed or not unchanged():
        raise RuntimeError("Setup window check failed; inspect " + str(log))
    if (stub / "ran.json").exists() or not request.is_file():
        raise RuntimeError("Setup ran before Editor exit, or its explicit handoff was not written")
    if entry.finish_handoff(stub, request, session, sys.executable):
        raise RuntimeError("Authored setup handoff failed")
    observed = json.loads((stub / "ran.json").read_text())
    args_seen = observed["Arguments"]
    if args_seen[args_seen.index("--dump") + 1] != str(stub / "local inputs"):
        raise RuntimeError("Local paths were not preserved as arguments")
    if observed["ConfigPath"] != str(work / "not-written-config.json"):
        raise RuntimeError("Setup lost the explicitly saved configuration")
    print("SETUP_EDITOR_ENTRY_PASS", flush=True)
    print("SETUP_EDITOR_HANDOFF_PASS actual Editor exit then authored setup; no real setup or downloads", flush=True)


if __name__ == "__main__":
    main()
