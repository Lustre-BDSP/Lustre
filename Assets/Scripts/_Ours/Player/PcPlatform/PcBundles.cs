#if !SWITCH
// PC platform layer: opening asset bundles wherever they lie: a file of their own, or an entry of a Lustre data file, which Unity reads in
// place (nothing is unpacked). PcConvert.PackFiles has the paths.
using UnityEngine;

namespace PcPlatform
{
    public static class PcBundles
    {
        /// <summary>AssetBundle.LoadFromFile for any path; null when there is no such bundle.</summary>
        public static AssetBundle Load(string path) =>
            Locate(path, out string file, out long at) ? AssetBundle.LoadFromFile(file, 0, (ulong)at) : null;

        // (from here on Unity has the file open: HeldFiles)
        static bool Locate(string path, out string file, out long at)
        {
            if (!PcConvert.PackFiles.Locate(path, out file, out at, out _)) return false;
            PcConvert.HeldFiles.Opened(file, "Unity");
            return true;
        }

        /// <summary>AssetBundle.LoadFromFileAsync for any path. A missing one gives a request whose bundle is null, as Unity's does.</summary>
        public static AssetBundleCreateRequest LoadAsync(string path) =>
            Locate(path, out string file, out long at) ? AssetBundle.LoadFromFileAsync(file, 0, (ulong)at) : AssetBundle.LoadFromFileAsync(path);
    }
}
#endif
