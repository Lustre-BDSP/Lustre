#!/bin/bash
# Builds Lustre's Windows player executable (launcher.c, see there) into bin/Lustre.exe, which is committed: the product build
# (setup/stages/product.py) puts it in place of Unity's own Lustre.exe. Cross-compiled with MinGW-w64: CC_WIN (with the windres
# beside it, or WINDRES), else llvm-mingw's /opt/llvm-mingw/bin/x86_64-w64-mingw32-clang, else x86_64-w64-mingw32-gcc when its
# Windows headers are installed (mingw-w64-headers, -crt). The executable needs only Windows' own DLLs (KERNEL32, USER32, ADVAPI32, SHELL32, OLE32 and the
# C runtime). Its version and date come from the file VERSION (version: the name of the release, as in "Lustre 1.1.0"; release:
# PcFolder.Release, checked by the tests; date: the day of the build, set by hand), never from the clock, and no build id is written, so the same compiler gives the same bytes.
#   ./build.sh [company] [product]      (PlayerSettings' names; default Lustre Lustre, as LustreProductBuild sets them)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
company=${1:-Lustre}; product=${2:-Lustre}
llvm=/opt/llvm-mingw/bin
if [ -n "${CC_WIN:-}" ]; then cc=$CC_WIN; windres=${WINDRES:-${cc%-*}-windres}   # (the compiler's own: .../x86_64-w64-mingw32-windres)
elif [ -x $llvm/x86_64-w64-mingw32-clang ]; then cc=$llvm/x86_64-w64-mingw32-clang; windres=${WINDRES:-$llvm/x86_64-w64-mingw32-windres}
else cc=x86_64-w64-mingw32-gcc; windres=${WINDRES:-x86_64-w64-mingw32-windres}; fi
command -v "$cc" >/dev/null || { echo "no MinGW-w64 compiler ($cc); set CC_WIN"; exit 1; }
command -v "$windres" >/dev/null || { echo "no resource compiler ($windres); set WINDRES"; exit 1; }
version=$(sed -n 's/^version=\([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\)$/\1/p' "$here/VERSION"); date=$(sed -n 's/^date=\([0-9-]*\)$/\1/p' "$here/VERSION")
[ -n "$version" ] && [ -n "$date" ] || { echo "VERSION needs version=<1.2.3> and date=<year-month-day>"; exit 1; }
stamp=$(python3 -c 'import calendar, sys, time; print(calendar.timegm(time.strptime(sys.argv[1], "%Y-%m-%d")))' "$date")
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
(cd "$here" && "$windres" -O coff -DLUSTRE_VERSION="${version//./,},0" -DLUSTRE_VERSION_TEXT="\\\"$version\\\"" -o "$work/manifest.o" launcher.rc)
mkdir -p "$here/bin"
SOURCE_DATE_EPOCH=$stamp "$cc" -std=c11 -O2 -Wall -Wextra -municode -mwindows -s \
  -DLUSTRE_COMPANY="L\"$company\"" -DLUSTRE_PRODUCT="L\"$product\"" \
  -Wl,--insert-timestamp -Wl,--build-id=none \
  -o "$work/Lustre.exe" "$here/launcher.c" "$work/manifest.o" -lshell32 -ladvapi32 -lole32 -luser32
mv "$work/Lustre.exe" "$here/bin/Lustre.exe"
sha256sum "$here/bin/Lustre.exe" | sed "s#  .*#  bin/Lustre.exe#" > "$here/bin/SHA256SUMS"
"$cc" --version | head -1 > "$here/bin/TOOLCHAIN"      # (the same bytes come only from the same compiler)
echo "built $here/bin/Lustre.exe ($(stat -c %s "$here/bin/Lustre.exe") bytes, $company/$product)"
