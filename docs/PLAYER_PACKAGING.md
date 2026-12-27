# Player packaging and launch - requirements

What a player of Lustre gets and how a launcher starts it. Written against the community's shared standards for decomp / recomp
ports (r/decomps, 2026: one executable, portable by default, a tarball beside any AppImage, a flag for everything, native Linux),
with LostOdysseyRecomp's launcher as the model for the first point.

Current status (desktop: Linux and Windows, CoreCLR, Vulkan): the first start generates the game's code from the user's own dump
and applies Lustre's edit layer inside the player. The product player and the package made from it hold no game code and no
game data, and a desktop setup uses no uDPR; the old development package (`--dev`)
still holds compiled base game code and **must stay local**. The accepted generation
profiles cover Brilliant Diamond 1.3.0 and Shining Pearl 1.3.0 (`bd130`, `sp130`); a release built with `--without-edition <id>`
leaves one out, and a dump of a left-out edition is refused. Shining Pearl added to converted Brilliant Diamond data keeps the
Brilliant Diamond code.

## 1. One executable (the converter is built into the player: C#, Assets/Scripts/_Ours/Player/Converter)

End users supply their own game as two extracted, decrypted folders (or both in one `.nup` file, an open format without encryption) - its **ExeFS** (the game's code: `main`, `main.npdm`,
`rtld`, `sdk`, `subsdk0`) and its **RomFS** (the game's data), Brilliant Diamond or Shining Pearl with the v1.3.0 update
applied - and optionally a mod; never keys, never the Unity editor, no Python. The player decrypts nothing: an .nsp / .xci is
refused with the instructions of section 1b. The ExeFS supplies runtime code generation: the player generates the game's code
from the user's own `exefs/main` + `romfs/Data/Managed/Metadata/global-metadata.dat` (section 1a). The setup in `setup/`
(AssetRipper, Unity import, bundle build: hours) is a developer tool and is not how players get the game.

- The shipped player is the only thing a player runs. On a launch that finds no converted game data it opens a first-run
  screen (the folder holding `exefs/` and `romfs/`), converts beside itself, restarts into the generated code and starts the
  game; later launches go straight in.
- The player's folder must be writable: the first start installs the generated game assembly into it. The AppImage
  (`setup/stages/appimage.py`, made from the finished .tar.gz) therefore puts the program into a folder `Lustre` beside itself and starts
  it there; a newer one replaces `program/` only. A Flatpak is not supported.
- Detection: `--data <folder>` if given, else the converted data beside the executable. Launching never invokes Unity or the
  developer setup.
- Headless conversion for launchers ([RECOMPLAUNCHER.md](RECOMPLAUNCHER.md) has the options made for them): `--prepare --dump <folder with exefs/ + romfs/, or .nup file> [--exefs <folder>] [--mod <archive|folder>]
  [--mod-for <game>] [--data <folder>]`; exit code 0 converted, 1 conversion failed, 2 bad arguments, 3 cancelled, 4 the folder
  cannot be written, 5 all done except the automatic National Dex update (the game and the older import stay usable),
  6 all done, but `--natdex-forget` could not remove the remembered folders (`settings.ini` cannot be written).

### 1a. The game's code is generated inside the player too

First-run conversion (the screen and `--prepare` alike) first runs the code generator (our Cpp2IL fork, plain C#, no native
libraries) on the user's ExeFS + metadata, then converts the data:

- Supported inputs are recognised by hash (`exefs/main` and `global-metadata.dat`). Anything else is refused with what was found
  and what is needed (usually: the v1.3.0 update was not applied).
- The output is deterministic: the same dump gives byte-identical DLLs. Each release lists the expected SHA-256 of every
  generated DLL; a mismatch stops with a clear error.
- The game assembly is the generated code plus the **edit layer**: a patch assembly of our hooks, added members, clean-room
  methods and `_Ours`' game side, applied in-process by `Lustre.Graft.EditLayer` and checked against the hash the developer's
  build of the same steps had. It travels in `StreamingAssets/Lustre/editlayer/`, written into the player by its own developer
  command `--build-editlayer` (setup stage `editlayer`; [tools/editlayer/README.md](../tools/editlayer/README.md)), and never
  committed. The bundle also gives the generator its inline-lift lists, and the texts clean-room code needs are written from the
  user's own metadata. Without the bundle the player falls back to splicing the profile's validated methods into its compiled
  game assembly (the older route).
- The first-run screen, converter and generator live in their own assembly (`Lustre.Player`) with no reference to game code:
  `PcPlatform/PcGenerate.cs` (profile by SHA-256, generation, output check, graft, install) and `Graft/` (`Lustre.Graft`).
  It is built in `cache/code/` and put into the game's data file as `code/Assembly-CSharp.dll`. Only a development player, which has a base game assembly, keeps it
  outside `Managed/` so the runtime never sees two: `<game>/Lustre_Data/LustreBase/Assembly-CSharp.dll` on Linux,
  `<game>/LustreBase/Assembly-CSharp.dll` on Windows. A product player has none. An older player's
  `Managed/Assembly-CSharp.shipped.dll` is moved there by the next install. On Windows a loaded DLL that an install replaces is
  renamed to `<name>.dll.old` and removed by the next install.
- Profiles: `Assets/StreamingAssets/Lustre/generator` (`profiles.tsv`, `<id>/key_functions.txt`, `imports.tsv`,
  `outputs.sha256`; `<id>/keys.txt` is a method list derived from the game, never committed, copied in by the setup from the
  folder its config's `generator_keys` names). `setup/dev/generator_profiles.py` writes the hashes from a validated run.
- The HOME colour fits: `Assets/StreamingAssets/Lustre/colours/home-fits.tsv` (committed; numbers fitted by our own scripts, the
  format is described at its top), read once by `TrinityColorFits` at the first lookup of an import. A player without it refuses
  to import and the product build refuses to finish.
- The generator's assemblies are not committed: setup stage `generator` builds our fork at the commit
  `setup/data/generator.json` pins into `Assets/Plugins/Cpp2IL` (git-ignored).
- The shader converter: setup stage `converter` installs the translator and GLSL compiler builds `setup/data/shader_converter.json`
  pins (committed under `tools/shader_xlate/prebuilt` and `native/shader_compiler/prebuilt`) into
  `Assets/Plugins/LustreShaderConvert` (git-ignored), for Linux and Windows; the product player is not built without it
  ([SHADER_CONVERTER.md](cleanroom/SHADER_CONVERTER.md)).
- Test hook: `Lustre.x86_64 -batchmode -nographics --generate-only --dump <folder with exefs/ + romfs/> --out <dir> [--graft]`.
- Phones: IL2CPP players do not generate code yet (HybridCLR is the planned route).
- Installation works without a base game DLL, repairs the native startup registry on the next try if it was interrupted, and
  keeps the base-hash cache checks. Startup methods come from the generated metadata plus the bundle's
  `runtime_initializers.tsv`.
- The game side is compiled **once** - the edit layer, with Linux's symbols (`tools/editlayer/player_defines.txt`) - and the same
  bundle goes into the Linux and the Windows package. So code outside `_Ours/Player` asks `PcSystem` which system it runs on, never
  `#if UNITY_STANDALONE_*`, and what it calls in `Lustre.Player` (compiled per system) exists on all of them;
  `tools/tests/test_platform_symbols.py` checks both.
- The release commands are `release.py` (the product package) and `release.py --dev` (a local development package); see section 8.

### 1b. Telling the user what Lustre needs (every place that asks for the game uses this wording)

The first-run screen, the refusal messages (`.nsp` / `.xci`, missing ExeFS, wrong version), `--help` and the release README
say what the files must be, and nothing about how to get them:

> Lustre needs your own game as two decrypted folders: **ExeFS** (the game's code) and **RomFS** (its data), from Brilliant
> Diamond or Shining Pearl **with the v1.3.0 update applied**. Lustre decrypts nothing and needs no keys. Pick the folder that
> holds both (`exefs/` and `romfs/`), or a `.nup` file with both.

The README says "How to dump the game is not covered here"; the player says no more than that. An `.nsp` / `.xci`, a base-only dump (no update)
or a RomFS without its ExeFS is refused with the matching part of this text.

## 2. Everything beside the game (PcPaths, the launchers)

Desktop players keep every file they write in the **Lustre folder**: the program's own, or the one above it when that is called
`program`. A folder appears when there is something to put in it:

```
Lustre/
  Lustre (Lustre.exe)   Read me.txt
  program/        the program's own files and licences
  data/           one file per game and big import (DATA_FILES.md)
  mods/           one folder per other mod; downloaded archives may lie here too, the Mods page offers them
  saves/          <game>/ with backups/ and "earlier saves"/; Multiplayer/; exported/; Lustre.ini (the folder's form, and which save folder is whose:
                  UPDATES.md)
  gifts/          wonder cards (.wb8)
  screenshots/    settings.ini
  logs/           Lustre.log; Lustre.relaunch.log is the second half of the first start
  cache/          working files, Unity's temporary cache and crash reports: can be deleted at any time while Lustre is closed
```

There is no per-user fallback: a folder that cannot be written stops the player with a message on the first-start screen, and
`--prepare` exits with 4. `--user-dir <folder>` (or `BDSP_USER_DIR`) names another Lustre folder, with everything in it, `data/` too;
`--data <folder>` another place for the data files alone, for one run. `data_folder=` in `settings.ini` does that for good: the first start
writes it when a prepared file is to stay where it lies. The editor and the phones keep Unity's per-user folder (they have no program folder to write). In code the
places are `PcPaths`; nothing else puts them together.

Unity's own files can only be placed before the engine starts, so the players start through launchers. Both find the Lustre
folder as PcPaths does (`BDSP_USER_DIR` first, then `--user-dir`, flags spelt as PcArgs reads them, then RecompLauncher's `RECOMPLAUNCHER_DATA`):
- Linux `Lustre.sh`, called `Lustre` in a release (LustreProductBuild.LinuxLauncher): `TMPDIR` = `cache/`, `-logFile logs/Lustre.log` unless the
  command line names a log, `DOTNET_EnableDiagnostics_Debugger=0` (the .NET runtime's debugger pipes would be left in
  `TMPDIR`), `PULSE_PROP` = `application.id=Lustre` (the desktop remembers a mute per program, and Unity's stream is called "FMOD Ex App" in
  every Unity game: one muted there silenced imported music and move sounds here), then it execs the game, so signals reach the game itself. When the folder cannot be written the log goes
  to the terminal (`-logFile -`).
- Windows `Lustre.exe` (native/windows_launcher, committed and put in place of Unity's executable by product.py): Unity's
  executable only calls `UnityMain2` in `UnityPlayer.dll`; ours does the same after setting `TEMP` / `TMP` to `cache\`
  (Unity's temporary cache and `UnityCrashHandler64`'s reports) and adding `-logFile logs\Lustre.log`, and removes the empty
  `%USERPROFILE%\AppData\LocalLow\Lustre\Lustre` folder Unity makes at start. A release with `program\` has this executable twice:
  the one at the top finds no `UnityPlayer.dll` beside it, starts `program\Lustre.exe` with the same command line, waits for it and
  hands back its exit code.

Unity's engine prefs (PlayerPrefs: the window's size and mode, which Unity reads at start and writes when it quits, and the
game's own - ViewerSettings) can only be where Unity looks for them, so both launchers keep them in `settings.ini` between
runs and put them in Unity's place only while the game runs: `engine_prefs=` (Unity's own file, base64) on Linux,
`engine_prefs_windows=` (the registry values, base64) on Windows. Before the start the kept copy goes to Unity's place; after the end
the copy Unity wrote (one that differs from the kept one; the later of two) is taken back, and Unity's copies go with the
folders or keys made for them when empty. Unity's place is `~/.config/unity3d/Lustre/Lustre/prefs` and
`HKEY_CURRENT_USER\Software\Lustre\Lustre`, but this Unity version reads and writes `unity3d/unknown/unknown` on Linux (its
temporary cache does use `Lustre/Lustre`); both places are handled, on Windows `Software\unknown\unknown` too. A file or key
another program had there is set aside beside the state (below) and put back after the run; one that cannot be set aside whole (a
failed move, a registry key with subkeys, a set-aside copy already there) is left as it is, and Unity's copy in it is not
taken back. Those places are the desktop user's, whichever copy of the game runs, so the state sits beside them
(`~/.config/unity3d/lustre_prefs.state`; `HKEY_CURRENT_USER\Software\LustreLauncher`, value `PrefsState`; there only while a
run has the prefs in place) and is changed only under a lock every copy shares (`flock` on
`$XDG_RUNTIME_DIR/lustre-unity-prefs-<uid>.lock`; the mutex `Local\LustreUnityPrefs`). It names the Lustre folder that owns
the prefs, the phase, the places left alone and the runs using them (process ids). A start while a run of the same Lustre
folder goes joins it, and the last run to end takes the prefs back - a quick restart or a second start never has them taken
away; a start from another Lustre folder while one runs is refused with a message (both would use the same prefs). The phases -
setup (another program's set aside), install (the kept copy put in place), run, back (Unity's copy taken back, another
program's put back) - are recorded before each step, so a run whose clean-up never ran (the watcher killed, a power cut) is
finished at the next start of any copy, from where it stopped. Unity's copy is removed only once it is saved: when it cannot
be (a full disk), everything stays and the next start tries again, and refuses to start until it can. A start that cannot
record its state does not start the game. When the folder cannot be written there is nowhere to keep them: only what the run
made goes. On Linux all of this needs `flock` (util-linux); without it the prefs stay in Unity's place.
- Linux: a small watcher process waits for the game to end. The game's own restarts - the first start's restart into the
  generated code, another game from the start menu, a soft reset - exec in the same process (PcProgram.Relaunch), so the
  watcher waits for the restarted game too and the prefs stay in place for it.
- Windows: a player that ends itself at once (PcArgs.Exit: headless runs, `--help`, the first start's restart) ends the
  launcher with it, so it calls the launcher's exported `LustreLauncherAfterRun` first (Unity's own executable has none).
  The game's restarts start `Lustre.exe` again in a new process; that one waits for the earlier game process to end - its
  clean-up takes the prefs back - before it puts them in place (`LUSTRE_LAUNCHER_PID`).
  The player can also end the process inside `UnityMain2` without either: Unity's "Failed to initialize player" (no Vulkan GPU
  or driver) ends it with `exit()` or `ExitProcess`. So, as on Linux, a watcher - a second `Lustre.exe` started with
  `--lustre-after-run=<handle>`, holding only a handle to the game process - waits for the game process to end, however it
  ends, and does the same clean-up; it changes nothing when the game did it already, another run of the same Lustre folder
  still goes, or its wait does not show the game process ended. It inherits that handle and nothing else, or is not started.
  If the watcher cannot be started and Unity ends the process that way, the next start cleans up.

Development players get the same Linux script without the prefs handling: they keep Unity's default company name, whose
prefs other Unity programs share. Product players are built with the company name `Lustre`. The first start restarts the
player into the generated code with the log renamed (`logs/Lustre.relaunch.log`), so the first start's own log stays.
`--help` through a launcher also makes `logs/` and `cache/`.

Not ours: the GPU driver's own shader caches (Mesa `~/.cache/mesa_shader_cache`, NVIDIA `~/.cache/nvidia`, the Windows
drivers' folders under `%LOCALAPPDATA%`), and what system libraries keep for any program: the sound server's
`~/.config/pulse/cookie` (made only when the desktop has none), the file picker's recent files, fontconfig's cache.

## 3. Packages

- Linux: a `.tar.gz` with `Lustre`, `Read me.txt` and `program/` (`Lustre.x86_64`, `Lustre_Data`, `fsr4/`, ...) is the main download -
  launchers can unpack it anywhere writable. `Lustre` starts the game (section 2). Beside it, an `.AppImage` with the same files for people
  who want one file to open; it makes the folder `Lustre` beside itself (section 1). A Flatpak cannot work: Lustre writes only beside itself.
- Windows: a ZIP (portable). `release.py --program-folder` puts everything but `Lustre.exe` and `Read me.txt` into `program\` there as
  well; until that has passed a test on Windows (virus scanners, the taskbar's icon, Proton, the restart after the first start, crash
  logs) the DLLs lie beside `Lustre.exe`. It carries SDL3 for the controllers (`Lustre_Data/Plugins/x86_64/SDL3.dll`, licence in
  `licenses/`), pinned by `setup/data/sdl3.json`; the product build and `release.py` refuse a Windows player without exactly that
  file. macOS is a test build so far ([PORTING_MACOS.md](PORTING_MACOS.md)).

## 4. A flag for everything (PcArgs; `--help` prints the list)

`--user-dir <folder>`, `--fullscreen`, `--borderless`, `--windowed`, `--width <px>`,
`--height <px>`, `--set <key>=<value>` (a settings.ini setting for one run), `--data <folder>`, `--prepare`,
`--dump <folder|.nup>`, `--dump-diamond`, `--dump-pearl`, `--progress`, `--ready-file <file>`, `--start-menu`, `--exefs <folder>`, `--mod <archive|folder>` (repeatable), `--mod-for <game>`, `--game <id>`, `--help` (which
also lists the developer flags). Unity's own flags (`-logFile`, `-screen-*`) keep working.

## 5. Native Linux

Linux x86_64 is a first-class target (CoreCLR, Vulkan, the system's SDL3 or SDL2 for controllers); every change is tested on it.

## 6. Mods (PcMods, PcConvert.ModImport, PcStartMenu)

Mods are taken as players download them for the Switch: an archive (`.zip` read in place; `.7z` by our own reader,
`.rar` / `.tar.*` / others through SharpCompress, unpacked in `cache/` first) or the folder it was extracted to,
holding `romfs/Data/StreamingAssets` and maybe `exefs`. Import converts the mod's bundles exactly as the game's were (against
the converted layers below it) into `data/<title>.lustre` (a game mod, the National Dex) or `mods/<title>/` - same layout as the game's data file, made in `cache/` and
moved into place when it is whole - so
nothing is converted at play time.

- **Start menu:** every start (not `--game`, not `start_menu=0`) opens the game's own hidden backup screen (BackUpReport),
  reused: the games' cards top left, Play <game> / Mods on the right. The Mods page lists the mods in layer order, each with
  an enabled box and Delete; a selected data mod adds Move up / Move down and Use with <another game>; Add a mod opens the
  system's file picker (kdialog / zenity / yad / qarma, osascript, GetOpenFileNameW) and shows the import's progress bar. The
  menu's words follow the game's language (PcStartMenuWords, 9 languages). Choosing a game whose layers this run did not load
  starts the player again with `--game <id>` (PcProgram.Relaunch).
- **Game mods:** a mod whose exefs the player knows (Luminescent Platinum 2.2F, by `subsdk1`, in its Brilliant Diamond and its
  Shining Pearl build) has its code compiled into the player; the exefs itself never runs. A game mod keeps its own saves (`saves/<title>/`). Any other exefs is left out and marked "(code left out)": its romfs is still used.
- **Shining Pearl:** a game mod released for both editions with the same data (Luminescent Platinum) is imported once per
  edition; `mod.json` records the imported `editions` (`bd`, `sp`, told apart by the exefs hash). On a converted Shining Pearl
  the mod is played as the game id `<mod id>@pearl` (for example `luminescent@pearl`), with its own saves in `saves/<title> (Shining Pearl)/`.
  It needs Shining Pearl in the game data and the mod's Shining Pearl release imported; otherwise the start falls back to the mod
  on Brilliant Diamond, and a game id that cannot be played falls back to Brilliant Diamond (the reason is in the log). A data
  mod belongs to a game; Shining Pearl uses the data mods of Brilliant Diamond, which has the same files.
- **Data mods:** romfs only; each belongs to one game (the question while importing, its file list's best match suggested;
  `--mod-for` headless) and is used whenever that game is played, the latest import on top unless moved.
- **Files:** every file the game reads from its data goes through `PcMods.Resolve` (bundles, `Dpr.bin`, movies);
  Wwise loads the game's data file as a sound package and each mod's over it (a mod folder's sounds are packed in `cache/` first,
  `SoundPackage`); a mod's loading-screen pictures (`player/ui.json`) are
  applied to the game's Now Loading screen.
- **Headless:** `--prepare --mod <archive|folder> [--mod-for <game>]` (exit codes as above).
- **National Dex update:** the layer's `NatDex/natdex.json` carries `output` (NatDexImport.OutputVersion). At start
  (PcFirstRun.Hold) and in `--prepare` without National Dex sources, an older layer is imported again from the dump folders
  saved in `settings.ini` (`natdex_dump_<game>=<identity>|<path>`, a Lustre extension, `natdex_remember_dumps=0` off) when
  they all still match; otherwise the start menu asks for the missing one. The paths are local settings only: not in the
  multiplayer rules, not logged. `--natdex-forget` removes them. Luminescent is not among them: the import reads what the installed mod
  keeps under `originals/` (`LumiOriginals`), else the folder in `mod_source_luminescent`; only without both is it asked for.
- **Not yet:** mods for other game versions are not supported, and no code mod other than Luminescent Platinum runs.

## 7. Conversion speed

On desktops the converter's workers default to min(cores - 1, (free memory - 1.5 GB) / 600 MB), where free memory is what the
system and any container limit really leave (`PcMemory`: MemAvailable, the cgroup limit, or free physical memory on Windows);
the peak was 6.3 GB on the whole PC and 2.9 GB at a 3.5 GB limit ([release notes](RELEASE_NOTES.md#what-you-need)). Phones keep
one worker per 1.5 GB of RAM. `LUSTRE_PREPARE_WORKERS=<n>` (or the old `UDPR_` name) overrides it. Rule for converter code, because on IL2CPP (phone) players these take process-wide locks and make more workers
slower: no `Buffer.BlockCopy`, no boxing and no small arrays in per-block loops (use `Mem.Copy` and typed arrays).

## 8. Making a release (setup/stages/release.py)

`python -I setup/stages/release.py [--player Builds/product_<target>_<time>]`, or `build.py --release` (setup config
`release_after_build: true`) right after a build: the newest product player copied (files of its own - reflinks where the file
system has them, never hard links, so a player rebuilt in place never changes a published package) to
`Builds/release/Lustre-<target>-<time>/` WITHOUT the game's content and code, and WITH the converter's `scripts.pack`
(`Lustre_Data/StreamingAssets/Lustre/converter`), the licences and a read-me for players, arranged as the player sees them (`arrange`); then a `.tar.gz` (Linux) or `.zip`
(Windows). The pack is made from a development player's bundles (`--packs-from`, default the newest) and then put in the product
player's own Unity layouts (`udpr_convert.scripts relayout`): the product build writes a bundle of empty package objects
(`converter_layouts/layouts`, `Assets/Editor/LustreProduct/ConverterLayouts.cs`; never packaged), so a development build of an
older Unity still gives a correct pack (Unity 7000.0.0b2 added `TMP_FontAsset.m_DynamicDataPersistence`). A product player
built before 2026-12-19 has no such bundle and is refused. It carries no `shaders.pack`: the desktop player converts the game's shaders itself. A product package also carries the desktop Kraken helper (`Resources/ooz`, see THIRD_PARTY.md):
`--ooz <folder>` stages it with `native/ooz/build.py`'s `stage()` (pinned source archives, licences) from a `Resources/ooz` folder
built outside the checkout (`build.py --release` takes that folder from setup config `ooz_helper`), whose program must be the build
`setup/data/ooz_helper.json` names by its SHA-256 (`ooz` for Linux; `ooz.exe`, built with `build.py --windows`, for Windows - one folder may hold both; the import keeps one running and hands it block after block); `--without-ooz` leaves it out
on purpose, and without either option the release is refused. A player without the helper stops a National Dex import that reads
Scarlet/Violet, Sword/Shield or a Legends dump at once, naming the missing file, rather than leaving those forms out. `--dev` makes the old development
package instead (a development player without the game's bundles, banks and movies, with `bundles.txt`); that one contains
compiled base game code and is for local validation only. `--no-archive` publishes the folder as
`Lustre-<target>-<time>-folder/`, and a package marked NOT FOR RELEASE (`--custom-converter`, `--allow-path-leak`) as `...-test/`
with no archive: neither replaces a release's folder or archive of the same minute. Each attempt is built and checked in its own
folder under `Builds/release/.staging/` and published under a lock for its name (`Builds/release/.locks/`), so a manual run and a
build's `--release` in the same minute do not mix their files; the archive is made from the checked tree before it is published.
A `.staging/` entry left by a killed run can be deleted.

A Mac package (`"build_target": "macos"`) is the app, a read-me and `recomplauncher.json` in a `.zip`: licences, `scripts.pack` and the Kraken helper
(`--ooz`) are inside the app; `--managed-like` names the Linux player its edit layer came from. The app is sealed and signed last.

Nothing that is published names the machine it was made on. `release.py` looks for the checkout's folder, the drive (its mount folder
and id), the home folder and the user name in every file of the package - also in file names, link targets and packed contents - and
in the archive's own entries, and refuses such a package. The cause is fixed at the build (path maps, `strip`, a neutral build
folder), never in the finished file; a tar entry says who owns the file, so the archive is packed without an owner.
