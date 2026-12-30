#if !SWITCH
// PC platform layer: Mystery Gift from files.
//
// Mystery Gift offline. The game's "Get via Internet" downloads 732-byte gift records
// (DPData.MysteryGiftData.DataSize: a common header, the gift, a CRC at 720) and lists them (GiftWindow.DownloadList ->
// ConvertGiftDatas -> GiftListWindow); receiving one needs no server. Nintendo's servers cannot be reached from here (and the
// Brilliant Diamond / Shining Pearl distributions have ended), so on PC "Get via Internet" lists the gift files in
// <the user folder>/gifts/ instead: .wb8 files (the same 732-byte records - PKHeX's wonder card files for these games)
// or any file whose size is a multiple of 732. The game itself checks each one (CRC, card text, edition) and receives it as a
// download, once per delivery ID as on the console. "Get with Code/Password" still needs the server (it says so).
// On a phone the start menu's Wonder card brings one in (PcStartScreenSaves).
using System;
using System.Collections.Generic;
using System.IO;

namespace PcPlatform
{
    public static class PcGiftFiles
    {
        public static string Folder => PcPaths.Gifts;

        // at most this many records in all (a few hundred KB): a big unrelated file of a 732 multiple is skipped, not read
        const int MaxRecords = 2048;

        /// <summary>A copy of the card among the gift files (a phone's file chooser). Null, or what is wrong.</summary>
        public static string Add(string file)
        {
            const string Not = "This file is not a gift for this game (.wb8).", Many = "There are too many gifts in Lustre's folder \"gifts\". Take some of the files out first.";
            try
            {
                long n = new FileInfo(file).Length;
                int size = DPData.MysteryGiftData.DataSize;
                if (n == 0 || n % size != 0 || n > (long)MaxRecords * size) return Not;
                Directory.CreateDirectory(Folder);
                string to = Path.Combine(Folder, Path.GetFileName(file));
                // (what Read takes in already, but for the one this replaces: with more than fits, Read would leave a file out)
                long there = 0;
                foreach (var f in Directory.GetFiles(Folder))
                {
                    long has = f == to ? 0 : new FileInfo(f).Length;
                    if (has % size == 0 && there + has <= (long)MaxRecords * size) there += has;
                }
                if (there + n > (long)MaxRecords * size) return Many;
                File.Copy(file, to, true);
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return e.Message; }
        }

        /// <summary>The gift files' records, one after another (null: none). The folder is made when missing, to be found.</summary>
        public static byte[] Read(out int files)
        {
            files = 0;
            try
            {
                Directory.CreateDirectory(Folder);
                var all = new List<byte>();
                var names = Directory.GetFiles(Folder);
                Array.Sort(names, StringComparer.OrdinalIgnoreCase);
                int size = DPData.MysteryGiftData.DataSize;
                foreach (var f in names)
                {
                    // each file on its own: one that cannot be read, or changed since it was listed, leaves the others' gifts
                    try
                    {
                        long n = new FileInfo(f).Length;
                        if (n == 0 || n % size != 0)
                        {
                            UnityEngine.Debug.LogWarning("[PcGiftFiles] " + Path.GetFileName(f) + ": not gift records (" + n + " bytes; a gift is 732)");
                            continue;
                        }
                        if (all.Count + n > (long)MaxRecords * size)
                        {
                            UnityEngine.Debug.LogWarning("[PcGiftFiles] " + Path.GetFileName(f) + ": skipped - more than " + MaxRecords + " gift records in all");
                            continue;
                        }
                        byte[] bytes = File.ReadAllBytes(f);
                        if (bytes.Length == 0 || bytes.Length % size != 0 || all.Count + (long)bytes.Length > (long)MaxRecords * size)
                        {
                            UnityEngine.Debug.LogWarning("[PcGiftFiles] " + Path.GetFileName(f) + ": changed while read (" + bytes.Length + " bytes) - skipped");
                            continue;
                        }
                        all.AddRange(bytes);
                        files++;
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        UnityEngine.Debug.LogWarning("[PcGiftFiles] " + Path.GetFileName(f) + ": " + e.Message);
                    }
                }
                UnityEngine.Debug.Log("[PcGiftFiles] " + files + " file(s), " + all.Count / DPData.MysteryGiftData.DataSize + " gift record(s) in " + Folder);
                return all.Count > 0 ? all.ToArray() : null;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcGiftFiles] " + e.Message);
                return null;
            }
        }
    }
}
#endif
