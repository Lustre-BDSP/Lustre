#if !SWITCH
// PC platform layer: rolling save backups (Options > Game > Save backups, PcQolOptions).
// With the option on, every save the game commits (manual saves,
// autosaves, event saves - they all end in PcFs.Commit) is copied with its side files (<save>.dexex, <save>.nuzlocke,
// randomizer.txt: the whole save folder) to <the game's save dir>/save_backups/<yyyy-MM-dd HH.mm.ss>/. Kept: the newest Keep
// (5; phones 3) and, before them, the newest of each of the last Days (7) days; older ones are removed. A save identical to the
// newest backup makes none. The start menu's game page offers "Restore backup" (only with the option on and a backup there): the
// backup becomes the save through PcSaveFiles.Import, which keeps the save it replaces in "earlier saves".
// A backup holds the save folder's lock (PcConvert.SaveLock) as imports and restores do, so two Lustre windows never back up, import
// or restore the same save folder at once (two processes could pick the same staging folder; one's
// clean-up deleted the other's live copy, and one could publish the other's incomplete one). When another window holds it the
// backup is skipped at once (logged; the next save makes it): a backup must never fail or hold up the game's save.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcSaveBackups
    {
        public const string FolderName = "backups";
        const int Days = 7;
#if UNITY_ANDROID || UNITY_IOS
        const int Keep = 3;             // (phones: less storage)
#else
        const int Keep = 5;
#endif
        static readonly object gate = new object();
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        const string StampFormat = "yyyy-MM-dd HH.mm.ss";

        /// <summary>A backup: its folder and when it was made.</summary>
        public struct Entry
        {
            public string Folder;
            public DateTime Time;
        }

        static string Root(string gameId) => Path.Combine(PcMods.SaveDirOf(gameId), FolderName);

        /// <summary>Called by PcFs.Commit (the game's save thread) once a save mount is flushed. Never throws: a failed copy must not
        /// fail the game's save.</summary>
        public static void Snapshot(string saveRoot)
        {
            try
            {
                if (!PcQolOptions.SaveBackups)
                    return;
                lock (gate)
                {
                    string game = PcMods.Game;
                    string main = Path.Combine(saveRoot, PcSaveFiles.Main);
                    if (!File.Exists(main))
                        return;
                    // (no wait: this runs on the game's save thread, after the save is flushed - a save must never be held up by
                    // another window's backup / import / restore. That one is rare and short; the next save makes the backup)
                    IDisposable held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(game), out string busy);
                    if (held == null)
                    {
                        UnityEngine.Debug.LogWarning("[PcPlatform] save backup skipped: " + busy);
                        return;
                    }
                    using (held)
                    {
                        // (again under the lock: a Delete in another window before it moves the save to history, leaving the folder;
                        // a backup of that would be empty, unlisted and never pruned)
                        if (File.Exists(main))
                            SnapshotHeld(saveRoot, game);
                    }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] save backup failed: " + e.Message);
            }
        }

        // (the save folder's lock held)
        static void SnapshotHeld(string saveRoot, string game)
        {
            var list = List(game);
            if (list.Count > 0 && SameSet(saveRoot, list[0].Folder))
                return;         // (the same save again, side files included: an autosave right after a save)
            DateTime now = DateTime.Now;
            string to = Path.Combine(Root(game), now.ToString(StampFormat, Inv));
            for (int n = 2; Directory.Exists(to); n++)
                to = Path.Combine(Root(game), now.ToString(StampFormat, Inv) + " " + n);
            string part = PcConvert.SaveLock.StageName(to, "backup", ".part");    // (this copy's own: no one else's is ever reused)
            Directory.CreateDirectory(part);
            try
            {
                foreach (var f in Directory.GetFiles(saveRoot))
                    File.Copy(f, Path.Combine(part, Path.GetFileName(f)), true);
                Directory.Move(part, to);       // (complete or absent: a crash mid-copy leaves only a .part folder)
            }
            catch (Exception)
            {
                try { Directory.Delete(part, true); } catch (Exception) { }
                throw;
            }
            int removed = Prune(game, now);
            UnityEngine.Debug.Log("[PcPlatform] save backup " + Path.GetFileName(to) + (removed > 0 ? " (" + removed + " older removed)" : ""));
        }

        // the save folder and a backup hold the same files (names and contents)
        static bool SameSet(string saveRoot, string backup)
        {
            try
            {
                var a = Directory.GetFiles(saveRoot);
                if (a.Length != Directory.GetFiles(backup).Length)
                    return false;
                foreach (var f in a)
                    if (!SameFile(f, Path.Combine(backup, Path.GetFileName(f))))
                        return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static bool SameFile(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a);
                var fb = new FileInfo(b);
                if (!fb.Exists || fa.Length != fb.Length)
                    return false;
                byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
                for (int i = 0; i < x.Length; i++)
                    if (x[i] != y[i])
                        return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The game's backups, newest first.</summary>
        public static List<Entry> List(string gameId)
        {
            var list = new List<Entry>();
            try
            {
                string root = Root(gameId);
                if (!Directory.Exists(root))
                    return list;
                foreach (var d in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(d);
                    if (name.EndsWith(".part", StringComparison.Ordinal) || !File.Exists(Path.Combine(d, PcSaveFiles.Main)))
                        continue;
                    string stamp = name.Length >= StampFormat.Length ? name.Substring(0, StampFormat.Length) : name;
                    if (!DateTime.TryParseExact(stamp, StampFormat, Inv, System.Globalization.DateTimeStyles.None, out DateTime t))
                        continue;
                    list.Add(new Entry { Folder = d, Time = t });
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] save backups: " + e.Message);
            }
            list.Sort((a, b) => b.Time != a.Time ? b.Time.CompareTo(a.Time) : string.CompareOrdinal(b.Folder, a.Folder));
            return list;
        }

        // the newest Keep, then the newest of each of the last Days days; the rest removed (and .part leftovers). Returns how many.
        static int Prune(string gameId, DateTime now)
        {
            var list = List(gameId);
            var days = new HashSet<DateTime>();
            int removed = 0;
            for (int i = 0; i < list.Count; i++)
            {
                DateTime day = list[i].Time.Date;
                bool keep = i < Keep || ((now.Date - day).TotalDays < Days && days.Add(day));
                if (i < Keep)
                    days.Add(day);
                if (keep)
                    continue;
                Directory.Delete(list[i].Folder, true);
                removed++;
            }
            foreach (var d in Directory.GetDirectories(Root(gameId), "*.part"))
                if (Directory.GetLastWriteTime(d) < now.AddMinutes(-5))
                    Directory.Delete(d, true);
            return removed;
        }

        /// <summary>Makes the backup the game's save (the save there kept in "earlier saves"). Returns null, or what is wrong.</summary>
        public static string Restore(string gameId, Entry backup)
        {
            UnityEngine.Debug.Log("[PcPlatform] save backups: restoring " + Path.GetFileName(backup.Folder) + " for " + gameId);
            return PcSaveFiles.Import(gameId, Path.Combine(backup.Folder, PcSaveFiles.Main));
        }
    }
}
#endif
