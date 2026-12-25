# The Universal Render Pipeline port

Lustre on Unity 7000.0.0b2 renders with the Universal Render Pipeline (URP 17.7.0) instead of the built-in pipeline the game was made
for. The goal is the same picture as the built-in pipeline - the game's own shaders, recovered from the Switch build, its own
camera set-up and its own image effects - on the pipeline Unity keeps developing (upscalers, HDR output, render graph).
`BdspUrp.UseBuiltin` (menu BDSP > Render pipeline) refuses on Unity 7000 and newer, where the built-in pipeline renders black;
it remains only for older editors. Everything below only acts while a render pipeline asset is active (`PcPlatform.PcUrpCameras.Active`) and is compiled out of a Switch build.

Desktop players are CoreCLR and Vulkan only. The player a user runs, with its generated game code, is URP only: the edit layer's
methods have no built-in-pipeline branch. The recovered shaders
described here are the ones phone builds use (setup stage `base`); desktop players convert the shaders from the user's own
programs at first start ([SHADER_CONVERTER.md](cleanroom/SHADER_CONVERTER.md)).

## Set-up

- `Packages/manifest.json` lists `com.unity.render-pipelines.universal`; `setup/stages/shaders.py` sees it and installs the
  recovered shaders in their URP form (below).
- `BdspUrp.Use` (`Assets/Editor/BdspUrp`) writes `Assets/RenderPipeline/BdspUrp.asset` + `BdspUrpRenderer.asset` with the
  game's built-in quality settings (soft shadows of the main light, 2048 map, no MSAA, LDR, depth and opaque textures) and
  the renderer features *Screen Space Shadows* and `PcPlatform.PcGameRendererFeature` (Lustre.Player: it creates the game
  assembly's `PcPlatform.PcUrpCameraFeature` and passes the renderer's calls on), and makes them the active pipeline.
- `BdspWinBuild` translates the shipped shader-variant collection for URP (ForwardBase -> the SRP pass type,
  SHADOWS_SCREEN -> _MAIN_LIGHT_SHADOWS_SCREEN, ShadowCaster variants also for the DepthOnly copies). Untranslated, every
  forward entry is refused and the build compiles only what materials in the shaders bundle use.

## The shaders (`setup/stages/shaders.py`, URP_TAGS / for_pipeline)

| Built-in | URP |
|---|---|
| pass tag ForwardBase, SHADOWCASTER | UniversalForward, ShadowCaster |
| `_ShadowMapTexture` / SHADOWS_SCREEN (collected screen shadows) | `_ScreenSpaceShadowmapTexture` / `_MAIN_LIGHT_SHADOWS_SCREEN` |
| camera depth texture drawn with the ShadowCaster pass | a DepthOnly copy of every ShadowCaster pass (URP's depth pre-pass) |
| a renderer with Receive Shadows off gets the program without SHADOWS_SCREEN | bit 31 of its rendering-layer mask (baked into the prefabs / scenes); the shadow lookup reads lit for it (`unity_RenderingLayer.x`) |
| GrabPass `_BackgroundTexture` in the water shaders | URP's opaque texture; the ripple plane around the player (WaterInteraction, queue 3001) gets a copy of its own with the sea (queue 3000) in it (`PcWaterGrab`), as the GrabPass had |
| GrabPass in Battle/Encount01-02, UI/Blur (full-screen effects) | `_PcScreenGrab`, the compositor's finished picture (or a demo camera's, `SetScreenPicture`), v flipped; UI/Blur's second pass blurs through the first pass's taps, and both draw nothing at radius 0 or when the grab is not the picture under them (`_PcScreenGrabUnderUI`; overlay UI: `PcUiGrab`) |
| GrabPass that is never sampled (Map/Fog, Map/FlowMap) | removed |

Delphis/Map/Standard materials in cascade mode BlendUV1 (no keyword exists for it) get `_CASCADE_BLENDUV0`, the program the
built-in pipeline picked for them by closest match; URP's tie-break picked the black `_CASCADE_MASK` program.

