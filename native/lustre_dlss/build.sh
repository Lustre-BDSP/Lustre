#!/bin/bash
# Builds Lustre's DLSS module for Linux players: liblustre_dlss.so, into a dlss/ folder to put beside Lustre.x86_64 together with
# NVIDIA's DLSS library and licence. NOT committed, and never put into Assets/: it links NVIDIA's libnvsdk_ngx.a, which the
# NVIDIA RTX SDKs License allows to ship only inside an application's object code under NVIDIA's terms (not this repository's
# MIT licence). Windows needs none of this: Unity's own DLSS (nvidia.dlss4) runs there, Vulkan included.
#
#   DLSS_SDK=<NVIDIA's DLSS SDK folder (github.com/NVIDIA/DLSS: include/, lib/Linux_x86_64/)> ./build.sh [out folder]
#
# out folder: default Builds/dlss (ignored by git). It receives liblustre_dlss.so, NVIDIA's libnvidia-ngx-dlss.so.<version>
# (lib/Linux_x86_64/rel - the release library; never dev/) and NVIDIA's LICENSE.txt. Needs a C++17 compiler (g++ or CXX) and
# the Vulkan headers.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
sdk=${DLSS_SDK:-}
[ -f "$sdk/include/nvsdk_ngx_vk.h" ] && [ -f "$sdk/lib/Linux_x86_64/libnvsdk_ngx.a" ] || {
  echo "NVIDIA's DLSS SDK not found: set DLSS_SDK to the folder holding include/nvsdk_ngx_vk.h and lib/Linux_x86_64/libnvsdk_ngx.a"
  exit 1
}
out=${1:-$root/Builds/dlss}
case "$(realpath -m "$out")/" in "$(realpath "$root")"/Assets/*) echo "refusing to build into Assets/ (NVIDIA's code is never committed)"; exit 1 ;; esac
feature=$(ls "$sdk"/lib/Linux_x86_64/rel/libnvidia-ngx-dlss.so.* 2>/dev/null | sort -V | tail -1)
[ -n "$feature" ] || { echo "no lib/Linux_x86_64/rel/libnvidia-ngx-dlss.so.* in $sdk"; exit 1; }
version=${feature##*libnvidia-ngx-dlss.so.}
mkdir -p "$out"
${CXX:-g++} -std=c++17 -O2 -fPIC -shared -fvisibility=hidden -Wall -Wextra -Wno-missing-field-initializers \
  -DLUSTRE_DLSS_SDK="\"$version\"" -I"$sdk/include" -o "$out/liblustre_dlss.so" "$here/lustre_dlss.cpp" \
  "$sdk/lib/Linux_x86_64/libnvsdk_ngx.a" -ldl -static-libstdc++ -static-libgcc -Wl,--no-undefined
cp -f "$feature" "$out/"
cp -f "$sdk/LICENSE.txt" "$out/NVIDIA_RTX_SDKs_LICENSE.txt"
echo "built $out/liblustre_dlss.so (DLSS $version) + $(basename "$feature") + NVIDIA_RTX_SDKs_LICENSE.txt"
