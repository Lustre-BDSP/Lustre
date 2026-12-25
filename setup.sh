#!/usr/bin/env bash
# Keep setup packages in the configured work folder, independent of the caller's working directory.
set -euo pipefail
project=$(CDPATH= cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
python=${LUSTRE_PYTHON:-python3}
if ! command -v "$python" >/dev/null 2>&1; then
    printf '[setup] Python 3.12+ is required. Set LUSTRE_PYTHON to its executable.\n' >&2
    exit 1
fi
exec "$python" -I "$project/setup/bootstrap.py" "$@"
