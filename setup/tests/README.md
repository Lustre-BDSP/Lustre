# Setup tests

The tests use authored fixtures: no game dump and no downloads. Only `run_generated_editor.py` and `run_invariant_culture.py` take your own game DLL.

## Unit tests

```sh
python tools/check.py
```

runs every `test_*.py` here and the maintenance tests in `tools/tests`. It needs neither Unity nor a game dump.

## Engine and SDK checks

The `run_*.py` scripts compile or run the real code against an installed Unity Editor or .NET SDK. They are not part of
`check.py`. Give each one a `--work` path that does not exist yet. Run Unity-based checks one at a time, with the heavy-job lock and a
memory limit. Most Unity runners also take `--prepare-only` (create the project without
starting Unity) and `--prepared` (run an unchanged prepared one).

In the commands below, `<unity>` is the Editor executable, `<cli>` the installed Unity CLI, `<dotnet>` the SDK's `dotnet`, and
`<asmresolver>` a folder with the AsmResolver DLLs.

The Unity 7 serialized-file reader and writer, against files the Editor creates and imports again.

```sh
python setup/tests/run_unity_serialized.py --unity <unity> --work <new path>
```

The Wwise settings helper compiles without a Wwise assembly reference.

```sh
python setup/tests/run_wwise_editor_boundary.py --unity <unity> --work <new path>
```

The setup window: paths, the saved configuration and the hand-over to setup.

```sh
python setup/tests/run_setup_editor.py --cli <cli> --work <new path>
```

The DOTween Editor API redirects (add `--vendor <DOTweenEditor.dll>` to check your own copy).

```sh
python setup/tests/run_editor_compat.py --unity <unity> --asmresolver <asmresolver> --work <new path>
```

First-start installation and its cache, in a built player library (add `--windows-player <dll>` for the Windows build).

```sh
python setup/tests/run_runtime_install.py --dotnet <dotnet> --player <Lustre.Player.dll> --managed <Data/Managed> --work <new path>
```

The startup-callback phases the graft writes (add `--player` and `--managed` to check a built player).

```sh
python setup/tests/run_runtime_phases.py --dotnet <dotnet> --asmresolver <asmresolver> --work <new path>
```

Members a generic type's generated code names on the open definition (`Graft/OpenGenericMembers.cs`): .NET 10 took a wrong field offset for them.

```sh
python setup/tests/run_open_generic.py --dotnet <dotnet> --asmresolver <asmresolver> --work <new path>
```

A phone interprets the game's code and has no forwarding assemblies; this checks the step that names the defining ones:

```sh
python setup/tests/run_phone_references.py --dotnet <dotnet> --asmresolver <asmresolver> --work <new path>
```

How the graft steps load modules (`Graft/Modules.cs`): a reference resolves from the module's own folder and added search
directories only, never from the machine's GAC or .NET install (a Windows first start threw in `Patch.Relax` when System.Core came
from the GAC). field_type tells a referenced value type from a class through the module's folder or the folders
`Modules.KindsFrom` gives it, and stops when neither holds the type's assembly (never a class guess).
`--mono <Unity editor>/Data/MonoBleedingEdge/lib/mono` adds the contrast case: a .NET Framework resolver with a GAC.
`test_graft_modules.py` (in the quick checks) keeps every other module load out of the Graft code.

```sh
python setup/tests/run_graft_modules.py --dotnet <dotnet> --asmresolver <asmresolver> --work <new path> [--mono <lib/mono>]

The shader converter's GLSL line ends: the translator writes `\r\n` on Windows and the rewriter matches `\n`, so
`StageTranslator` passes its text through `GlslRewriter.Lines` (a Windows first start failed every program with "support buffer
declaration"). `test_glsl_newlines.py` (in the quick checks) keeps that call in place.

```sh
python setup/tests/run_glsl_newlines.py --dotnet <dotnet> --work <new path>
```

The calculator app and the sequence macros' number parsing when .NET runs without culture data (edit-layer hooks m182 and m183),
on the game DLL an edit-layer build made from your own dump. `--unpatched` (the generated DLL before the edit layer) is the control.

```sh
python setup/tests/run_invariant_culture.py --dotnet <dotnet> --game <setup work>/editlayer/check/Assembly-CSharp.dll \
    --unpatched <setup work>/editlayer/generated/gen/Assembly-CSharp.dll --lib <setup work>/editlayer/out/build/final \
    --lib <setup work>/editlayer/generated/gen --lib <player>/Lustre_Data/Managed --work <new path>
