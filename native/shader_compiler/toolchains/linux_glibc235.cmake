# Explicit Linux baseline: Unity LLVM15.0.6 and glibc2.35/GCC11.3.0 SDK layout.
# The caller supplies already installed inputs; this file never finds or obtains them.
foreach(_input LUSTRE_LLVM_ROOT LUSTRE_LINUX_SDK_ROOT LUSTRE_RANLIB_EXECUTABLE)
 if(NOT DEFINED ${_input} OR NOT IS_ABSOLUTE "${${_input}}")
  message(FATAL_ERROR "Set ${_input} to its explicit absolute installed path")
 endif()
endforeach()
list(APPEND CMAKE_TRY_COMPILE_PLATFORM_VARIABLES
 LUSTRE_LLVM_ROOT LUSTRE_LINUX_SDK_ROOT LUSTRE_RANLIB_EXECUTABLE)
set(CMAKE_SYSTEM_NAME Linux)
set(CMAKE_SYSTEM_PROCESSOR x86_64)
set(_gccroot "${LUSTRE_LINUX_SDK_ROOT}")
set(_sysroot "${_gccroot}/x86_64-unity-linux-gnu/sysroot")
set(_llvm "${LUSTRE_LLVM_ROOT}")
set(_triple "x86_64-unity-linux-gnu")
set(_cpp "${_gccroot}/x86_64-unity-linux-gnu/include/c++/11.3.0")
set(_builtin "${_llvm}/lib/clang/15.0.6/include")
# Refuse incomplete layouts before the compiler can select any fallback.
foreach(_file
 "${_llvm}/bin/clang" "${_llvm}/bin/clang++" "${_llvm}/bin/ld.lld"
 "${_llvm}/bin/llvm-ar" "${_llvm}/bin/llvm-strip" "${_builtin}/stddef.h"
 "${LUSTRE_RANLIB_EXECUTABLE}"
 "${_cpp}/vector" "${_cpp}/mutex" "${_cpp}/filesystem" "${_cpp}/variant"
 "${_cpp}/${_triple}/bits/c++config.h"
 "${_gccroot}/lib/gcc/${_triple}/11.3.0/crtbeginS.o"
 "${_gccroot}/lib/gcc/${_triple}/11.3.0/crtendS.o"
 "${_gccroot}/lib/gcc/${_triple}/11.3.0/libgcc.a"
 "${_sysroot}/usr/include/features.h" "${_sysroot}/usr/include/stdio.h"
 "${_sysroot}/usr/lib64/crti.o" "${_sysroot}/usr/lib64/crtn.o"
 "${_sysroot}/usr/lib64/libstdc++.so" "${_sysroot}/usr/lib64/libc.so"
 "${_sysroot}/lib64/libgcc_s.so" "${_sysroot}/lib64/ld-linux-x86-64.so.2")
 if(NOT EXISTS "${_file}" OR IS_DIRECTORY "${_file}")
  message(FATAL_ERROR "Required installed Linux baseline input missing: ${_file}")
 endif()
endforeach()
set(CMAKE_SYSROOT "${_sysroot}")
set(CMAKE_C_COMPILER "${_llvm}/bin/clang")
set(CMAKE_CXX_COMPILER "${_llvm}/bin/clang++")
set(CMAKE_C_COMPILER_TARGET "${_triple}")
set(CMAKE_CXX_COMPILER_TARGET "${_triple}")
set(CMAKE_C_COMPILER_EXTERNAL_TOOLCHAIN "${_gccroot}")
set(CMAKE_CXX_COMPILER_EXTERNAL_TOOLCHAIN "${_gccroot}")
set(CMAKE_AR "${_llvm}/bin/llvm-ar")
# Host ranlib only indexes native ELF archives; it contributes no target headers/libraries.
set(CMAKE_RANLIB "${LUSTRE_RANLIB_EXECUTABLE}")
set(CMAKE_LINKER "${_llvm}/bin/ld.lld")
set(CMAKE_STRIP "${_llvm}/bin/llvm-strip")
set(CMAKE_C_FLAGS_INIT "-march=x86-64 -mtune=generic -nostdinc -isystem \"${_builtin}\" -isystem \"${_sysroot}/usr/include\"")
set(CMAKE_CXX_FLAGS_INIT "-march=x86-64 -mtune=generic -nostdinc -nostdinc++ -isystem \"${_cpp}\" -isystem \"${_cpp}/${_triple}\" -isystem \"${_cpp}/backward\" -isystem \"${_builtin}\" -isystem \"${_sysroot}/usr/include\"")
set(_link "-fuse-ld=\"${_llvm}/bin/ld.lld\" -L\"${_gccroot}/lib/gcc/${_triple}/11.3.0\" -L\"${_sysroot}/usr/lib64\" -L\"${_sysroot}/lib64\"")
set(CMAKE_EXE_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_SHARED_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_MODULE_LINKER_FLAGS_INIT "${_link}")
set(CMAKE_FIND_ROOT_PATH "${_sysroot}")
set(CMAKE_FIND_ROOT_PATH_MODE_PROGRAM NEVER)
set(CMAKE_FIND_ROOT_PATH_MODE_LIBRARY ONLY)
set(CMAKE_FIND_ROOT_PATH_MODE_INCLUDE ONLY)
set(CMAKE_FIND_ROOT_PATH_MODE_PACKAGE ONLY)
