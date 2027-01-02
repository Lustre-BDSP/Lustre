# Developing Lustre

This document is for building Lustre from source and working on it. Players: see the [README](../README.md).

## How it fits together

Lustre is a Unity project that rebuilds Pokémon Brilliant Diamond / Shining Pearl from the developer's own dump and builds a
standalone player from it. Desktop (Windows and Linux, CoreCLR, Vulkan, URP) is what ships; Android is experimental.

- **This repository** holds only Lustre's own code, tools and settings - no game assets and none of the game's restored source.
  Parts of it were written after studying how the original programs work.
- **The game's assets** (models, textures, sound, text) are exported from your dump by the setup.
- **The game's code** is never in the project. The setup builds the product player (stage `gamecode`), whose first start runs
  Lustre's [Cpp2IL fork](https://github.com/Lustre-BDSP/Cpp2IL-Lustre) on your dump and applies Lustre's changes through the
  edit layer; the Editor then opens the project on that generated game DLL (stage `editor_mode`). A desktop setup downloads
  nothing from [uDPR](https://github.com/Manurocker95/uDPR) and the project holds no game source.
- **Phone builds only:** the setup's stage **`base`** (`setup/stages/lustre_base.py`, setup config `phones: true` or
  `setup.py --phones`) still brings in uDPR's recovered shaders, which the phones' shader pack is built from:
  1. downloads uDPR at the commit `setup/data/lustre_base.json` pins;
  2. checks every file it takes against its SHA-256;
  3. applies Lustre's changes to the 11 shader files Lustre changed (`setup/data/lustre_edits/`: line ranges and Lustre's own
     lines - no line of the original), and checks each result against its SHA-256.

**The runtime route is merged into main:** first start runs Lustre's [Cpp2IL fork](https://github.com/Lustre-BDSP/Cpp2IL-Lustre)
on the user's dump and applies Lustre's hooks and clean-room implementations through the edit layer. Generation, conversion,
grafting and restart all happen inside the player. Desktop players use CoreCLR; HybridCLR is the experimental phone route.
The accepted generated-code profiles cover Brilliant Diamond 1.3.0 and Shining Pearl 1.3.0. The shaders are converted from your
own dump at first start ([how](cleanroom/SHADER_CONVERTER.md)).

**Remaining work:** the phone builds' shader pack still reads uDPR's recovered shaders (stage `base`) until the phones run the
converter. See [player packaging](PLAYER_PACKAGING.md).

## Requirements

1. **Unity 7000.0.0b2** (Unity Hub; a free Personal licence is enough) with the Windows, Linux or Android build module for the
   player you want. The setup refuses an editor that is not the project's version (`ProjectSettings/ProjectVersion.txt`).
