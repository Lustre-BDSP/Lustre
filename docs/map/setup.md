# The setup and the release

`setup`

## (this folder)

- `bootstrap.py`: Linux launcher: an isolated Python environment and explicit, local-only dependency installation

## dev

- `generator_profiles.py`: Maintainers' tool: the code generator's game profiles for the player (Assets/StreamingAssets/Lustre/generator, read by PcGenerate)

## (this folder)

- `editor.py`: Open the owned setup window without importing the unprepared game's project or installing packages
- `generated_editor.py`: The generated-DLL Editor (setup stages gamecode + editor_mode): the project opens on the game DLL the player generates from the developer's own dump, with the edit layer ...

## lib

- `References.cs`: The assemblies a phone's player builds the game's code against (setup/lib/references.py): the desktop player's own, with their types and signatures but no code
- `android_app.py`: The Android app from the Gradle project Unity exported (setup/stages/product.py, docs/PORTING_ANDROID.md): finish(project, ...) what Unity does not know about: ...
- `asset_identity.py`: Plan fresh-export identities from owned path rules, independent of inherited identity tables
- `assetripper_settings.py`: Read an AssetRipper GUI settings page (GET /Settings/Edit, saved as html) into name=value lines, or compare two of them. py -3.13 -I tools/assetripper_settings.py -> ...
- `atlas_identity.py`: Build atlases with stable new identities while retaining the identities of existing user assets
- `audit_policy.py`: Strict comparison of native asset-audit results with reviewed local allowances
- `editor_compat.py`: Prepare an owned Unity 7 Editor helper and two local vendor redirects; never changes project assets
- `editor_cutover.py`: Source exclusion and plugin installation for the generated-DLL Editor project (rolled back when it fails part way)
- `export_provenance.py`: Bind a raw export to its checked dump, local exporter, effective settings and exact output bytes
- `identity_transaction.py`: Crash-resumable publication of a prepared export tree
- `kraken.py`: The Kraken decoder in players, packages and apps
- `lustre_editor_profile.py`: Lustre's reviewed Editor scope policy; plugin bytes remain private, supplied by the developer
- `macsign.py`: Ad-hoc code signature of a macOS app, without a Mac: the last step of a Mac build made on Linux or Windows
- `native_calls.py`: Every native library and function a phone's app calls by name, against what its project really holds
- `native_crunch.py`: Build the included all-mip Crunch decoder locally on Linux; use the bundled executable on Windows
- `normalise_inputs.py`: Freeze the metadata/provider inputs used to plan fresh asset identities, including directory membership
- `opaque_audit.py`: The native (binary) serialized assets of a project, checked to hold no script reference: the input the generated-DLL Editor cutover needs before it rewrites script ...
- `osutil.py`: Operating-system helpers for the setup stages: the same answers on Windows (the original code paths) and on Linux. memory_gb() (free physical RAM, free commit) in GB - ...
- `paths.py`: Paths for every setup stage, from one config file
- `pe_exports.py`: What a 64-bit Windows program or library exports, with the values of exported data: for comparing Lustre's own Lustre.exe with the one Unity built ...
- `preload_plugins.py`: Adds native plugins to a built player's BuildSettings.preloadedPlugins (Lustre_Data/globalgamemanagers)
- `python_deps.py`: Check the exact setup lock and import its direct native dependencies, without installing anything
- `references.py`: The assemblies a phone's player builds the game's code against: the desktop player's Managed folder without the code, all but our stand-ins for the Switch's types and ...
- `scene_tween_yaml.py`: Migrate Unity YAML from the game's exported animation assets to the owned SceneTween fields
- `script_bindings.py`: Plan and reversibly retarget source MonoScript references to imported DLL MonoScripts
- `script_identity.py`: Resolve exported MonoScripts from the builder's installed SDK metadata, without a reference GUID table
- `script_types.py`: The game's per-type MonoScript table, read from the builder's own export
- `sdl3.py`: SDL3 in players and packages: the controller library Lustre ships on Windows (and on a Mac, once there is a Mac player)
- `source_state.py`: The checkout a product player was built from: its commit and a digest of its uncommitted tracked changes, kept beside the player folder (never inside it: a release ...
- `targets.py`: The systems a product player is built for, and where each keeps its parts (paths relative to the player folder)
- `texconv.py`: D7 texture conversion in pure Python - for stage d7
- `tween_inputs.py`: The files of the free DOTween and of DOTween Pro by name: what a checkout or player with the free one must not hold (setup/lib/tween_route.py decides which of the two it ...
- `tween_route.py`: Which DOTween a checkout is built with
- `unity.py`: Run one Unity editor method on this project for the setup, under a watchdog (was tools/import_watchdog.py). python -I setup/lib/unity.py --method [--marker ] [--quit] ...
- `unity_serialized.py`: Read and rewrite the one object of a small Unity serialized file that THIS editor wrote (the d7 texture templates)
- `wwise_settings.py`: Create fresh settings through the local SDK, retaining existing user configuration and stable owned identities
- `xcode_fix.py`: xcode_fix.py [--xcode 2730] [--icon ]: what Unity 7000.0.0b2's export leaves for Xcode 27 to complain about

## runtime_shader_sources/codec

- `OpcodeTables.g.cs`: SMOL-V v1 opcode encoding facts: Aras Pranckevicius (public domain / MIT), source/smolv.cpp
- `Smolv.cs`: Lustre's format-based C# SMOL-V codec
- `Unity7Parameters.cs`: Owned Unity 7000.0.0a23 parameter-blob reader/writer
- `Unity7Program.cs`: Owned Unity 7000.0.0a23 Vulkan program envelope

## runtime_shader_sources/compiler

- `GlslCompiler.cs`: Owned portable CPU compiler adapter. Intended for Lustre.Player, never an interpreted game assembly
- `MetalTranslator.cs`: SPIR-V to Metal source text through Lustre's native library (native/shader_msl

## runtime_shader_sources/convert

- `FallbackPass.cs`: Lustre in-player shader converter: the plain URP program a mod's pass gets when none of its own programs converted and the game has no converted shader of that name ...
- `GalarGlarePrograms.cs`: Lustre runtime shader converter: Shield TexUtil fullscreen passes from the user's executable
- `GlslRewriter.cs`: Lustre in-player shader converter: text edits that turn the translator's Vulkan GLSL into what Unity 7's Vulkan backend binds
- `HisuiLookPrograms.cs`: Lustre in-player shader converter: glow and highlight roll-off for the Legends Arceus move scenes; drawn as image-effect blits
- `MetalPrograms.cs`: Lustre in-player shader converter: one Unity 7 Metal program pair and its parameter blobs, from the same GLSL and parameters the Vulkan programs are made of
- `MotionPass.cs`: Lustre in-player shader converter: URP's per-object motion-vector pass for the converted shaders, written here (the maths of URP's ObjectMotionVectors: current ...
- `NvnAccessor.cs`: Lustre in-player shader converter: answers the translator's GPU-state questions from the program's own Unity metadata (no GPU, no device state)
- `OrderUpPrograms.cs`: Lustre runtime shader converter: Violet's Order Up companion passes
- `ParticleShaderWriter.cs` (90 kB): Lustre in-player shader converter: compile locally supplied VFXB graphics programs
- `ParticleTarget.cs`: Lustre in-player shader converter. Adapt particle programs to the battle render target
- `ProgramBuilder.cs`: Lustre in-player shader converter: one Unity 7 Vulkan program (vertex + fragment) and its parameter blob from a Switch vertex/fragment pair
- `StageTranslator.cs`: Lustre in-player shader converter: one Switch stage program through the pinned Ryujinx translator to Vulkan GLSL
- `SvPostPrograms.cs`: Lustre in-player shader converter: the Scarlet/Violet move screen effects BDSP's own effects do not draw the same way (PcConvert.SvScreenPost has the source's maths): ...
- `SwitchShader.cs`: Reads a Switch Shader object: parsed form (type-tree value) and its NVN program blob
- `SwitchShaderRewriter.cs`: Lustre in-player shader converter: converts every Switch Shader object of a serialized file to Unity 7 Vulkan programs (the IShaderRewriter the bundle converter calls)
- `UiBlur.cs`: Lustre in-player shader converter: the UI blur programs, written for Lustre from what the game's blur does
- `Unity7ShaderTree.g.cs` (110 kB): GENERATED by tools/shader_convert (treegen) from Unity 7000.0.0a23's own Shader class layout
- `Unity7ShaderWriter.cs`: Lustre in-player shader converter: the Unity 7 Shader object (Vulkan programs) built from a Switch one
- `UrpRules.cs`: Lustre in-player shader converter: the Universal Render Pipeline rules (formerly setup/stages/shaders.py, applied to the uDPR shader sources) as edits on the converted ...
- `ZaPostPrograms.cs`: Lustre in-player shader converter: Legends Z-A's post programs for the Z-A post chain option (PcZaPost, a Lustre extension)

## (this folder)

- `setup.py`: BDSP PC rebuild - automated project setup: turns the user's own game dump into this Unity project's assets. python setup/setup.py --dump [--unity ] [--wwise ] ...

## stages

- `appimage.py`: Makes the AppImage of a finished Linux package (setup/appimage/README.md): the same files, in one that can be started. python3 setup/stages/appimage.py writes ...
- `ar_export.py`: Unattended AssetRipper export of the game dump into a Unity project - the first stage of the automated setup
- `atlas_index.py`: setup/stages/atlas_index.py - write the sprite index of every SpriteAtlas (.spriteatlas.pcatlas.asset)
- `build.py`: Optional stage build: a standalone Windows game (setup.cmd -Build) - Builds/win64_/Lustre.exe - or, with the setup config `build_target
- `bundle_containers.py`: The Switch bundles' container tables, for the editor load path
- `check.py`: Stage check: everything the setup needs, verified before anything is written
- `cubemap_shipped_index.py`: Stage d7: index every shipped Cubemap object (UnityPy, read-only): name, size, format, mips, sampler, data size
- `d7.py`: Stage d7: every texture holds the SHIPPED texels (.tga / .jpg sources included)
- `d7_build.py`: Stage d7: rebuild project textures as NATIVE Unity Texture2D assets holding the shipped texels - every mip level, BCn blocks exactly as shipped, ASTC decoded to RGBA32 ...
- `d7_check_refs.py`: Stage d7: check the editor's resolution of material texture references after the native rebuild: for every material in SetupWork/d7/d7_verify_materials.txt, each texture ...
- `d7_cubemaps.py`: Stage d7: the 10 reflection cubemaps (CubeSample, T_C_001_Reflection_03 + AssetRipper duplicates _0.._3) become NATIVE Cubemap assets holding the shipped BC6H data (6 ...
- `d7_map.py`: Stage d7: map every project .png texture to the shipped Texture2D it was exported from, and measure what the native rebuild costs on disk
- `d7_png_route.py`: Stage d7, route "png": textures whose .meta defines SPRITES (textureType 8) stay PNG files - converting them to native assets would drop the importer-made Sprite ...
- `d7_refs.py`: Stage d7: after d7_build.py turned PNG textures into native Texture2D assets (same GUID, main fileID 2800000), re-point the project at them: 1. every YAML file under ...
- `d7_repair_pairs.py`: Stage d7: re-pair textures whose rebuilt mip 0 did not verify (same name + size, different shipped content): try EVERY shipped Texture2D with the same base name and size ...
- `d7_verify_lists.py`: Stage d7: write the editor verification inputs for the rebuilt textures - SetupWork/d7/d7_verify.txt (every asset of the manifest, or the last N) and ...
- `dotween_pro.py`: Install the builder's local purchased DOTween Pro package before Unity's first import
- `dotween_standard.py`: Stage the pinned, unmodified standard DOTween runtime and its notice
- `editlayer.py`: Setup stage `editlayer` (run by `build` after the player step): the edit layer's bundle for a built desktop player
- `fix_arrays.py`: Stage fix_arrays: repair the negative values the free AssetRipper 1.3.14 export damages in YAML hex arrays
- `generator.py`: Setup stage `generator`: the code generator the player runs at its first start (docs/PLAYER_PACKAGING.md 1a)
- `lustre_base.py`: Setup stage `base` (phone builds only - setup config `phones: true`): the recovered shaders the phone shader pack is built from
- `merge.py`: Stage merge: MOVE the normalised export's asset folders into Assets/ (same drive - nothing is copied). - every top-level entry of /export/ExportedProject/Assets except ...
- `normalise_guids.py`: Stage normalise: prepare deterministic fresh-export asset identities and publish them as one resumable transaction
- `pin_atlases.py`: Stage atlases: build and check the current spec, preserve existing identities, and give new atlases stable Lustre GUIDs
- `placeholders.py`: Stage placeholders: point AssetRipper's SpriteAtlas placeholders at the rebuilt atlases (was tools/phase4_settings.py --placeholders)
- `product.py` (70 kB): Build step `product`: the player as players get it - no compiled game code and no game data in it (docs/PLAYER_PACKAGING.md)
- `release.py`: Optional stage release: the player packaged as players get it (docs/PLAYER_PACKAGING.md)
- `shader_convert.py`: Stage shader_convert: install the in-player shader converter into the Unity project
- `shader_variants_shipped.py`: The SHIPPED shader variant list of the shipped `shaders` bundle
- `shaders.py`: Stage shaders: install the recovered shaders over AssetRipper's placeholder .shader files
- `sprite_bake.py`: Bake the shipped atlas binding into the atlas-packed Sprite assets
- `sprite_restore_shipped.py`: Restore the SHIPPED sprite geometry that AssetRipper's export cropped away
- `sprite_shipped_index.py`: Index every shipped Sprite object's raw geometry from the Switch bundles (UnityPy, read-only)
- `sprite_untag.py`: Empty the runtime atlas tags (m_AtlasTags) that AssetRipper wrote into the Sprite .asset files
- `spriteatlas_spec.py`: Rebuild spec for the 73 SpriteAtlas objects AssetRipper did not export
- `startup.py`: Stage startup: Assets/Resources/StartupSettings.asset (an exported asset) set up for this project's editor. - _assetBundleTarget 3 (StreamingAssets bundles) -> 0 ...
- `template_copies.py`: Stage template_copies (dump layers only): tell apart the exports of bundles a mod made from another bundle as a template
- `texture_shipped_index.py`: Stage d7: index every shipped Texture2D's format + sampler settings from the Switch bundles and the player's own serialized files (UnityPy, read-only, header fields only ...
- `verify.py`: Stage verify: the finished project, checked in the Unity editor. 1
- `winbuild_plan.py`: The Windows AssetBundle build PLAN. Read-only on every input; writes SetupWork/build/
- `winbuild_survey.py`: Read-only cross-check for the Windows bundle build
- `wwise.py`: Stage wwise: install the Wwise Unity Integration 2019.2.5.1831 files from the user's own Launcher integration (Audiokinetic's files are not shipped with this repository)
- `wwise_settings.py`: Create fresh Wwise settings through the builder's installed SDK; preserve existing audio configuration
