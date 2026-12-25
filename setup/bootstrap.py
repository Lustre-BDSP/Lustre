"""Linux launcher: an isolated Python environment and explicit, local-only dependency installation."""
import argparse
import json
import os
from pathlib import Path
import shlex
import subprocess
import sys
import venv

SETUP = Path(__file__).resolve().parent
PROJECT = SETUP.parent
LOCK = SETUP / "requirements.lock"


def run(command):
    return subprocess.run([str(x) for x in command]).returncode


def configured_work(explicit):
    if explicit:
        return Path(explicit).resolve()
    config = Path(os.environ.get("BDSP_SETUP_CONFIG") or PROJECT / "SetupWork/config.json")
    if config.is_file():
        cfg = json.loads(config.read_text(encoding="utf-8-sig"))
        if cfg.get("work"):
            return Path(cfg["work"]).resolve()
    return PROJECT / "SetupWork"


def main(argv=None):
    parser = argparse.ArgumentParser(
        description=__doc__, add_help=False,
        epilog="All other arguments go to setup/setup.py. LUSTRE_PYTHON selects Python 3.12+; no system packages are changed.")
    parser.add_argument("--wheelhouse", help="install locked dependencies from this local wheel directory (never contacts an index)")
    parser.add_argument("--check-deps", action="store_true", help="check an existing environment without creating or installing anything")
    parser.add_argument("--work", help="work folder; its venv holds setup's Python packages")
    parser.add_argument("--python-env", help="reuse this existing isolated venv without changing the setup work folder")
    options, forwarded = parser.parse_known_args(argv)
    if "--help" in forwarded or "-h" in forwarded:
        parser.print_help()
        print("\nSetup stages and options:", flush=True)
        return run([sys.executable, "-I", SETUP / "setup.py", "--help"])
    if sys.version_info < (3, 12):
        raise ValueError("Python 3.12+ is required by setup/requirements.lock; set LUSTRE_PYTHON to its executable")
    # Planning and listing need only the standard library; they must work before the environment is prepared.
    if "--list" in forwarded or "--plan" in forwarded:
        if options.work:
            forwarded += ["--work", options.work]
        return run([sys.executable, "-I", SETUP / "setup.py", *forwarded])
    work = configured_work(options.work)
    env = Path(options.python_env).resolve() if options.python_env else work / "venv"
    python = env / "bin/python"
    wheelhouse = Path(options.wheelhouse).resolve() if options.wheelhouse else None
    if wheelhouse is not None and not wheelhouse.is_dir():
        raise ValueError("wheel directory does not exist: " + str(wheelhouse))
    if not python.is_file():
        if options.check_deps or options.python_env:
            raise ValueError("setup environment is missing: " + str(env))
        print("[setup] creating Python environment: " + str(env), flush=True)
        try:
            venv.EnvBuilder(with_pip=True, symlinks=True).create(env)
        except (OSError, subprocess.SubprocessError) as exc:
            raise ValueError("cannot create the environment; Python's venv and ensurepip support are required: " + str(exc)) from exc
    if options.python_env:
        isolated = subprocess.run([str(python), "-I", "-c", "import sys; sys.exit(sys.prefix == sys.base_prefix)"], check=False)
        if isolated.returncode:
            raise ValueError("--python-env must name an existing isolated virtual environment: " + str(env))
    probe = [python, "-I", SETUP / "lib/python_deps.py", LOCK]
    status = run(probe)
    if status and wheelhouse is not None and not options.check_deps:
        print("[setup] installing locked packages from " + str(wheelhouse), flush=True)
        status = run([python, "-I", "-m", "pip", "--isolated", "install", "--disable-pip-version-check",
                      "--no-index", "--find-links", wheelhouse, "--only-binary=:all:", "-r", LOCK])
        if status:
            return status
        status = run(probe)
    if status:
        retry = [str(PROJECT / "setup.sh"), "--work", str(work)]
        if options.python_env:
            retry += ["--python-env", str(env)]
        print("[setup] Prepare wheels for this Python version and Linux architecture, then run:\n  "
              + shlex.join([*retry, "--wheelhouse", "/path/to/wheels", *forwarded]),
              file=sys.stderr)
        return status
    print("[setup] Python dependencies match " + str(LOCK), flush=True)
    if options.check_deps:
        return 0
    return run([python, "-I", SETUP / "setup.py", *forwarded, "--work", work])


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError) as error:
        print("[setup] " + str(error), file=sys.stderr)
        sys.exit(1)
