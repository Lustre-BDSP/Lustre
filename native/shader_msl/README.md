# SPIR-V to Metal source text

The Metal half of the in-player shader converter (`MetalTranslator.cs`): a small C face over SPIRV-Cross (Apache-2.0 or MIT, taken under
Apache-2.0: `notices/`), used when the game is prepared for a Mac or an iPhone. On Linux and Windows, nothing loads it for the computer's own
game.

Source: https://github.com/KhronosGroup/SPIRV-Cross, commit `f11ba9f0b21ba8fc15153d50a2a1ae31ab1cf8f7` (git tree
`85495d43955e3764051db37c9c974e298583de21`). The build takes its folder as `LUSTRE_SPIRV_CROSS_ROOT`, fetches nothing, and uses the toolchains
of [../shader_compiler](../shader_compiler/README.md), whose other variables it needs too:

```sh
cmake -S native/shader_msl -B msl-build -G Ninja -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_TOOLCHAIN_FILE=/path/to/repository/native/shader_compiler/toolchains/macos_arm64.cmake \
  -DLUSTRE_LIBCXX_HEADERS=/installed/llvm-mingw23/generic-w64-mingw32/include/c++/v1 -DLUSTRE_SPIRV_CROSS_ROOT=/verified/SPIRV-Cross
cmake --build msl-build
```

The builds under `prebuilt/` are pinned in `setup/data/shader_converter.json` and installed by `setup/stages/shader_convert.py`; the Linux
and Windows ones are stripped with `llvm-strip --strip-unneeded`. A build that writes other Metal text for the same program needs a change in
`MetalPrograms.cs` (its comment will do), so that prepared files made with the old one are renewed.

## iPhones

[native/phones](../phones/README.md) builds the same sources as a static library that is linked into the app. No Android version: Android draws with Vulkan.