`PcPlatform.PcBuiltinLighting` sets what the built-in pipeline set for a ForwardBase pass and URP does not: `_LightColor0`,
`_WorldSpaceLightPos0` from the main light, and the game's per-scene `QualitySettings.shadowDistance` / `shadowResolution`
onto the URP asset. `PcUrpCameraFeature` sets `unity_LightShadowBias` for the main light's shadow map the built-in way
(`-shadowBias x` the projection's depth per world unit, 1, 0) and back to 0 for everything else. The shadow map's raster
bias is URP's: the built-in pipeline drew it with a slope of 1 (captures), URP's fixed mode has 2.5
(`URPShadowBiasSettings` depth bias mode 0). Its slope-scale mode 1 gives 12.5 with the Medium filter: shadows then start
beside a post, a sign or a Poké Ball instead of under it.

## The cameras (`PcPlatform.PcUrpCameras`)

URP runs no camera command buffers, ignores `SetTargetBuffers`, calls no OnPreCull / OnPreRender / OnPostRender /
OnRenderImage / Camera.current, and does not allow `Camera.Render()` inside the frame. What uses those, and its URP form:

- **MultipleCameraCompositor / BattleMultipleCameraCompositor** - layer cameras become URP overlay cameras in the main
  camera's stack (no depth clear), the stack renders into the compositor's texture, depth copies become
  `_OpaqueDepthTexture` / `_GlobalDepthTexture` at the points the command buffers set them, and a pass copies the picture over
  the compositor camera before its opaques.
- **Camera messages** - OnPreCull and OnPreRender are sent to a camera's enabled scripts before it renders, OnPostRender after
  (PostProcessFilter's effect updates, CameraSortTragroups, RenderPriorityController, PcUiCameraScale, ...).
- **PostProcessFilter / BattlePostProcessFilter** (bloom, depth of field, FXAA and colour grading, the battle effects) - the
  game's own effect command buffers run after the compositor's main-camera stack (`AfterStack`); the compositor camera only
  copies that picture to the screen, so it is the same result.
- **OnRenderImage on a compositor camera** (AfterImage, FieldWazaCutInCapture) - run on the same picture after the effects.
  For SequenceCameraObject's colour filter, `PostEffects` calls `PcImageEffects.AddBattleBackground` on the base camera at `BeforeRenderingTransparents`. The completed camera stack stays untinted.
- **The 3D model views** (party, summary) - the reflection and model cameras become overlays on the background camera; the
  background snapshot, the reflection's OnRenderImage blend and its inverted culling are jobs.
- **MirrorPlane** (mirror floors, water reflections) - renders before the frame (`Application.onBeforeRender`) through a
  render request, for the camera that shows the mirror.

## Render scale and upscalers (`PcPlatform.PcUpscaling`, `PcFsr4`)

`render_scale=<0.33..1>|native_aa` and `upscaler=auto|dlss|fsr4|fsr3|fsr2|xess|metalfx|stp|fsr1|bilinear|point` (settings.ini
or `--set`). The Options row offers them as quality modes: Native (1, the default), Native AA, Ultra Quality 0.77, Quality 0.67,
Balanced 0.59, Performance 0.5, Ultra Performance 0.33. At Native nothing below happens. At Native AA the asset is put in upscaling
mode at render scale 1 and URP runs the temporal upscaler 1:1 as anti-aliasing (`PcUpscaling.NativeAA`; the game's FXAA then keeps
only its colour grade - `PcEffectOptions.IsOn`); a spatial choice there falls back to auto. There is no separate Anti-Aliasing row
any more: an old `anti_aliasing=<upscaler>` at render scale 1 is read once as `native_aa` with that upscaler and dropped. From Native
AA down:

- Unity's upscaler framework picks the first supported upscaler in the order DLSS, FSR 4, FSR 3, FSR 2, XeSS, MetalFX, STP, FSR 1
  (Lustre's `udpr.*` entries are put where Unity's would be). Unity's DLSS and XeSS size the render from their own quality mode
  (`GetResolutionInfo` Fixed), which would override the render scale: `PcUpscaling.QualityModes` gives their global options the
  mode of the scale in effect (DLSS under CustomScaling, so URP clamps the scale into DLSS's range for it). URP runs
  every upscaler but bilinear / point inside post-processing, which the game's cameras have off, so a compositor's main camera
  (the base of its stack) gets post-processing and the upscaler runs once on the finished scene. The game has no volumes, so
  post-processing adds only a neutral colour-grading pass. Other cameras (compositor, effect layers, mirrors, model views) are
  stretched without jitter.
- A temporal upscaler runs in the post-processing of the camera that has it on, not after the whole stack. Under FSR 4 a stack
  with active overlays therefore gets post-processing on its last active overlay (checked every frame): upscaling on the base
  would stretch the result again for the overlays, which draw the Pokemon in battle. PcFsr4 jitters the whole stack, since URP
  neither jitters nor renders motion vectors for a camera stack.
- Texture LOD: the recovered shaders sample with `_PcMipBias`, which PcUrpCameraFeature sets per camera: log2(scale), one level
  lower under a temporal upscaler. Without it a temporal upscaler cannot bring texture detail back.
- FSR 4 on Linux and Windows (`PcFsr4`, upscaler id `udpr.fsr4`): Unity's own FSR 4 is Direct3D 12 only and Lustre's players
  are Vulkan. The native plugin [`native/lustre_fsr4`](../native/lustre_fsr4/README.md) is preloaded (the player build adds it to
  the player's settings), gives Unity's Vulkan device what FSR 4 needs and records AMD's dispatch into Unity's command buffer.
  AMD's DLLs ship in `fsr4/` beside the executable and load natively on Windows and through ffx-vk-linux on Linux.
  `fsr4_model=lite` picks FSR 4 Lite: through ffx-vk-linux on Linux; on Windows the plugin answers AMD's DLLs' GPU question
  (D3DKMTQueryAdapterInfo, in their import tables only) with an integrated GPU's family, at start-up. `upscaler=fsr3` / `fsr2` are the same plugin with AMD's FSR 3.1.6 / 2.3.4.

## Motion and effects under temporal upscalers

- Per-object motion vectors: the `shaders` setup stage gives every opaque and cut-out recovered shader, and the Pokemon's Mitake
  shaders, URP's per-object motion pass, so characters, Pokemon and objects carry their own motion.
- In the battle's overlay camera Unity once handed the Pokemon's motion draws an identity previous matrix (the cause is not
  known), and PcFsr4 draws those renderers again with URP's motion shader as an override material, with each renderer's own
  matrices (`LUSTRE_FSR4_CHARA_MV=0` turns this off, `LUSTRE_FSR4_MV_PROBE=1` logs the motion). In player builds that redraw does
  not run: nothing references URP's shader, so the build leaves it out ("URP's motion vector shader not found" in the log). A b2
  player measured on 2026-12-19 did not need it: no pixel off by more than 4 px in the battle's idle moments.
- Sharpness: AMD's sharpening defaults to 0.5 (`fsr4_sharpness`, Options > Sharpness). FSR is given the real time between frames.
- Effects above 1: URP's post-processing clamps to 1, but the game's additive effects go above 1 and its bloom makes their glow
  from that. `PcPostOverflow` takes the part above 1 before post-processing and adds it back at the end.
- FSR 4 reactive mask (battle): AMD's generator, from the colour before the effect camera's transparents and the colour before
  the upscale (`fsr4_reactive`).

## UI blur

The starter briefcase blurs as made. The Poketch Day-Care Checker's blur sits on an overlay canvas, which URP draws after every
camera; while it runs, `PcPlatform.PcUiGrab` renders that canvas into a texture each frame with a hidden camera and publishes it
as the grab.

## Testing helpers

- `BDSP_BUNDLE_SUBSET=<file>` builds only the bundles listed in the file, one per line, and their dependencies, in minutes
  instead of a full build; a run with `bundle_log=1` logs the bundle names it loads.
- The input driver's `gpucapture <name>` step writes a RenderDoc capture when the player runs under `renderdoccmd capture`.
- `clock=HH:MM` freezes the time of day.

## Known limits

- STP at render scale 0.5 shows a dot pattern on shadows that move over still ground; it has no motion vectors for them and takes
  no reactive mask. At 0.67 it is nearly gone, and FSR does not show it.
- HDR output is Linux's own encode only; Unity's Windows path is not offered in gamma colour space.
