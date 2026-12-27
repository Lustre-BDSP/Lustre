# Third-party software

## Included in this repository

| What | Where | Licence |
|---|---|---|
| HybridCLR's Unity package (Code Philosophy) as ported to Unity 7 by mmm1h, with Lustre's changes (its `LUSTRE.md`) - for the phone builds | `Packages/com.code-philosophy.hybridclr/` | MIT License (`Packages/com.code-philosophy.hybridclr/LICENSE`), Copyright (c) 2025 Code Philosophy Technology Ltd. Sources: github.com/focus-creative-games/hybridclr_unity, github.com/mmm1h/hybridclr_unity (branch codex/unity7-support). It bundles UnityHook (MIT, Copyright (c) 2018 Misaka Mikoto, `Editor/3rds/UnityHook/LICENSE`) and dnlib (MIT, Copyright (c) 0xd4d, github.com/0xd4d/dnlib, `Plugins/dnlib.dll`), and the .NET Standard 2.0 and 2.1 reference assemblies of Mono (`Data~/NetStandard/netstandard2.0.dll`, `netstandard2.1.dll`; their file notice: "(c) Various Mono authors") |
| Luminescent Platinum 2.2F's code (The Luminescent Team), ported to C# - only active when a dump carries the Luminescent layer | `Assets/Scripts/_Ours/Lumi/` and the hooks guarded by `Lumi.LumiMode.On` | MIT License (`docs/licenses/Luminescent-MIT.txt`). Copyright (c) 2020 The Luminescent Team. Source: github.com/SaltContainer/Luminescent commit a8b0bf44 (2025-01-06; a fork of github.com/z80rotom/Luminescent), matched to the 2.2F release binary. First ported from uDPRE's Luminescent pack 1.3.13 (u2-bot, github.com/u2-bot/uDPRE, MIT) |
| Features of Luminescent Platinum's ExLaunch code, ported or written after it: the no-escape rule, item evolutions that cannot be cancelled, the end of Illusion | the files that name `Luminescent_ExLaunch` in `tools/editlayer/` and `Assets/Scripts/_Ours/PcPlatform/PcGameOptions.cs` | BSD 3-Clause License, Copyright (c) 2021, Martmists and the Sigma Platinum Development Team (`docs/licenses/Luminescent-ExLaunch-LICENSE.txt`, shipped in `licenses/`). Source: github.com/TeamLumi/Luminescent_ExLaunch |
| uDPRE's converter (u2-bot) - its texture rules unchanged, its bundle conversion adapted | `converter/udpr_convert/textures.py`, `converter/udpr_convert/bundle.py`, and as C# `Assets/Scripts/_Ours/Player/Converter/BundleConverter.cs` and `Textures.cs` | MIT License, Copyright (c) 2026 u2-bot (`docs/licenses/uDPRE-LICENSE.txt`). Source: github.com/u2-bot/uDPRE commit debfeb60 (converter/udpre/textures.py, bundle.py, unityfiles.py) |
| LumiOS-Platinum's repair of mod bundles with wrong block lengths (seedds), ported to C# | `DecodeUntil` in `Assets/Scripts/_Ours/Player/Converter/Lz4.cs`, its use in `UnityFs.cs` | MIT License, Copyright (c) 2026 seedds (`docs/licenses/LumiOS-Platinum-LICENSE.txt`, shipped in `licenses/`) |
| Published numbers of the Academy Color Encoding System (ACES), Academy of Motion Picture Arts and Sciences: the ACEScg colour space, two saturations and the exponent for dim surroundings; no ACES code | `setup/runtime_shader_sources/convert/ParticleTarget.cs` (`Filmic`) | numbers only, credited |
| UnityPy's reading of object data through a type tree (K0lb3), ported to C# | `Assets/Scripts/_Ours/Player/Converter/TypeValue.cs` | MIT License, Copyright (c) 2019-2021 K0lb3 (`docs/licenses/UnityPy-LICENSE.txt`, shipped in `licenses/`). Source: github.com/K0lb3/UnityPy |
| uDPRE's player features (u2-bot, version 0.5.15 and earlier), backported with Lustre's changes: the Nuzlocke mode, roaming wild Pokémon, the in-game keyboard, control bindings, game speed, background audio, controllers through SDL, the UI camera scale, the raised species limit, and the game-method hooks that go with them | the files that say "Backported from uDPRE" in `Assets/Scripts/_Ours/` (`Nuzlocke/`, `PcPlatform/`, `Player/PcPlatform/`, `Species/`, `Lumi/`) and the hooks that name uDPRE in `tools/editlayer/` | MIT License, Copyright (c) 2026 u2-bot (`docs/licenses/uDPRE-LICENSE.txt`, shipped in `licenses/`). Source: github.com/u2-bot/uDPRE |
| Netcode for GameObjects 3.2.1 (Unity Technologies), modified: bounded receive paths, see its `LUSTRE-PATCH.md` | `Packages/com.unity.netcode.gameobjects/` | Unity Companion License (`Packages/com.unity.netcode.gameobjects/LICENSE.md`), copyright © 2024 Unity Technologies |
| crunch, Unity Technologies' fork (commit 8708900e) - the decoder header + our small `crn_levels` program and its static build; its decoding half ported to C# for the phone build | `setup/bin/crunch_src/`, `setup/bin/crn_levels.exe`, `Assets/Scripts/_Ours/Player/Converter/Crunch.cs` | zlib licence (see the end of `crn_decomp.h`). Copyright (c) 2010-2016 Richard Geldreich, Jr. and Binomial LLC |
| uDPR fork changes: the cheats menu (MatheusAugustoGarcia, commit 8def419990), the sign-interaction softlock fix (ElChusky, b4839ac03a) | `Assets/Scripts/_Ours/Cheats/` and the files that note them | MIT License, Copyright (c) 2026 pkdec (uDPR's licence) |
| AMD FidelityFX SDK API headers | `native/lustre_fsr4/third_party/ffx/` | MIT License, Copyright (c) Advanced Micro Devices, Inc. - github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK |
| AMD FSR SDK (FidelityFX SDK) 2.4.0 Vulkan runtime: `amd_fidelityfx_loader_vk.dll` (1.0.2.4555), `amd_fidelityfx_upscaler_vk.dll` (4.1.2.4555: FSR Upscaling 4.1.2, 3.1.6, 2.3.4) from `Kits/FidelityFX/signedbin`, unmodified - copied into `fsr4/` beside every desktop player | `native/lustre_fsr4/redist/` | MIT License, Copyright (C) 2026 Advanced Micro Devices, Inc. (`native/lustre_fsr4/redist/LICENSE`, shipped as `fsr4/LICENSE.txt`) - github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK |
| SDL 3.4.22 (`SDL3.dll` from the official `SDL3-3.4.22-win32-x64.zip`, unmodified) - reads the controllers; part of every Windows player (Linux players use the system's SDL) | `Assets/Plugins/Windows/x86_64/`, pinned in `setup/data/sdl3.json` | zlib licence, Copyright (C) 1997-2026 Sam Lantinga (`docs/licenses/SDL3-LICENSE.txt`, shipped in `licenses/`) - github.com/libsdl-org/SDL |
| ffx-vk-linux (`libffx_vk_linux.so`, commit d9926ef, Release build) - loads AMD's Vulkan DLLs natively on Linux; copied into `fsr4/` beside the Linux player | `native/lustre_fsr4/redist/` | MIT License, Copyright (c) 2026 DuIslingr (`native/lustre_fsr4/redist/LICENSE`) - github.com/DuIslingr/ffx-vk-linux |

| Intel's licence for its XeSS runtime (Intel Simplified Software License, Version October 2022), from github.com/intel/xess - the notice Windows releases must carry: Unity's Windows players include Intel's XeSS runtime (`libxess.dll`, `libxess_dx11.dll`) and Unity's `XeSSUnityPlugin.dll` | `docs/licenses/Intel-XeSS-LICENSE.txt` | Intel Simplified Software License: redistribution in binary form, unmodified, with the copyright notice and these terms reproduced; no reverse engineering, decompilation or disassembly |

## NVIDIA DLSS

- **Windows**: Unity's own DLSS (`com.unity.modules.nvidia`). Unity's Windows player includes NVIDIA's DLSS runtime
  (`nvngx_dlss.dll`), so the Windows release zips carry it as part of the Unity player, under Unity's terms for its engine and
  NVIDIA's for the runtime. No file of NVIDIA's is in this repository, and Lustre's own code calls none of it on Windows.
- **Linux**: Lustre's DLSS module. Its source is Lustre's own (`native/lustre_dlss`, MIT). Building it needs **NVIDIA's DLSS SDK**
  ([github.com/NVIDIA/DLSS](https://github.com/NVIDIA/DLSS), tested with v310.9.16), under the **NVIDIA RTX SDKs License**. That
  licence lets NVIDIA's SDK ship only as object code inside an application, under terms at least as protective as NVIDIA's, never
  under an open-source licence; and it never allows the SDK's `dev/` libraries to ship. So nothing of NVIDIA's is in this
  repository, and the built module (`liblustre_dlss.so`, which links the SDK's `libnvsdk_ngx.a`) is never committed or put into
  `Assets/`. `native/lustre_dlss/build.sh` builds it into a `dlss/` folder, together with NVIDIA's release library
  (`libnvidia-ngx-dlss.so.<version>`) and NVIDIA's licence. Putting that folder beside `Lustre.x86_64` turns DLSS on for NVIDIA RTX GPUs.
  Whether a Lustre release may carry that folder is decided under NVIDIA's licence, not under this repository's MIT licence.

## Supplied by each builder (not in this repository)
- **DOTween Pro** and the DOTween it comes with (Demigiant, Asset Store) - your own purchase: installed into the ignored
  `Assets/Plugins/Demigiant` (sources into `Assets/DOTweenProSources`) and compiled into the players you build, as the Asset
  Store EULA allows for embedded distribution. Neither the free DOTween nor Pro is redistributed here.

## Shader converter

The player converts the game's shaders at first start ([how it works](docs/cleanroom/SHADER_CONVERTER.md)). It uses:
- Ryujinx's shader translator (MIT), a pinned subset built by [tools/shader_xlate](tools/shader_xlate/README.md), with its
  notices in [tools/shader_xlate/THIRD_PARTY.md](tools/shader_xlate/THIRD_PARTY.md);
- the [native GLSL compiler wrapper](native/shader_compiler/README.md), built against shaderc (Google), glslang, SPIRV-Tools
  and SPIRV-Headers (Khronos Group and their contributors), and [SPIRV-Cross](native/shader_msl/README.md) (Khronos Group, Arm Limited and
  its contributors, Apache License 2.0) for Macs and iPhones; the Windows build uses LLVM-MinGW; the Mac build's
  `native/shader_compiler/toolchains/macos_include/libcxx/__config_site` is LLVM's (Apache License 2.0 with LLVM Exceptions). The sources are pinned in
  [SOURCE_PIN.json](native/shader_compiler/SOURCE_PIN.json), and the complete licence notices are in
  [notices](native/shader_compiler/notices) (shipped in `licenses/`);
- SMOL-V (MIT, Aras Pranckevičius), in [setup/runtime_shader_sources/codec](setup/runtime_shader_sources/codec/SMOLV-LICENSE.txt).

The installed converter carries all of these notices under `Assets/Plugins/LustreShaderConvert/Notices`.

## Downloaded by the setup (not redistributed here)

| What | Licence |
|---|---|
| uDPR by pkdec at the commit `setup/data/lustre_base.json` pins (github.com/Manurocker95/uDPR): the recovered shaders, for phone builds only - the setup's `base` stage (a desktop setup does not run it), with Lustre's edits applied (`setup/data/lustre_edits/`) | uDPR's MIT License for pkdec's work; the game-derived parts are covered by your own copy of the game |
| Python 3.13.12 (python.org's NuGet package) | Python Software Foundation License |
| UnityPy, numpy, Pillow, texture2ddecoder and their dependencies (`setup/requirements.lock`, from PyPI) | each package's own licence (MIT / BSD / HPND / ...) |
| AssetRipper 1.3.14 (free edition, GitHub release) | GPL-3.0 |
| The code generator, built from source by setup stage `generator` and compiled into built players (`Assets/Plugins/Cpp2IL`, not in the repository): our fork of Cpp2IL (github.com/Lustre-BDSP/Cpp2IL-Lustre, at the commit `setup/data/generator.json` pins; based on y52en's Cpp2IL-Vibe-Coding and Sam Byass's Cpp2IL, incl. LibCpp2IL, StableNameDotNet, WasmDisassembler) and the NuGet packages it uses: AsmResolver 6.0.1, AssetRipper.CIL / AssetRipper.Primitives, Disarm, Iced, AssetRipper.Gee.External.Capstone | Cpp2IL and the fork: MIT; the packages: each one's own licence (AsmResolver, AssetRipper.*, Disarm, Iced, Gee.External.Capstone: MIT; their notices: `docs/licenses/Generator-libraries-LICENSE.txt`, shipped in `licenses/`) |
| The edit layer's ported game-method edits (setup stage `editlayer`, `tools/editlayer`): committed in `tools/editlayer/ported` (made once from uDPR's published source and reviewed; the setup fetches nothing) - uDPR's own PC changes to game methods (its `#if !SWITCH` paths, the bodies it gave the Switch SDK's natives) carried as hooks into the patch assembly a built player holds; `tools/editlayer/switch_facade.tsv` mirrors uDPR's PC bodies | uDPR's MIT License (pkdec) |
| The edit layer's developer command (`--build-editlayer`: `tools/editlayer/devtools`, compiled by the player at the command's start) uses AsmResolver 6.0.1 (the generator's copy) and the developer's own .NET SDK's Roslyn (Microsoft.CodeAnalysis; not in players) | MIT |

## Installed by you

| What | Licence |
|---|---|
| Unity 7000.0.0b2 and its packages (Universal Render Pipeline, Unity Transport, Collections, Burst) and modules - among them NVIDIA DLSS (`com.unity.modules.nvidia`) and Intel XeSS (`com.unity.modules.intelxess`), whose runtimes Unity puts in its Windows players | Unity's terms / the Unity Companion License; the runtimes Unity includes: NVIDIA's and Intel's terms (Intel's: `docs/licenses/Intel-XeSS-LICENSE.txt`) |
| Audiokinetic Wwise 2019.2.5 + its Unity Integration (not included here; the setup copies it from your own Launcher install - the integration's `.meta` files, i.e. the Unity GUIDs the game's assets reference, are written by the setup's `wwise` stage; this repository keeps only this project's Wwise settings and the `.meta` files of the Linux integration it added). Built players contain the integration's compiled runtime (`AkWwise.dll`) and the sound engine library, never as a separate download | Audiokinetic's end-user licence. A Wwise project without a licence key runs on the Free Trial: it may publish **non-commercial** titles and is limited to 200 media assets in the project's SoundBanks ([Audiokinetic Launcher docs](https://www.audiokinetic.com/en/public-library/launcher_2026.2.0.6755/?source=InstallGuide&id=projects), Audiokinetic's licensing FAQ). Lustre builds no SoundBanks: the setup only moves the game's own banks, unaltered, from the player's dump, and releases ship none - so Lustre's count is zero and the Free Trial covers it. Registering the project for Audiokinetic's free Non-Commercial licence (no asset limit) is optional. Lustre must stay free with no monetisation: commercialising it would need a Wwise Commercial licence |

## Used while making this project (not included)

| What | Licence |
|---|---|
| Il2CppDumper | MIT |
| Ghidra | Apache-2.0 |

The game's own assets are never in this repository: the setup exports them from your dump. Nor is any code restored from the
game: the player generates it from your own dump. Everything this project used or studied is credited at the end of `README.md`. This project's own work is under the
MIT License (`LICENSE`).

## AppImage runtime (setup/appimage/runtime-x86_64)

The start program at the front of Lustre's AppImage, unchanged: https://github.com/AppImage/type2-runtime, commit fedfad5 (MIT, Copyright (c)
the AppImage contributors). It contains squashfuse (BSD-2-Clause), libfuse (LGPL-2.1), zstd (BSD-3-Clause), zlib (Zlib) and musl (MIT); that
repository has the build script and names their sources.

## SharpCompress 1.0.0 (Assets/Plugins/SharpCompress)

Reading mod archives other than .zip (.7z, .rar, .tar, .gz, .bz2, .xz, .zst) in the player's mod import
(`PcConvert.ModSource`). MIT licence (`docs/licenses/SharpCompress-LICENSE.txt`), Copyright (c) 2014 Adam Hathcock - https://github.com/adamhathcock/sharpcompress
(nuget.org package SharpCompress 1.0.0, netstandard2.0 build). With it, from the same nuget.org packages (MIT, Microsoft,
https://github.com/dotnet/runtime): System.Text.Encoding.CodePages 10.0.0 (netstandard2.0) and Microsoft.Bcl.AsyncInterfaces
10.0.0 (netstandard2.1 facade); their licence text: `docs/licenses/Microsoft-NET-LICENSE.txt` (shipped in `licenses/`). System.Memory / System.Buffers come with Unity's .NET profile.

## Letters of the logo (tools/icon, docs/images)

The name in the wide logo is drawn with outlines of Adwaita Sans, which is based on Inter: Copyright (c) 2016 The Inter Project Authors,
SIL Open Font License 1.1 - https://github.com/rsms/inter. No font file is included. The icon and the logo are this project's own.

## Vorbis codebooks

The National Dex importer decodes the games' Wwise Vorbis sounds with its own decoder (`WwiseVorbis.cs`). Such a sound names its codebooks by
number instead of carrying them. The table of them, `WwiseCodebooks.cs`, has two sources:

- **The codebooks** are those of the Vorbis encoder [libvorbis](https://xiph.org/vorbis/) 1.3.7, Copyright © 2002-2020 Xiph.org Foundation,
  BSD-3-Clause. `tools/vorbis_books/make_books.py` asks an installed libvorbis for the headers it writes at its usual rates, channels, qualities
  and bitrates and takes all 598 codebooks from there. Anyone with libvorbis gets the same table: 73,009 bytes, SHA-256
  `8a88b90ce361256778adf321d8f9d863ae6e11752714ef491726a5b9afd87df8`.
- **The numbering**, which number means which codebook, is as [ww2ogg](https://github.com/hcs64/ww2ogg) by Adam Gashlin (BSD-3-Clause) describes
  it. `tools/vorbis_books/numbers.txt` holds it as a short checksum for each number. None of ww2ogg's code or files is included.
- **Giving out the codewords** (`WwiseVorbis.cs`, the `Codebook` constructor) follows libvorbis' way of doing it.

libvorbis' licence:

```
Copyright (c) 2002-2020 Xiph.org Foundation

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions
are met:

- Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.

- Redistributions in binary form must reproduce the above copyright
notice, this list of conditions and the following disclaimer in the
documentation and/or other materials provided with the distribution.

- Neither the name of the Xiph.org Foundation nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
``AS IS'' AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL THE FOUNDATION
OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Desktop Kraken helper

The optional National Dex importer runs [zao/ooz](https://github.com/zao/ooz/tree/ff5aeb9e45e362e8d6bb1199aa82406285dd2a18)'s
Kraken decoder as a separate program that unpacks block after block over its standard input and output. Copyright © 2016 Powzix,
GPL-3.0-or-later. It uses [SIMDe](https://github.com/simd-everywhere/simde/tree/dd0b662fd8cf4b1617dbbb4d08aa053e512b08e4) under the
MIT licence. ooz's three decoder files are compiled as published; the program's front end, `lustre_ooz.cpp`, is Lustre's, under
GPL-3.0-or-later too.

Desktop packages with this helper include both original source archives, the front end, the build script and both licences in
`Resources/ooz/`. To rebuild, run `python build.py . GPL-3.0.txt ../ooz-rebuilt` from that directory with Python 3.12
or newer and CMake; add `--windows` for `ooz.exe` (on Windows with Visual Studio's x64 C++ tools, elsewhere with
[LLVM-MinGW](https://github.com/mstorsjo/llvm-mingw), `CXX_WIN` naming its `x86_64-w64-mingw32-clang++`), or `--macos` for the
Mac's (Apple silicon; on a Mac with its own compiler, elsewhere with clang and lld). `TOOLCHAIN.txt` or
`TOOLCHAIN-windows.txt` names the compiler of the program beside it.

The Windows packages' `ooz.exe` is the LLVM-MinGW build. It contains parts of LLVM's compiler runtime (Apache-2.0 with LLVM exceptions)
and of the MinGW-w64 runtime; their licences are in `Resources/ooz/llvm-mingw-notices/`.

In the Mac app the helper is `Contents/Helpers/ooz`, and everything named above lies in `Contents/Resources/ooz/`; `TOOLCHAIN-macos.txt` says how it was built.

