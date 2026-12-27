# lustre_fsr4 - AMD FSR 4 for the Vulkan players (Linux and Windows)

A Unity native rendering plugin, the native half of `Assets/Scripts/_Ours/PcPlatform/PcFsr4.cs` (upscaler `udpr.fsr4`):
`liblustre_fsr4.so` (Linux) and `lustre_fsr4.dll` (Windows), one source (`lustre_fsr4.cpp`). Unity's own FSR 4 runs on
Windows with Direct3D 12 only; Lustre's players are Vulkan on both systems, and this runs AMD's FSR 4 (FSR Upscaling 4.1.2
from AMD's FSR SDK 2.4) through Vulkan. Its exported functions keep their `udpr_fsr4_*` / `udpr_hdr_*` names for binary
compatibility.
Native debugging options use `LUSTRE_FSR4_*` / `LUSTRE_HDR_*`; their existing `UDPR_*` spellings remain accepted as fallbacks.

## What the player needs

All of it ships with the player (AMD's SDK DLLs and ffx-vk-linux are MIT): the files are in `redist/` (versions,
licence, SHA-256 in its README) and every player build copies them into `fsr4/` beside the executable (`Lustre.x86_64` /
`Lustre.exe`; the folder `LUSTRE_FSR4_DIR` - or the old name `UDPR_FSR4_DIR` - names is looked at first):

- `amd_fidelityfx_loader_vk.dll`, `amd_fidelityfx_upscaler_vk.dll` - AMD's FSR SDK 2.4 (`Kits/FidelityFX/signedbin`). The
  upscaler DLL carries FSR 4 (4.1.2) itself, besides FSR 3.1.6 and 2.3.4.
- Linux only: `libffx_vk_linux.so` - ffx-vk-linux (MIT, github.com/DuIslingr/ffx-vk-linux), which loads AMD's Windows DLLs
  natively and answers their questions about the GPU (glibc 2.31 or newer, no OpenSSL needed for the SDK DLLs - details in
  `redist/README.md`).
- Windows only: the Microsoft Visual C++ 2015-2022 runtime (x64), which AMD's DLLs import (`MSVCP140.dll`, `VCRUNTIME140.dll`,
  `VCRUNTIME140_1.dll`); without it the log says so. `lustre_fsr4.dll` itself needs only Windows' own DLLs (KERNEL32 and the
  Universal CRT), and AMD's upscaler DLL Vulkan's `vulkan-1.dll` (the GPU driver's).

On Linux AMD's driver DLL `amdvkffx64.dll` is no longer needed. It is still used if present (the SDK then takes the same FSR 4.1.2 from
it). FSR 4 needs an AMD GPU the SDK DLL's checks take (RX 7000; RX 6000 in AMD's own version of the network; Radeon 800M
integrated GPUs get FSR 4 Lite) with a Vulkan 1.3 driver; other GPUs get FSR 3.1. Without them the game runs as before and the log says why
(`[PcPlatform] fsr4: not available - ...`); `upscaler=fsr4` then falls back along PcUpscaling's order (STP). On Windows AMD's
driver answers the SDK DLL's GPU checks itself.

## How it works

1. The plugin is loaded at start-up (BuildSettings.preloadedPlugins - `setup/lib/preload_plugins.py`, run by the player build:
   Unity's editor leaves the list empty for Linux players; Windows players get it the same way) and hooks Unity's Vulkan initialisation
   (`IUnityGraphicsVulkanV2::AddInterceptInitialization`). With the files present, the instance asks for Vulkan 1.3 (Unity
   asks 1.1) and the device is made with every feature the GPU has, as AMD's own probe enables them; Unity's per-extension
   feature blocks that the core 1.1-1.3 blocks cover are left out of the chain (the spec forbids both).
   Linux: where the driver has them, the device also gets what FSR 4's matrix shaders for RX 9000 use
   (`VK_KHR_cooperative_matrix`, `VK_EXT_shader_float8`, and `VK_EXT_cooperative_matrix_maintenance1` for its conversions), and with
   the conversions the plugin sets `FFXVK_COOPMAT_MAINTENANCE1=1`, so that ffx-vk-linux declares the shaders' conversions as that
   extension and not as NVIDIA's. A value already in the environment is kept. A driver that names these and then refuses the device
   gets one without them. Not tested on an RX 9000 card. Windows: unchanged, and whether AMD's driver there wants them is not known.
   (Vulkan headers from 1.4.359 on; built with older ones, the plugin leaves the conversions out.)
2. When the device exists, AMD's DLLs are loaded - on Windows `amd_fidelityfx_loader_vk.dll` itself (`LoadLibraryExW`, the
   DLLs it imports searched beside it first), on Linux through ffx-vk-linux (`ffxvkLoad`) - and a small context asks which FSR
   they offer (4.x only for a GPU the SDK DLL takes). Both export the same FSR API (`ffxCreateContext` ...).
3. Each frame `PcFsr4Upscaler` (URP's post-processing, the compositor's main camera) issues a plugin event: the plugin puts
   Unity's textures in the layouts the dispatch wants (`AccessTexture` records the barriers and Unity tracks the layouts),
   copies the depth when it has stencil (AMD's SDK views a depth image as a depth-only format: D32 + S8 into R32, D16 + S8
   into R16; a D24 depth is not upscaled, the colour is scaled in) and records AMD's dispatch into Unity's command buffer.
   One context per camera; old ones are destroyed once Unity's safe frame number passes them (never `vkDeviceWaitIdle`:
   Unity's threads use the queue). A context not dispatched for 30 frames (a switch to another upscaler or to Native, a
   camera turned off) is released at once - FSR's and DLSS's alike - from a pass that runs every frame (`PcFsr4.Housekeep`),
   not at URP's own 400-frame expiry. A frame whose upscale fails (no context, a failed
   dispatch or DLSS evaluate) gets the colour scaled into the output by a blit, not a stale texture.