```

The edit layer's two Editor proxy lookups.

```sh
python setup/tests/run_editor_proxy.py --dotnet <dotnet> --work <new path>
```

The source workspace: export, status and selected-method build.

```sh
python setup/tests/run_source_workspace.py --dotnet <dotnet> --decompiler <ICSharpCode.Decompiler.dll> --work <new path>
```

Compiling and grafting selected edited methods, with a built player.

```sh
python setup/tests/run_source_compile.py --dotnet <dotnet> --decompiler <ICSharpCode.Decompiler.dll> --player <Lustre.Player.dll> --managed <Data/Managed> --work <new path>
```

Unity's catalog of the MonoScripts in imported DLLs (what the cutover binds the project's script references to).

```sh
python setup/tests/run_script_inventory.py --cli <cli> --work <new path>
```

`editor_cutover.py` end to end, including rollback.

```sh
python setup/tests/run_editor_cutover.py --cli <cli> --work <new path>
```

Your grafted game DLL (with its `DebugLog.dll` beside it) in an Editor-compiled player.

```sh
python setup/tests/run_generated_editor.py --cli <cli> --game <Assembly-CSharp.dll> --managed <Data/Managed> --editor-player <Lustre.Player.dll> --editor-data <Editor/Data> --work <new path>
```

## The generated-DLL Editor tools

`setup/generated_editor.py` makes the project open on your generated game DLL (setup stages `gamecode` and `editor_mode`; the
project holds no game source). Close the project's Editor first.

```sh
python setup/generated_editor.py gamecode --project <project> --setup-work <setup work> --target linux64
python setup/generated_editor.py editor-mode --project <project> --setup-work <setup work> --editor <Unity> \
  --metadata <dump>/romfs/Data/Managed/Metadata/global-metadata.dat --target linux64
```

- `gamecode` builds the product player (`setup/stages/product.py --until player`) and runs its edit-layer step; a later run of
  the same commit reuses the player.
- `editor-mode` disables the project's own game-side sources (the edit layer compiled them into the DLL), installs the DLLs in
  `Assets/LustreGenerated`, lets the Wwise settings stage open the project once, then rewrites the script references to the
  DLL's MonoScripts and imports again. It rolls back if that fails. A newer DLL later replaces the installed one in place; every
  script reference must still resolve. It is not a Play check (stage `verify` runs that).
- `editor-mode` only adds files, all of them ignored by git, and the script references it rewrites are in exported (ignored)
  assets only. A tracked asset names no script under the disabled sources: the URP renderer names Lustre.Player's
  `PcGameRendererFeature`, which creates the game's feature from the loaded game assembly. So `git status` stays clean after
  setup and `git pull` works; a test (`test_lustre_editor_profile.py`) checks that every file it writes is ignored. The
  settings the first import saves are tracked as it writes them: URP's global settings with an empty player list (URP
  fills it only while a player builds; the player builds write the file back) and DOTween's `DOTWEEN;DOTWEENPRO` defines in
  every build target group. No asset is preloaded: a fresh export's GUIDs differ from an older setup's, and a build saves a
  missing preloaded reference away. A project
  set up with an older `editor-mode` (which moved two Editor sources and rewrote the renderer) cannot pull this: make a fresh
  clone.
- Binary serialized assets need a no-script audit (`setup/lib/opaque_audit.py`). It runs after the first import, because
  Unity writes the scenes' LightingData in its binary format during that import. An asset the audit refuses, or one that
  changes later, stops the run.
- `play-check` (end of stage `verify`) needs a Play report with zero unique errors and advancing frames. It does not count only
  the Unity-package messages reviewed in `setup/data/editor_play_allowances.json`:
  - Quick Search's start-up exception, from `SearchDatabase.GetDefaultSearchDatabase`, before the second Play sample;
  - ugui's `TMP_FontAsset.OnDestroy` "Destroying assets is not permitted", once the font bundles unload at Play exit.

  Each must match its message and its originating frame, and each holds only with the Editor (and ugui) version it was reviewed
  with. A different version prints "review it again" and counts the message as an error.

The steps are also available on their own as `setup/lib/editor_cutover.py` (`plan`, `apply`, `bind`, `rollback`) and
`setup/lib/script_bindings.py` (`plan`, `apply`, `rollback`). The catalog they bind with comes from
`Lustre.Editor.Setup.GeneratedScriptInventory.ExportCatalog`. Plans and backups contain game-derived data: keep them out of
version control and packages.
