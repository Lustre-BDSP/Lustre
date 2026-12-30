#if !SWITCH
// PC platform layer: files that leave a phone's app. Newer Android versions hide an app's folder from the player, so a save or a photo there is out of
// reach: an exported save goes to Downloads as one .zip and into Android's own menu to send it, a photo into the gallery. No permission is needed. (An
// iPhone shows Lustre's folder in its Files app, which can send a file itself.)
// The .zip holds the save's own files, flat; PcSaveFiles.Import takes it back, here or on a computer.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace PcPlatform
{
    public static class PcShare
    {
        /// <summary>Files are sent through the system here.</summary>
        public static bool Offered => Application.platform == RuntimePlatform.Android;

        const long MaxEntry = 16L << 20;
        const int MaxEntries = 32;

        /// <summary>The folder's files as folder.zip beside it.</summary>
        public static string Pack(string folder)
        {
            string zip = folder + ".zip";
            using var to = ZipFile.Open(zip, ZipArchiveMode.Create);
            foreach (string f in Directory.GetFiles(folder)) to.CreateEntryFromFile(f, Path.GetFileName(f));
            return zip;
        }

        public static bool IsZip(string file)
        {
            try
            {
                using var s = File.OpenRead(file);
                return s.ReadByte() == 'P' && s.ReadByte() == 'K' && s.ReadByte() == 3 && s.ReadByte() == 4;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }

        /// <summary>The entries of a .zip whose names are wanted, into a folder (whatever folder of the .zip they are in; the first of a name counts).
        /// Returns how many.</summary>
        public static int Unpack(string zip, string folder, Func<string, bool> wanted)
        {
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var from = ZipFile.OpenRead(zip);
            foreach (var e in from.Entries)
            {
                if (e.Name.Length == 0 || e.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !wanted(e.Name) || done.Count >= MaxEntries || !done.Add(e.Name)) continue;
                using var i = e.Open();
                using var o = File.Create(Path.Combine(folder, e.Name));
                var part = new byte[81920];
                long all = 0;
                for (int n; (n = i.Read(part, 0, part.Length)) > 0; o.Write(part, 0, n))
                    if ((all += n) > MaxEntry) throw new InvalidDataException(e.Name + " is too large for a save's file.");
            }
            return done.Count;
        }

        /// <summary>A copy of the file in Downloads, and Android's menu to send it. False: `problem` says why.</summary>
        public static bool Send(string file, out string problem)
        {
            problem = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            try { PcAndroid.Send(file, "application/zip"); return true; }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcShare] " + e); problem = e.Message; return false; }
#else
            problem = "not on this system";
            return false;
#endif
        }

        /// <summary>Android: a copy of the picture in the gallery (Pictures/Lustre). Elsewhere it stays where it is.</summary>
        public static void ToGallery(string png)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { PcAndroid.Keep(png, "image/png", "android.provider.MediaStore$Images$Media", "Pictures/Lustre")?.Dispose(); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcShare] the photo is not in the gallery, only in Lustre's folder: " + e.Message); }
#endif
        }
    }
}
#endif