## Speed and FSR 4 Lite

- ffx-vk-linux changes AMD's memory types, wave sizes and FSR 4's image tiling for RADV on its own (its README, "Performance
  on RADV"); the wave64 change needs `subgroupSizeControl`, which the device gets with every other Vulkan 1.3 feature.
- Linux: the plugin sets `radv_disable_dcc_stores=true` before Vulkan's instance is made (FSR 4's compressed storage writes cost
  about 0.3 ms a frame at 4K on RADV; the game's own rendering is unchanged). A value already in the environment is kept.
- `fsr4_model=lite` (settings.ini or `--set`): FSR 4 Lite, AMD's smaller network for its integrated GPUs, on any GPU FSR 4
  takes - faster, its own picture. Default `full`: the model AMD's DLLs pick for the GPU. AMD's SDK has no option for the model
  (all four FSR 4 providers of its DLL share one version id, so `ffxOverrideVersion` cannot pick one; the DLL takes the model from
  the GPU family it reads from gdi32's `D3DKMTQueryAdapterInfo`). Linux: ffx-vk-linux answers that question with an integrated
  GPU's family (`ffxvkFsr4Model`), and can switch while the game runs. Windows: the plugin puts the same answer in AMD's DLLs'
  import tables (theirs only - `lite::start`; also in the DLLs they load or look the call up in afterwards, such as the driver's
  FSR 4 DLL), and only when Lite is chosen. The DLLs settle on a model the first time they ask, when Unity's device is made and
  before any C# runs, so the plugin reads `fsr4_model` itself, by the game's own rules (`-pcset`, then `--set` in either spelling,
  else settings.ini of the Lustre folder: `--user-dir`, else the program's own, or the one above it when that is
  called program), and a change in the Options applies at the next start (logged).
- Not used: frame generation (not supported by ffx-vk-linux).

## FSR 3 and FSR 2

AMD's SDK upscaler DLL also carries FSR 3.1.6 and 2.3.4. `upscaler=fsr3` / `fsr2` (upscaler ids `udpr.fsr3`, `udpr.fsr2`) are
this plugin with AMD's provider of that version (`ffxOverrideVersion` at context creation): the same pass as FSR 4, with the
battle's stack jitter, motion vectors and reactive mask. The plugin is ready when AMD's files offer any version; FSR 4 is
offered only where the SDK DLL's GPU checks take the GPU.

## Debugging

Debugging (environment): `LUSTRE_FSR4_TIMING=1` logs the upscale's GPU time (timestamps around AMD's dispatch, every 120
dispatches); `FFXVK_DEBUG=1` makes ffx-vk-linux log each moved allocation, wave64 pipeline and linear image;
`LUSTRE_FSR4_TRACE=1` logs the inputs of the first frames; `LUSTRE_FSR4_DEBUG_VIEW=1` draws AMD's debug view into the picture;
`LUSTRE_FSR4_MV=<x>,<y>` scales motion vectors. `LUSTRE_FSR4_REACTIVE_SCALE` and `LUSTRE_FSR4_REACTIVE_SOFT` retain the native
reactive-mask diagnostic overrides. Each native option prefers its `LUSTRE_` value, including an explicit empty value, and
falls back to `UDPR_` when unset. Presence-based switches keep their existing semantics: unset them to disable them.
The separate C# switch `LUSTRE_FSR4_NO_JITTER=1` renders unjittered.

## HDR (Linux only)

`hdr_present.cpp` (HDR10 output below Unity's Linux player, C# side `PcHdrLinux`) is part of the Linux library only; the
Windows DLL leaves Unity's swapchain alone.

The native HDR diagnostics accept `LUSTRE_HDR_TRACE`, `LUSTRE_HDR_DUMP`, `LUSTRE_HDR_DUMP_FRAME` and `LUSTRE_HDR_NITS`, with
the corresponding `UDPR_` fallbacks and the same precedence. Existing exported entry points and saved settings are unchanged.

## Building

`./build.sh [linux|windows|all]` (default all) writes `Assets/Plugins/Linux/x86_64/liblustre_fsr4.so` (g++ or `CXX`) and
`Assets/Plugins/Windows/x86_64/lustre_fsr4.dll` (cross-compiled with MinGW-w64: `CXX_WIN`, else llvm-mingw's
`/opt/llvm-mingw/bin/x86_64-w64-mingw32-clang++`, else `x86_64-w64-mingw32-g++` with mingw-w64-headers/-crt/-winpthreads;
linked statically, so it needs no MinGW runtime DLLs), both committed. Both need the Vulkan headers (vulkan-headers;
`VULKAN_INCLUDE` for another folder). Unity's plugin API headers come from the editor install (`Editor/Data/PluginAPI`, Unity
Companion License - not copied here): found from setup's config, or `UNITY_PLUGIN_API=<folder>`. `third_party/ffx`: AMD's FSR
API headers (MIT).

Check after a Windows build: `x86_64-w64-mingw32-objdump -p lustre_fsr4.dll` lists KERNEL32 and `api-ms-win-crt-*` imports only,
and the exports `UnityPluginLoad`, `UnityPluginUnload`, `udpr_fsr4_*`.
