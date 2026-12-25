#if !SWITCH
// PC platform layer: the game's image effects (Bloom, DepthOfField, Fxaa, RadialBlur, ColorFilter, ChromaticAberration,
// FeedbackBlur, BtlvPfx - SmartPoint.Rendering / Dpr.Rendering ImageEffectObject) as render-graph passes of the URP renderer
// feature. NOT shipped code (clean-room: the effects' own steps are the game's, re-expressed from specifications; this file is the
// host they record through. The bloom of Scarlet / Violet and of Legends Arceus came later, written after reading how those games do it).
//
// The shipped game built each effect's command buffer once (ImageEffectObject.Build) and the post-process filters attached the
// buffers to their camera (BeforeImageEffects / OnPostRender / AfterEverything). Under URP a render-graph pass cannot execute a
// prebuilt CommandBuffer, so the effects now RECORD their steps every frame into a PcEffectFrame:
//   PcImageEffects.Add(stackBase, record)    a chain: `record` is called every frame the camera stack whose base camera is
//                                            `stackBase` is drawn, after the stack has finished (the shipped buffers' point:
//                                            the finished picture, before the compositor copies it to the screen); chains of a
//                                            stack run in registration order
//   PcImageEffects.Remove(record)            unregisters (every entry of that delegate; safe at any time)
// The steps a chain records (PcEffectFrame) map one to one onto the shipped command-buffer commands:
//   Picture                  BuiltinRenderTextureType.CameraTarget: the stack's finished picture (the base camera's target
//                            texture; for a stack drawn to the screen, URP's camera colour before its final blit)
//   Import(rt)               a texture the game owns (a filter's temporaryRT, DepthOfField's blur textures, FeedbackBlur's
//                            delay buffer): once per frame, the same handle for every chain
//   Temporary(...)           CommandBuffer.GetTemporaryRT (a render-graph texture for this frame; contents undefined at first use)
//   Copy(src, dst)           CommandBuffer.Blit(src, dst) without a material: a render-graph blit pass (Blitter, bilinear)
//   Blit(src, dst, mat)      CommandBuffer.Blit(src, dst, mat): an unsafe pass recording the same legacy material blit (_MainTex
//                            and _MainTex_TexelSize = src, every pass of the material, its own vertex program on a full-screen
//                            quad). The game's image-effect shaders take a mesh quad and _MainTex, which Blitter's procedural
//                            draws do not provide, so a raster pass with Blitter cannot draw them unchanged.
//   BlitWithTexelSize(...)   the same draw with _MainTex_TexelSize given (FXAA Off: its taps all on the centre pixel, so only
//                            its colour grading remains - PcEffectOptions)
//   SetGlobalVector / SetGlobalTexture   the buffer's SetGlobal* commands, at that point of the sequence; a global texture
//                            stays readable for every later Blit of the frame (render-graph lifetimes cover it)
// The pass runs at AfterRendering (+10, after PcPostOverflow's) of the stack's LAST camera, on its final target; a stack drawn to the
// screen runs it before URP's final blit instead (AfterRenderingPostProcessing, the back buffer cannot be read: the after-stack
// runner's buffers ran there with CameraTarget = the back buffer - the poffin cooking screen came out solid white, bloom sampling
// a 4x4 default texture and FXAA writing white over the screen, suite_s80 / pfx_cook_frame20056.rdc). The
// after-stack runner's image effects (AfterImage, FieldWazaCutInCapture: PcUrpCameras.AfterStackImageEffect, endCameraRendering)
// still come after, as the built-in pipeline ran OnRenderImage after the BeforeImageEffects buffers.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    /// <summary>Where an effect step reads or writes: the shipped BuiltinRenderTextureType.CameraTarget (the stack's picture) or
    /// the effect's temporaryRT (the filter's intermediate texture). None: nothing (an effect that records nothing).</summary>
    public enum PcEffectTarget
    {
        None = 0,
        Picture = 1,
        Intermediate = 2,
    }

    public static class PcImageEffects
    {
        // The Z-A post chain option (Lustre extension): the Player's feature reads the option through this, every frame,
        // whatever the Bloom image effect's own setting; and whether the port's own anti-aliasing is on (Z-A's FXAA stays out then).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PlugIntoZaPost()
        {
            PcZaPostFeature.Option = () => PcGameOptions.On("mega.zapost");
            // the port's own anti-aliasing: the game's FXAA image effect (Options > Graphics; off under Native AA) or an upscaler
            PcZaPostFeature.OwnAntiAliasing = () => PcEffectOptions.IsOn(PcEffectKind.Fxaa) || PcUpscaling.Upscaling;
            // The Mega scene camera fit option (Lustre extension), read by PcMegaCamera every frame.
            PcMegaSequence.CameraFitOption = () => PcGameOptions.On("mega.camerafit");
            // The battle camera's step back for large battlers (Lustre extension, on by default), read every frame.
            PcBattleFraming.StepBackOption = () => PcGameOptions.On("battle.stepback") && !PcPhotoMode.Active;
            // The Scarlet/Violet move look option (Lustre extension, on by default), read by PcSvPost every frame.
            PcMegaSequence.SvLookOption = () => PcGameOptions.On("mega.svlook");
            // The game's language (MsgLangId) for the Ultra Sun Z cuts' move-name textures (code 91).
            PcMegaSequence.GameLanguage = () => PcStartMenuWords.Lang;
        }

        sealed class Entry
        {
            public Camera stackBase;
            public Action<PcEffectFrame> record;
            public bool background;
        }

        static readonly List<Entry> entries = new List<Entry>();
        static readonly List<Entry> run = new List<Entry>();          // this frame's copy (a chain may add / remove chains)
        static readonly Dictionary<RenderTexture, RTHandle> handles = new Dictionary<RenderTexture, RTHandle>();
        static readonly List<RenderTexture> deadHandles = new List<RenderTexture>();
        static PcImageEffectPass toTarget, toScreen, background;

        public static void Add(Camera stackBase, Action<PcEffectFrame> record)
        {
            if (stackBase != null && record != null)
                entries.Add(new Entry { stackBase = stackBase, record = record });
        }

        // EffSpBackCol darkens the battle scene behind the move. Tinting
        // the completed stack also blacks out the attack when alpha is one.
        public static void AddBattleBackground(Camera stackBase, Action<PcEffectFrame> record)
        {
            if (stackBase != null && record != null)
                entries.Add(new Entry { stackBase = stackBase, record = record, background = true });
        }

        public static void Remove(Action<PcEffectFrame> record)
        {
            if (record != null)
                entries.RemoveAll(e => e.record == record);
        }

        internal static bool HasChains(Camera stackBase) => stackBase != null && Has(stackBase);

        static bool Has(Camera stackBase)
        {
            foreach (var e in entries)
                if (e.stackBase == stackBase)
                    return true;
            return false;
        }

        // PcUrpCameraFeature.AddRenderPasses: the pass on the last camera of a stack that has chains
        internal static void Enqueue(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (entries.Count == 0 && !PcMegaSequence.SvPostActive)
                return;
            entries.RemoveAll(e => e.stackBase == null);       // cameras destroyed with their scene
            if (renderingData.cameraData.renderType == CameraRenderType.Base)
            {
                foreach (var entry in entries)
                {
                    if (!entry.background || entry.stackBase != renderingData.cameraData.camera)
                        continue;
                    background ??= new PcImageEffectPass(true)
                    {
                        renderPassEvent = RenderPassEvent.BeforeRenderingTransparents,
                        requiresIntermediateTexture = true,
                        backgroundOnly = true
                    };
                    background.stackBase = entry.stackBase;
                    renderer.EnqueuePass(background);
                    break;
                }
            }
            if (!renderingData.cameraData.resolveFinalTarget)
                return;                                          // not the stack's last camera
            var camera = renderingData.cameraData.camera;
            var stackBase = renderingData.cameraData.renderType == CameraRenderType.Overlay ? renderingData.cameraData.baseCamera : camera;
            // (a Scarlet/Violet move's screen effects draw in this pass too, also on a stack with no chain of the game's)
            if (stackBase == null || !Has(stackBase) && PcMegaSequence.SvPostPasses(stackBase) == null &&
                PcMegaSequence.SceneBlurImageEffect(stackBase) == null)
                return;
            bool screen = stackBase.targetTexture == null;
            if (toTarget == null)
            {
                toTarget = new PcImageEffectPass(false) { renderPassEvent = RenderPassEvent.AfterRendering + 10 };
                toScreen = new PcImageEffectPass(true) { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing, requiresIntermediateTexture = true };
            }
            var pass = screen ? toScreen : toTarget;
            pass.stackBase = stackBase;
            renderer.EnqueuePass(pass);
        }

        // the chains of `stackBase`, in registration order (a copy: one may remove itself or others while it records)
        internal static void Record(Camera stackBase, PcEffectFrame frame, bool backgroundOnly)
        {
            run.Clear();
            foreach (var e in entries)
                if (e.stackBase == stackBase && e.background == backgroundOnly)
                    run.Add(e);
            foreach (var e in run)
            {
                if (!entries.Contains(e))
                    continue;
                try
                {
                    e.record(frame);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogException(ex);
                }
            }
            run.Clear();
            if (backgroundOnly) return;
            try
            {
                // A Z-A scene's radial blur (Mega Evolution, Primal Reversion, Battle Bond) when the Z-A post chain does not draw
                // it: at half size, copied up (PcMegaSequence.SceneBlurImageEffect)
                var scene = PcMegaSequence.SceneBlurImageEffect(stackBase);
                if (scene != null)
                {
                    var half = frame.Temporary("Z-A radial blur", Mathf.Max(1, frame.PictureWidth / PcMegaSequence.SceneBlurDivisor),
                        Mathf.Max(1, frame.PictureHeight / PcMegaSequence.SceneBlurDivisor), RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);
                    frame.Blit(frame.Picture, half, scene);
                    frame.Copy(half, frame.Picture);
                    PcMegaSequence.SceneBlurDrawn();
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
            }
            try
            {
                // Fallback for an older bundle, disabled bloom or a different camera stack.
                var passes = frame.SvFiltersDrawn ? null : PcMegaSequence.SvPostPasses(stackBase);
                if (passes != null)
                {
                    foreach (var pass in passes)
                        frame.Blit(frame.Picture, frame.Picture, pass);
                    PcMegaSequence.SvPostDrawn();
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
            }
            try
            {
                PcScreenAdjust.Record(stackBase, frame);      // (the Brightness / Reduce Flashing options: after the game's effects)
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
            }
        }

        // one RTHandle per game texture (the texture stays the game's: only the handle is released with it)
        internal static RTHandle Handle(RenderTexture texture)
        {
            if (handles.Count > 0)
            {
                foreach (var kv in handles)
                    if (kv.Key == null)
                        deadHandles.Add(kv.Key);
                foreach (var dead in deadHandles)
                {
                    handles[dead]?.Release();
                    handles.Remove(dead);
                }
                deadHandles.Clear();
            }
            if (!handles.TryGetValue(texture, out var handle) || handle == null || handle.rt != texture)
            {
                handle?.Release();
                handle = RTHandles.Alloc(texture);
                handles[texture] = handle;
            }
            return handle;
        }
    }

    // Leave the final fog pass in place. The transformation supplies its own
    // blur and composite, so the five ordinary glow levels must stay black.
    // That glow and its exposure meter are Lustre fits around Z-A's values (PcMegaSequence.PrepareBloom /
    // AdvanceMeter); Z-A's own programs draw instead under the mega.zapost option.
    internal static class BattleBloom
    {
        public static bool UsePyramid(bool enabled, PcEffectFrame frame, TextureHandle source)
        {
            // Z-A's own bloom, lens flares and tone mapping draw this picture after the image effects (PcZaPostFeature,
            // enqueued for this frame before the effects record): neither bloom runs.
            if (PcZaPostFeature.Enqueued(frame.Camera) || PcMegaSequence.GalarBloomDrawn(frame.Camera)) return false;
            if (!enabled) return false;
            if (PcMegaSequence.HisuiGlow(frame.Camera) is PcHisuiGlow hisui)
            {
                HisuiBloom(frame, hisui, source);
                return false;
            }
            var passes = PcMegaSequence.BloomPasses(frame.Camera);
            if (passes == null) return true;
            int width = Mathf.Max(1, frame.PictureWidth / 4);
            int height = Mathf.Max(1, frame.PictureHeight / 4);
            var a = frame.Temporary("Battle glow", width, height, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);
            var b = frame.Temporary("Battle blur", width, height, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);
            frame.Blit(source, a, passes[0]);
            a = frame.Finite(a);
            if (PcMegaSequence.IsSvBloom(passes))
            {
                a = VioletBloom(frame, passes, a, b, width, height, 6);
                var stars = PcMegaSequence.StarPasses(passes, frame.PictureWidth, frame.PictureHeight, out float intensity);
                if (stars != null)
                {
                    // Violet's program names the *accumulated* light RT_BloomSourceHalf
                    // and uses the same quarter viewport for the star draws.
                    // Keep the prepared source separate from the SrcAlpha One sum.
                    var prepared = Light(frame, "Star prepare", width, height);
                    var ray = Light(frame, "Star ray", width, height);
                    var sum = Light(frame, "Star sum", width, height);
                    frame.Blit(a, prepared, stars[0]);
                    for (int i = 1; i < stars.Length; i += 2)
                    {
                        frame.Blit(prepared, b, stars[i]);
                        frame.Blit(b, ray, stars[i + 1]);
                        frame.BlitAddScaled(a, ray, sum, intensity);
                        (sum, a) = (a, sum);
                    }
                }
            }
            else
            {
                var meter = passes.Length > 4 ? PcMegaSequence.AdvanceMeter(frame.Camera) : null;
                if (meter != null) frame.Blit(a, frame.Import(meter), passes[4]);
                frame.Blit(a, b, passes[1]);
                frame.Blit(b, a, passes[2]);
            }
            frame.SetGlobalTexture(Shader.PropertyToID("_LustreBloomLight"), a);
            var filters = PcMegaSequence.SvLinearFilters(frame.Camera, passes, out var compose, out var grade);
            if (filters == null)
                frame.Blit(source, source, passes[3]);
            else
            {
                // Violet shifts the red/green samples in its tonemap before
                // the LUT lookup. Keep the composite and radial blur in HDR
                // until those samples have been assembled.
                var picture = Light(frame, "SV linear composite", frame.PictureWidth, frame.PictureHeight);
                var next = Light(frame, "SV linear filter", frame.PictureWidth, frame.PictureHeight);
                frame.Blit(source, picture, compose);
                foreach (var filter in filters)
                {
                    if (PcMegaSequence.SvRadialStages(filter, frame.PictureWidth, frame.PictureHeight,
                        out var blur, out var resolve, out var size))
                    {
                        var radial = Light(frame, "SV radial blur", size.x, size.y);
                        frame.Blit(picture, radial, blur);
                        frame.SetGlobalTexture(Shader.PropertyToID("_SvRadialHalf"), radial);
                        frame.Blit(picture, next, resolve);
                    }
                    else frame.Blit(picture, next, filter);
                    (picture, next) = (next, picture);
                }
                frame.Blit(picture, source, grade);
                frame.SvFiltersDrawn = true;
                PcMegaSequence.SvPostDrawn();
            }
            return false;
        }

        static TextureHandle Light(PcEffectFrame frame, string name, int width, int height) =>
            frame.Temporary(name, width, height, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear);

        // Legends Arceus halves the prepared picture five more times, blurs each
        // of those, then adds the smaller ones back up (PcConvert.HisuiLook).
        static void HisuiBloom(PcEffectFrame frame, PcHisuiGlow glow, TextureHandle source)
        {
            int cut = PcHisuiGlow.Halvings(frame.PictureHeight);
            int Width(int level) => Mathf.Max(1, frame.PictureWidth >> level);
            int Height(int level) => Mathf.Max(1, frame.PictureHeight >> level);
            var levels = new TextureHandle[PcHisuiGlow.Last + 1];
            var picture = Light(frame, "Hisui picture", Width(1), Height(1));
            frame.Blit(source, picture, glow.Prepare);
            picture = frame.Finite(picture);
            for (int i = 2; i <= cut; i++)
            {
                var half = Light(frame, "Hisui picture", Width(i), Height(i));
                frame.Copy(picture, half);
                picture = half;
            }
            levels[1] = picture;
            for (int i = PcHisuiGlow.First; i <= PcHisuiGlow.Last; i++)
            {
                levels[i] = Light(frame, "Hisui glow", Width(cut + i - 1), Height(cut + i - 1));
                frame.Copy(levels[i - 1], levels[i]);
            }
            for (int i = PcHisuiGlow.First; i <= PcHisuiGlow.Last; i++)
            {
                var blur = Light(frame, "Hisui blur", Width(cut + i - 1), Height(cut + i - 1));
                frame.Blit(levels[i], blur, glow.Vertical[i]);
                frame.Blit(blur, levels[i], glow.Horizontal[i]);
            }
            var sum = levels[PcHisuiGlow.Last];
            for (int i = PcHisuiGlow.Last; i >= PcHisuiGlow.First; i--)
            {
                var next = Light(frame, "Hisui sum", Width(cut + i - 2), Height(cut + i - 2));
                frame.SetGlobalTexture(PcHisuiGlow.Larger, levels[i - 1]);
                frame.Blit(sum, next, glow.Up[i]);
                sum = next;
            }
            frame.SetGlobalTexture(PcHisuiGlow.Glow, sum);
            frame.SetGlobalTexture(PcHisuiGlow.Picture, picture);
            frame.Blit(source, source, glow.Composite);
        }

        // Violet allocates seven levels, quarter resolution down to 1/256.
        // For the bloom output, levels 6 through 2 read the previous level and 1
        // reads black. Skip 0, which only feeds the histogram. Only the
        // first reduction clamps. Vertical Gaussian target 2 adds the smaller light
        // after applying the local threshold, without re-thresholding the sum.
        static TextureHandle VioletBloom(PcEffectFrame frame, Material[] passes, TextureHandle input,
            TextureHandle horizontal, int width, int height, int level)
        {
            TextureHandle smaller = default;
            if (level > 1)
            {
                int w = Mathf.Max(1, width / 2), h = Mathf.Max(1, height / 2);
                var down = Light(frame, "SV bloom downsample", w, h);
                frame.Copy(input, down);
                smaller = VioletBloom(frame, passes, down, Light(frame, "SV bloom horizontal", w, h), w, h, level - 1);
            }
            frame.Blit(input, horizontal, passes[1]);
            frame.Blit(horizontal, input, passes[2]);
            if (level == 1) return input;
            var result = Light(frame, "SV bloom sum", width, height);
            frame.BlitAddScaled(input, smaller, result, 1f);
            return result;
        }
    }

    // What one stack's chains record into, this frame (see PcImageEffects).
    public sealed class PcEffectFrame
    {
        internal RenderGraph graph;
        internal bool SvFiltersDrawn;
        readonly Dictionary<RenderTexture, TextureHandle> imported = new Dictionary<RenderTexture, TextureHandle>();
        readonly List<TextureHandle> globals = new List<TextureHandle>();     // global textures set this frame

        /// <summary>The base camera of the stack whose picture this is.</summary>
        public Camera Camera { get; internal set; }

        /// <summary>The stack's finished picture (the shipped CameraTarget). Read and written by the chains.</summary>
        public TextureHandle Picture { get; internal set; }

        public int PictureWidth { get; internal set; }
        public int PictureHeight { get; internal set; }

        /// <summary>A black texture (render-graph default resource).</summary>
        public TextureHandle Black => graph.defaultResources.blackTexture;

        internal void Begin(RenderGraph renderGraph, Camera stackBase, TextureHandle picture)
        {
            graph = renderGraph;
            SvFiltersDrawn = false;
            Camera = stackBase;
            Picture = picture;
            var desc = renderGraph.GetTextureDesc(picture);
            PictureWidth = desc.width;
            PictureHeight = desc.height;
            imported.Clear();
            globals.Clear();
        }

        internal void End()
        {
            graph = null;
            imported.Clear();
            globals.Clear();
        }

        /// <summary>A texture the game owns (created first if it is not): the same handle for the whole frame. Null: an invalid
        /// handle.</summary>
        public TextureHandle Import(RenderTexture texture)
        {
            if (texture == null)
                return TextureHandle.nullHandle;
            if (imported.TryGetValue(texture, out var h))
                return h;
            if (!texture.IsCreated())
                texture.Create();
            h = graph.ImportTexture(PcImageEffects.Handle(texture));
            imported[texture] = h;
            return h;
        }

        /// <summary>CommandBuffer.GetTemporaryRT(name, width, height, 0, filter, format): a texture for this frame, no depth, clamped,
        /// no mips or MSAA; a width or height of 0 or less is the picture's. The format as GetTemporaryRT reads it (readWrite
        /// Default: sRGB only in a linear-colour project).</summary>
        public TextureHandle Temporary(string name, int width, int height, RenderTextureFormat format, FilterMode filter)
        {
            var desc = new TextureDesc(width > 0 ? width : PictureWidth, height > 0 ? height : PictureHeight)
            {
                name = name,
                format = GraphicsFormatUtility.GetGraphicsFormat(format, RenderTextureReadWrite.Default),
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
                msaaSamples = MSAASamples.None,
                useMipMap = false,
                clearBuffer = false,
            };
            return graph.CreateTexture(desc);
        }

        /// <summary>A frame texture of the picture's size AND format (HDR when the picture is; no depth, clamped, no mips or MSAA):
        /// ColorFilter's copy of the picture (a tint must not clamp the picture's values above 1).</summary>
        public TextureHandle TemporaryLikePicture(string name, FilterMode filter)
        {
            var desc = graph.GetTextureDesc(Picture);
            var d = new TextureDesc(PictureWidth, PictureHeight)
            {
                name = name,
                // the imported picture's desc.format is its DEPTH format when the target
                // texture has a depth buffer (battle: D32S8) - the tint then sampled a depth texture (black); its colour format instead
                format = PcPictureColorFormat(desc.format),
                filterMode = filter,
                wrapMode = TextureWrapMode.Clamp,
                msaaSamples = MSAASamples.None,
                useMipMap = false,
                clearBuffer = false,
            };
            return graph.CreateTexture(d);
        }

        GraphicsFormat PcPictureColorFormat(GraphicsFormat f)
        {
            if (GraphicsFormatUtility.IsDepthFormat(f) || GraphicsFormatUtility.IsStencilFormat(f))
                return Camera != null && Camera.targetTexture != null ? Camera.targetTexture.graphicsFormat : GraphicsFormat.B10G11R11_UFloatPack32;
            return f;
        }

        /// <summary>CommandBuffer.Blit(source, destination) without a material: the whole source over the whole destination,
        /// bilinear.</summary>
        public void Copy(TextureHandle source, TextureHandle destination)
        {
            if (!source.IsValid() || !destination.IsValid() || source == destination)
                return;                                             // (a copy onto itself changes nothing: no draw)
            // AddBlitPass from the imported Picture sampled a 1x1 default texture and left the
            // destination unchanged (RenderDoc: FXAA's Picture -> Intermediate copy kept Bloom's output, the DoF composite was lost)
            // - the shipped CommandBuffer.Blit(src, dst) in an unsafe pass instead
            using (var builder = graph.AddUnsafePass<BlitData>("Lustre image effect copy", out var data))
            {
                data.source = source;
                data.destination = destination;
                builder.UseTexture(source, AccessFlags.Read);
                builder.UseTexture(destination, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((BlitData d, UnsafeGraphContext ctx) =>
                    CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).Blit(d.source, d.destination));
            }
        }

        // a frame copy of t (its size and colour format) to read from where t is also the target
        static Material finiteMaterial;
        static bool finiteWarned;

        /// <summary>The same picture without infinite or invalid values (Resources/PcFinite.shader; bit for bit the same where it is healthy):
        /// for a bloom's first level, whose blurs would spread one such pixel over the screen. `t` itself when the shader is missing.</summary>
        public TextureHandle Finite(TextureHandle t)
        {
            if (!t.IsValid())
                return t;
            if (finiteMaterial == null)
            {
                var shader = Resources.Load<Shader>("PcFinite");
                if (shader == null || !shader.isSupported)
                {
                    if (!finiteWarned)
                        UnityEngine.Debug.LogWarning("[PcPlatform] image effects: Resources/PcFinite shader missing");
                    finiteWarned = true;
                    return t;
                }
                finiteMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            var desc = graph.GetTextureDesc(t);
            desc.name = "Lustre finite";
            desc.clearBuffer = false;
            var clean = graph.CreateTexture(desc);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(t, clean, finiteMaterial, 0), "Lustre finite values only");
            return clean;
        }

        TextureHandle StagedCopy(TextureHandle t, string name)
        {
            TextureHandle copy;
            if (t == Picture)
                copy = TemporaryLikePicture(name, FilterMode.Bilinear);
            else
            {
                var desc = graph.GetTextureDesc(t);
                desc.name = name;
                desc.format = PcPictureColorFormat(desc.format);
                desc.clearBuffer = false;
                copy = graph.CreateTexture(desc);
            }
            Copy(t, copy);
            return copy;
        }

        sealed class BlitData
        {
            public TextureHandle source, destination;
            public Material material;
        }

        sealed class GlobalData
        {
            public int id;
            public Vector4 vector;
            public TextureHandle texture;
            public bool isTexture;
        }

        /// <summary>CommandBuffer.Blit(source, destination, material): the legacy material blit (see PcImageEffects).</summary>
        public void Blit(TextureHandle source, TextureHandle destination, Material material)
        {
            if (!source.IsValid() || !destination.IsValid() || material == null)
                return;
            if (source == destination)
                source = StagedCopy(source, "Lustre image effect blit source");   // (a draw must not sample its own target)
            using (var builder = graph.AddUnsafePass<BlitData>("Lustre image effect blit", out var data))
            {
                data.source = source;
                data.destination = destination;
                data.material = material;
                if (source == destination)
                    builder.UseTexture(destination, AccessFlags.ReadWrite);
                else
                {
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.UseTexture(destination, AccessFlags.ReadWrite);
                }
                foreach (var g in globals)
                    if (g != source && g != destination)
                        builder.UseTexture(g, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((BlitData d, UnsafeGraphContext ctx) =>
                    CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).Blit(d.source, d.destination, d.material));
            }
        }

        sealed class TexelBlitData
        {
            public TextureHandle source, destination;
            public Material material;
            public Vector4 texelSize;
        }

        static readonly int MainTex = Shader.PropertyToID("_MainTex");
        static readonly int MainTexTexelSize = Shader.PropertyToID("_MainTex_TexelSize");
        static MaterialPropertyBlock texelProps;
        static Mesh quad;

        // the legacy blit's quad: (0,0)-(1,1) with the same uv, drawn under an orthographic 0..1 projection (GL.LoadOrtho)
        static Mesh Quad()
        {
            if (quad != null)
                return quad;
            quad = new Mesh { name = "Lustre image effect quad", hideFlags = HideFlags.HideAndDontSave };
            quad.vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, 0f, 0f) };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.UploadMeshData(true);
            return quad;
        }

        /// <summary>Blit(source, destination, material), but the material sees `_MainTex_TexelSize` = texelSize instead of the
        /// source's own (pass 0, the legacy blit's quad and projection). FXAA with (0, 0, w, h): every tap is the centre pixel, so
        /// the anti-aliasing changes nothing and only the shader's colour grading remains (PcEffectOptions: FXAA Off).</summary>
        public void BlitWithTexelSize(TextureHandle source, TextureHandle destination, Material material, Vector4 texelSize)
        {
            if (!source.IsValid() || !destination.IsValid() || material == null || source == destination)
                return;
            using (var builder = graph.AddUnsafePass<TexelBlitData>("Lustre image effect blit (texel size)", out var data))
            {
                data.source = source;
                data.destination = destination;
                data.material = material;
                data.texelSize = texelSize;
                builder.UseTexture(source, AccessFlags.Read);
                builder.UseTexture(destination, AccessFlags.ReadWrite);
                foreach (var g in globals)
                    if (g != source && g != destination)
                        builder.UseTexture(g, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((TexelBlitData d, UnsafeGraphContext ctx) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    if (texelProps == null)
                        texelProps = new MaterialPropertyBlock();
                    texelProps.Clear();
                    texelProps.SetTexture(MainTex, (RenderTexture)d.source);
                    texelProps.SetVector(MainTexTexelSize, d.texelSize);      // (after SetTexture: the explicit value wins)
                    cmd.SetRenderTarget(d.destination);
                    // SetViewProjectionMatrices adjusts the projection for the device itself;
                    // the GPU matrix flipped the picture upside down (FXAA Off)
                    cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 100f));
                    cmd.DrawMesh(Quad(), Matrix4x4.identity, d.material, 0, 0, texelProps);   // (DrawMesh copies the block)
                });
            }
        }

        sealed class AddData
        {
            public TextureHandle source, addend, destination;
            public float scale;
            public Material material;
        }

        static readonly int AddendId = Shader.PropertyToID("_PcAddend");
        static readonly int AddScaleId = Shader.PropertyToID("_PcAddScale");
        static Material addMaterial;
        static bool addWarned;

        /// <summary>destination = source + scale x addend (rgba; one draw, float maths, both textures sampled bilinear and clamped
        /// at the destination pixel's texture coordinate). Shader Resources/PcAddScaled (ours). Nothing for an invalid handle or
        /// source == destination.</summary>
        public void BlitAddScaled(TextureHandle source, TextureHandle addend, TextureHandle destination, float scale)
        {
            if (!source.IsValid() || !addend.IsValid() || !destination.IsValid() || source == destination)
                return;
            if (addend == destination)
                addend = StagedCopy(addend, "Lustre image effect addend");     // (bound as _PcAddend while drawn into: a copy)
            if (addMaterial == null)
            {
                var shader = Resources.Load<Shader>("PcAddScaled");
                if (shader == null || !shader.isSupported)
                {
                    if (!addWarned)
                        UnityEngine.Debug.LogWarning("[PcPlatform] image effects: Resources/PcAddScaled shader missing");
                    addWarned = true;
                    return;
                }
                addMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            using (var builder = graph.AddUnsafePass<AddData>("Lustre image effect add", out var data))
            {
                data.source = source;
                data.addend = addend;
                data.destination = destination;
                data.scale = scale;
                data.material = addMaterial;
                builder.UseTexture(source, AccessFlags.Read);
                if (addend != source)
                    builder.UseTexture(addend, AccessFlags.Read);
                builder.UseTexture(destination, AccessFlags.Write);
                foreach (var g in globals)
                    if (g != source && g != addend && g != destination)
                        builder.UseTexture(g, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((AddData d, UnsafeGraphContext ctx) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    cmd.SetGlobalTexture(AddendId, d.addend);
                    cmd.SetGlobalFloat(AddScaleId, d.scale);
                    cmd.SetRenderTarget(d.destination);
                    Blitter.BlitTexture(cmd, (RTHandle)d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 0);
                });
            }
        }

        sealed class PassData
        {
            public TextureHandle source, destination;
            public TextureHandle[] reads;
            public int[] readIds;
            public Material material;
            public int pass;
            public Action<CommandBuffer> setup;
        }

        /// <summary>destination = `material`'s pass `pass` drawn over source (Blitter: _BlitTexture = source); `reads` are bound as
        /// global textures `readIds` first and `setup` sets the rest (ours: PcScreenAdjust).</summary>
        internal void BlitPass(TextureHandle source, TextureHandle destination, Material material, int pass, TextureHandle[] reads, int[] readIds,
            Action<CommandBuffer> setup)
        {
            if (!source.IsValid() || !destination.IsValid() || source == destination || material == null)
                return;
            using (var builder = graph.AddUnsafePass<PassData>("Lustre screen adjust", out var data))
            {
                data.source = source;
                data.destination = destination;
                data.reads = reads;
                data.readIds = readIds;
                data.material = material;
                data.pass = pass;
                data.setup = setup;
                builder.UseTexture(source, AccessFlags.Read);
                if (reads != null)
                    foreach (var r in reads)
                        if (r.IsValid() && r != source && r != destination)
                            builder.UseTexture(r, AccessFlags.Read);
                builder.UseTexture(destination, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((PassData d, UnsafeGraphContext ctx) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                    if (d.reads != null)
                        for (int i = 0; i < d.reads.Length; i++)
                            if (d.reads[i].IsValid())
                                cmd.SetGlobalTexture(d.readIds[i], d.reads[i]);
                    d.setup?.Invoke(cmd);
                    cmd.SetRenderTarget(d.destination);
                    Blitter.BlitTexture(cmd, (RTHandle)d.source, new Vector4(1f, 1f, 0f, 0f), d.material, d.pass);
                });
            }
        }

        /// <summary>CommandBuffer.SetGlobalVector(id, value), at this point of the sequence.</summary>
        public void SetGlobalVector(int id, Vector4 value)
        {
            AddGlobal(new GlobalData { id = id, vector = value });
        }

        /// <summary>CommandBuffer.SetGlobalTexture(id, texture), at this point of the sequence; the texture stays readable for the
        /// frame's later Blits.</summary>
        public void SetGlobalTexture(int id, TextureHandle texture)
        {
            if (!texture.IsValid())
                return;
            AddGlobal(new GlobalData { id = id, texture = texture, isTexture = true });
            if (!globals.Contains(texture))
                globals.Add(texture);
        }

        void AddGlobal(GlobalData g)
        {
            using (var builder = graph.AddUnsafePass<GlobalData>("Lustre image effect global", out var data))
            {
                data.id = g.id;
                data.vector = g.vector;
                data.texture = g.texture;
                data.isTexture = g.isTexture;
                if (g.isTexture)
                    builder.UseTexture(g.texture, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((GlobalData d, UnsafeGraphContext ctx) =>
                {
                    if (d.isTexture)
                        ctx.cmd.SetGlobalTexture(d.id, d.texture);
                    else
                        ctx.cmd.SetGlobalVector(d.id, d.vector);
                });
            }
        }
    }

    public sealed class PcImageEffectPass : ScriptableRenderPass
    {
        internal Camera stackBase;
        internal bool backgroundOnly;
        readonly bool screen;
        static readonly PcEffectFrame frame = new PcEffectFrame();
        static bool warned;

        public PcImageEffectPass(bool screen)
        {
            this.screen = screen;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (stackBase == null)
                return;
            var res = frameData.Get<UniversalResourceData>();
            TextureHandle picture;
            if (screen)
                picture = res.activeColorTexture;                    // before URP's final blit: the camera's colour
            else
                // the backbuffer-imported activeColorTexture has no descriptor
                // (GetTextureDesc throws, the camera's whole graph is dropped: black field) - import the target texture instead
                picture = renderGraph.ImportTexture(PcImageEffects.Handle(stackBase.targetTexture));
            if (!picture.IsValid())
            {
                if (!warned)
                    UnityEngine.Debug.LogWarning("[PcPlatform] image effects: no picture on '" + stackBase.name + "'");
                warned = true;
                return;
            }
            frame.Begin(renderGraph, stackBase, picture);
            try
            {
                PcImageEffects.Record(stackBase, frame, backgroundOnly);
            }
            finally
            {
                frame.End();
            }
        }
    }
}
#endif
