# Lustre's DLSS module (Linux)

NVIDIA's DLSS Super Resolution for the Linux player: DLAA at render scale 1, and DLSS as an upscaler below it. Unity's own DLSS
runs only on Windows, so Lustre needs this module on Linux.

- `lustre_dlss.h` is the interface between `liblustre_fsr4.so` and this module. It is Lustre's own code and contains no NVIDIA code.
- `lustre_dlss.cpp` is the module: NGX's Vulkan API, one DLSS feature per upscaler context.
- `build.sh`: `DLSS_SDK=<NVIDIA's DLSS SDK> ./build.sh [out]` builds `liblustre_dlss.so` into `Builds/dlss/` (ignored by git), and
  copies NVIDIA's `libnvidia-ngx-dlss.so.<version>` and `LICENSE.txt` beside it.

The SDK is [github.com/NVIDIA/DLSS](https://github.com/NVIDIA/DLSS) (tested: v310.9.16). Only `include/`,
`lib/Linux_x86_64/libnvsdk_ngx.a` and `lib/Linux_x86_64/rel/` are needed.

**Nothing built here is committed.** The module links NVIDIA's `libnvsdk_ngx.a`, and the NVIDIA RTX SDKs License allows NVIDIA's
code to ship only inside an application's object code, under NVIDIA's terms, never under this repository's MIT licence (see
`THIRD_PARTY.md`).

## How it runs

1. `liblustre_fsr4.so` (`native/lustre_fsr4`) looks for `dlss/liblustre_dlss.so` beside `Lustre.x86_64`, or in `LUSTRE_DLSS_DIR`.
2. It adds the Vulkan instance extensions NGX names.
3. On an NVIDIA GPU that NGX accepts, it also adds NGX's device extensions.
4. Once Unity's device exists it starts NGX, with its logs in `~/.cache/lustre/ngx`.
5. It hands the module every frame of PcFsr4's `udpr.dlss` upscaler: the same pass and inputs as FSR, with provider 100.
6. When any step fails, DLSS is simply not offered and the reason is logged:
   - `[lustre_fsr4] DLSS needs an NVIDIA RTX GPU - this is ...`;
   - `[PcPlatform] dlss: not available - ...`.

   The Options rows list only the upscalers that run.
