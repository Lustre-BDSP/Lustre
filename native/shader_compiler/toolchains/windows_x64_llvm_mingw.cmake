# Explicit installed LLVM-MinGW23 Windows x64/UCRT source-build recipe.
if(NOT DEFINED LUSTRE_LLVM_MINGW_ROOT OR NOT IS_ABSOLUTE "${LUSTRE_LLVM_MINGW_ROOT}")
 message(FATAL_ERROR "Set LUSTRE_LLVM_MINGW_ROOT to its explicit absolute installed path")
endif()
list(APPEND CMAKE_TRY_COMPILE_PLATFORM_VARIABLES LUSTRE_LLVM_MINGW_ROOT)
set(CMAKE_SYSTEM_NAME Windows)
set(CMAKE_SYSTEM_PROCESSOR AMD64)
set(_sdk "${LUSTRE_LLVM_MINGW_ROOT}")
set(_triple "x86_64-w64-mingw32")
set(_sysroot "${_sdk}/${_triple}")
set(_cpp "${_sdk}/generic-w64-mingw32/include/c++/v1")
set(_builtin "${_sdk}/lib/clang/23/include")
# Refuse incomplete SDK/runtime layouts rather than selecting host tools or libraries.
foreach(_file
 "${_sdk}/bin/clang" "${_sdk}/bin/clang++" "${_sdk}/bin/ld.lld"
 "${_sdk}/bin/llvm-ar" "${_sdk}/bin/llvm-ranlib" "${_sdk}/bin/llvm-strip"
 "${_sdk}/bin/${_triple}-windres" "${_builtin}/stddef.h"
 "${_cpp}/__config" "${_cpp}/__config_site" "${_cpp}/vector" "${_cpp}/mutex"
 "${_sysroot}/include/windows.h" "${_sysroot}/include/stdint.h"
 "${_sysroot}/lib/dllcrt2.o" "${_sysroot}/lib/crtbegin.o" "${_sysroot}/lib/crtend.o"
 "${_sysroot}/lib/libc++.a" "${_sysroot}/lib/libc++abi.a" "${_sysroot}/lib/libunwind.a"
 "${_sysroot}/lib/libmingw32.a" "${_sysroot}/lib/libmingwex.a"
 "${_sysroot}/lib/libmsvcrt.a" "${_sysroot}/lib/libucrt.a"
 "${_sdk}/lib/clang/23/lib/windows/libclang_rt.builtins-x86_64.a")
 if(NOT EXISTS "${_file}" OR IS_DIRECTORY "${_file}")
  message(FATAL_ERROR "Required installed LLVM-MinGW input missing: ${_file}")
 endif()
endforeach()
# This tested profile is UCRT; the SDK's standard msvcrt import alias must match it.
file(SHA256 "${_sysroot}/lib/libmsvcrt.a" _msvcrt_alias)
file(SHA256 "${_sysroot}/lib/libucrt.a" _ucrt_import)
if(NOT _msvcrt_alias STREQUAL _ucrt_import)
 message(FATAL_ERROR "The supplied LLVM-MinGW SDK does not match the tested UCRT import profile")
endif()
set(CMAKE_SYSROOT "${_sysroot}")
set(CMAKE_C_COMPILER "${_sdk}/bin/clang")
set(CMAKE_CXX_COMPILER "${_sdk}/bin/clang++")
set(CMAKE_C_COMPILER_TARGET "${_triple}")
set(CMAKE_CXX_COMPILER_TARGET "${_triple}")
set(CMAKE_AR "${_sdk}/bin/llvm-ar")
set(CMAKE_RANLIB "${_sdk}/bin/llvm-ranlib")
set(CMAKE_LINKER "${_sdk}/bin/ld.lld")
set(CMAKE_STRIP "${_sdk}/bin/llvm-strip")
set(CMAKE_RC_COMPILER "${_sdk}/bin/${_triple}-windres")
# Suppress automatic compiler config and host include discovery; select UCRT/libc++ explicitly.
set(CMAKE_C_FLAGS_INIT "--no-default-config -march=x86-64 -mtune=generic -D_UCRT -nostdinc -isystem \"${_builtin}\" -isystem \"${_sysroot}/include\"")
set(CMAKE_CXX_FLAGS_INIT "--no-default-config -march=x86-64 -mtune=generic -D_UCRT -stdlib=libc++ -nostdinc -nostdinc++ -isystem \"${_cpp}\" -isystem \"${_builtin}\" -isystem \"${_sysroot}/include\"")
# Static libc++/libunwind/compiler-rt and MinGW support, with Windows system UCRT/API imports.
set(_link "-static -rtlib=compiler-rt -unwindlib=libunwind -fuse-ld=\"${_sdk}/bin/ld.lld\" -L\"${_sysroot}/lib\" -Wl,--no-insert-timestamp")
set(CMAKE_EXE_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_SHARED_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_MODULE_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_FIND_ROOT_PATH "${_sysroot}" "${_sdk}")
set(CMAKE_FIND_ROOT_PATH_MODE_PROGRAM NEVER)
set(CMAKE_FIND_ROOT_PATH_MODE_LIBRARY ONLY)
set(CMAKE_FIND_ROOT_PATH_MODE_INCLUDE ONLY)
set(CMAKE_FIND_ROOT_PATH_MODE_PACKAGE ONLY)
