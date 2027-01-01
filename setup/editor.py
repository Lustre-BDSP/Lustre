#!/usr/bin/env python3
"""Open the owned setup window without importing the unprepared game's project or installing packages."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[1]
MARKER = ".lustre-setup-editor.json"
SOURCES = ["Assets/Editor/LustreSetup/" + name for name in
           ["SetupConfiguration.cs", "SetupConfiguration.cs.meta", "LustreSetupWindow.cs", "LustreSetupWindow.cs.meta",
            "Lustre.Setup.Editor.asmdef", "Lustre.Setup.Editor.asmdef.meta"]]
CONFIG_KEYS = ("dump", "unity", "wwise", "assetripper", "dotween_pro", "dotween", "work")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def refuse_symlinks(path):
    if any(p.is_symlink() for p in [path, *path.parents]):
        raise ValueError("Setup editor path contains a symlink")


def prepare(project, work, python):
    project, work = Path(project).resolve(), Path(work).absolute()
    if work.resolve().is_relative_to(project / "Assets"):
        raise ValueError("Keep the setup editor outside the main project's Assets")
    if not (project / "setup/setup.py").is_file():
        raise ValueError("Not a Lustre checkout")
    refuse_symlinks(work)
    inputs = {relative: sha(project / relative) for relative in [*SOURCES, "ProjectSettings/ProjectVersion.txt"]}
    record = {"Format": 1, "ProjectRoot": str(project), "WorkRoot": str(work), "Python": str(Path(python).absolute()), "Inputs": inputs}
    key = hashlib.sha256(json.dumps(record, sort_keys=True).encode()).hexdigest()
    output = work / "editor-start" / key / "project"
    refuse_symlinks(output)
    if output.exists():
        marker = output / MARKER
        if output.is_symlink() or not marker.is_file() or json.loads(marker.read_text()) != record:
            raise ValueError("Unrecognized setup editor cache")
        for relative, expected in inputs.items():
            copied = output / ("Assets/Editor/" + Path(relative).name if relative.startswith("Assets/") else relative)
            refuse_symlinks(copied)
            if not copied.is_file() or copied.is_symlink() or sha(copied) != expected:
                raise ValueError("Setup editor input changed: " + relative)
        expected_code = {"Assets/Editor/" + Path(relative).name for relative in SOURCES if not relative.endswith(".meta")}
        for folder in ("Assets", "Packages", "ProjectSettings"):
            refuse_symlinks(output / folder)
            if any(p.is_symlink() for p in (output / folder).rglob("*")):
                raise ValueError("Setup editor inputs contain a symlink")
        actual_code = {p.relative_to(output).as_posix() for p in (output / "Assets").rglob("*")
                       if p.is_file() and p.suffix.lower() in (".cs", ".dll", ".asmdef", ".asmref", ".rsp")}
        if actual_code != expected_code:
            raise ValueError("Setup editor gained unexpected source or plugin inputs")
        manifest = output / "Packages/manifest.json"
        if json.loads(manifest.read_text()) != {"dependencies": {}}:
            raise ValueError("Setup editor gained package dependencies")
        return output
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_name(".preparing-" + uuid.uuid4().hex)
    temporary.mkdir()
    try:
        for name in ["Assets/Editor", "Packages", "ProjectSettings"]:
            (temporary / name).mkdir(parents=True, exist_ok=True)
        for relative in SOURCES:
            shutil.copy2(project / relative, temporary / "Assets/Editor" / Path(relative).name)
        shutil.copy2(project / "ProjectSettings/ProjectVersion.txt", temporary / "ProjectSettings/ProjectVersion.txt")
        (temporary / "Packages/manifest.json").write_text('{"dependencies":{}}\n')
        (temporary / MARKER).write_text(json.dumps(record, indent=2) + "\n")
        temporary.rename(output)
    finally:
        if temporary.exists():
            shutil.rmtree(temporary)
    return output


def finish_handoff(project, request, session, python, windows=None):
    """Called only after the owned Editor child exits successfully; a normal close has no request."""
    if not request.exists():
        return 0
    refuse_symlinks(request)
    data = json.loads(request.read_text(encoding="utf-8-sig"))
    project = Path(project).resolve()
    if (not isinstance(data, dict) or data.get("Format") != 1 or data.get("Session") != session or data.get("ProjectRoot") != str(project)):
        raise ValueError("Setup handoff does not match this Editor launch")
    if not isinstance(data.get("ConfigPath"), str) or not data["ConfigPath"]:
        raise ValueError("Malformed setup handoff configuration path")
    config = Path(data["ConfigPath"])
    values = data.get("Values")
    if not config.is_absolute() or not isinstance(values, dict) or set(values) != set(CONFIG_KEYS):
        raise ValueError("Malformed setup handoff settings")
    saved = json.loads(config.read_text(encoding="utf-8-sig"))
    if not isinstance(saved, dict):
        raise ValueError("Setup configuration must be an object")
    for key in CONFIG_KEYS:
        value = values[key]
        if not isinstance(value, str) or saved.get(key, "") != value:
            raise ValueError("Setup settings changed after the Editor saved them: " + key)
        if value and not Path(value).is_absolute():
            raise ValueError("Use an absolute local path for " + key)
    for key in ("dump", "wwise"):
        if not values[key] or not Path(values[key]).is_dir():
            raise ValueError("Missing local " + key + " folder")
    for key in ("unity", "assetripper", "dotween_pro", "dotween"):
        if (not key.startswith("dotween") or values[key]) and (not values[key] or not Path(values[key]).is_file()):
            raise ValueError("Missing local " + key + " file")
    windows = os.name == "nt" if windows is None else windows
    env = dict(os.environ, BDSP_SETUP_CONFIG=str(config))
    if windows:
        executable = data.get("WindowsPython") or str(python)
        if not Path(executable).is_absolute() or not Path(executable).is_file():
            raise ValueError("Choose an existing local Python executable")
        command = [executable, "-I", str(project / "setup/setup.py")]
    else:
        # Invoke the existing launcher as argv, never evaluate the displayed shell command.
        command = [str(project / "setup.sh")]
        env["LUSTRE_PYTHON"] = str(python)
        for field, option in (("PythonEnvironment", "--python-env"), ("Wheelhouse", "--wheelhouse")):
            value = data.get(field, "")
            if not isinstance(value, str) or (value and (not Path(value).is_absolute() or not Path(value).is_dir())):
                raise ValueError("Missing local " + field + " folder")
            if value:
                command += [option, value]
    for key in CONFIG_KEYS:
        if values[key]:
            command += ["--" + key.replace("_", "-"), values[key]]
    log = request.parent / "setup.log"
    print("Setup Editor closed. Running setup; log: " + str(log), flush=True)
    with log.open("xb") as stream:
        result = subprocess.run(command, cwd=project, env=env, stdout=stream, stderr=subprocess.STDOUT)
    (request.parent / "result.json").write_text(json.dumps({"ExitCode": result.returncode, "Log": str(log)}) + "\n")
    print("Setup " + ("finished" if result.returncode == 0 else "failed") + "; log: " + str(log), flush=True)
    return result.returncode


def run_editor(editor, starter, project, python):
    session = uuid.uuid4().hex
    session_dir = starter.parent / "sessions" / session
    refuse_symlinks(session_dir)
    session_dir.mkdir(parents=True)
    request = session_dir / "request.json"
    log = session_dir / "editor.log"
    env = dict(os.environ, LUSTRE_SETUP_HANDOFF_SESSION=session, LUSTRE_SETUP_HANDOFF_PATH=str(request))
    if env.get("BDSP_SETUP_CONFIG"):
        env["BDSP_SETUP_CONFIG"] = str(Path(env["BDSP_SETUP_CONFIG"]).absolute())
    else:
        env.pop("BDSP_SETUP_CONFIG", None)
    result = subprocess.run([str(editor), "-projectPath", str(starter), "-logFile", str(log)], cwd=starter, env=env)
    if result.returncode:
        print("Setup Editor failed; setup was not started. Log: " + str(log), file=sys.stderr)
        return result.returncode
    return finish_handoff(project, request, session, python)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, help="existing Unity executable; no installer is run")
    parser.add_argument("--work", type=Path, help="private work folder; defaults to configured work or SetupWork")
    parser.add_argument("--prepare-only", action="store_true", help="create or verify the tiny owned project without opening Unity")
    args = parser.parse_args(argv)
    config_path = Path(os.environ.get("BDSP_SETUP_CONFIG") or ROOT / "SetupWork/config.json")
    config = json.loads(config_path.read_text(encoding="utf-8-sig")) if config_path.is_file() else {}
    work = args.work or Path(config.get("work") or ROOT / "SetupWork")
    if not work.is_absolute():
        work = ROOT / work
    editor = args.unity or (Path(config["unity"]) if config.get("unity") else None)
    if not args.prepare_only and (editor is None or not editor.is_file()):
        parser.error("--unity must name your installed Unity editor (or save unity in the local setup configuration)")
    starter = prepare(ROOT, work, sys.executable)  # Preserve a venv executable's path; resolving its symlink loses the environment.
    print("Setup editor project: " + str(starter), flush=True)
    if args.prepare_only:
        return 0
    return run_editor(editor.absolute(), starter, ROOT, sys.executable)


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError) as error:
        print("[setup editor] " + str(error), file=sys.stderr)
        raise SystemExit(1)
