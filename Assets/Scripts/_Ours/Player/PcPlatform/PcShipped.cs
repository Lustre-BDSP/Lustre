#if !SWITCH
// PC platform layer: the player's own StreamingAssets/Lustre files (the converter's packs, PSO caches) as a plain folder.
//
// On desktops that is StreamingAssets/Lustre itself. On Android StreamingAssets lies inside the APK (jar:file://...), where File cannot
// read it, so the files are extracted once per build into persistentDataPath/shipped/<build GUID>/Lustre. The APK is a zip archive:
// ZipArchive reads it with managed code only, on any thread (the prepare thread asks first), no JNI.
using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace PcPlatform
{
    public static class PcShipped
    {
        static string dir, apk, persistent, build, streaming;
        static bool android;
        static readonly object gate = new object();

        // Application's paths are read on the main thread, before any scene
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            android = Application.platform == RuntimePlatform.Android;
            streaming = Application.streamingAssetsPath;
            build = Application.buildGUID;
            PcConvert.TrinityColorFits.Folder = () => Path.Combine(Dir, "colours");
            if (!android) return;
            apk = Application.dataPath;
            persistent = Application.persistentDataPath;
        }

        /// <summary>Tells one build of this player from every other; null before start-up ran.</summary>
        internal static string Build => build;

        /// <summary>The player's own data folder (Application.dataPath: <game>/Lustre_Data), read at start-up on the main thread;
        /// null on Android or before start-up ran (tools and tests that set the paths themselves).</summary>
        internal static string PlayerDataDir => android || streaming == null ? null : Path.GetDirectoryName(streaming);

        /// <summary>The folder holding the player's StreamingAssets/Lustre files.</summary>
        public static string Dir
        {
            get
            {
                if (dir != null) return dir;
                lock (gate)
                {
                    if (dir != null) return dir;
                    if (streaming == null) Init();                     // (an early caller on the main thread)
                    if (!android) return dir = Path.Combine(streaming, "Lustre");
                    string target = Extract(out bool whole);
                    if (whole) dir = target;                           // (a failed extraction is tried again by the next caller)
                    return target;
                }
            }
        }

        static string Extract(out bool whole)
        {
            whole = false;
            string root = Path.Combine(persistent, "shipped");
            string target = Path.Combine(root, string.IsNullOrEmpty(build) ? "build" : build, "Lustre");
            string done = Path.Combine(target, ".extracted");
            if (File.Exists(done)) { whole = true; return target; }
            try
            {
                if (Directory.Exists(root))
                    foreach (var old in Directory.GetDirectories(root))              // an earlier build's copy
                        if (!target.StartsWith(old + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                            Directory.Delete(old, true);
                int files = 0;
                long bytes = 0;
                using (var zip = new ZipArchive(File.OpenRead(apk), ZipArchiveMode.Read))
                    foreach (var e in zip.Entries)
                    {
                        const string Prefix = "assets/Lustre/";
                        if (!e.FullName.StartsWith(Prefix, StringComparison.Ordinal) || e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        string dst = Path.Combine(target, e.FullName.Substring(Prefix.Length).Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        using (var src = e.Open())
                        using (var o = File.Create(dst + ".part"))
                            src.CopyTo(o, 1 << 20);
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(dst + ".part", dst);
                        files++; bytes += e.Length;
                    }
                Directory.CreateDirectory(target);
                File.WriteAllText(done, build ?? "");
                UnityEngine.Debug.Log($"[PcShipped] {files} files ({bytes >> 20} MB) from the APK into {target}");
                whole = true;
            }
            catch (Exception x)
            {
                UnityEngine.Debug.LogError("[PcShipped] could not extract StreamingAssets/Lustre from " + apk + ": " + x.GetType().Name + ": " + x.Message);
            }
            return target;
        }
    }
}
#endif
