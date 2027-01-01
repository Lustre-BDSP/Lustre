# Tools and their tests

`tools`

## (this folder)

- `check.py`: Run Lustre's lightweight setup and maintenance checks without Unity or game inputs
- `check_package.py`: Checks a finished Lustre package on the system it is for: what lies in it, and that the program starts there. python tools/check_package.py [--sums SHA256SUMS] ...
- `code_map.py`: The code map: docs/map/, one line for each source file with what it is for, taken from the file's own first description. python3 tools/code_map.py write docs/map/ ...
- `data_files.py`: Look into and change Lustre's data files ("Brilliant Diamond.lustre"). docs/DATA_FILES.md has the format; the player's own code for it is ...

## editlayer/api_retarget

- `ApiRetarget.cs`: The edit layer's api_retarget helpers (editlayer/api_retarget/api_retarget.tsv: redirect_call descriptors, every generated game method): each replaces an engine member ...

## editlayer/devtools

- `EditLayerBuild.cs`: Lustre.DevTools: the developer command that builds the edit layer's bundle for this player (desktop CoreCLR players only; never part of a player's normal first start). ...
- `FacadeTool.cs`: Lustre.DevTools FacadeTool (from the Cpp2IL harness's genproject/gentool `facade`, 2026-12-05): an engine module the generated code was built against but this Unity ...

## editlayer/devtools/Porter

- `Decl.cs`: Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer (tools/editlayer/devtools). editlayer decl : the patch ...
- `PortClean.cs` (60 kB): Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer (tools/editlayer/devtools). editlayer port-clean: the ...
- `Side.cs`: Lustre.Porter: part of the edit layer's porter, a library of the player's developer command --build-editlayer (tools/editlayer/devtools)

## editlayer/dvt

- `PcDebugViewTableData.cs`: PcPlatform.PcDebugViewTableData (edit layer, compiled into the patch assembly): what the clean-room Pml.DebugViewTable's static constructor fills its six name arrays ...
- `make_literals.py`: dvt/make_literals.py: the DebugViewTable's literal list in the game's own metadata order (Lustre, 2026-12-05)

## editlayer/gametext

- `PcGameText.cs`: PcPlatform.PcGameText (edit layer, compiled into the patch assembly): the game's own texts the edit layer's code uses (label keys, asset paths, menu labels, log lines), ...
- `literals.py`: The game's own texts in the edit layer: by index only (Lustre, 2026-12-11)

## editlayer

- `port_check.py`: Check the committed port (tools/editlayer/ported) for game code: what it may not hold (Lustre, 2026-12-11)
- `private_refs.py`: Private references in the edit layer's comments and records: find them, and take them out

## editlayer/stringhash

- `Il2CppStringHash.cs`: The string hash the game's code relies on

## editor_compat

- `RedirectTweenEditor.cs`: Lustre setup: metadata-only redirects for the builder's local purchased Editor DLL; no vendor implementation copied
- `TweenEditorCompatibility.cs`: Authored Unity 7 Editor compatibility for locally purchased tools

## (this folder)

- `emulator_collector.py`: emulator_collector.py : a test app whose garbage collector works in an Android emulator that translates ARM code

## icon

- `make_icon.py`: Makes icons and logos from the SVG artwork in this directory. Use `--android-res <folder>` to generate the Android launcher resources from the original Lustre PNGs. See `tools/icon/README.md` for the other modes.
- `menu_glyphs.py`: The menus' symbols (PcMenuGlyphs.cs), drawn here as SVG paths on a 24 x 24 grid: own drawings, nothing of a game's

## shader_convert

- `DevShims.cs`: Developer host only: stands in for the player's environment reader that the converter sources call
- `Program.cs`: Developer host for the in-player shader converter
- `ShaderObjectWriter.cs`: Owned Shader-object envelope writer using the player's existing type-tree and LZ4 codecs

## shader_xlate/owned

- `CbufConstantReplace.cs`: shader_probe addition: replace reads of constant buffers whose contents are known at translation time (NVN c1 = the program's literal pool, embedded in the NVN code ...
- `RawCallSummaries.cs`: Lustre owned compiler fix: infer raw NVN call effects before caller context creation
- `Shims.cs`: System.Threading.Lock (.NET 9) on Monitor, with the EnterScope the C# lock statement uses

## shader_xlate

- `prepare.py`: Verify the pinned Ryujinx shader subset, write the patched sources to a new work directory and optionally build Lustre.ShaderXlate.dll there

## shader_xlate/tests/compiler_regressions

- `AstSnapshotCpuTests.cs`: Test-only: AstOptimizer snapshot guard checked by interpreting small ASTs before and after optimization
- `CallSummaryCpuTests.cs`: Test-only: raw-call register summaries (CFG/RegisterUsage) checked against an independent shared-register reference model
- `RegressionHost.cs`: Offline authored regression host. This file is never selected into the shipping translator

## shader_xlate/tests/glsl_grouping

- `Program.cs`: Wholly authored ASTs; invoke the actual pinned generator without test types in its assembly

## shader_xlate/tests

- `run_compiler_regressions.py`: Check that the owned compiler fixes (AST snapshot guard, transitive raw-call register summaries) still behave
- `run_glsl_grouping.py`: Check the GLSL Negate grouping fix in a built Lustre.ShaderXlate.dll
- `run_semantic.py`: Check the AstOptimizer Call-argument fix, or the embedded GLSL helper resources, in a built Lustre.ShaderXlate.dll

## shader_xlate/tests/semantic

- `Program.cs`: Authored AST interpreter/regression: an in-argument's private cell must not alias the caller's original local

## shader_xlate/tests

- `test_compiler_fixes.py`: The owned compiler fixes are selected into the shipping sources and the test fixtures are not; no SDK needed
- `test_glsl_grouping.py`: The GLSL Negate grouping edit in patches/netstandard21.json; no SDK needed
- `test_prepare.py`: prepare.py against a small fixture package; no game files, SDK or network needed

## source_workspace

- `SourceCommands.cs`: Owned developer command dispatch. Generated source and build products are always private SetupWork outputs
- `SourceCompile.cs`: Owned developer tooling: compile selected private source edits and map their bodies onto the exact input assembly
- `SourceWorkspace.cs`: Owned developer tooling: editable local views of a user's generated assembly, with method-token edit tracking

## vorbis_books

- `make_books.py`: Makes Assets/Scripts/_Ours/Player/Converter/WwiseCodebooks.cs: the Vorbis codebooks that Wwise sounds name by number. python3 tools/vorbis_books/make_books.py [--check] ...
