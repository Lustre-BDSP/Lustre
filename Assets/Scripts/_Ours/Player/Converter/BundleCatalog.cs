// BundleCatalog (Lustre, 2026-12-11): the bundles the game itself uses, from its own catalog (StreamingAssets/AssetAssistant/Dpr.bin).
//
// The dump's AssetAssistant folder holds more than the game loads: each top folder's AssetBundleManifest and bundles no
// catalog record names (a few hundred of the dump's files). Only the
// ones the catalog names are converted: the rest the game never opens, and some of them need shaders no build of ours has.
// Dpr.bin is a .NET binary-formatter stream; a record's bundle name is a string record (0x06, object id, 7-bit-length string)
// holding the bundle's path below its top folder. A dump file is the
// game's when that path is among the catalog's strings; the catalog's other strings (asset paths, which start with "assets/",
// folder names, hashes) name no bundle file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public static class BundleCatalog
    {
        /// <summary>Every string record of a binary-formatter stream (printable ASCII ones), lower-cased.</summary>
        public static HashSet<string> Strings(byte[] b)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 6 <= b.Length; i++)
            {
                if (b[i] != 0x06) continue;
                int j = i + 5, n = 0, shift = 0;
                while (j < b.Length && shift < 35)
                {
                    int c = b[j++];
                    n |= (c & 0x7F) << shift;
                    if ((c & 0x80) == 0) break;
                    shift += 7;
                }
                if (n < 1 || n >= 300 || j + n > b.Length) continue;
                bool printable = true;
                for (int k = j; k < j + n && printable; k++) printable = b[k] >= 0x20 && b[k] < 0x7F;
                if (!printable) continue;
                set.Add(Encoding.ASCII.GetString(b, j, n).ToLowerInvariant());
                i = j + n - 1;
            }
            return set;
        }

        /// <summary>The bundles of <paramref name="aaDir"/> (relative paths, '/') the catalog <paramref name="dprBin"/> names,
        /// sorted; null when the catalog names fewer than <paramref name="minimum"/> of them (not the game's catalog).</summary>
        public static List<string> GameBundles(string aaDir, string dprBin, int minimum = 1000)
        {
            var names = Strings(File.ReadAllBytes(dprBin));
            var list = new List<string>();
            foreach (var f in Directory.GetFiles(aaDir, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(aaDir.Length).TrimStart('/', '\\').Replace('\\', '/');
                int slash = rel.IndexOf('/');
                if (slash <= 0) continue;                                         // (Dpr.bin itself, top-level files)
                string top = rel.Substring(0, slash), below = rel.Substring(slash + 1);
                if (string.Equals(top, below, StringComparison.OrdinalIgnoreCase)) continue;   // the folder's AssetBundleManifest
                if (names.Contains(below.ToLowerInvariant())) list.Add(rel);
            }
            if (list.Count < minimum) return null;
            list.Sort(StringComparer.Ordinal);
            return list;
        }
    }
}
