#if !SWITCH
// PC platform layer: what a long frame spent its time on, from Unity's own profiler markers - for players where no profiler can
// be attached (2026-11-28: the Pixel 9's start-up had frames of up to 5.9 s on a black screen; simpleperf needs a device setting).
// Off unless LUSTRE_FRAME_PROFILE=1 (Android: a line in args.txt). Development players only (the markers are
// recorded there): every time marker Unity offers at start gets a recorder; a frame over LUSTRE_FRAME_PROFILE_MS (default 250)
// logs its 14 most expensive markers ("[PcFrameProfile]"). Markers nest - a parent's time includes its children's.
using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace PcPlatform
{
    public class PcFrameProfile : MonoBehaviour
    {
        readonly List<KeyValuePair<string, ProfilerRecorder>> recs = new List<KeyValuePair<string, ProfilerRecorder>>();
        readonly List<KeyValuePair<string, long>> top = new List<KeyValuePair<string, long>>();
        float limitMs = 250f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (PcEnvironment.Get("FRAME_PROFILE") != "1")
                return;
            var go = new GameObject("PcFrameProfile");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PcFrameProfile>();
        }

        // LUSTRE_TEX_BENCH=1: what Unity says about ASTC 6x6 here and how long a 2048x2048 upload takes, ASTC 6x6 (linear / sRGB)
        // against RGBA32 - the start-up's long frames were all Async.UploadTexture / Gfx.CopyTextureData (Pixel 9, 2026-11-29)
        static void TexBench()
        {
            var fmts = new[] { UnityEngine.Experimental.Rendering.GraphicsFormat.RGBA_ASTC6X6_UNorm, UnityEngine.Experimental.Rendering.GraphicsFormat.RGBA_ASTC6X6_SRGB };
            foreach (var g in fmts)
                UnityEngine.Debug.Log("[PcTexBench] " + g + ": sample " + SystemInfo.IsFormatSupported(g, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Sample)
                    + ", SupportsTextureFormat(ASTC_6x6) " + SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_6x6));
            void Time(string what, TextureFormat f, bool linear, int bytes)
            {
                var data = new byte[bytes];
                new System.Random(1).NextBytes(data);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var t = new Texture2D(2048, 2048, f, false, linear);
                t.LoadRawTextureData(data);
                t.Apply(false, true);
                UnityEngine.Debug.Log("[PcTexBench] " + what + ": " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms (graphicsFormat " + t.graphicsFormat + ")");
                Destroy(t);
            }
            int astc = ((2048 + 5) / 6) * ((2048 + 5) / 6) * 16;
            for (int run = 0; run < 2; run++)
            {
                Time("ASTC 6x6 sRGB", TextureFormat.ASTC_6x6, false, astc);
                Time("ASTC 6x6 linear", TextureFormat.ASTC_6x6, true, astc);
                Time("RGBA32 sRGB", TextureFormat.RGBA32, false, 2048 * 2048 * 4);
            }
        }

        // LUSTRE_ETC2_BENCH=<folder> (2026-11-29): the converter's BC -> ETC2 path (Textures.Convert, every level) on the folder's
        // textures (.bin + .json, pushed into the app's files), one thread, three rounds: Mpx/s on this phone
        // in seconds, not a 6-minute conversion. Logs "[PcEtc2Bench]" (needs LUSTRE_FRAME_PROFILE=1 too: this component).
        static void Etc2Bench(string dir)
        {
            var items = new List<(byte[] data, int fmt, int w, int h, int mips, long px)>();
            foreach (var j in System.IO.Directory.GetFiles(dir, "*.json"))
            {
                var m = (Dictionary<string, object>)PcConvert.Json.Parse(System.IO.File.ReadAllText(j));
                int fmt = System.Convert.ToInt32(m["fmt"]), w = System.Convert.ToInt32(m["w"]), h = System.Convert.ToInt32(m["h"]), mips = System.Convert.ToInt32(m["mips"]);
                var data = System.IO.File.ReadAllBytes(System.IO.Path.ChangeExtension(j, ".bin"));
                long itemPx = 0;
                for (int l = 0; l < mips; l++) itemPx += (long)System.Math.Max(1, w >> l) * System.Math.Max(1, h >> l);
                items.Add((data, fmt, w, h, mips, itemPx));
            }
            for (int round = 0; round < 3; round++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                long bytes = 0, px = 0; int failed = 0;
                foreach (var it in items)
                {
                    try { bytes += PcConvert.Textures.Convert(it.fmt, it.w, it.h, it.mips, 1, it.data, true, false).data.Length; px += it.px; }
                    catch (System.Exception) { failed++; }      // (not in the Mpx/s: only what converted)
                }
                double s = sw.Elapsed.TotalSeconds;
                UnityEngine.Debug.Log($"[PcEtc2Bench] round {round}: {items.Count} textures, {px / 1e6:F1} Mpx in {s:F2} s = {px / 1e6 / s:F1} Mpx/s ({bytes} bytes out, {failed} failed)");
            }
        }

        void Awake()
        {
            string bench = PcEnvironment.Get("ETC2_BENCH");
            if (!string.IsNullOrEmpty(bench))
            {
                new System.Threading.Thread(() =>
                {
                    try { Etc2Bench(bench); } catch (System.Exception e) { UnityEngine.Debug.Log("[PcEtc2Bench] " + e.GetType().Name + ": " + e.Message); }
                    UnityEngine.Debug.Log("[PcEtc2Bench] done");
                }) { IsBackground = true, Name = "Lustre etc2 bench" }.Start();
            }
            if (PcEnvironment.Get("TEX_BENCH") == "1")
                try { TexBench(); } catch (System.Exception e) { UnityEngine.Debug.Log("[PcTexBench] " + e.GetType().Name + ": " + e.Message); }
            if (float.TryParse(PcEnvironment.Get("FRAME_PROFILE_MS"), out float ms) && ms > 0) limitMs = ms;
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds)
                    continue;
                string n = d.Name;
                if (n == "PlayerLoop" || n.StartsWith("Main Thread") || n == "EditorLoop")
                    continue;
                recs.Add(new KeyValuePair<string, ProfilerRecorder>(d.Category.Name + "/" + n, ProfilerRecorder.StartNew(d.Category, n, 1)));
            }
            UnityEngine.Debug.Log("[PcFrameProfile] recording " + recs.Count + " time markers; frames over " + limitMs + " ms are logged");
        }

        void LateUpdate()
        {
            float ms = Time.unscaledDeltaTime * 1000f;      // the frame that just ended - the recorders' last samples are its
            if (ms < limitMs)
                return;
            top.Clear();
            foreach (var kv in recs)
            {
                long v = kv.Value.LastValue;
                if (v >= 1_000_000) top.Add(new KeyValuePair<string, long>(kv.Key, v));      // 1 ms or more (the biggest 14 shown below)
            }
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new System.Text.StringBuilder("[PcFrameProfile] frame " + Time.frameCount + " " + ms.ToString("0") + " ms:");
            for (int i = 0; i < top.Count && i < 14; i++)
                sb.Append(" | ").Append(top[i].Key).Append(' ').Append((top[i].Value / 1_000_000).ToString()).Append(" ms");
            UnityEngine.Debug.Log(sb.ToString());
        }

        void OnDestroy()
        {
            foreach (var kv in recs) kv.Value.Dispose();
        }
    }
}
#endif
