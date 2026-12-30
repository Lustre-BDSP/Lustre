# windows_launcher - Lustre.exe

Lustre keeps everything it writes in its own folder (see docs/PLAYER_PACKAGING.md section 2). Unity's own
Windows executable keeps three things elsewhere: `Player.log` and an (empty) profile folder in
`%USERPROFILE%\AppData\LocalLow\<company>\<product>`, the temporary cache (Vulkan pipeline cache) and `UnityCrashHandler64`'s
crash reports in `%TEMP%\<company>\<product>`, and the engine prefs (PlayerPrefs) in the registry under
`HKEY_CURRENT_USER\Software\<company>\<product>`. Those are decided before any game code runs, so the executable has to do it.

Unity's executable is a stub that calls `UnityMain2` in `UnityPlayer.dll`. `launcher.c` does the same, after:
- choosing the Lustre folder as the player does (PcPaths): `BDSP_USER_DIR`, else `--user-dir <folder>` (any number of dashes,
  any case, or `--user-dir=<folder>`, as PcArgs reads flags), else the executable's own, or the one above it when that is called `program`;
- creating `cache\` and `logs\`, checking that `cache\` and the folder can be written, and setting `TEMP` / `TMP` to it (the temporary cache
  and the crash handler's reports follow);
- adding `-logFile logs\Lustre.log` unless the command line names a log (`-logFile -` when the folder cannot be made: the
  game then says why it cannot start);
- keeping the engine prefs (PlayerPrefs: the window's size and mode, and the game's own) in `settings.ini` (`engine_prefs_windows=`, base64) between
  runs: before the start they go into `HKEY_CURRENT_USER\Software\<company>\<product>` and `Software\unknown\unknown` (on
  Linux this Unity reads and writes them under unknown/unknown; Windows is assumed to do the same); after the end the key
  Unity wrote is taken back into that line and both keys go (with `<company>` / `unknown` when empty). A key another program
  had there is kept beside the state (below) for the run and put back after it (one with subkeys is left as it is). The keys are
  the Windows user's, whichever copy of the game runs, so who has them in place is recorded beside them
  (`HKEY_CURRENT_USER\Software\LustreLauncher`, value `PrefsState`: the owning Lustre folder, the phase, the keys left alone,
  the runs) under the mutex `Local\LustreUnityPrefs`: a second start of the same Lustre folder joins the first and the last to
  end takes them back, a start of another Lustre folder while one runs is refused, and a run whose clean-up never ran is
  finished at the next start from the step it stopped at (each is recorded before it is made); when the Lustre folder cannot
  be written only the keys the run made go;
- removing the empty `LocalLow\<company>\<product>` folder Unity makes at start, after the run.

With the program in `program\`, the same executable lies above it too: it finds no `UnityPlayer.dll` beside itself, starts
`program\Lustre.exe` with the same command line, waits and returns its exit code. It touches nothing else.

A player that ends itself at once (PcArgs.Exit: TerminateProcess) ends this process too, so it calls the exported
`LustreLauncherAfterRun` - the same clean-up - first. The player can also end the process inside `UnityMain2` without either: Unity's
"Failed to initialize player" (no Vulkan GPU or driver) ends it with `exit()` or `ExitProcess` (seen in a Windows VM:
the default start ExitProcess, `-force-d3d11` exit(1)). So once the prefs are in place the launcher starts a second copy of
itself, `Lustre.exe --lustre-after-run=<handle>`, which inherits only a SYNCHRONIZE handle to the game process (out of the game's
job when the job allows it), waits for the process to end - however it ends, killed too - and runs `LustreLauncherAfterRun`;
it changes nothing when the game did the clean-up itself or another run of the same Lustre folder still goes, nor unless its
wait shows the game process ended (a handle that is not one leaves everything as it is). Where that single-handle list cannot
be set up the copy is not started at all. Only then, or when that copy is killed as well, does the next start finish the
clean-up. The game's restarts start `Lustre.exe` again in a new process and quit; the
new one waits for the earlier game process to end (`LUSTRE_LAUNCHER_PID`) before it puts the prefs in place.
setup/tests/test_portable_launchers.py runs it under Wine with a stand-in `UnityPlayer.dll` (quit and start, restart, an end
at once, a crash, a kill, Unity's own ExitProcess / exit() inside UnityMain2, a kill of the game and its watching copy, a watching copy
given a handle that is not one, another program's key, two starts at once, another Lustre folder refused) when
`LUSTRE_WINE_TESTS` names a work folder.

It exports what Unity's executable exports (`NvOptimusEnablement`, `AmdPowerXpressRequestHighPerformance`,
`D3D12SDKVersion`, `D3D12SDKPath`), with the same values: setup/stages/product.py compares them with the executable Unity built
for the player and with the player's `D3D12/D3D12Core.dll`, and stops the build when they differ (they change with the Unity
version: 619 in 7000.0.0a23, 620 in 7000.0.0b2). It carries the same application manifest (`launcher.manifest`: DPI awareness, Windows 10
compatibility, common controls 6). Its icon (`lustre.ico`, made by tools/icon/make_icon.py) has the number Unity's own
executable uses, 103, where UnityPlayer.dll looks for the window's icon. Its version details (Properties > Details: name, publisher,
version, web address) and its date come from the file `VERSION`: programs without them are flagged by virus scanners more
often. For a new release set `version` to its name (1.1.0), `release` to PcFolder.Release and `date` to the day, and run build.sh.

`bin/Lustre.exe` is committed with its SHA-256 (`bin/SHA256SUMS`). setup/stages/product.py checks the sum and puts it in place
of Unity's executable in every Windows product player; release.py refuses a Windows package without it. Rebuild with
`./build.sh [company] [product]` (default `Lustre Lustre`, the names LustreProductBuild gives the product player) after any
change here, and commit all three files it writes: `bin/Lustre.exe`, `bin/SHA256SUMS` and `bin/TOOLCHAIN` (the test picks how to
check the build by `bin/TOOLCHAIN`). It was built with llvm-mingw (clang 23.1; `bin/TOOLCHAIN` holds the compiler's version line); the build takes
its date from `VERSION`, not from the clock, and writes no build id, so the same compiler gives the same bytes. setup/tests/test_portable_launchers.py checks that: against
the committed executable with the compiler `bin/TOOLCHAIN` names, otherwise two builds against each other.
