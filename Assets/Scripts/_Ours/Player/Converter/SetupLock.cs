// Lustre: one first start / conversion / mod import per data folder at a time, and one save backup / import / restore per
// save folder (SaveLock) (owned code).
using System;
using System.IO;

namespace PcConvert
{
    /// <summary>An exclusive lock file in the data folder (LockFolder), held while a first start converts or installs and while a mod is
    /// imported. A second Lustre window on the same data folder would otherwise write the same .new / .part files. FileShare.None
    /// is a real cross-process lock on Windows and an advisory flock on Linux/macOS (.NET); a crash releases it with the process. The file stays (empty).</summary>
    public static class SetupLock
    {
        public const string FileName = "setup.lock";

        /// <summary>The held lock, or null with the message to show when another Lustre holds it.</summary>
        public static IDisposable TryTake(string dataRoot, out string problem) => TryTake(dataRoot, out problem, out _);

        /// <summary>As TryTake; elsewhere: null because another setup holds it (not because the file could not be opened).</summary>
        public static IDisposable TryTake(string dataRoot, out string problem, out bool elsewhere) =>
            TryTakeFile(LockFolder(dataRoot, out string mark), mark + FileName, Busy(dataRoot), "setup", out problem, out elsewhere);

        /// <summary>Where the locks of a folder lie. The data folder's, and those of a data file in it: in the folder itself, so that everybody who
        /// uses it meets there, also two copies of Lustre with working files of their own (--data). Any other folder's: with the working files,
        /// under a name made from the folder's.</summary>
        internal static string LockFolder(string folder, out string mark)
        {
            mark = "";
            if (DataPlaces.Cache == null) return folder;
            string full = Name(folder);
            if (DataPlaces.Data != null)
            {
                string data = Name(DataPlaces.Data);
                if (full == data || PackFiles.Split(folder, out string file, out _) && Name(Path.GetDirectoryName(Path.GetFullPath(file))) == data)
                    return Path.Combine(DataPlaces.Data, DataLocks);
            }
            mark = Path.GetFileName(full) + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(full)), 0, 4).ToLowerInvariant() + " ";
            return Path.Combine(DataPlaces.Cache, "locks");
        }

        /// <summary>The locks' folder in the data folder.</summary>
        internal const string DataLocks = ".locks";

        // one name for a folder however it is written (Windows and macOS: upper and lower case are the same there)
        static string Name(string folder)
        {
            string full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
            return CaseMatters ? full : full.ToLowerInvariant();
        }

        /// <summary>Tests: as on the other systems.</summary>
        internal static bool CaseMatters = Path.DirectorySeparatorChar != '\\' && !System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX);

        /// <summary>The lock file `fileName` in `folder` (made when missing), taken as TryTake takes the setup lock: null with `busy`
        /// as the problem when another process or another thread of this one holds it; a nested take on the thread that holds it
        /// releases nothing. `what` names it in the message when the file cannot be opened.</summary>
        internal static IDisposable TryTakeFile(string folder, string fileName, string busy, string what, out string problem, out bool elsewhere)
        {
            problem = null;
            elsewhere = false;
            Directory.CreateDirectory(folder);
            string path = Path.GetFullPath(Path.Combine(folder, fileName));
            int me = System.Threading.Thread.CurrentThread.ManagedThreadId;
            lock (HeldHere)
                if (HeldHere.TryGetValue(path, out int owner))
                {
                    // this thread holds it already (the first start's install with --data on the player folder): a nested take;
                    // another thread of this process is another setup, refused as another window's would be
                    if (owner == me) return new Held(null, null);
                    problem = busy;
                    elsewhere = true;
                    return null;
                }
            try
            {
                var f = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);      // (kept after use: deleting it would race the next taker)
                lock (HeldHere) HeldHere[path] = me;
                return new Held(f, path);
            }
            catch (IOException x) when (HeldElsewhere(x))
            {
                problem = busy;
                elsewhere = true;
                return null;
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException)
            {
                problem = "Lustre could not open its " + what + " lock file in " + folder + " (" + x.GetType().Name + ": " + x.Message + ").";
                return null;
            }
        }

        internal static string Busy(string dataRoot) => "Lustre is already setting up in another window (it converts the game or imports a mod into " +
            dataRoot + "). Wait for it to finish or close it, then try again.";

        static readonly System.Collections.Generic.Dictionary<string, int> HeldHere = new System.Collections.Generic.Dictionary<string, int>(
            Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        /// <summary>A taken lock (or, with no file, a nested take in the process that holds it: releases nothing).</summary>
        sealed class Held : IDisposable
        {
            FileStream file;
            readonly string path;
            public Held(FileStream file, string path) { this.file = file; this.path = path; }
            public void Dispose()
            {
                if (file == null) return;
                lock (HeldHere) HeldHere.Remove(path);
                file.Dispose();
                file = null;
            }
        }

        /// <summary>The lock is held by another process: a sharing or lock violation on Windows (ERROR_SHARING_VIOLATION 32,
        /// ERROR_LOCK_VIOLATION 33), a refused flock on Linux/macOS (.NET reports EWOULDBLOCK's errno, 11 / 35, as HResult).</summary>
        internal static bool HeldElsewhere(IOException x)
        {
            if (x.GetType() != typeof(IOException)) return false;      // (not found, path too long, ...: not a held lock)
            int h = x.HResult;
            if (Path.DirectorySeparatorChar == '\\') { int code = h & 0xFFFF; return code == 32 || code == 33; }
            return h == 11 || h == 35;
        }
    }

    /// <summary>One save backup, save import or backup restore per save folder (a game's PcMods.SaveDirOf) at a time, across
    /// processes: two Lustre windows can have the same save folder open (SetupLock covers only first starts and mod imports). A
    /// lock file there, taken as SetupLock's; its holder works in a staging folder of its own (StageName), so nothing another
    /// operation stages is ever installed or cleaned up by this one.</summary>
    public static class SaveLock
    {
        public const string FileName = "save.lock";

        /// <summary>The held lock, or null with the message to show (another window or thread is changing this save folder).</summary>
        public static IDisposable TryTake(string saveDir, out string problem) => TryTake(saveDir, out problem, out _);

        /// <summary>As TryTake; elsewhere: null because another window or thread holds it (not because the file could not be opened).</summary>
        public static IDisposable TryTake(string saveDir, out string problem, out bool elsewhere) =>
            SetupLock.TryTakeFile(SetupLock.LockFolder(saveDir, out string mark), mark + FileName, "Lustre is changing this save in another window (a backup, an import or a restore " +
                "in " + saveDir + "). Wait for it to finish or close it, then try again.", "save", out problem, out elsewhere);

        /// <summary>A staging folder name of this operation's own beside `path`: path + "." + what + "." + process id + "-" + a new
        /// GUID (+ suffix), unique across operations and processes.</summary>
        public static string StageName(string path, string what, string suffix = "") =>
            path + "." + what + "." + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + suffix;
    }
}
