#if !SWITCH
// Unity's own Unity 7 blobs of converted AnimationClips (2026-11-21): the clips are converted once, when the game
// is prepared, and reused after that. A converted bundle keeps its clips in the Switch's 2019.4 layout and Unity
// converts each of them every time it loads one; here the player loads the bundle once during the conversion, takes the blob
// it built for every clip (AnimationClip.GetBlobData - private in 7000.0.0a20, IL2CPP and CoreCLR alike: reflection, kept by
// Assets/link.xml) and PcConvert.ClipUpgrade writes the clips again with it. A Unity without the call, or a clip it does not
// hand over, keeps the old layout (converted at load, as before).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace PcPlatform
{
    /// <summary>Work a converter thread needs done on Unity's main thread: the main thread runs it in Pump (each frame / each
    /// wait of whoever drives the conversion).</summary>
    public static class PcMainThread
    {
        static int mainId = -1;
        static readonly Queue<Action> queue = new Queue<Action>();
        static volatile bool pumped;

        /// <summary>Call once on the main thread (PcPrepare / the mod importer do).</summary>
        public static void Init()
        {
            mainId = Thread.CurrentThread.ManagedThreadId;
            if (PcTarget.Phone && watch == null) { watch = new GameObject("Lustre main thread").AddComponent<Watch>(); UnityEngine.Object.DontDestroyOnLoad(watch.gameObject); }
        }

        // a phone stops the main thread while another app is in front: that time does not count as "nothing pumps"
        static Watch watch;
        static volatile bool away;
        sealed class Watch : MonoBehaviour { void OnApplicationPause(bool gone) => away = gone; }

        // (counted in short waits: an iPhone stops the whole app, and its clock may go on meanwhile)
        static bool WaitFor(ManualResetEventSlim done, int timeoutMs)
        {
            const int Part = 250;
            for (int waited = 0; waited < timeoutMs; ) { if (done.Wait(Part)) return true; if (!away) waited += Part; }
            return false;
        }

        public static bool OnMain => Thread.CurrentThread.ManagedThreadId == mainId;

        public static void Pump()
        {
            if (!OnMain) return;
            pumped = true;
            while (true)
            {
                Action a;
                lock (queue) { if (queue.Count == 0) return; a = queue.Dequeue(); }
                a();
            }
        }

        /// <summary>a on the main thread at its next Pump (now, when already there), without waiting; an exception is logged.</summary>
        public static void Post(Action a)
        {
            void Safe() { try { a(); } catch (Exception x) { UnityEngine.Debug.LogWarning("[PcMainThread] " + x.GetType().Name + ": " + x.Message); } }
            if (OnMain) { Safe(); return; }
            lock (queue) queue.Enqueue(Safe);
        }

        /// <summary>f on the main thread (now, when already there). The default when nothing pumps within the timeout: f is then
        /// dropped and never runs. Once the main thread has started f, the caller waits for it to finish.</summary>
        public static T Run<T>(Func<T> f, T fallback, int timeoutMs = 60000)
        {
            if (mainId < 0) return fallback;
            if (OnMain) return f();
            T result = fallback;
            Exception error = null;
            int state = 0;                                          // 0 queued, 1 started by the main thread, 2 dropped by the caller
            using (var done = new ManualResetEventSlim())
            {
                lock (queue) queue.Enqueue(() =>
                {
                    if (Interlocked.CompareExchange(ref state, 1, 0) != 0) return;     // (the caller gave up before it started)
                    try { result = f(); } catch (Exception x) { error = x; } finally { done.Set(); }
                });
                if (!WaitFor(done, timeoutMs))
                {
                    if (Interlocked.CompareExchange(ref state, 2, 0) == 0) return fallback;   // (nobody pumped: dropped, never runs)
                    done.Wait();                                    // (started meanwhile: its result, not a second guess)
                }
            }
            if (error != null) UnityEngine.Debug.LogWarning("[PcMainThread] " + error.GetType().Name + ": " + error.Message);
            return result;
        }
    }

    public static class PcClipBlobs
    {
        static MethodInfo getData, getVersion;
        static bool looked, available;
        /// <summary>The blob version this Unity builds (2 in 7000.0.0a20), from the first clip handed over; -1 before.</summary>
        public static int BlobVersion = -1;

        static bool Lookup()
        {
            if (looked) return available;
            looked = true;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            getData = typeof(AnimationClip).GetMethod("GetBlobData", F, null, new[] { typeof(ulong).MakeByRefType(), typeof(uint).MakeByRefType() }, null);
            getVersion = typeof(AnimationClip).GetMethod("GetBlobVersion", F, null, Type.EmptyTypes, null);
            available = getData != null && getVersion != null && getData.ReturnType.IsPointer;
            UnityEngine.Debug.Log("[PcClipBlobs] AnimationClip.GetBlobData " + (available ? "found" : "not found: clips stay in the old layout"));
            return available;
        }

        /// <summary>Why the last Capture handed nothing over (for the clip pass's log).</summary>
        public static string LastProblem;

        /// <summary>Main thread only. The converted bundle's clips: ClipUpgrade.BlobKey(name, blob) -> blob as stored (null:
        /// nothing to hand over - the call missing, the bundle not loadable now, e.g. one of its files already loaded). expected: the
        /// 2019-layout clips the converter counted in it. Clips inside a prefab (an Animator's, a UI window's) are not in the bundle's
        /// asset list, so the load goes on in steps until all are there: the clips, the animator controllers (their clips come
        /// along), everything.</summary>
        public static unsafe Dictionary<string, byte[]> Capture(string bundlePath, int expected = 0)
        {
            LastProblem = null;
            if (!Lookup()) { LastProblem = "no GetBlobData"; return null; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), tp = t0;
            void Mark(int i) { long n = System.Diagnostics.Stopwatch.GetTimestamp(); PartTicks[i] += n - tp; tp = n; }
            AssetBundle ab = null;
            try { ab = PcBundles.Load(bundlePath); } catch (Exception) { }
            Mark(0);
            if (ab == null) { LastProblem = "not loadable (a file of it already loaded?)"; return null; }
            UnityEngine.Object[] all = null;
            try
            {
                var clips = new List<AnimationClip>(ab.LoadAllAssets<AnimationClip>());
                Mark(1);
                int stage = 0;
                if (clips.Count < expected)
                {
                    var known = new HashSet<EntityId>();
                    foreach (var c in Resources.FindObjectsOfTypeAll<AnimationClip>()) known.Add(c.GetEntityId());
                    void TakeNew() { foreach (var c in Resources.FindObjectsOfTypeAll<AnimationClip>()) if (known.Add(c.GetEntityId())) clips.Add(c); }
                    ab.LoadAllAssets<RuntimeAnimatorController>();
                    TakeNew();
                    stage = 1;
                    Mark(2);
                    if (clips.Count < expected) { all = ab.LoadAllAssets(); TakeNew(); stage = 2; Mark(3); }
                }
                StageCount[stage]++;
                if (clips.Count == 0) { LastProblem = "no clips loaded"; return null; }
                var blobs = new Dictionary<string, byte[]>();
                var unusable = new HashSet<string>();
                foreach (var clip in clips)
                {
                    int version = (int)getVersion.Invoke(clip, null);
                    if (BlobVersion < 0) BlobVersion = version;
                    if (version != BlobVersion) { LastProblem = "blob version " + version; return null; }
                    var args = new object[] { 0UL, 0U };
                    void* p = Pointer.Unbox(getData.Invoke(clip, args));
                    uint size = (uint)args[1];
                    if (p == null || size < 32) continue;
                    var raw = new byte[size];
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(p), raw, 0, (int)size);
                    var stored = PcConvert.ClipUpgrade.Stored(raw);
                    string key = stored != null ? PcConvert.ClipUpgrade.BlobKey(clip.name, stored) : null;
                    if (key == null) continue;
                    if (blobs.TryGetValue(key, out var had))
                    {
                        // two clips alike by name and size: one blob for both when they are the same, neither when not
                        if (!had.AsSpan().SequenceEqual(stored)) unusable.Add(key);
                        continue;
                    }
                    blobs[key] = stored;
                }
                foreach (var k in unusable) blobs.Remove(k);
                Mark(4);
                if (blobs.Count == 0) LastProblem = "no usable blob (" + clips.Count + " clips)";
                return blobs;
            }
            finally
            {
                // a bundle loaded whole may hold a camera prefab rendering into a render texture of the same bundle: unloading both
                // logs "Releasing render texture that is set as Camera.targetTexture!" (an error - on screen in development
                // players; 2026-11-29, once per conversion). The prefab is never rendered and goes with the bundle: unhook it first.
                if (all != null)
                    foreach (var o in all)
                    {
                        if (o is Camera cam) { if (cam.targetTexture != null) cam.targetTexture = null; }
                        else if (o is GameObject go)
                            foreach (var c in go.GetComponentsInChildren<Camera>(true))
                                if (c.targetTexture != null) c.targetTexture = null;
                    }
                tp = System.Diagnostics.Stopwatch.GetTimestamp();
                ab.Unload(true);
                Mark(5);
                StageTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            }
        }

        /// <summary>How many captures needed each loading step (0 the clips, 1 + the animator controllers, 2 everything) and
        /// the time they took in all (the clip pass logs them).</summary>
        public static readonly int[] StageCount = new int[3];
        public static long StageTicks;
        /// <summary>The main thread's time by part (2026-11-29): open, the clips, the animator controllers, the whole bundle, the
        /// blobs read, unload.</summary>
        public static readonly long[] PartTicks = new long[6];
        static readonly string[] PartNames = { "open", "clips", "controllers", "whole", "blobs", "unload" };
        public static string StageSummary()
        {
            double f = System.Diagnostics.Stopwatch.Frequency;
            var parts = new List<string>();
            for (int i = 0; i < PartTicks.Length; i++) parts.Add($"{PartNames[i]} {PartTicks[i] / f:F1} s");
            return $"{StageCount[0]} bundles with their clips listed, {StageCount[1]} through animator controllers, {StageCount[2]} loaded whole; " +
                   $"main thread {(double)StageTicks / f:F1} s: " + string.Join(", ", parts);
        }

        /// <summary>From a converter thread: Capture on the main thread.</summary>
        public static Dictionary<string, byte[]> CaptureFromWorker(string bundlePath, int expected) => PcMainThread.Run(() => Capture(bundlePath, expected), null);

        /// <summary>From a converter thread: several captures in one trip to the main thread (the clip pass sends them in batches -
        /// one wait per batch, not per bundle). Problems: why an item came back null; failed: the capture threw (out of memory, ...),
        /// so the item stays for a later pass rather than counting as one without blobs.</summary>
        public static List<(Dictionary<string, byte[]> blobs, string problem, bool failed)> CaptureManyFromWorker(List<(string path, int expected)> items)
        {
            return PcMainThread.Run(() =>
            {
                var res = new List<(Dictionary<string, byte[]>, string, bool)>(items.Count);
                foreach (var (path, expected) in items)
                {
                    Dictionary<string, byte[]> b;
                    bool failed = false;
                    try { b = Capture(path, expected); }
                    catch (Exception x) { b = null; failed = true; LastProblem = x.GetType().Name + ": " + x.Message; }   // (that item only)
                    res.Add((b, LastProblem, failed));
                }
                return res;
            }, null);
        }
    }
}
#endif
