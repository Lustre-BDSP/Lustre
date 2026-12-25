"""Check the exact setup lock and import its direct native dependencies, without installing anything."""
import importlib
import importlib.metadata
from pathlib import Path
import re
import sys

IMPORTS = {"unitypy": "UnityPy", "numpy": "numpy", "pillow": "PIL", "texture2ddecoder": "texture2ddecoder"}


def check(lock):
    problems = []
    for line in Path(lock).read_text(encoding="utf-8").splitlines():
        line = line.split("#", 1)[0].strip()
        if not line:
            continue
        pin = re.fullmatch(r"([A-Za-z0-9_.-]+)==([^\s;]+)", line)
        if not pin:
            raise ValueError("unsupported setup lock entry: " + line)
        name, expected = pin.groups()
        try:
            actual = importlib.metadata.version(name)
        except importlib.metadata.PackageNotFoundError:
            problems.append(name + "==" + expected + " is missing")
            continue
        if actual != expected:
            problems.append(name + ": installed " + actual + ", required " + expected)
            continue
        module = IMPORTS.get(re.sub(r"[-_.]+", "-", name).lower())
        if module:
            try:
                importlib.import_module(module)
            except Exception as exc:
                problems.append(name + " cannot load: " + str(exc))
    return problems


def main():
    if sys.version_info < (3, 12):
        print("[setup] Python 3.12+ is required by setup/requirements.lock", file=sys.stderr)
        return 1
    try:
        problems = check(sys.argv[1])
    except (OSError, ValueError) as exc:
        print("[setup] " + str(exc), file=sys.stderr)
        return 1
    for problem in problems:
        print("[setup] " + problem, file=sys.stderr)
    return int(bool(problems))


if __name__ == "__main__":
    sys.exit(main())
