#if !SWITCH
// PC platform layer: one write of the game's save, from the lock to the last file.
//
// The game writes a save by deleting the old file and writing the new one in its place, and never looks whether that worked. On a
// computer it can fail: another Lustre window imports or restores this save (it holds the folder's lock, PcConvert.SaveLock), the
// disk is full, the drive is gone. So (edit layer: SaveSystem.SaveCore, ThreadLoop, Save, LoadCore; clean room: SaveSystem.SaveAsync):
//   - the files a write replaces wait in <the game's save dir>/"being written" until the new ones are there, byte for byte, side
//     files too; a write that fails puts them back. A list beside them (ListFile), written before the first one moves, says what the old
//     files were and what the new ones have to be. After a crash or a power cut the next start (Recover) goes by it: the new save stays
//     only when it is proven whole. Else the one from before is back, what the write left lies in "earlier saves", and the player is told;
//   - the save in the folder may not be the one this window knows (Loaded, and its own writes): another window has imported, restored or
//     played on. That one is copied to "earlier saves" before anything replaces it, and the player is told. When it cannot be copied,
//     nothing is written;
//   - the background save (every save the game makes in play: the report window, autosave, link trades, gifts) tries again until it is
//     written. The save system stays busy meanwhile, so the game goes on saying "Saving" and never says "saved";
//   - after 1.5 s of that the player reads why (PcSaveNotice) and can go on without the save, or close Lustre without it.
// A lock file that cannot be opened stops no save: the write goes on without the lock, as it did before there was one.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace PcPlatform
{
    public sealed class PcSaveWriter : IDisposable
    {
        public const string PreviousFolder = "being written";      // (there only while the game writes)

        // what the files of a write were and what they have to be: a line each, "old|new <SHA-256> <name>", then "end"; "done" once the new
        // ones are whole. The last file to go: without it the old files would pass for the right ones (Settle)
        const string ListFile = "files.txt";

        readonly IDisposable held;
        readonly string folder, previous;
        readonly List<string> replaced = new List<string>();
        readonly Dictionary<string, byte[]> files;          // by name: the bytes each file of this write has to hold
        readonly HashSet<string> existed = new HashSet<string>();
        /// <summary>Told after each whole save, on the thread that wrote it (PcGameClock).</summary>
        internal static System.Action OnWritten;
        bool written;

        // of the last attempt on this thread
        [ThreadStatic] static bool blocked;
        [ThreadStatic] static string problem;

        /// <summary>Tests: milliseconds a save takes longer.</summary>
        internal static int TestSlow;
        /// <summary>Tests: deleting a file.</summary>
        internal static Action<string> Delete = File.Delete;

        static volatile string waiting;
        static volatile bool giveUp, lost;
        static long since;

        /// <summary>Takes the save folder for one write of `data` and its side files (null: none). Null: nothing was touched and nothing may
        /// be written now - another window is changing this save, or a save there could not be put in safety first.</summary>
        public static PcSaveWriter Begin(byte[] data, byte[] dexEx, byte[] nuzlocke, bool main, bool backup)
        {
            problem = null;
            var held = PcSaveFiles.BeginWrite(out string busy);
            blocked = held == null;
            if (blocked) { problem = busy; PcExitGuard.Tried(); return null; }
            PcClosing.Hold();
            string folder = PcSaveFiles.Folder(PcMods.Game);
            try
            {
                Settle(PcMods.Game);
                Discard(Path.Combine(folder, PreviousFolder));      // (the next list needs an empty place)
                KeepOthers(folder, main, backup);
                return new PcSaveWriter(held, folder, data, dexEx, nuzlocke, main, backup);
            }
            catch (Exception e)
            {
                problem = Reason(e);
                if (waiting == null) UnityEngine.Debug.LogWarning("[PcSaveWriter] a save there cannot be put in safety: " + e);
                held.Dispose();
                PcExitGuard.Tried();
                PcClosing.Release();
                return null;
            }
        }

        PcSaveWriter(IDisposable held, string folder, byte[] data, byte[] dexEx, byte[] nuzlocke, bool main, bool backup)
        {
            this.held = held;
            this.folder = folder;
            previous = Path.Combine(folder, PreviousFolder);
            files = new Dictionary<string, byte[]>();
            // (a save after its side files: once it is set aside, all of them are)
            foreach (var (written, save) in new[] { (main, PcSaveFiles.Main), (backup, PcSaveFiles.Backup) })
            {
                if (!written) continue;
                if (dexEx != null) files[save + ".dexex"] = dexEx;
                if (nuzlocke != null) files[save + ".nuzlocke"] = nuzlocke;
                files[save] = data;
            }
            foreach (string name in files.Keys)         // (all of them before anything can fail: PutBack takes the others for new)
                if (File.Exists(Path.Combine(folder, name))) existed.Add(name);
            try
            {
                var list = new System.Text.StringBuilder();
                foreach (var f in files)
                {
                    if (existed.Contains(f.Key))
                        list.Append("old ").Append(Hash(File.ReadAllBytes(Path.Combine(folder, f.Key)))).Append(' ').Append(f.Key).Append('\n');
                    list.Append("new ").Append(Hash(f.Value)).Append(' ').Append(f.Key).Append('\n');
                }
                list.Append("end\n");
                Directory.CreateDirectory(previous);
                using (var o = new FileStream(Path.Combine(previous, ListFile), FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    o.Write(System.Text.Encoding.ASCII.GetBytes(list.ToString()));
                    o.Flush(true);
                }
                foreach (string name in files.Keys)
                    if (existed.Contains(name)) SetAside(name);
            }
            catch (Exception)
            {
                PutBack();              // (no write without the net: one that failed then would have cost the old save)
                throw;
            }
        }

        void SetAside(string name)
        {
            string at = Path.Combine(folder, name), to = Path.Combine(previous, name);
            try { PcMove.Over(at, to); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // (held by a program that lets it be read; on the disk before the game deletes the original)
                byte[] all = File.ReadAllBytes(at);
                using var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None);
                o.Write(all);
                o.Flush(true);
            }
            replaced.Add(name);
        }

        // The state before this write: every file it replaced comes back, a file it made anew goes. What cannot come back now stays where it
        // is with the list, and Settle does it before the next write.
        void PutBack()
        {
            bool stays = false;
            foreach (string name in files.Keys)
                if (!existed.Contains(name))
                    try { Delete(Path.Combine(folder, name)); }
                    catch (Exception e) { stays = true; UnityEngine.Debug.LogWarning("[PcSaveWriter] " + name + " cannot be deleted: " + e.Message); }
            foreach (string name in replaced.ToArray())
                try
                {
                    PcMove.Over(Path.Combine(previous, name), Path.Combine(folder, name));
                    replaced.Remove(name);
                }
                catch (Exception e) { UnityEngine.Debug.LogWarning("[PcSaveWriter] " + name + " stays in " + previous + ": " + e.Message); }
            if (replaced.Count == 0 && !stays) RemovePrevious(previous);
        }

        static void RemovePrevious(string previous) { try { Discard(previous); } catch (Exception) { } }

        // The old files, then the list: as long as one of them is there, the list says what it is.
        static void Discard(string previous)
        {
            if (!Directory.Exists(previous)) return;
            string list = Path.Combine(previous, ListFile);
            foreach (string f in Directory.GetFiles(previous))
                if (f != list) Delete(f);
            Delete(list);
            Directory.Delete(previous, true);
        }

        // The new files are whole: whatever is left of the old ones after this only has to go, even when something else puts a save there.
        void Done()
        {
            try
            {
                using var o = new FileStream(Path.Combine(previous, ListFile), FileMode.Append, FileAccess.Write, FileShare.None);
                o.Write(System.Text.Encoding.ASCII.GetBytes("done\n"));
                o.Flush(true);
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[PcSaveWriter] " + ListFile + ": " + e.Message); }      // (the checksums say it too)
        }

        /// <summary>The game's write is over. True when every file of it holds what it should.</summary>
        public bool End(bool saved)
        {
            if (TestSlow > 0) Thread.Sleep(TestSlow);
            if (saved)
                foreach (var f in files)
                    if (!(saved = Holds(f.Key, f.Value))) break;
            written = saved;
            if (saved)
            {
                Done();
                OnWritten?.Invoke();
                if (waiting != null) UnityEngine.Debug.Log("[PcSaveWriter] the save is written now");
                waiting = null;
                giveUp = lost = false;
                lock (known)
                    foreach (var f in files)
                        if (IsSave(f.Key)) known[f.Key] = Hash(f.Value);
            }
            else problem ??= "the save file could not be written";
            return saved;
        }

        bool Holds(string name, byte[] data)
        {
            try { return File.ReadAllBytes(Path.Combine(folder, name)).AsSpan().SequenceEqual(data); }
            catch (Exception e) { problem = Reason(e); return false; }
        }

        /// <summary>The two reasons a player can do something about, as PcStartMenuWords has them.</summary>
        public const string Full = "the disk is full.", Denied = "Lustre is not allowed to write to the save folder.";

        static string Reason(Exception e)
        {
            if (e is UnauthorizedAccessException) return Denied;
            // (ENOSPC; ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL)
            int code = e.HResult & 0xFFFF;
            return e is IOException && (Path.DirectorySeparatorChar == '\\' ? code is 39 or 112 : e.HResult == 28) ? Full : e.Message;
        }

        /// <summary>The game's write threw (a full disk, a drive that is gone).</summary>
        public bool Failed(Exception e)
        {
            problem = Reason(e);
            if (waiting == null) UnityEngine.Debug.LogWarning("[PcSaveWriter] writing the save: " + e);
            return false;
        }

        public void Dispose()
        {
            try
            {
                if (!written)
                {
                    PcFs.CloseUnder(folder);        // (the game closes no file after an error; Windows would keep it locked)
                    PutBack();
                }
                else RemovePrevious(previous);      // (one that stays is known to be over by its list: Settle)
                held.Dispose();
            }
            finally
            {
                PcExitGuard.Tried();
                PcClosing.Release();
            }
        }

        // ---- the save this window knows -------------------------------------------------------------------------------------------------

        static readonly Dictionary<string, string> known = new Dictionary<string, string>();       // Main, Backup: SHA-256, null: not there

        static bool IsSave(string name) => name == PcSaveFiles.Main || name == PcSaveFiles.Backup;
        static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
        static string HashOf(string file) => File.Exists(file) ? Hash(File.ReadAllBytes(file)) : null;

        /// <summary>The game's save as it lies there is the one this window goes on from: at the start, after an import or a restore of its
        /// own.</summary>
        public static void Know()
        {
            string folder = PcSaveFiles.Folder(PcMods.Game);
            foreach (string name in new[] { PcSaveFiles.Main, PcSaveFiles.Backup })
                try
                {
                    string hash = HashOf(Path.Combine(folder, name));
                    lock (known) known[name] = hash;
                }
                catch (Exception e) { UnityEngine.Debug.LogWarning("[PcSaveWriter] " + name + ": " + e.Message); }
        }

        /// <summary>The game has loaded these bytes (path as it names it, "SaveData:/SaveData.bin").</summary>
        public static void Loaded(string path, byte[] buffer, int length)
        {
            Know();
            string name = path.Substring(path.LastIndexOf('/') + 1);
            // (what was read, not what lies there: another window may have replaced it in between)
            if (IsSave(name))
                lock (known) known[name] = Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, Math.Min(length, buffer.Length))));
            global::PcRandomizer.Remember();
        }

        // A save about to be replaced that this window has not seen: a copy of the whole save goes to "earlier saves" first. Throws when that
        // does not work.
        static void KeepOthers(string folder, bool main, bool backup)
        {
            bool foreign = false;
            foreach (var (written, name) in new[] { (main, PcSaveFiles.Main), (backup, PcSaveFiles.Backup) })
            {
                string hash = written ? HashOf(Path.Combine(folder, name)) : null;
                if (hash == null) continue;
                lock (known) foreign |= !known.TryGetValue(name, out string mine) || mine != hash;
            }
            if (!foreign) return;
            string kept = PcSaveFiles.KeepCopy(PcMods.Game, "from_another_window");
            Know();                         // (kept once: a write that fails after this does not keep it again)
            global::PcRandomizer.WriteOwn();
            Notice = OtherWindow;
            UnityEngine.Debug.LogWarning("[PcSaveWriter] another window had changed this save; its state is kept in " + kept);
        }

        /// <summary>What the player has to be told about their saves, once (PcSaveNotice, PcStartMenuWords), or null.</summary>
        public static volatile string Notice;
        public const string OtherWindow = "Another Lustre window had changed this save. Its state is kept in the folder \"earlier saves\".",
            CutOff = "The last save was cut off. You have the one from before; the other is kept in the folder \"earlier saves\".";

        // ---- what a failed attempt leads to -----------------------------------------------------------------------------------------

        /// <summary>The save thread, after an attempt that wrote nothing: waits a moment. True: try again. False: the player went on
        /// without this save.</summary>
        public static bool Again()
        {
            string why = blocked ? "" : problem ?? "";
            if (waiting == null)
            {
                Volatile.Write(ref since, Environment.TickCount64);
                UnityEngine.Debug.LogWarning("[PcSaveWriter] the save is not written yet: " + problem);
            }
            waiting = why;
            for (int i = blocked ? 2 : 20; i > 0 && !giveUp; i--) Thread.Sleep(50);
            if (!giveUp) return true;
            UnityEngine.Debug.LogWarning("[PcSaveWriter] the player went on without this save: " + problem);
            lost = true;
            waiting = null;
            giveUp = false;
            return false;
        }

        /// <summary>The same for a save on the main thread, which must not stand still: true a few times while another window has the
        /// folder. False: hand the save to the save thread.</summary>
        public static bool AgainSoon(int attempt)
        {
            if (!blocked || attempt >= 8) return false;
            Thread.Sleep(50);
            return true;
        }

        /// <summary>The save on its way has not been written for 1.5 s: why ("": another window is changing it). Else null.</summary>
        public static string Stuck
        {
            get
            {
                string why = waiting;
                return why != null && Environment.TickCount64 - Volatile.Read(ref since) >= 1500 ? why : null;
            }
        }

        /// <summary>The last save was given up: the files hold an older one.</summary>
        public static bool Lost => lost;

        /// <summary>The player goes on without the save that is stuck.</summary>
        public static void GiveUp() { if (waiting != null) giveUp = true; }

        /// <summary>At the start, before a save is read: a write that never ended (a crash, a power cut) is settled.</summary>
        public static void Recover(string gameId)
        {
            string previous = Path.Combine(PcSaveFiles.Folder(gameId), PreviousFolder);
            // (another window may be writing right now: its files are half there for a moment)
            for (int wait = 0; Directory.Exists(previous); wait++)
            {
                using (var held = PcConvert.SaveLock.TryTake(PcMods.SaveDirOf(gameId), out _))
                    if (held != null)
                    {
                        try { Settle(gameId); return; }
                        catch (Exception) when (wait < 30) { }          // (a scanner has a file open)
                    }
                if (wait >= 30) throw new IOException("a write of this save has not ended, or its files cannot be moved: " + previous);
                Thread.Sleep(100);
            }
        }

        // What a write that did not end has left, by its list (the folder's lock held). Per save with its side files: all new files whole, and
        // they stay; anything else, and the old ones come back. A file that is neither the old nor the whole new one is moved to "earlier
        // saves", as is an old one that is not what the list says. Throws when a file cannot be moved: the old ones are still in `previous`
        // then, and nothing may be written over them.
        internal static void Settle(string gameId)
        {
            string folder = PcSaveFiles.Folder(gameId), previous = Path.Combine(folder, PreviousFolder);
            if (!Directory.Exists(previous)) return;
            Dictionary<string, string> old = new Dictionary<string, string>(), fresh = new Dictionary<string, string>();
            bool listed = false, done = false;
            string listFile = Path.Combine(previous, ListFile);
            if (File.Exists(listFile))
                foreach (string line in File.ReadAllLines(listFile))
                {
                    var part = line.Split(new[] { ' ' }, 3);
                    if (part.Length == 3) (part[0] == "old" ? old : fresh)[part[2]] = part[1];
                    else if (line == "end") listed = true;
                    else if (line == "done") done = listed;
                }
            if (done) { RemovePrevious(previous); return; }         // (one that cannot go yet harms nothing)
            var aside = Directory.GetFiles(previous).Select(Path.GetFileName).Where(n => n != ListFile).ToList();
            // (the list is whole before the first file moves: without it nothing moved, or it was lost and only the old files count)
            if (!listed) { old.Clear(); fresh.Clear(); foreach (string n in aside) fresh[n] = ""; }
            string to = null;
            foreach (string save in new[] { PcSaveFiles.Main, PcSaveFiles.Backup })
            {
                var names = fresh.Keys.Where(n => n == save || n.StartsWith(save + ".", StringComparison.Ordinal)).ToList();
                if (names.All(n => HashOf(Path.Combine(folder, n)) == fresh[n])) continue;
                var others = new List<string>();
                foreach (string n in names)
                {
                    string at = Path.Combine(folder, n), back = Path.Combine(previous, n), there = HashOf(at);
                    if (there != null && old.TryGetValue(n, out string was) && there == was) continue;      // (never moved, or back already)
                    // (the old one never moved, and somebody put this one in its place: there is nothing to put back for it)
                    if (there != null && old.ContainsKey(n) && !File.Exists(back)) { others.Add(n); continue; }
                    if (there != null)
                    {
                        to ??= PcSaveFiles.NewHistoryFolder(gameId, "cut_off");
                        PcMove.Over(at, Path.Combine(to, n));
                    }
                    if (!File.Exists(back)) continue;
                    if (!old.TryGetValue(n, out was) || HashOf(back) == was) { PcMove.Over(back, at); continue; }
                    to ??= PcSaveFiles.NewHistoryFolder(gameId, "cut_off");
                    PcMove.Over(back, Path.Combine(to, "damaged " + n));
                }
                // (a cut-off backup: the save itself is the new one; no save at all: the start asks about the backup)
                if (to != null && save == PcSaveFiles.Main && File.Exists(Path.Combine(folder, save))) Notice = CutOff;
                UnityEngine.Debug.LogWarning("[PcSaveWriter] " + save + ": its last write never ended, " +
                    (others.Count > 0 ? "and other files were put there since; they stay: " + string.Join(", ", others) : "the save from before it is back") + (to == null ? "" : "; what was written is in " + to));
            }
            Discard(previous);
        }
    }
}
#endif
