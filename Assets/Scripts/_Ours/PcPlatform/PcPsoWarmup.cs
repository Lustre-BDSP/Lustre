#if !SWITCH
// PC platform layer: shader / pipeline-state warm-up (Unity 6's GraphicsStateCollection).
//
// On Vulkan / DX12 / Metal a pipeline state (shader variant + vertex layout + render state + target formats) is compiled by the
// driver the first time something draws with it - a frame hitch the first time a battle effect, area or menu shows. The Switch
// build had them all precompiled; a PC player builds them on the player's machine. This records the states the game really
// uses and compiles them ahead, a few per frame, once the shaders are loaded:
//   -psotrace <file>   record: trace every state drawn this run and add them to <file> (created or extended) at quit. The
//                      test suites run with it, so the list covers what they play.
//   StreamingAssets/Lustre/pso/<graphics API>.graphicsstate   the shipped list (Vulkan.graphicsstate, Direct3D12..., Metal...);
//                      warmed up progressively from the first frame the game's shaders are registered. settings.ini
//                      pso_warmup=0 turns it off.
// The driver keeps what it compiled in its own cache, so the warm-up costs a little only on the first run after an install or a
// driver update. Unity 6.0+ only (GraphicsStateCollection); older versions compile as before.
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_6000_0_OR_NEWER && !UNITY_6000_1_OR_NEWER
using UnityEngine.Experimental.Rendering;      // Unity 6.0 kept GraphicsStateCollection in the experimental namespace
#endif

namespace PcPlatform
{
    public class PcPsoWarmup : MonoBehaviour
    {
#if UNITY_6000_0_OR_NEWER
        const int PerFrame = 8;                 // states compiled per frame while warming up
        static GraphicsStateCollection trace, warm;
        static string tracePath;
        static float warmStart;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isEditor)
                return;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-psotrace")
                    tracePath = args[i + 1];
            if (tracePath != null)
            {
                var t = new GraphicsStateCollection();
                if (t.BeginTrace())
                {
                    trace = t;
                    Application.quitting += SaveTrace;
                    PcConfig.Log("pso: tracing pipeline states into " + tracePath);
                }
                else
                    PcConfig.Log("pso: could not start a trace (another collection is tracing?) - this run traces nothing into " + tracePath);
            }
            string off = PcSettingsIni.Get("pso_warmup");
            if (trace == null && (off == null || off.Trim() != "0"))
            {
                string file = Path.Combine(PcShipped.Dir, "pso", SystemInfo.graphicsDeviceType + ".graphicsstate");
                if (File.Exists(file))
                {
                    warm = new GraphicsStateCollection(file);
                    PcConfig.Log("pso: " + warm.totalGraphicsStateCount + " pipeline states (" + warm.variantCount + " shader variants) to warm up from "
                        + Path.GetFileName(file) + " (settings.ini pso_warmup=0 turns it off)");
                    var go = new GameObject("PcPsoWarmup");
                    go.hideFlags = HideFlags.HideInHierarchy;
                    DontDestroyOnLoad(go);
                    go.AddComponent<PcPsoWarmup>();
                }
                else
                    PcConfig.Log("pso: no warm-up list for " + SystemInfo.graphicsDeviceType + " - pipeline states compile on first use");
            }
        }

        // the game's shaders come from its shader bundle (AssetManager registers them); warm up once that has happened
        void Update()
        {
            if (warm == null || warm.isWarmedUp)
            {
                if (warm != null)
                    Destroy(gameObject);       // done: nothing left to do per frame
                return;
            }
            if (Shader.Find("Delphis/Map/Standard") == null)
                return;
            if (warmStart == 0f)
                warmStart = Time.realtimeSinceStartup;
            warm.WarmUpProgressively(PerFrame);
            if (warm.isWarmedUp)
            {
                PcConfig.Log("pso: warmed up " + warm.completedWarmupCount + " pipeline states in "
                    + (Time.realtimeSinceStartup - warmStart).ToString("F1") + " s");
            }
        }

        static void SaveTrace()
        {
            if (trace == null)
                return;
            using var _ = PcClosing.Writing();
            trace.EndTrace();
            try
            {
                if (File.Exists(tracePath))
                {
                    // extend the list of earlier runs (several test runs build one list)
                    var all = new GraphicsStateCollection(tracePath);
                    if (!all.Append(trace))
                    {
                        PcConfig.Log("pso: could not merge this run's trace into " + tracePath + " - the file is left as it was");
                        return;
                    }
                    trace = all;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(tracePath)));
                if (!trace.SaveToFile(tracePath))
                {
                    PcConfig.Log("pso: could not save the trace to " + tracePath);
                    return;
                }
                PcConfig.Log("pso: traced " + trace.totalGraphicsStateCount + " pipeline states (" + trace.variantCount + " shader variants) -> " + tracePath);
            }
            catch (Exception e)
            {
                PcConfig.Log("pso: could not save the trace (" + e.Message + ")");
            }
        }
#endif
    }
}
#endif
