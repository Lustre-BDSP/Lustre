#if !SWITCH
// PC platform layer: a game's save files for the start menu - import one, export it, delete it.
//
// The start menu's game page (PcStartMenu) has Start, Import save, Export save and Delete save. A
// game's save is the folder the game writes (PcFs): <the game's save dir (PcMods.SaveDirOf)>/nn/save/<application id>/<user>/
// SaveData.bin + Backup.bin, byte for byte the Switch's (so the same files go to and from Ryujinx, JKSV, Checkpoint).
//   Import  - a SaveData.bin chosen in the file picker becomes the game's save (its Backup.bin beside it too, else the same file); also an exported
//             save as a .zip, which is what a phone sends (PcShare).
//   Export  - the save's files copied to <the user folder (PcPaths.UserDir)>/exports/<game> <date>/ (tests: LUSTRE_EXPORT_DIR
//             instead). Everything Lustre writes stays in its user/ folder next to the game, not in Downloads.
//   Delete  - the save's files moved out.
// One import (a backup restore is one) or delete per save folder at a time, across Lustre windows (PcConvert.SaveLock): a second
// is refused with a message. An import stages its files in a folder of its own beside the save folder.
// Nothing is destroyed: a save that import replaces or delete removes is MOVED to <the game's save dir>/"earlier saves"/<date>_<why>/,
// where it can be copied back (or imported). A change to the save the running game has loaded makes its Start start the game again
// (Changed), so the new save is the one read.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcPlatform
{
    public static class PcSaveFiles
    {
        public const string Main = "SaveData.bin", Backup = "Backup.bin";
        // a save's side files (<save><ext>) and the folder's other files that belong to it (2026-11-28)
        static readonly string[] SideExts = { ".dexex", ".nuzlocke" };
        static readonly string[] Extras = { "randomizer.txt" };

        // where a side file's data is, or null: the file, else the <file>.old that a replacing cut off in the middle has left (as SaveSystem.ReadSideFile)
        static string SideAt(string file) => File.Exists(file) ? file : File.Exists(file + ".old") ? file + ".old" : null;

        // a save file's size: the game's 1.3.0 save is 979,108 bytes (older versions' a little smaller, which the game converts);
        // anything far from that is not a save of this game
        const long MinSize = 512 * 1024, MaxSize = 8 * 1024 * 1024;

        static readonly HashSet<string> changed = new HashSet<string>();
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>The game's save was imported or deleted since the start (its loaded copy is not the one on disk).</summary>
        public static bool Changed(string gameId) => changed.Contains(gameId);

        /// <summary>The folder the game's save is written to (whether it exists yet or not).</summary>
        public static string Folder(string gameId) => PcMods.SaveDirOf(gameId);

        /// <summary>Where saves go that something else took the place of.</summary>
        const string History = "earlier saves";

        /// <summary>The game's SaveData.bin, or null (no save yet). Only the folder the game mounts (Folder).</summary>
        public static string Find(string gameId)
        {
            string own = Path.Combine(Folder(gameId), Main);
            return File.Exists(own) ? own : null;
        }

        // Both synchronous and background saves enter here (PcSaveWriter) before writing any save or side file.
        // Commit may take the same lock again on this thread for a rolling backup.
        /// <summary>The save folder's lock for one write. Null, with the reason, only while another window (or thread) is changing this
        /// save. A lock file that cannot be opened is nobody's lock: the write goes on without it.</summary>
        public static IDisposable BeginWrite(out string busy)
        {
            busy = null;
            string problem;
            try
            {
                var held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(PcMods.Game), out problem, out bool elsewhere);
                if (held != null) return held;
                if (elsewhere) { busy = problem; return null; }
            }
            catch (Exception e) { problem = e.Message; }
            UnityEngine.Debug.LogWarning("[PcSaveFiles] saving without the lock: " + problem);
            return new Unlocked();
        }

        sealed class Unlocked : IDisposable { public void Dispose() { } }

        static string Stamp => DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", Inv);

        // ---- a missing save with its backup there (a departure; PcFirstRun asks before the game starts) ----------------------------
        // The game reads only SaveData.bin: missing (or, in Luminescent's mode, read as an empty save that it then writes as a new one
        // that has never been in a zone), it starts a new game, and that game's first zone-change autosave writes Backup.bin too
        // (FieldManager.ZoneChangeAutoSave: main + backup), replacing the backup. The game's own way to the backup is a hidden
        // button combination on the title screen (Title.PlayBackUpSequence). On the Switch the save system commits both files
        // together, so a lone backup is rare there; on a PC a removed or lost SaveData.bin leaves one.

        // PlayerWork.SaveData's zoneID: after version (4), intValues (500 x 4), boolValues (4000 x 4), systemFlags (1000 x 4) and
        // rivalName (32 UTF-16 chars): the same in every save version and in Luminescent's layout. A save that has never been in a
        // zone (a new game's first write) holds ZoneID.UNKNOWN (-1) there.
        const int ZoneOffset = 22068;

        internal static bool HoldsGame(string file, out byte[] bytes)
        {
            bytes = null;
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists || info.Length < MinSize || info.Length > MaxSize) return false;
                bytes = File.ReadAllBytes(file);
                uint version = BitConverter.ToUInt32(bytes, 0);
                if (version == 0 || version >= 0x10000 && (version & 0xFFFF0000u) != 0xFFFF0000u) return false;
                return BitConverter.ToInt32(bytes, ZoneOffset) >= 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>The game's SaveData.bin is missing or holds no game while its Backup.bin holds one: a line about the backup (its
        /// date; the player, badges and play time for a save of the game's own layout), else null.</summary>
        public static string OnlyBackup(string gameId)
        {
            try { PcSaveWriter.Recover(gameId); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcSaveFiles] an unfinished save write: " + e); }     // (the question below still counts)
            if (gameId == PcMods.Game) PcSaveWriter.Know();
            string dir = Folder(gameId);
            if (HoldsGame(Path.Combine(dir, Main), out _)) return null;
            string backup = Path.Combine(dir, Backup);
            if (!HoldsGame(backup, out byte[] bytes)) return null;
            string line = "saved " + File.GetLastWriteTime(backup).ToString("yyyy-MM-dd HH:mm", Inv);
            if (PlayerWork.PcReadSaveCard(bytes, out string name, out int badges, out int hours, out int minutes))
                line += ", " + name + ", " + badges + " badges, " + hours + ":" + minutes.ToString("D2", Inv);
            return line;
        }

        /// <summary>Makes Backup.bin (and its side files) the save, before the game loads: the SaveData.bin files there are kept in
        /// "earlier saves". Null on success, otherwise the error.</summary>
        public static string RestoreBackup(string gameId)
        {
            IDisposable held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(gameId), out string busy);
            if (held == null) return busy;
            using (held)
            {
                string dir = Folder(gameId);
                string backup = Path.Combine(dir, Backup);
                try { PcSaveWriter.Settle(gameId); }        // (a good save may still wait there, when the start could not get at it)
                catch (Exception e) { return "The backup could not be restored: " + e.Message; }
                if (!HoldsGame(backup, out byte[] bytes)) return "Backup.bin is not a save of this game any more.";
                if (HoldsGame(Path.Combine(dir, Main), out _)) return "A save appeared. Restart Lustre to load it.";
                string stage = PcConvert.SaveLock.StageName(dir, "restore");
                var undo = new Stack<Action>();
                void Move(string from, string to)
                {
                    File.Move(from, to);
                    undo.Push(() => File.Move(to, from));
                }
                try
                {
                    Directory.CreateDirectory(stage);
                    File.WriteAllBytes(Path.Combine(stage, Main), bytes);
                    foreach (var ext in SideExts)
                        if (SideAt(backup + ext) is string side) File.Copy(side, Path.Combine(stage, Main + ext));

                    var old = Directory.GetFiles(dir, Main + "*");
                    if (old.Length > 0)
                    {
                        string to = HistoryFolder(gameId, "before_backup_restore");
                        Directory.CreateDirectory(to);
                        foreach (var f in old) Move(f, Path.Combine(to, Path.GetFileName(f)));
                    }
                    // Publish the main file last so an interrupted restore still triggers the recovery prompt.
                    foreach (var ext in SideExts)
                        if (File.Exists(Path.Combine(stage, Main + ext))) Move(Path.Combine(stage, Main + ext), Path.Combine(dir, Main + ext));
                    Move(Path.Combine(stage, Main), Path.Combine(dir, Main));
                }
                catch (Exception e)
                {
                    while (undo.Count > 0)
                    {
                        try { undo.Pop()(); }
                        catch (Exception rollback) { UnityEngine.Debug.LogWarning("[PcSaveFiles] restore rollback: " + rollback); }
                    }
                    UnityEngine.Debug.LogWarning("[PcSaveFiles] " + gameId + ": restoring the backup: " + e);
                    return "The backup could not be restored: " + e.Message;
                }
                finally
                {
                    try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (Exception) { }
                }
                if (gameId == PcMods.Game) PcSaveWriter.Know();
                UnityEngine.Debug.Log("[PcSaveFiles] " + gameId + ": Backup.bin restored as the save (" + bytes.Length + " bytes)");
                return null;
            }
        }

        static string HistoryFolder(string gameId, string reason)
        {
            string path = Path.Combine(PcMods.SaveDirOf(gameId), History, Stamp + "_" + reason);
            return Directory.Exists(path) ? path + "_" + Guid.NewGuid().ToString("N") : path;
        }

        /// <summary>A folder of its own in "earlier saves", made.</summary>
        internal static string NewHistoryFolder(string gameId, string reason)
        {
            string path = HistoryFolder(gameId, reason);
            Directory.CreateDirectory(path);
            return path;
        }

        /// <summary>A copy of the whole save (every file of its folder) in "earlier saves", complete or not there at all; returns where. The
        /// save folder's lock is held by the caller.</summary>
        internal static string KeepCopy(string gameId, string reason)
        {
            string to = HistoryFolder(gameId, reason), stage = PcConvert.SaveLock.StageName(to, "copy");
            try
            {
                Directory.CreateDirectory(stage);
                foreach (string f in Directory.GetFiles(Folder(gameId)))
                    if (Path.GetFileName(f) != PcConvert.SaveLock.FileName) File.Copy(f, Path.Combine(stage, Path.GetFileName(f)));    // (held open right now)
                Directory.Move(stage, to);
                return to;
            }
            finally
            {
                try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (Exception) { }
            }
        }

        /// <summary>Publish the complete backup before allowing a new game. Errors must reach the recovery prompt.</summary>
        public static string KeepBackup(string gameId)
        {
            using (var held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(gameId), out string busy))
            {
                if (held == null) throw new IOException(busy);
                PcSaveWriter.Settle(gameId);        // (as RestoreBackup)
                string dir = Folder(gameId), backup = Path.Combine(dir, Backup);
                if (HoldsGame(Path.Combine(dir, Main), out _)) throw new IOException("A save appeared. Restart Lustre to load it.");
                if (!HoldsGame(backup, out byte[] bytes)) throw new IOException("Backup.bin is no longer a valid save.");
                string to = HistoryFolder(gameId, "backup_before_new_game");
                string stage = PcConvert.SaveLock.StageName(to, "copy");
                try
                {
                    Directory.CreateDirectory(stage);
                    File.WriteAllBytes(Path.Combine(stage, Backup), bytes);
                    foreach (var ext in SideExts)
                        if (SideAt(backup + ext) is string side) File.Copy(side, Path.Combine(stage, Backup + ext));
                    foreach (var extra in Extras)
                        if (File.Exists(Path.Combine(dir, extra))) File.Copy(Path.Combine(dir, extra), Path.Combine(stage, extra));
                    Directory.Move(stage, to);
                    return to;
                }
                finally
                {
                    try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch (Exception) { }
                }
            }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookFirstRun()
        {
            PcFirstRun.OnlyBackup = () => OnlyBackup(PcMods.Game);
            PcFirstRun.RestoreBackup = () => RestoreBackup(PcMods.Game);
            PcFirstRun.KeepBackup = () => KeepBackup(PcMods.Game);
        }

        // the save's files moved to "earlier saves"/<date>_<why>/ (returns that folder, null: nothing there)
        static string Keep(string gameId, string why)
        {
            PcSaveWriter.Settle(gameId);        // (a write that never ended: its old files must not come back over the next save)
            string save = Find(gameId);
            if (save == null) return null;
            string from = Path.GetDirectoryName(save);
            string to = NewHistoryFolder(gameId, why);
            // all of the save's files or none: a move that fails puts the ones already moved back, so the save stays whole
            var moved = new List<string>();
            try
            {
                foreach (var f in Directory.GetFiles(from))
                {
                    PcMove.Over(f, Path.Combine(to, Path.GetFileName(f)));
                    moved.Add(Path.GetFileName(f));
                }
            }
            catch (Exception)
            {
                foreach (var name in moved)
                    try { PcMove.Over(Path.Combine(to, name), Path.Combine(from, name)); } catch (Exception) { }
                throw;
            }
            UnityEngine.Debug.Log("[PcSaveFiles] " + gameId + ": the save moved to " + to);
            return to;
        }

        /// <summary>Makes `file` the game's save (the one there kept in "earlier saves"). Returns null, or what is wrong (another window
        /// changing the same save folder: refused, nothing changed).</summary>
        public static string Import(string gameId, string file)
        {
            IDisposable held;
            try
            {
                held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(gameId), out string busy);
                if (held == null) { UnityEngine.Debug.LogWarning("[PcSaveFiles] import " + file + ": " + busy); return busy; }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcSaveFiles] import " + file + ": " + e);
                return "The save could not be imported: " + e.Message;
            }
            using (held)
                return PcShare.IsZip(file) ? ImportPacked(gameId, file) : ImportHeld(gameId, file);
        }

        static bool OfSave(string name) => Array.IndexOf(Extras, name) >= 0 || name == Main || name == Backup
            || Array.Exists(SideExts, x => name == Main + x || name == Backup + x || name == Main + x + ".old" || name == Backup + x + ".old");

        static string ImportPacked(string gameId, string zip)
        {
            string to = Path.Combine(PcPaths.Saves, "unpacked " + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(to);
                PcShare.Unpack(zip, to, OfSave);
                string save = Path.Combine(to, Main);
                return File.Exists(save) ? ImportHeld(gameId, save) : Path.GetFileName(zip) + " holds no save (" + Main + ").";
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcSaveFiles] import " + zip + ": " + e);
                return "The save could not be imported: " + e.Message;
            }
            finally
            {
                try { Directory.Delete(to, true); } catch (Exception) { }
            }
        }

        /// <summary>The saves in Lustre's own folder that did not come from this phone's game: put there with a file app, or exported before. The newest
        /// first.</summary>
        internal static List<string> Lying()
        {
            var found = new List<string>();
            void Look(string dir, int deeper)
            {
                try
                {
                    foreach (string f in Directory.GetFiles(dir))
                    {
                        string name = Path.GetFileName(f);
                        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? PcShare.IsZip(f) && Holds(f) : name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) && name != Backup && HoldsGame(f, out _)) found.Add(f);
                    }
                    if (deeper > 0) foreach (string d in Directory.GetDirectories(dir)) if (!string.Equals(d, PcPaths.Saves, StringComparison.Ordinal)) Look(d, deeper - 1);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[PcSaveFiles] " + e.Message); }
            }
            Look(PcPaths.UserDir, 1);
            Look(PcPaths.Saves, 0);
            if (Directory.Exists(Exports)) Look(Exports, 1);
            found.Sort((a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            return found;
        }

        static bool Holds(string zip)
        {
            try
            {
                using var z = System.IO.Compression.ZipFile.OpenRead(zip);
                foreach (var e in z.Entries) if (e.Name == Main) return true;
            }
            catch (Exception) { }
            return false;
        }

        static string Exports => Path.Combine(PcPaths.Saves, "exported");

        static string ImportHeld(string gameId, string file)
        {
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists) return "The file is not there: " + file;
                if (info.Length < MinSize || info.Length > MaxSize)
                    return Path.GetFileName(file) + " is not a save of this game (" + (info.Length / 1024) + " KB; a save is about 956 KB).";
                string dir = Folder(gameId);
                if (string.Equals(Path.GetFullPath(Path.GetDirectoryName(file)), Path.GetFullPath(dir), StringComparison.Ordinal))
                    return "That is this game's save already.";
                // (read first: the file may be the one being moved aside - a save of the same game picked from its folder)
                byte[] main = File.ReadAllBytes(file);
                // the save's version word (SaveDex: a vanilla save's is below 0x10000 - 0x34 for 1.3.0, older versions' lower, which
                // the game converts - and a Luminescent save's 0xFFFFxxxx): anything else is not a save of this game
                uint version = BitConverter.ToUInt32(main, 0);
                if (version >= 0x10000 && (version & 0xFFFF0000u) != 0xFFFF0000u)
                    return Path.GetFileName(file) + " is not a save of this game (unknown save version " + version.ToString("X8", Inv) + ").";
                if (PcSaveVersions.OtherGames(gameId, main))
                    return Path.GetFileName(file) + " was made with Luminescent Platinum. Import it for that game.";
                if (PcSaveVersions.NewerBeside(file))
                    return Path.GetFileName(file) + " was written by a newer version of Lustre. Update Lustre to import it.";
                string besideBackup = Path.Combine(Path.GetDirectoryName(file), Backup);
                byte[] backup = File.Exists(besideBackup) && new FileInfo(besideBackup).Length == main.Length && !string.Equals(besideBackup, file, StringComparison.Ordinal)
                    ? File.ReadAllBytes(besideBackup) : main;
                // (2026-11-28) the save's side files beside it come along: <save>.dexex (the National Dex mod's per-form Pokedex,
                // Gen 9 steps), <save>.nuzlocke, and randomizer.txt (PcRandomizer) - an export holds them all
                var side = new Dictionary<string, byte[]>();
                foreach (var ext in SideExts)
                {
                    string sf = SideAt(file + ext), bf = SideAt(besideBackup + ext);
                    if (sf != null) side[Main + ext] = File.ReadAllBytes(sf);
                    if (backup != main && bf != null) side[Backup + ext] = File.ReadAllBytes(bf);
                    else if (sf != null) side[Backup + ext] = File.ReadAllBytes(sf);
                }
                foreach (var extra in Extras)
                {
                    string ef = Path.Combine(Path.GetDirectoryName(file), extra);
                    if (File.Exists(ef)) side[extra] = File.ReadAllBytes(ef);
                }
                // written beside the save folder first (a full disk fails here, the save untouched), then moved in by renames; in a
                // folder of this import's own (one shared <dir>.import let a second window's import replace
                // the staged files this one then installed). Under the lock no other import is live, so an earlier run's leftovers
                // (an interrupted import; the shared name before) go once they are 5 minutes old.
                string parent = Path.GetDirectoryName(dir);
                if (Directory.Exists(parent))
                    foreach (var old in Directory.GetDirectories(parent, Path.GetFileName(dir) + ".import*"))
                        if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddMinutes(-5))
                            try { Directory.Delete(old, true); } catch (Exception) { }
                string stage = PcConvert.SaveLock.StageName(dir, "import");
                try
                {
                    Directory.CreateDirectory(stage);
                    File.WriteAllBytes(Path.Combine(stage, Main), main);
                    File.WriteAllBytes(Path.Combine(stage, Backup), backup);
                    foreach (var kv in side) File.WriteAllBytes(Path.Combine(stage, kv.Key), kv.Value);
                }
                catch (Exception)
                {
                    try { Directory.Delete(stage, true); } catch (Exception) { }
                    throw;
                }
                try
                {
                    Keep(gameId, "replaced");
                }
                catch (Exception)
                {
                    try { Directory.Delete(stage, true); } catch (Exception) { }
                    throw;
                }
                changed.Add(gameId);        // (the folder changes from here: Start reads it again whatever follows)
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(stage))
                {
                    PcMove.Over(f, Path.Combine(dir, Path.GetFileName(f)));
                }
                try { Directory.Delete(stage, true); } catch (Exception) { }        // (empty by now; one that stays goes at a later import)
                if (gameId == PcMods.Game) PcSaveWriter.Know();
                UnityEngine.Debug.Log("[PcSaveFiles] " + gameId + ": imported " + file + " (" + main.Length + " bytes)");
                return null;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcSaveFiles] import " + file + ": " + e);
                return "The save could not be imported: " + e.Message;
            }
        }

        /// <summary>Copies the game's save files to a new folder in the user folder's exports/; returns it, null: failed
        /// (`problem` says why).</summary>
        public static string Export(string gameId, string title, out string problem)
        {
            problem = null;
            try
            {
                string save = Find(gameId);
                if (save == null) { problem = "There is no save to export."; return null; }
                string root = Exports;
                string test = PcEnvironment.Get("EXPORT_DIR");   // (tests: a folder of their own)
                if (!string.IsNullOrEmpty(test)) root = test;
                foreach (char c in Path.GetInvalidFileNameChars()) title = title.Replace(c, ' ');
                string to = Path.Combine(root, title.Trim() + " " + Stamp);
                Directory.CreateDirectory(to);
                string from = Path.GetDirectoryName(save);
                // (2026-11-28: every file of the save folder - the saves and their side files, randomizer.txt - not just the two
                // saves: an exported National Dex save lost its per-form Pokedex)
                foreach (var f in Directory.GetFiles(from))
                    File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
                UnityEngine.Debug.Log("[PcSaveFiles] " + gameId + ": exported to " + to);
                return to;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcSaveFiles] export: " + e);
                problem = "The save could not be exported: " + e.Message;
                return null;
            }
        }

        /// <summary>Moves the game's save out (to "earlier saves"); returns where it went, null: failed (`problem` says why).</summary>
        public static string Delete(string gameId, out string problem)
        {
            problem = null;
            IDisposable held = null;
            try
            {
                held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(gameId), out string busy);
                if (held == null) { problem = busy; return null; }
                // (the randomizer's settings stay for the next new game, with a new seed - PcRandomizer)
                var rnd = global::PcRandomizer.Read(gameId);
                string kept = Keep(gameId, "deleted");
                if (kept == null) { problem = "There is no save to delete."; return null; }
                changed.Add(gameId);
                if (rnd.Mode != global::PcRandomizer.RMode.Off) { rnd.Seed = 0; global::PcRandomizer.Write(gameId, rnd); }
                return kept;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcSaveFiles] delete: " + e);
                problem = "The save could not be deleted: " + e.Message;
                return null;
            }
            finally
            {
                held?.Dispose();
            }
        }
    }
}
#endif
