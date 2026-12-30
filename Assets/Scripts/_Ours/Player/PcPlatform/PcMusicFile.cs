#if !SWITCH
// PC platform layer: the imported music of one game as one file, on its way from a computer to a phone (docs/MUSIC.md). The import is a folder of ordinary
// music files, the same for every system; on the phone it becomes that folder again and the file is gone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PcConvert;
using PcMusic;

namespace PcPlatform
{
    public static class PcMusicFile
    {
        const string Reader = "reader";                    // (a fact: the version of the reader that made it, MusicSources.ReaderOf)

        /// <summary>The imported games: beside the converted game data.</summary>
        public static string Games => Path.Combine(PcData.Folder, "music from games");

        /// <summary>The games whose music is imported in this folder of games, in the order of the Music page.</summary>
        public static List<string> Installed(string games)
        {
            var ids = new List<string>();
            if (!Directory.Exists(games)) return ids;
            foreach (string dir in Directory.GetDirectories(games))
            {
                string id = Path.GetFileName(dir);
                if (MusicSources.NameOf(id) != null && File.Exists(Path.Combine(dir, MusicTable.FileName))) ids.Add(id);
            }
            ids.Sort((a, b) => string.Compare(MusicSources.NameOf(a), MusicSources.NameOf(b), StringComparison.OrdinalIgnoreCase));
            return ids;
        }

        public static string Title(string id) => "Music of " + MusicSources.NameOf(id);

        /// <summary>What tells one import of a game's music from the next.</summary>
        public static string Stamp(string games, string id)
        {
            string dir = Path.Combine(games, id);
            return MusicTable.ReaderOf(dir) + " " + File.GetLastWriteTimeUtc(Path.Combine(dir, MusicTable.FileName)).Ticks.ToString(CultureInfo.InvariantCulture);
        }

        public static long Size(string games, string id)
        {
            long n = 0;
            foreach (var f in new DirectoryInfo(Path.Combine(games, id)).EnumerateFiles("*", SearchOption.AllDirectories)) n += f.Length;
            return n;
        }

        /// <summary>Makes the file of one imported game in `folder`. Null: asked to stop.</summary>
        public static string Pack(string games, string id, string folder, Func<bool> stop, Action<int, int> progress)
        {
            string dir = Path.Combine(games, id), place = Path.Combine(folder, DataPlaces.FileName(Title(id)) + PackFile.Extension), coming = place + ".coming";
            if (DataDisk.Problem(folder, Size(games, id) + 20_000_000, Title(id)) is string room) throw new IOException(room);
            if (File.Exists(coming)) File.Delete(coming);                       // (a stopped run's)
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);
            bool done = false;
            try
            {
                using (var pack = PackFile.Write(coming))
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (stop()) return null;
                        progress(i, files.Length);
                        pack.Put(Path.GetRelativePath(dir, files[i]).Replace('\\', '/'), File.ReadAllBytes(files[i]));
                    }
                    pack.SetFact(DataPlaces.Kind, DataPlaces.KindMusic);
                    pack.SetFact("title", Title(id));
                    pack.SetFact(DataPlaces.ModId, id);
                    pack.SetFact(Reader, MusicTable.ReaderOf(dir).ToString(CultureInfo.InvariantCulture));
                    pack.SetFact(DataPlaces.Ready, "1");
                    pack.Commit();
                }
                InPlace.Put(coming, place);
                done = true;
                return place;
            }
            finally { if (!done && File.Exists(coming)) File.Delete(coming); }
        }

        /// <summary>Why this player cannot use such a file, or null.</summary>
        internal static string Problem(PackFile file)
        {
            string id = file.Fact(DataPlaces.ModId);
            int.TryParse(file.Fact(Reader), NumberStyles.Integer, CultureInfo.InvariantCulture, out int reader);
            if (id == null || MusicSources.NameOf(id) == null || reader > MusicSources.ReaderOf(id)) return "This file was made by a newer version of Lustre. Please update Lustre to use it.";
            return file.TryGet(MusicTable.FileName, out _) ? null : "This file holds no music.";
        }

        /// <summary>Puts a checked file's music in place of an earlier import of the same game (nothing may play from there now); the file itself stays.</summary>
        public static void Unpack(string path, string games, Action<float> progress)
        {
            using var file = PackFile.Read(path);
            string id = file.Fact(DataPlaces.ModId), made = Path.Combine(games, ".new-" + id), old = Path.Combine(games, ".old-" + id), place = Path.Combine(games, id);
            var all = file.Entries;
            all.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            long size = 0, at = 0;
            foreach (var e in all) size += e.Length;
            if (DataDisk.Problem(games, size + 20_000_000, Title(id)) is string room) throw new IOException(room);
            Remove(made);
            try
            {
                Directory.CreateDirectory(made);
                foreach (var e in all)
                {
                    if (!MusicTable.Inside(e.Path)) throw new InvalidDataException(Path.GetFileName(path) + " is damaged. Please copy it again.");
                    string to = Path.Combine(made, e.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using (var from = file.Open(e))
                    using (var into = File.Create(to)) from.CopyTo(into, 1 << 20);
                    at += e.Length;
                    progress(size > 0 ? (float)((double)at / size) : 1);
                }
                // (an import that was cut off between these two is put right at the next look: PcMusicImport.PutBack)
                if (Directory.Exists(place)) { Remove(old); Directory.Move(place, old); }
                Directory.Move(made, place);
                Remove(old);
            }
            finally
            {
                Remove(made);
                if (Directory.Exists(old) && !Directory.Exists(place)) Directory.Move(old, place);
            }
        }

        static void Remove(string folder) { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
#endif
