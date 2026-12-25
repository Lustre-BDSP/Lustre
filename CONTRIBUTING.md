# Contributing to Lustre

Thank you for helping. Bug reports are as valuable as code: most of the game has not been played through on PC yet.
Building from source and the project's layout are in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

What is planned, and where help would make the biggest difference, is in the [roadmap](docs/ROADMAP.md).

## Reporting a problem

Open an issue and say what you did, what you expected and what happened instead.

- **Setup problems:** attach the files in `SetupWork/logs/` (at least `setup.log` and the log of the stage that failed) and say
  which line of `setup.cmd`'s or `./setup.sh`'s output you stopped at.
- **Game problems:** attach `logs/Lustre.log` from the Lustre folder (`logs/Lustre.relaunch.log` too after a first
  start; a Windows development build, which starts through Unity's own `Lustre.exe`, writes
  `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Lustre\Player.log` instead; in the editor, use the Console's output). Say where in the game it happened
  and, if you can, add a save from just before it (`SaveData.bin`).
- Your PC: OS and version, CPU, RAM, GPU and driver version.

Never attach game files, exported assets, generated code or a build: they are the game's copyrighted data.

## Pull requests

Keep each pull request to one fix or feature, and describe how you tested it.

**Never commit game data.** `.gitignore` keeps everything the setup exports out of the repository; do not force-add exported assets,
textures, sound banks, shipped bundles, decompiled or generated game code, or built players. Do not add DOTween Pro or the
Audiokinetic Wwise integration files either - only the Wwise `.meta` files are tracked.

**Game code**

The game's own code is never in the repository, and a development project does not hold it either: the player generates it from
your own dump, and the Editor opens the project on that generated DLL.

- Make a small change to a game method as a hook file in the edit layer (`tools/editlayer/manual/`: your statements plus a
  descriptor of where they attach; see [tools/editlayer](tools/editlayer/README.md)). Do not edit a ported hook by hand.
- A change to a method listed in `tools/editlayer/cleanroom/cleanroom_shipped.tsv` or `closed_edits.tsv` is skipped - change the
  clean-room method or the recorded decision instead.
- A change that rewrites a whole method follows the clean-room protocol ([docs/cleanroom](docs/cleanroom/PROTOCOL.md)). Never
  rewrite a game method from decompiled source into the repository.
- A fix should make a method behave like the shipped one; work from the game's own executable (your dump), not from other
  reconstruction projects.
- Call `UnityEngine.Debug` explicitly (the game has its own `Debug` types).
- `.cs` files use LF line endings (`.gitattributes` enforces it).

**PC layer (`Assets/Scripts/_Ours/PcPlatform`)** - PC input, display, saves and options live here, not inside game types, wherever
possible. A new feature is an option on its settings page, and the original behaviour stays the default.

**Your own assets (`Assets/_Ours/`)** - the one tracked asset folder: original prefabs, UI, icons, materials or ScriptableObjects a
feature needs. Commit each asset with its `.meta`; put assets loaded by name at runtime in `Assets/_Ours/Resources/`. See
`Assets/_Ours/README.md`.

**Setup (`setup/`)** - every stage must stay resumable (running the setup again continues where it stopped) and must give the same
result on every machine. Test a setup change on a fresh clone with a full run.

**Changing the setup for people who already ran it** (`setup/setup.py`):

- A change to the game's own exported assets (a scene, prefab, material or data asset) cannot ship as the edited file - each
  developer has their own export. Ship it as code, or as a setup stage that applies the change to every export.
- A **new stage** runs on every existing setup at the next run (it is not in their `SetupWork/state.json` yet), so it must also
  work on a finished project - see how `fix_arrays` finds its folder.
- A **changed stage** reaches existing setups only when you bump its number in `VERSIONS`. That stage then runs again on the
  finished project with `BDSP_STAGE_FRESH=1` (its own sub-steps start over; it may replace what it installed earlier), followed by
  `verify`. Only stages in `RERUNNABLE` may be bumped - add a stage there only after testing it on a finished project. Bumping any
  other stage makes the setup stop and ask for a fresh one.
- `setup.py --plan` prints what a run would do on a given `SetupWork/` without doing it.

**Before you open the pull request**

- `python tools/check.py` exits 0.
- The project compiles in Unity 7000.0.0b2 with no errors (Console clean after the scripts reload).
- The game still boots to the title screen and your change works in play mode.
- For anything that touches the build: `setup.cmd -Build` (Windows) or `./setup.sh --build` (Linux, with
  `build_target: linux64` in the setup config - the default is a Windows player) still produces a working player.
- Project settings you did not mean to change are not in the diff (in particular, the Sprite Packer mode stays **Disabled**).
