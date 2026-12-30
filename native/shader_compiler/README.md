# Native GLSL compiler (lustre_shader_compiler)

`lustre_shader_compiler` (`liblustre_shader_compiler.so` on Linux, `lustre_shader_compiler.dll` on Windows, `.dylib` on Macs) compiles the
GLSL the shader converter produces to SPIR-V. It is shaderc, glslang, SPIRV-Tools and SPIRV-Headers, linked statically
behind a small C ABI. The converter calls it through
[GlslCompiler.cs](../../setup/runtime_shader_sources/compiler/GlslCompiler.cs), and
[setup/stages/shader_convert.py](../../setup/stages/shader_convert.py) installs the built libraries into the Unity project.

## C ABI

Declared in [native/lustre_shader_compiler.h](native/lustre_shader_compiler.h); only the `lc_*` functions are exported.
All functions use the C calling convention.

- `lc_abi_version()` returns 1; `lc_create(1)` returns an opaque compiler handle (null on an ABI mismatch or failure) and
  `lc_destroy` frees it. A compiler may be used by one thread at a time; separate compilers can run concurrently.
- `lc_compile(compiler, source, source_bytes, stage, name)` compiles `source_bytes` bytes of GLSL (not zero-terminated)
  for stage 0 = vertex or 1 = fragment. The settings are fixed: Vulkan 1.1, SPIR-V 1.3, no optimization, entry point
  `main`; `#include` and automatic binding/location assignment are off. `min`, `max` and `clamp` return the other operand when
  one is a NaN (shaderc's `nan_clamp`: `NMin`, `NMax`, `NClamp`), as the Switch's GPU does for its min/max and saturate; plain
  GLSL leaves the result open, and drivers differ. `name` is a zero-terminated UTF-8 tag used in
  diagnostics. It returns an opaque result handle, or null for invalid arguments or an internal failure.
- The result owns its own storage and stays valid after its compiler is destroyed, until `lc_result_destroy`.
  `lc_result_status` is the shaderc compilation status (0 = success); `lc_result_bytes`/`lc_result_length` give the
  SPIR-V module; `lc_result_errors`, `lc_result_warnings` and `lc_result_diagnostic_bytes`/`lc_result_diagnostic_length`
  give the diagnostics as UTF-8 bytes.

`GlslCompiler.cs` wraps both handles in `SafeHandle`s, checks the ABI version, copies the module and diagnostic bytes
into managed arrays before freeing the result, and caps source, module and diagnostic sizes.

## Sources

[SOURCE_PIN.json](SOURCE_PIN.json) pins the four upstream repositories (commit and archive SHA-256). Check out or unpack
exactly those commits; the CMake build takes their roots as `-DLUSTRE_*_ROOT` paths (each must be absolute and contain a
`CMakeLists.txt`) and fetches nothing. It builds the shared library and the static libraries it needs, without install
rules, tests, executables, HLSL, WGSL, fuzzers or optional allocators, and has no fallback to a system shaderc.

Every source root and the build tree are mapped with `-ffile-prefix-map` (to `/_/lustre`, `/_/build`, `/_/shaderc`,
`/_/glslang`, `/_/spirv-tools` and `/_/spirv-headers`), so the library contains no build-machine paths.

## Building on Linux

With the host compiler:

```sh
cmake -S native/shader_compiler -B compiler-build -G Ninja \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_C_FLAGS='-march=x86-64 -mtune=generic' \
  -DCMAKE_CXX_FLAGS='-march=x86-64 -mtune=generic' \
  -DLUSTRE_SHADERC_ROOT=/verified/shaderc \
  -DLUSTRE_GLSLANG_ROOT=/verified/glslang \
  -DLUSTRE_TOOLS_ROOT=/verified/SPIRV-Tools \
  -DLUSTRE_HEADERS_ROOT=/verified/SPIRV-Headers
cmake --build compiler-build --target lustre_shader_compiler --parallel 2
```

For release builds use the baseline toolchain [toolchains/linux_glibc235.cmake](toolchains/linux_glibc235.cmake): Unity's
LLVM 15.0.6 with its glibc 2.35 / GCC 11.3.0 Linux SDK, so the library needs only GLIBC 2.29 and GLIBCXX 3.4.29. Give it
absolute paths to installed tools; it does not search for them. The SDK root must contain `x86_64-unity-linux-gnu/sysroot`,
`x86_64-unity-linux-gnu/include/c++/11.3.0` and `lib/gcc/x86_64-unity-linux-gnu/11.3.0`; the LLVM root must contain the
compiler, linker, archiver and strip tools and `lib/clang/15.0.6/include`. It compiles with `-nostdinc`/`-nostdinc++` against
the sysroot and the SDK's C++ headers and targets baseline x86-64.

```sh
cmake -S native/shader_compiler -B compiler-build -G Ninja \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_TOOLCHAIN_FILE=/path/to/repository/native/shader_compiler/toolchains/linux_glibc235.cmake \
  -DLUSTRE_LLVM_ROOT=/installed/unity-llvm15 \
  -DLUSTRE_LINUX_SDK_ROOT=/installed/unity-linux-sdk235 \
  -DLUSTRE_RANLIB_EXECUTABLE=/installed/ranlib \
  -DLUSTRE_SHADERC_ROOT=/verified/shaderc \
  -DLUSTRE_GLSLANG_ROOT=/verified/glslang \
  -DLUSTRE_TOOLS_ROOT=/verified/SPIRV-Tools \
  -DLUSTRE_HEADERS_ROOT=/verified/SPIRV-Headers
cmake --build compiler-build --target lustre_shader_compiler --parallel 2
```

The libraries under [prebuilt](prebuilt) are these builds after `llvm-strip --strip-unneeded`. With the pinned sources and the two release
toolchains the result is byte-identical each time.

On Linux the exports are limited by [native/exports.map](native/exports.map) and the library links with
`-z defs -z relro -z now`.

## Cross-building for Windows x64

[toolchains/windows_x64_llvm_mingw.cmake](toolchains/windows_x64_llvm_mingw.cmake) uses an installed LLVM-MinGW 23 (UCRT)
SDK given by its absolute root; it does not fall back to host headers or libraries. libc++, the C++ ABI, unwind,
compiler-rt and the MinGW support code are linked statically, so `lustre_shader_compiler.dll` imports only KERNEL32 and
the Windows UCRT api-set DLLs and exports only the `lc_*` functions. The SDK's `libmsvcrt.a` must be byte-identical to its
UCRT import library.

```sh
cmake -S native/shader_compiler -B compiler-win64 -G Ninja \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_TOOLCHAIN_FILE=/path/to/repository/native/shader_compiler/toolchains/windows_x64_llvm_mingw.cmake \
  -DLUSTRE_LLVM_MINGW_ROOT=/installed/llvm-mingw23 \
  -DPython_EXECUTABLE=/installed/host/python3 \
  -DPython3_EXECUTABLE=/installed/host/python3 \
  -DLUSTRE_SHADERC_ROOT=/verified/shaderc \
  -DLUSTRE_GLSLANG_ROOT=/verified/glslang \
  -DLUSTRE_TOOLS_ROOT=/verified/SPIRV-Tools \
  -DLUSTRE_HEADERS_ROOT=/verified/SPIRV-Headers
cmake --build compiler-win64 --target lustre_shader_compiler --parallel 2
```

The Windows build also writes a linker map, `lustre_shader_compiler.map`, to the build directory.

## Cross-building for Macs

[toolchains/macos_arm64.cmake](toolchains/macos_arm64.cmake) builds for macOS 12 or later on Apple silicon, on any system with clang, lld
and LLVM's tools (23 for the committed build), without an Apple SDK: the system's headers are the small ones in
[toolchains/macos_include](toolchains/macos_include/README.md), the C++ headers those of LLVM's libc++, for example of the LLVM-MinGW SDK above.
The library binds to the Mac's own libc++ and libSystem when it is loaded, exports only `lc_*` and carries the linker's ad-hoc signature (the
app's own seal is made later). Because the linker cannot check the names against an SDK, look at `llvm-nm -u` after a change: only functions
of libc++ 13 or older and of the C library may stand there.

```sh
cmake -S native/shader_compiler -B compiler-mac -G Ninja -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_TOOLCHAIN_FILE=/path/to/repository/native/shader_compiler/toolchains/macos_arm64.cmake \
  -DLUSTRE_LIBCXX_HEADERS=/installed/llvm-mingw23/generic-w64-mingw32/include/c++/v1 \
  -DLUSTRE_SHADERC_ROOT=/verified/shaderc -DLUSTRE_GLSLANG_ROOT=/verified/glslang \
  -DLUSTRE_TOOLS_ROOT=/verified/SPIRV-Tools -DLUSTRE_HEADERS_ROOT=/verified/SPIRV-Headers
cmake --build compiler-mac --target lustre_shader_compiler --parallel 2
```

## Phones

[native/phones](../phones/README.md) builds this library for Android and iPhones (`toolchains/ios_arm64.cmake`), with the decoder and, for iPhones, the translator to Metal.

## Tests

[tests/README.md](tests/README.md) runs 39 checks of `GlslCompiler.cs` against a built library. They need a .NET 10 SDK and
no game files, Unity or GPU.

## Notices

[notices](notices) holds the original licence texts from the four source repositories, and [notices/llvm-mingw](notices/llvm-mingw)
the LLVM-MinGW SDK texts that apply to the Windows build: LLVM (with its exceptions), the MinGW runtime, LLVM-MinGW, and
winpthreads (kept to be safe; no pthread objects appear in the link map). `SOURCE_PIN.json` records their source paths
and hashes. Ship the applicable notices with the built libraries; a system C/C++ runtime shipped alongside needs its own.
