# RecompLauncher

[RecompLauncher](https://recomplauncher.com) downloads, sets up, starts and updates PC versions of console games. `recomplauncher.json` tells it how
to do that with Lustre: which files to ask for, how to prepare the game and how to start it. The format is described in
[its documentation](https://github.com/elripalda/RecompLauncher). Lustre plays the same without it.

## The file

`recomplauncher.json` lies in the root of this repository and at the top of every package (`setup/stages/release.py`; in the AppImage beside `AppRun`,
`setup/stages/appimage.py`; on a Mac beside `Lustre.app`). Brilliant Diamond and Shining Pearl are two games in it, each with its own copy to pick, so either can be added later.
Never change the ids `brilliantdiamond`, `shiningpearl`, `diamond` and `pearl`: the launcher keeps what a player picked under them.
`tools/tests/test_recomplauncher.py` checks that every argument, setting and value in it is one the player knows.

## Preparing without a window

```
Lustre -batchmode -nographics --prepare --progress --ready-file=<file> --dump-diamond=<copy> --dump-pearl=<copy>
```

- No copy given: a prepared game of which only the code is of an older version is brought up to date from the files kept in it.
- `--dump-diamond`, `--dump-pearl`: each edition's copy, a folder with `exefs/` and `romfs/` or a `.nup` file. One or both. A copy whose edition is
  prepared already is not looked at again, except when a new version can improve the prepared game from it; if it is gone by then, the game is
  brought up to date without it. The wrong edition is refused.
- `--progress`: lines on standard output, `progress <0 to 1> <what it does>`, at least every 30 seconds. `progress 1 Already built` when there is
  nothing to do. When another copy has to be picked: `wrong-input diamond <why>` (or `pearl`).
  Unity puts its log in the place of the standard output when it starts, so `Lustre.sh` (Linux) and `Lustre.exe` (Windows) keep the one they
  were given under another number (`LUSTRE_STDOUT`); without a window, `Lustre.exe` also says there why it cannot start.
  On a Mac Unity leaves it alone in batch mode; its log comes between the lines there.
- `--ready-file`: written when the game is ready, and removed while the prepared game is made or brought up to date.
- Exit codes as for every `--prepare` ([PLAYER_PACKAGING.md](PLAYER_PACKAGING.md)); with `--progress`, 0 in place of 5: the game is ready, and only
  the National Dex could not be brought up to date.

A run that was stopped goes on where it stopped. A `.nup` file is read where it lies and is not unpacked.

## Starting

- `--game=brilliant-diamond` or `--game=shining-pearl` starts that game. The launcher always passes one of them, so that each game has its own tile.
- "Play opens" adds an argument to it. What wins, first to last:
  1. `--start-menu` ("Lustre's start menu"): the start menu opens, whatever else is set.
  2. `--last-game` ("The last game"): the game started last from the start menu starts at once, on either tile; a mod such as Luminescent Platinum too. If there is
     none yet, or it cannot start any more (the mod was removed or turned off), the tile's own game starts.
  3. `--game` alone ("The game"): the tile's game starts.
- "Start by itself" in Lustre's start menu (`start_menu=0` in `settings.ini`) is for starts without the launcher: there it skips the start menu. A start with `--game` never
  shows the menu, and one with `--start-menu` always does. The button shows what is saved, and under the launcher it points to "The last game".
- `RECOMPLAUNCHER_DATA` is the folder for everything Lustre writes (saves, settings, mods, the prepared game), when neither `BDSP_USER_DIR` nor
  `--user-dir` names one.
- The launcher unpacks the AppImage and starts its `AppRun`; the program then runs from where it was unpacked instead of making a folder `Lustre`.
- When the game that is to start is not prepared yet, Lustre says so under the launcher (`RECOMPLAUNCHER=1`) and does not start the other one.

Lustre never updates itself, so there is nothing to turn off for the launcher.

## `.nup` files

`Assets/Scripts/_Ours/Player/Converter/NupFile.cs` reads them. The format is open and has no encryption; Lustre checks every file it takes out against
the checksum in the package. The game and its newest update are put together; add-on content in the package is left out.
