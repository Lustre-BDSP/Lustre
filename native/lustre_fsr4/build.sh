#!/bin/bash
# Builds the FSR 4 plugin: liblustre_fsr4.so (Linux) into Assets/Plugins/Linux/x86_64/ and lustre_fsr4.dll (Windows, cross-
# compiled) into Assets/Plugins/Windows/x86_64/. Both are committed.
#
#   ./build.sh [linux|windows|all]        (default all; Windows is skipped with a note when no MinGW-w64 compiler is found)
#
# Linux: a C++17 compiler (g++ or CXX), the Vulkan headers (vulkan-headers).
# Windows: a MinGW-w64 C++ compiler (CXX_WIN, else llvm-mingw's /opt/llvm-mingw/bin/x86_64-w64-mingw32-clang++, else
# x86_64-w64-mingw32-g++ when its Windows headers are installed: mingw-w64-headers, -crt, -winpthreads), linked statically so the
# DLL needs only Windows' own DLLs (KERNEL32 and the Universal CRT); the same Vulkan headers (VULKAN_INCLUDE=<folder holding
# vulkan/>, default /usr/include).
# Both need Unity's native plugin API headers, which come with the editor (Editor/Data/PluginAPI - Unity Companion License, not
# copied here): UNITY_PLUGIN_API=<that folder>, or found from setup's config ("unity" = the editor executable).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
what=${1:-all}
case "$what" in linux|windows|all) ;; *) echo "usage: $0 [linux|windows|all]"; exit 2 ;; esac
api=${UNITY_PLUGIN_API:-}
if [ -z "$api" ]; then
  editor=$(python3 -c "import json,sys; print(json.load(open(sys.argv[1]))['unity'])" "$root/SetupWork/config.json" 2>/dev/null || true)
  [ -n "$editor" ] && api="$(dirname "$editor")/Data/PluginAPI"
fi
[ -f "$api/IUnityGraphicsVulkan.h" ] || { echo "Unity's PluginAPI headers not found (set UNITY_PLUGIN_API)"; exit 1; }
ffx=(-I"$here/third_party/ffx/api/include" -I"$here/third_party/ffx/upscalers/include")
warn=(-Wall -Wextra -Wno-missing-field-initializers)
# no build-machine paths in the committed binaries (tools/tests/test_binary_build_paths.py): the sources' and Unity's folders mapped
map=(-ffile-prefix-map="$root"=/_/lustre -ffile-prefix-map="$api"=/_/unity)

if [ "$what" != windows ]; then
  out="$root/Assets/Plugins/Linux/x86_64"
  mkdir -p "$out"
  # the HDR10 encode pass (hdr_present.cpp, Linux only): SPIR-V as a header, kept in the repository (rebuilt when glslc is there)
  if command -v glslc >/dev/null; then
    glslc -O --target-env=vulkan1.1 -mfmt=num -o "$here/hdr_encode.spv.h" "$here/hdr_encode.comp"
  fi
  ${CXX:-g++} -std=c++17 -O2 -fPIC -shared -fvisibility=hidden "${warn[@]}" "${map[@]}" -I"$api" "${ffx[@]}" \
    -o "$out/liblustre_fsr4.so" "$here/lustre_fsr4.cpp" "$here/hdr_present.cpp" -ldl
  echo "built $out/liblustre_fsr4.so"
fi

if [ "$what" != linux ]; then
  cxx=${CXX_WIN:-}
  if [ -z "$cxx" ]; then
    for c in /opt/llvm-mingw/bin/x86_64-w64-mingw32-clang++ x86_64-w64-mingw32-clang++ x86_64-w64-mingw32-g++; do
      command -v "$c" >/dev/null || continue
      if echo '#include <windows.h>' | "$c" -x c++ -fsyntax-only - 2>/dev/null; then cxx=$c; break; fi
    done
  fi
  if [ -z "$cxx" ]; then
    echo "Windows: no MinGW-w64 compiler with Windows headers found (CXX_WIN, llvm-mingw or mingw-w64-gcc + mingw-w64-headers/crt/winpthreads) - lustre_fsr4.dll not built"
    [ "$what" = windows ] && exit 1
    exit 0
  fi
  # the Vulkan headers alone (not the rest of the Linux system's include folder)
  vkdir=${VULKAN_INCLUDE:-/usr/include}
  [ -f "$vkdir/vulkan/vulkan.h" ] || { echo "Vulkan headers not found in $vkdir (set VULKAN_INCLUDE)"; exit 1; }
  inc=$(mktemp -d)
  trap 'rm -rf "$inc"' EXIT
  ln -s "$vkdir/vulkan" "$inc/vulkan"
  if [ -d "$vkdir/vk_video" ]; then ln -s "$vkdir/vk_video" "$inc/vk_video"; fi
  out="$root/Assets/Plugins/Windows/x86_64"
  mkdir -p "$out"
  extra=()
  case "$("$cxx" --version | head -1)" in *clang*) extra=(-Wno-unused-template) ;; esac
  "$cxx" -std=c++17 -O2 -shared -static -s "${warn[@]}" "${extra[@]}" "${map[@]}" -I"$api" "${ffx[@]}" -isystem "$inc" \
    -o "$out/lustre_fsr4.dll" "$here/lustre_fsr4.cpp" -Wl,--no-insert-timestamp
  echo "built $out/lustre_fsr4.dll ($cxx)"
fi
