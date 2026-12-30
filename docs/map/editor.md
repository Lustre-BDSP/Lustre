# Unity Editor tools and builders

`Assets/Editor`

## BdspAudit

- `BdspAtlas.cs`: SpriteAtlas rebuild + probe, editor-only PC tooling - not game code
- `BdspAudit.cs`: Editor-only audit, PC tooling - not game code
- `BdspD7.cs`: Editor-only tooling for the native texture rebuild - not game code
- `BdspPlay.cs`: The Play-mode boot driver, editor-only PC tooling - not game code

## BdspNuzlockeTest

- `BdspNuzlockeTest.cs`: Editor self-test of the Nuzlocke settings parser and run file (no game data needed). python -I setup/lib/unity.py --method BdspNuzlockeTest.Run --marker "nuzlocke ...

## BdspUrp

- `BdspUrp.cs`: BDSP PC rebuild - the Universal Render Pipeline set-up

## BdspWinBuild

- `AtlasBuildProbe.cs`: BDSP PC rebuild - Windows build. Editor only, Experiment, nothing runs by itself: `-executeMethod BdspWinBuild.AtlasBuildProbe.Run` (the editor exits 0 / 1)
- `BdspNrbfCheck.cs`: BDSP PC rebuild - editor check of PcPlatform.PcNrbf against BinaryFormatter
- `BdspWinBuild.cs` (90 kB): BDSP PC rebuild - the real Windows build

## EditorAssetAssistant

- `UnityEditorProxy.cs`: CustomBDSP editor tooling, rewritten for this project: loads assets through AssetDatabase in place of AssetBundles.: the developers' own EditorAssetAssistant.dll never ...

## LustreFsr4Redist

- `Fsr4Redist.cs`: FSR 4's runtime files into every desktop player Unity builds (AMD's FSR 4 SDK files are under the MIT licence and may be redistributed). native/lustre_fsr4/redist/ (see ...

## LustreProduct

- `ConverterLayouts.cs`: The converter's script layouts of THIS Unity version (2026-12-19, Unity 7000.0.0b2 move): one asset bundle, written beside the product player (converter_layouts/layouts, ...
- `LustreProductAndroid.cs`: The Android part of the product build (LustreProductBuild with -buildTarget Android): the settings of the app, and the interpreter's runtime sources in the exported ...
- `LustreProductBuild.cs`: The product player: Lustre's desktop player with no game code and no game data in it (docs/PLAYER_PACKAGING.md 1, 8)
- `LustreProductHybrid.cs`: The phones' way to build the product player, for iOS (LustreProductIos) and as a test player on Linux (docs/PLAYER_PACKAGING.md 1a "Phones")
- `LustreProductIos.cs`: The iOS part of the product build (LustreProductBuild with -buildTarget iOS): the settings of the app, and what the exported Xcode project needs before it goes to a Mac

## LustreSetup

- `GeneratedScriptInventory.cs`: Lustre Editor tooling: the private catalog of the generated DLLs' MonoScripts, from Unity's actual import data (setup/generated_editor.py binds the project's script ...
- `LustreSetupWindow.cs`: Lustre editor setup: no game, package, integration, or player assembly is needed to show this window
- `SetupConfiguration.cs`: Lustre editor setup: local paths and command preparation, independent of the game's assemblies
- `WwiseSettingsCreator.cs`: developer setup settings made by the locally installed Wwise SDK

## (this folder)

- `PcEditorPlatform.cs`: connect Unity Editor services to source-built or generated game code

## PcPlatform

- `PcStaticReset.cs`: EDITOR ONLY: put the game's static state back to its start values when Play mode is entered
- `PcSwkbdWindow.cs`: (editor only) the modal text-entry window that stands in for the Switch software-keyboard applet
