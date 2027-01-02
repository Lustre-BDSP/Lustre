# FSR 4 runtime files (shipped with the player)

The files the FSR 4 plugin (`liblustre_fsr4.so` / `lustre_fsr4.dll`, `../README.md`) loads from `fsr4/` beside the executable. Every desktop player build copies them
there (`Assets/Editor/LustreFsr4Redist/Fsr4Redist.cs`, a post-build callback), so the FSR 4 upscaler (`upscaler=fsr4`, also
FSR 3.1 / 2.3 as `fsr3` / `fsr2`) works without the player fetching anything:

| File | Linux player | Windows player |
|---|---|---|
| `amd_fidelityfx_loader_vk.dll` | yes | yes |
| `amd_fidelityfx_upscaler_vk.dll` | yes | yes |
| `libffx_vk_linux.so` | yes | - |
| `LICENSE` (as `LICENSE.txt`) | yes | yes |

The build checks each file against `SHA256SUMS` first and fails on a mismatch. On Windows `lustre_fsr4.dll` loads the DLLs
natively (no bridge; they need the Microsoft Visual C++ 2015-2022 runtime, x64).

## Versions

- `amd_fidelityfx_loader_vk.dll` - AMD FSR SDK (FidelityFX SDK) **2.4.0**, `Kits/FidelityFX/signedbin`, unmodified (AMD's
  Authenticode signature intact). File version 1.0.2.4555, product "AMD FidelityFX" 1.0.2.0.
- `amd_fidelityfx_upscaler_vk.dll` - the same SDK, unmodified. File version 4.1.2.4555, product "AMD FidelityFX Upscaler"
  4.1.2.0: FSR Upscaling 4.1.2 (and FSR 4 Lite), 3.1.6 and 2.3.4 for Vulkan.
- `libffx_vk_linux.so` - ffx-vk-linux (github.com/DuIslingr/ffx-vk-linux) branch `portable`, commit **a09f2fa**, built with
  `cmake -DCMAKE_BUILD_TYPE=Release -DCMAKE_C_FLAGS=-ffile-prefix-map=<src>=. -DCMAKE_CXX_FLAGS=-ffile-prefix-map=<src>=.` (the
  default `FFXVK_PORTABLE` build; the prefix map keeps the build machine's paths out of the library). It loads AMD's Windows DLLs natively on Linux (PE
  loader, Windows API stand-ins, Vulkan thunks).
  It runs on every x86-64 processor: `-march=x86-64` and a **libstdc++ built for plain x86-64**, here the headers and `libstdc++.a` of Unity's
  Linux sysroot (GCC 11.3: `-nostdinc++ -isystem <its c++ headers>`, `-L<folder with its libstdc++.a>`, and
  `-Wl,--defsym=stat64=__wrap_stat,--defsym=fstat64=__wrap_fstat,--defsym=lstat64=__wrap_lstat`, which keeps to glibc 2.31). A distribution
  made for newer processors, such as CachyOS, has a libstdc++ with AVX-512 inside: linked in, it ended Lustre 1 to 1.2.0 at the start on
  every processor without AVX-512, the Steam Deck's included. `tools/tests/test_processor_baseline.py` checks it.

AMD's driver DLL `amdvkffx64.dll` is not needed and is not here.

## Licence

`LICENSE`: both MIT notices. AMD's FidelityFX SDK licence (`docs/license.md` in the SDK) lists the `Kits/FidelityFX/signedbin`
DLLs among the files under the MIT licence (checked in SDK 2.3.0's copy, which lists the DX12 ones; ffx-vk-linux's README
records the same for 2.4.0's Vulkan DLLs). ffx-vk-linux is MIT (its `LICENSE`).

## Linux: what libffx_vk_linux.so needs from the system

**glibc 2.31 or newer** (Ubuntu 20.04, Debian 11, Fedora 32, SteamOS 3 and later) on x86-64. Its needed libraries are only
`libc.so.6`, `libm.so.6`, `libdl.so.2`, `libpthread.so.0`, `libgcc_s.so.1` and the dynamic linker (libstdc++ and SPIRV-Tools are
linked in; it exports only the FSR API and `ffxvk*`). Loaded when used, by soname:

- `libvulkan.so.1` (the player's own Vulkan).
- `libdrm.so.2` + `libdrm_amdgpu.so.1`, to tell AMD's DLL the GPU's family: without them it offers FSR 3, not FSR 4.
- `libcrypto.so.4`, `.so.3` or `.so.1.1` (OpenSSL 4, 3 or 1.1.1): only for the signature checks AMD's driver DLL makes, which is
  not shipped here, so the files here need no OpenSSL.

If the library can't load, the log says `[PcPlatform] fsr4: not available - ...` and the upscaler falls back along PcUpscaling's
order (STP). FSR 4 itself needs an AMD GPU AMD's DLL takes (RX 7000; Radeon 800M integrated GPUs get FSR 4 Lite) with a Vulkan
1.3 driver; other GPUs get FSR 3.1 from the same DLL.

## Updating

Replace the file, run `sha256sum amd_fidelityfx_loader_vk.dll amd_fidelityfx_upscaler_vk.dll libffx_vk_linux.so > SHA256SUMS`
here and update the versions above.
