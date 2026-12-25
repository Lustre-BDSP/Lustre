#if !SWITCH
// PC platform layer: the game's Resources in a player that ships none (the game-free product, docs/PLAYER_PACKAGING.md). NOT
// shipped code.
//
// The game loads a few assets with Resources.Load: its start-up settings and scene list (SingletonScriptableObject<T> loads its
// class name), the network library's initialiser, the TextMesh Pro settings, fonts and sprite assets, DOTweenSettings. A development player has them
// in its own resources.assets, exported from the developer's dump. The product player ships no game content: the first start
// converts the Switch romfs/Data/resources.assets of the user's own dump into <data>/Lustre/resources.bundle (PcResourcesBundle),
// whose container names are the game's Resources paths, and this override of Unity's ResourcesAPI answers from it.
//
// Unity routes Resources.Load / LoadAll / LoadAsync through ResourcesAPI.ActiveAPI (checked in the Unity 7 CoreModule IL), and
// ResourceRequest.asset resolves through Resources.Load again, so LoadAsync needs nothing of its own. A path the bundle does not
// hold falls back to the player's own Resources (Lustre's shaders and settings).
//
// Installed only in a player that carries StreamingAssets/Lustre/bootstrap.txt (the product) and only once the bundle exists; the
// bundle is opened on the first Load, not at start-up.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed class PcResources : ResourcesAPI
    {
        public const string FileName = "resources.bundle";
        /// <summary>The fact that says what the bundle was made with; without it the bundle is not finished.</summary>
        public const string Stamp = "resources";

        /// <summary>The converted Resources of this data folder.</summary>
        public static string BundlePath => PathIn(PcData.Root);
        internal static string PathIn(string root) => Path.Combine(root, "Lustre", FileName);

        /// <summary>This run answers Resources.Load from the converted bundle (a product player with its Resources converted).</summary>
        internal static bool Installed => installed != null;

        /// <summary>This run left the data file alone because it is going to be changed: what Unity asked for came from the player only, as at the
        /// very first start, and the game must not go on with that (PcFirstRun starts again).</summary>
        internal static bool HeldBack { get; private set; }

        // A preparation is due, on the first-start page or without a window. Unity would keep the data file open for this bundle, and on Windows
        // nobody could write it then (HeldFiles). (Without a shader writer yet it is not known whether the data is this player's.)
        static bool PreparationDue => PcArgs.Has("--prepare") || PcGameAssembly.NeedsInstall ||
            PcConvert.ShaderRewriters.Identity != null && PcData.NeedsFirstRun;

        static PcResources installed;
        AssetBundle bundle;
        bool opened;
        // lower-case Resources path -> the bundle's container names under it (normally one)
        readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Also called by PcFirstRun's headless entry, which runs in the same phase in no set order (idempotent).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Install()
        {
            if (Application.isEditor || installed != null)
                return;
            if (!File.Exists(Path.Combine(PcShipped.Dir, "bootstrap.txt")))
                return;
            try { if (!File.Exists(BundlePath)) return; }
            catch (Exception x) when (x is IOException || x is InvalidDataException || x is UnauthorizedAccessException) { return; }    // (the data file cannot be read: the preparation says why)
            if (PcConvert.DataPlaces.Fact(PcData.Root, Stamp) == null)
            {
                UnityEngine.Debug.LogWarning("[PcResources] " + BundlePath + " is not finished: the first start converts it again");
                return;
            }
            if (!Whole(BundlePath, out string why))
            {
                // not marked installed and no stamp: PcGameAssembly.NeedsInstall sends the start to the first start, whose
                // ConvertResources makes the bundle again
                UnityEngine.Debug.LogWarning("[PcResources] " + BundlePath + " is damaged (" + why + "): the first start converts it again");
                return;
            }
            installed = new PcResources();
            overrideAPI = installed;
            UnityEngine.Debug.Log("[PcResources] the game's Resources come from " + BundlePath);
        }

        /// <summary>The file is a whole UnityFS archive: its signature, and the size its header gives is the file's (cheap: the
        /// header only; the bundle itself opens on the first Load).</summary>
        internal static bool Whole(string path, out string why)
        {
            why = null;
            try
            {
                using var f = File.OpenRead(path);
                var head = new byte[256];
                int n = 0, got;
                while (n < head.Length && (got = f.Read(head, n, head.Length - n)) > 0) n += got;
                int at = 0;
                bool CString(out string text)
                {
                    int start = at;
                    while (at < n && head[at] != 0) at++;
                    text = at < n ? System.Text.Encoding.ASCII.GetString(head, start, at - start) : null;
                    at++;
                    return text != null;
                }
                if (!CString(out string signature) || signature != "UnityFS") { why = "not a UnityFS archive"; return false; }
                at += 4;                                                    // format
                if (!CString(out _) || !CString(out _) || at + 8 > n) { why = "header cut short"; return false; }
                long size = 0;
                for (int i = 0; i < 8; i++) size = (size << 8) | head[at + i];
                if (size != f.Length) { why = "header says " + size + " bytes, the file has " + f.Length; return false; }
                return true;
            }
            catch (Exception x) { why = x.GetType().Name + ": " + x.Message; return false; }
        }

        AssetBundle Bundle
        {
            get
            {
                if (opened)
                    return bundle;
                if (HeldBack || PreparationDue)
                {
                    if (!HeldBack) UnityEngine.Debug.Log("[PcResources] not opened: the data file is about to be prepared");
                    HeldBack = true;
                    return null;
                }
                opened = true;
                try
                {
                    bundle = PcBundles.Load(BundlePath);
                    if (bundle == null)
                    {
                        UnityEngine.Debug.LogError("[PcResources] could not open " + BundlePath);
                        return null;
                    }
                    foreach (var n in bundle.GetAllAssetNames())
                        names[n.ToLowerInvariant()] = n;
                    UnityEngine.Debug.Log("[PcResources] " + names.Count + " Resources paths in " + FileName);
                }
                catch (Exception x)
                {
                    UnityEngine.Debug.LogException(x);
                    bundle = null;
                }
                return bundle;
            }
        }

        static string Key(string path) => (path ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();

        protected override UnityEngine.Object Load(string path, Type systemTypeInstance)
        {
            var b = Bundle;
            if (b != null && names.TryGetValue(Key(path), out var name))
            {
                var found = b.LoadAsset(name, systemTypeInstance ?? typeof(UnityEngine.Object));
                if (found != null)
                    return found;
            }
            return base.Load(path, systemTypeInstance);
        }

        protected override UnityEngine.Object[] LoadAll(string path, Type systemTypeInstance)
        {
            var own = base.LoadAll(path, systemTypeInstance);
            var b = Bundle;
            if (b == null)
                return own;
            string key = Key(path);
            var all = new List<UnityEngine.Object>(own ?? Array.Empty<UnityEngine.Object>());
            var type = systemTypeInstance ?? typeof(UnityEngine.Object);
            foreach (var kv in names)
                if (key.Length == 0 || kv.Key == key || kv.Key.StartsWith(key + "/", StringComparison.Ordinal))
                    all.AddRange(b.LoadAssetWithSubAssets(kv.Value, type));
            return all.ToArray();
        }
    }
}
#endif