2. **Audiokinetic Wwise 2019.2.5** through the Audiokinetic Launcher (free account) - the setup copies its Unity integration in
   from your install. Include the integration for the Editor's platform and your selected player target. The integration is
   never committed. Built players carry its runtime under Audiokinetic's Free Trial
   (non-commercial titles, at most 200 media assets in the project's SoundBanks). Lustre builds no SoundBanks - the game's banks
   come unaltered from the player's dump - so the limit is never reached; registering for the free Non-Commercial licence is
   optional. Keep Lustre free with no monetisation (commercialising it would need a Wwise Commercial licence) and never offer the
   Wwise libraries as separate downloads ([THIRD_PARTY.md](../THIRD_PARTY.md)).
3. **DOTween Pro** (Demigiant, Unity Asset Store) - your own purchased local `.unitypackage`, never downloaded or committed (see
   [THIRD_PARTY.md](../THIRD_PARTY.md)). Without it: the free DOTween 1.3.055, for development
   ([below](#dotween-pro-or-the-free-one)).
4. **Python 3.12 or newer on Linux**, with `venv` and `ensurepip` support (the setup downloads its own pinned Python on Windows).
5. **Your dump** of Brilliant Diamond (or Shining Pearl) v1.3.0: a folder holding `exefs/` and `romfs/`, dumped from your own
   Switch with your own tools (how to dump it is not covered here).
6. About 60 GB of free disk space and 24 GB of RAM - the asset export and Unity's first import are heavy. The preflight stage
   refuses too little disk and warns about too little RAM (`setup/setup.py --plan` shows what a run would do).

Desktop CoreCLR players require the target's CoreCLR player module, without IL2CPP or a C++ compiler. The optional Linux
HybridCLR test player (`BDSP_PLAYER_HYBRID=1`) requires the Linux IL2CPP module and a C++ compiler.
Linux asset setup separately needs a local `g++`, `clang++` or `c++` to build the small included Crunch texture decoder.
Preflight checks for it before export; D7 builds it into `SetupWork/bin` when needed and reuses it while its sources match.
Windows uses the included decoder executable. This helper does not require Unity's IL2CPP build module.

## Setup

1. `git clone` this repository (or download it as a ZIP).
2. Windows: run **`setup.cmd`**. Linux: run **`./setup.sh`** as described below (stage options: `./setup.sh --help`).

The setup builds the code generator, fetches its own tools (each checked against a pinned checksum), asks for the one Wwise
Launcher step, and runs unattended from there: it exports the game's assets from your dump (AssetRipper), matches them to this
project, rebuilds the sprite atlases, restores the shipped textures, builds the product player and opens the project on the
game DLL it generates, and checks the result. `setup.py --list` names the stages. It takes hours and resumes where it stopped
if anything interrupts it. Logs: `SetupWork/logs/`.

A desktop setup makes no request to uDPR. Only a phone setup (`setup.py --phones`) downloads uDPR's recovered shaders; offline,
or with a local clone of uDPR: `python setup/stages/lustre_base.py --git <uDPR clone>` (or `--tar <uDPR tarball>`).

### DOTween: Pro or the free one

The game's menus and scenes use components of DOTween Pro. Setup knows two ways to build:

- **DOTween Pro**, your own purchase. The released Lustre is built this way. Setup takes the `.unitypackage` from the Asset Store's
  cache, or from `setup.py --dotween-pro "/path/to/DOTween Pro.unitypackage"`; it never downloads it.
- **The free DOTween**, for development without DOTween Pro. The game's components become components of Lustre's own
  ([how](cleanroom/DOTWEEN_REMOVAL.md)). Get `DOTween_1_3_055.zip` from [its maker](https://dotween.demigiant.com/download.php) and
  leave it in Downloads or name it with `setup.py --dotween <archive.zip>`. `setup.py --download-dotween` fetches it for you; without
  that option setup downloads nothing.

Setup decides before its first stage: an option on the command line, otherwise Pro when it finds your purchase and the free one
when it does not. It prints the answer and keeps it in its configuration (`dotween_route`). What is made one way does not fit the
other, so a checkout stays what it is: for the other way, make a new clone.

**No release can be made with the free DOTween.** Game data prepared by such a player does not fit a released Lustre, and the other
way round; each refuses the other's. `release.py` and the phone builds of `product.py` therefore stop; with `--free-dotween` they make
a test package, marked NOT FOR RELEASE. For everything else the free way is a full setup: the Unity project, a player, the edit
layer.

The `dotween_pro` stage runs after `merge` and before `startup`. It validates the complete archive before changing the project,
keeps component GUIDs stable, and omits the temporary UpgradeManager helper that loops in Unity 7. Pro sources compile from
`Assets/DOTweenProSources`; runtime DLLs live under `Assets/Plugins/Demigiant`. Changed/retired files are retained in
`_dotween_aside/<run>`; local assembly definitions and ownership files remain in place. Re-running the stage is safe.

The stage also redirects two DOTween Editor methods to Unity 7's API, using Lustre's helper, your Editor's .NET SDK and the
generator stage's AsmResolver libraries (see [tools/editor_compat](../tools/editor_compat/README.md)). A missing SDK or an
unexpected vendor signature stops before anything is installed. None of this output may be committed.

The `dotween_standard` stage runs in its place, before `normalise`. It checks the ZIP and installs its library, modules and readme
unchanged.

### Linux Python environment

`setup.sh` runs from any working directory. It uses Python 3.12+ (`python3`, or the executable named by `LUSTRE_PYTHON`) to create
`SetupWork/venv`; `--work <folder>` puts the environment in that work folder instead. A saved work folder in the setup config
is also respected. It checks every version in `setup/requirements.lock` and loads the direct Python dependencies before starting
the existing setup stages. It does not install system packages or contact a package index.

Supply a local directory containing wheels for every locked package and the selected Python version and Linux architecture:

```sh
./setup.sh --wheelhouse /path/to/wheels --dump "/path/to/your dump" \
  --unity "/path/to/7000.0.0b2/Editor/Unity" \
  --assetripper /path/to/AssetRipper.GUI.Free --wwise "/path/to/Wwise integration project"
```

The wheel installation uses pip's `--no-index` and accepts only wheels. Later runs reuse the environment and check the lock again;
locked packages are installed only with `--wheelhouse`. `--python-env /path/to/existing/venv` reuses an existing isolated environment
after the same lock check, without changing where setup writes its outputs. `./setup.sh --check-deps` checks the selected environment
without creating or installing anything. `--help`, `--list`, and `--plan` work before the environment is prepared; they skip dependency
preparation (the setup's `--plan` still saves its configuration and temporary-folder setting). The remaining stage
arguments and the setup exit status pass through unchanged. The setup stages can still download their pinned source inputs;
this launcher only prepares Python. Unity, AssetRipper, and the purchased integrations must already be available locally.

### Setup from the editor

For a fresh checkout, open the setup window in a tiny separate project:

```sh
python setup/editor.py --unity "/path/to/7000.0.0b2/Editor/Unity"
```

This uses your existing Python and Editor, copies only Lustre's setup window and requests no packages: the main project cannot
show it before the project has been set up. `--prepare-only` creates the small project without opening Unity; `--work` selects its
cache (default: the configured work folder or `SetupWork`). The window edits the main checkout's configuration. In a prepared
project, reopen it with **Lustre > Setup...**.

Select the local dump, Wwise integration, AssetRipper executable, DOTween Pro package (or the free DOTween's ZIP), Unity editor and work folder. **Save local
settings** keeps other options in the configuration. Linux also accepts an existing Python environment or local wheels; Windows
uses a local Python with the locked dependencies installed.

In the window opened by `setup/editor.py`, **Save, close this setup Editor and run setup** hands over to the launcher, which runs
setup after the Editor exits; keep that terminal open (`editor.log`, `setup.log` and `result.json` are in its folder under the
cache). **Copy command** gives the command instead; close the editor before running it, since setup opens Unity itself.

## Running and building

`python tools/check.py` runs the setup and maintenance unit tests from any directory. It needs no Unity editor or game dump and
exits 1 if a group fails (`--group setup` or `--group maintenance` runs one). [setup/tests/README.md](../setup/tests/README.md)
describes the engine checks.

- **Editor:** open the project in Unity 7000.0.0b2, open `Assets/Scenes/level0.unity` and press Play.
- **Player:** `setup.py --build` (`setup.cmd -Build`), or the editor menu **BDSP > Windows Build** (the same builder makes the
  Linux and Android players; for Linux set `build_target: linux64` in the setup config). A full build with bundles takes about
  40 minutes and ~7 GB. `setup.py --build` ends with the `editlayer` step, which has the new player write its edit-layer bundle
  from your dump ([tools/editlayer](../tools/editlayer/README.md)); a first start of that player then needs no developer tools.
- **Release packages:** `release.py` packages the product player - no compiled game code, no game data (`.tar.gz` for Linux,
  `.zip` for Windows), see [PLAYER_PACKAGING.md](PLAYER_PACKAGING.md). Its `--dev` option makes the old development package
  instead: keep that local, and never share any build that contains the game's assets.
  Packaging takes the converter's pack from a full player build, so run `setup.py --build` first. With only one of the two games,
  name the one you do not have: `--without-edition sp130` (Shining Pearl) or `--without-edition bd130` (Brilliant Diamond).
- **Android:** an arm64 IL2CPP APK (Vulkan or GLES3), built from a separate worktree of the project; the player converts the
  dump on the device on first start. Experimental - getting the dump onto the device still needs developer tools.

The build can be run in parts: `python -I setup/stages/build.py --until bundles`, then `--from player --until player`, then
`--from editlayer`. Each part resumes from the recorded state.

### Editing locally generated source

The player command `--source-workspace` exports a per-type C# view of your generated DLL into the git-ignored `SetupWork/`, tracks
which method bodies you edit, and compiles those into a new private DLL with your installed SDK and an already available
decompiler. Unchanged files never need to compile; structural changes and edits that need new compiler helpers are refused. It
does not install anything into the editor. See [tools/source_workspace](../tools/source_workspace/README.md).

The default setup opens the project on your generated game DLL (stages `gamecode` and `editor_mode`, `setup/generated_editor.py`);
the project never holds game source, and a project that does is refused ("set up a new clone"). The Play check allows exactly
two reviewed Unity-package messages. See [setup/tests/README.md](../setup/tests/README.md#the-generated-dll-editor-tools).

Generated source and anything derived from it must never be committed or shipped.

## Repository layout

| Path | What |
|---|---|
| `Assets/Scripts/_Ours` | Lustre's code: the PC / phone platform layer (`PcPlatform`), multiplayer, National Dex (`Species`), randomizer, Nuzlocke, cheats, Luminescent Platinum's features (`Lumi`) |
| `Assets/Scripts/_Ours/Player` | the game-independent player (`Lustre.Player`): first start, generator and graft (`PcPlatform`, `Graft`), converter and mod loader (`Converter`) |
| `Assets/Editor` | editor tooling: the builders, audits, probes, the editor asset loader |
| `Assets/_Ours` | Lustre's own assets (prefabs, UI, icons, materials) |
| `setup/` | the automated setup (`setup.py` and its stages); `setup/data/lustre_base.json` + `lustre_edits/` = the phone shaders' pin and edits (stage `base`) |
| `converter/` | developer-side Python converter: makes the packs a release package carries (the player converts in C#) |
| `native/` | native plugins (`lustre_fsr4`: FSR 4 through Vulkan, Linux and Windows) |
| `Packages/` | Unity packages, including HybridCLR for the phone builds |
| `Assets/Plugins` | SharpCompress and native libraries (DOTween Pro or the free DOTween is your own copy) |
| `tools/` | `check.py` (unit tests), `editlayer/`, `source_workspace/`, `icon/` (the icon and logo), the shader tools |
| `docs/` | technical documents (below) |

## Documents

| Document | About |
|---|---|
| [FEATURES.md](FEATURES.md) | the complete feature list: every option and what it does |
| [ROADMAP.md](ROADMAP.md) | what is planned and where help is welcome |
| [PLAYER_PACKAGING.md](PLAYER_PACKAGING.md) | what a player gets, the first-run conversion, the command line, release packages |
| [LUMI_PORT.md](LUMI_PORT.md) | how Luminescent Platinum's code is ported to C# and hooked into the game |
| [MULTIPLAYER_SECURITY.md](MULTIPLAYER_SECURITY.md) | the multiplayer protocol, encryption, host approval and its rules |
| [UPDATES.md](UPDATES.md) | what a player keeps from one version to the next, and the rules for changing a file, a folder or a number |
| [URP.md](URP.md) | the Universal Render Pipeline port, upscaling and HDR |
| [PORTING_MACOS.md](PORTING_MACOS.md) | the macOS version: how it is built and what still has to be checked |
| [PLAYER_TEST_OPTIONS.md](PLAYER_TEST_OPTIONS.md) | `LUSTRE_` developer and test options |
| [RELEASE_NOTES.md](RELEASE_NOTES.md) | release notes of the first desktop release |
| [cleanroom/](cleanroom/README.md) | the clean-room pages and the [shader converter](cleanroom/SHADER_CONVERTER.md) work |
| [tools/editlayer](../tools/editlayer/README.md) | how Lustre's changes are applied to the generated game code |

## Space in the save file

The save file has the original game's layout and size. Places that Lustre uses and nothing else may take:

| Where | What | Code |
|---|---|---|
| `SaveData.tvDataOld`, 2,956 bytes at offset 630,032 | the partners of fused Pokémon: layout version 1, marks and checksums (old saves hold leftovers there) | `_Ours/Species/Fusion.cs` |
| `camp_reserved`, 4 bytes at 0x44 of block A of each Pokémon | the Tera type it has of its own: the type now, the one it had first (1 to 18 in the order Normal, Fighting, Flying, Poison, Ground, Rock, Bug, Ghost, Steel, Fire, Water, Grass, Electric, Psychic, Ice, Dragon, Dark, Fairy; 19 Stellar), layout version 1, a check byte (CRC-8, polynomial 0x07, start 0xA5). Four zeros: nothing stored. Only in Luminescent | `_Ours/Species/TeraTypeRecord.cs` |

Everything else Lustre keeps goes into the save's side files (`.dexex`, `.nuzlocke`). A new use of the save file itself needs a row
here, a mark, a version and a checksum.

## Settings and command line for testing

Every `settings.ini` key can be set for one run with `--set key=value`. Useful ones: `start_menu=0` (skip the start menu),
`game=<id>` / `--game <id>`, `fps=`, `render_scale=`, `upscaler=`, `mouse_ui=0`, `mouse_walk=0`, `touch_controls=on|off|auto`,
`pad_native=0`, `background_audio=0|1|2`, `audio_api=alsa|pulse` (Linux), `mute=1`, `clock=HH:MM` (a frozen clock for tests). `--help` lists the command-line
flags; `--prepare --dump <folder> [--mod <archive> --mod-for <game>] [--data <folder>]` converts headless.

[Conversion and test environment options](PLAYER_TEST_OPTIONS.md) accept `LUSTRE_` names with their existing `UDPR_` spellings
as fallbacks. Android's `args.txt` and launch assignments accept both prefixes; existing launchers keep working.

## Contributing

See [CONTRIBUTING.md](../CONTRIBUTING.md): how to report problems, what a pull request needs, and the rules for game code, the
platform layer, assets and setup stages. **Never commit game data or a build.**
