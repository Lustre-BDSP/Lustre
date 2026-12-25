#if !SWITCH
// PC platform layer: the Brightness and Reduce Flashing options (PcQualityOptions, Display page).
//
// Both act on each 3D view's finished picture (the field, battles, the menus' 3D views - every camera stack the game's image
// effects run on: PcImageEffects calls Record after the game's effects); the 2D menus and text keep their colours.
//   Brightness        -2 .. +2: a gamma curve on the picture (black and white stay, the mid-tones darker / brighter):
//                     out = in ^ exponent, exponents 1.25, 1.12, 1 (the original: no pass at all), 0.89, 0.8
//   Reduce Flashing   On: above a mean brightness of Floor the picture's mean may rise only so fast (Rise per second): a move's
//                     full-screen white flash (Flash: mean 0.58 -> 0.98 in 0.4 s) is held back to a dimmer, slower change; darker
//                     frames, dark scenes and fades from black pass unchanged. Off (the original): no pass at all.
// Shader Resources/PcScreenAdjust (ours). The limiter keeps its previous mean per stack in a 1x1 texture (two, swapped per frame).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace PcPlatform
{
    public static class PcScreenAdjust
    {
        static readonly float[] Exponents = { 1.25f, 1.12f, 1f, 0.89f, 0.8f };
        public const int BrightnessDefault = 2;
        const float Rise = 0.25f;                   // mean luminance (0..1) per second the limited picture may rise by above Floor
        const float Floor = 0.5f;                   // (below it nothing is limited: fades from black, dark scenes)

        static float exponent = 1f;
        static bool limit;
        /// <summary>The player asked for less flashing: moving light keeps calm.</summary>
        public static bool ReduceFlashing => limit;
        static Material material;
        static bool warned;

        public static void Set(int brightness, bool reduceFlashing)
        {
            float e = Exponents[Mathf.Clamp(brightness, 0, Exponents.Length - 1)];
            if (e == exponent && reduceFlashing == limit)
                return;
            exponent = e;
            limit = reduceFlashing;
            UnityEngine.Debug.Log("[PcPlatform] screen adjust: brightness exponent " + exponent.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", reduce flashing " + (limit ? "on" : "off"));
        }

        sealed class History
        {
            public RenderTexture a, b;
            public int frame = -100;
        }

        static readonly Dictionary<Camera, History> histories = new Dictionary<Camera, History>();
        static readonly List<Camera> gone = new List<Camera>();
        static readonly int HistoryId = Shader.PropertyToID("_PcHistory"), MeanId = Shader.PropertyToID("_PcMean"),
            RiseId = Shader.PropertyToID("_PcRise"), FloorId = Shader.PropertyToID("_PcFloor"), ExponentId = Shader.PropertyToID("_PcExponent"), LimitId = Shader.PropertyToID("_PcLimit");

        internal static void Record(Camera stackBase, PcEffectFrame frame)
        {
            if (exponent == 1f && !limit)
                return;                               // the original: nothing drawn
            if (material == null)
            {
                var shader = Resources.Load<Shader>("PcScreenAdjust");
                if (shader == null || !shader.isSupported)
                {
                    if (!warned)
                        UnityEngine.Debug.LogWarning("[PcPlatform] screen adjust: Resources/PcScreenAdjust shader missing");
                    warned = true;
                    return;
                }
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            var copy = frame.TemporaryLikePicture("Lustre screen adjust copy", FilterMode.Bilinear);
            frame.Copy(frame.Picture, copy);
            float e = exponent;
            TextureHandle mean = TextureHandle.nullHandle;
            float on = 0f;
            if (limit && stackBase != null)
            {
                var h = HistoryOf(stackBase);
                bool fresh = Time.frameCount - h.frame > 2;        // (a stack not drawn lately: no history to limit against; rise 1000 tells the shader)
                h.frame = Time.frameCount;
                var prev = frame.Import(h.a);
                mean = frame.Import(h.b);
                float rise = fresh ? 1000f : Rise * Mathf.Max(Time.unscaledDeltaTime, 1f / 240f);
                frame.BlitPass(copy, mean, material, 0, new[] { prev }, new[] { HistoryId }, cmd =>
                {
                    cmd.SetGlobalFloat(RiseId, rise);
                    cmd.SetGlobalFloat(FloorId, Floor);
                    cmd.SetGlobalFloat(LimitId, 1f);
                });
                var t = h.a; h.a = h.b; h.b = t;                       // (this frame's limited mean: next frame's history)
                on = 1f;
            }
            frame.BlitPass(copy, frame.Picture, material, 1, mean.IsValid() ? new[] { mean } : null, mean.IsValid() ? new[] { MeanId } : null, cmd =>
            {
                cmd.SetGlobalFloat(ExponentId, e);
                cmd.SetGlobalFloat(LimitId, on);
            });
        }

        // ---- the same on a stack whose effects are camera command buffers (PcUrpCameras.RunAfterStack: the uDPR-source player's
        // effects), after them, on the stack's target texture
        sealed class Targets
        {
            public RenderTexture copy;
            public RTHandle copyHandle, targetHandle, aHandle, bHandle;
            public RenderTexture target;
        }

        static readonly Dictionary<Camera, Targets> targets = new Dictionary<Camera, Targets>();
        static CommandBuffer cmdBuffer;

        internal static void AfterStack(Camera stackBase, System.Action<CommandBuffer> execute)
        {
            if (exponent == 1f && !limit)
                return;
            var target = stackBase.targetTexture;
            if (target == null || !EnsureMaterial())
                return;
            if (!targets.TryGetValue(stackBase, out var t))
            {
                PruneTargets();
                targets[stackBase] = t = new Targets();
            }
            if (t.target != target || t.copy == null || t.copy.width != target.width || t.copy.height != target.height)
            {
                t.targetHandle?.Release();
                t.copyHandle?.Release();
                if (t.copy != null)
                    Object.Destroy(t.copy);
                t.target = target;
                t.copy = new RenderTexture(target.width, target.height, 0, target.graphicsFormat == UnityEngine.Experimental.Rendering.GraphicsFormat.None
                    ? UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm : target.graphicsFormat, 0) { name = "Lustre screen adjust copy", hideFlags = HideFlags.HideAndDontSave };
                t.copy.Create();
                t.targetHandle = RTHandles.Alloc(target);
                t.copyHandle = RTHandles.Alloc(t.copy);
            }
            if (cmdBuffer == null)
                cmdBuffer = new CommandBuffer { name = "Lustre screen adjust" };
            var cmd = cmdBuffer;
            cmd.Clear();
            Blitter.BlitCameraTexture(cmd, t.targetHandle, t.copyHandle);
            float on = 0f;
            RTHandle mean = null;
            if (limit)
            {
                var h = HistoryOf(stackBase);
                bool fresh = Time.frameCount - h.frame > 2;
                h.frame = Time.frameCount;
                if (t.aHandle == null || t.aHandle.rt != h.a) { t.aHandle?.Release(); t.aHandle = RTHandles.Alloc(h.a); }
                if (t.bHandle == null || t.bHandle.rt != h.b) { t.bHandle?.Release(); t.bHandle = RTHandles.Alloc(h.b); }
                cmd.SetGlobalTexture(HistoryId, h.a);
                cmd.SetGlobalFloat(RiseId, fresh ? 1000f : Rise * Mathf.Max(Time.unscaledDeltaTime, 1f / 240f));
                cmd.SetGlobalFloat(FloorId, Floor);
                cmd.SetGlobalFloat(LimitId, 1f);
                Blitter.BlitCameraTexture(cmd, t.copyHandle, t.bHandle, material, 0);
                mean = t.bHandle;
                var x = h.a; h.a = h.b; h.b = x;
                var y = t.aHandle; t.aHandle = t.bHandle; t.bHandle = y;
                on = 1f;
            }
            if (mean != null)
                cmd.SetGlobalTexture(MeanId, mean);
            cmd.SetGlobalFloat(ExponentId, exponent);
            cmd.SetGlobalFloat(LimitId, on);
            Blitter.BlitCameraTexture(cmd, t.copyHandle, t.targetHandle, material, 1);
            execute(cmd);
        }

        // stacks whose camera is gone (a menu's 3D view closed): their wrappers released, the copies destroyed - never the game's own
        // target texture (the wrappers do not own it) - and their limiter history with them
        static void PruneTargets()
        {
            gone.Clear();
            foreach (var kv in targets)
                if (kv.Key == null)
                    gone.Add(kv.Key);
            foreach (var c in gone)
            {
                var t = targets[c];
                t.targetHandle?.Release();
                t.copyHandle?.Release();
                t.aHandle?.Release();
                t.bHandle?.Release();
                if (t.copy != null)
                    Object.Destroy(t.copy);
                targets.Remove(c);
                if (histories.TryGetValue(c, out var h))
                {
                    Release(h);
                    histories.Remove(c);
                }
            }
        }

        static bool EnsureMaterial()
        {
            if (material != null)
                return true;
            var shader = Resources.Load<Shader>("PcScreenAdjust");
            if (shader == null || !shader.isSupported)
            {
                if (!warned)
                    UnityEngine.Debug.LogWarning("[PcPlatform] screen adjust: Resources/PcScreenAdjust shader missing");
                warned = true;
                return false;
            }
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        static History HistoryOf(Camera stackBase)
        {
            if (histories.Count > 8)
            {
                gone.Clear();
                foreach (var kv in histories)
                    if (kv.Key == null)
                        gone.Add(kv.Key);
                foreach (var c in gone)
                {
                    Release(histories[c]);
                    histories.Remove(c);
                }
            }
            if (!histories.TryGetValue(stackBase, out var h))
            {
                h = new History { a = Make(), b = Make() };
                histories[stackBase] = h;
            }
            return h;
        }

        static RenderTexture Make()
        {
            var rt = new RenderTexture(1, 1, 0, RenderTextureFormat.RGHalf) { name = "Lustre flash limiter", hideFlags = HideFlags.HideAndDontSave };
            rt.Create();
            return rt;
        }

        static void Release(History h)
        {
            if (h.a != null) Object.Destroy(h.a);
            if (h.b != null) Object.Destroy(h.b);
        }
    }
}
#endif
