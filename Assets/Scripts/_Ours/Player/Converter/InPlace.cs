// Lustre: a finished import takes its place, and a mod goes, without touching what somebody has open. Owned code.
//
// The game that runs has the files of its mods open, and on Windows such a file cannot be replaced or deleted (HeldFiles); on Linux and macOS
// another window would read the new file at the old one's places. So nothing is replaced where it lies:
//
//   National Dex.lustre            in place
//   National Dex.next.lustre       a finished newer one that waits (.next2, .next3: newer still). The highest number is the installed one.
//   .National Dex.lustre.gone      a number: that one and all below it are deleted, whether their files are still there or not
//
// (a mod's folder in mods/ the same way: "Name", "Name.next", ".Name.gone"). Each step is one rename or one small file, and what lies there
// between two steps is one of these states: a stop leaves the old import or the new one, never neither. Settle makes one file of it, when this
// window has none of them open and no other window is there: right away, or at the next start before anything is opened.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PcConvert
{
    public static class InPlace
    {
        static readonly Regex Next = new Regex(@"^(.+)\.next([0-9]*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        const string GoneMark = ".gone", ComingMark = ".coming";
        static readonly object gate = new object();

        /// <summary>Tests: called before every change on the disk.</summary>
        internal static Action Step;

        /// <summary>Told what could not be tidied up (the next start tries again).</summary>
        public static Action<string> Log;

        // ------------------------------------------------------------------ names

        /// <summary>The name a file or folder has or will have, and its number: 0 in place, 1 and up waiting.</summary>
        internal static string Place(string path, out int number)
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar), name = Path.GetFileName(full), end = "";
            if (name.EndsWith(PackFile.Extension, StringComparison.OrdinalIgnoreCase)) { end = name.Substring(name.Length - PackFile.Extension.Length); name = name.Substring(0, name.Length - end.Length); }
            var m = Next.Match(name);
            number = 0;
            if (!m.Success || m.Groups[2].Length > 0 && (!int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 2)) { number = 0; return full; }
            if (number == 0) number = 1;
            return Path.Combine(Path.GetDirectoryName(full), m.Groups[1].Value + end);
        }

        /// <summary>A name that stands for a waiting file or folder, not for one of its own.</summary>
        internal static bool Waits(string name) { Place(name, out int number); return number > 0; }

        static string Name(string place, int number)
        {
            if (number == 0) return place;
            string end = place.EndsWith(PackFile.Extension, StringComparison.OrdinalIgnoreCase) ? place.Substring(place.Length - PackFile.Extension.Length) : "";
            return place.Substring(0, place.Length - end.Length) + ".next" + (number == 1 ? "" : number.ToString(CultureInfo.InvariantCulture)) + end;
        }

        static bool There(string path) => File.Exists(path) || Directory.Exists(path);

        // the numbers of a place that are on the disk
        static List<int> Numbers(string place)
        {
            var found = new List<int>();
            string folder = Path.GetDirectoryName(place);
            if (!Directory.Exists(folder)) return found;
            foreach (var f in Directory.GetFileSystemEntries(folder))
                if (string.Equals(Place(f, out int n), place, StringComparison.OrdinalIgnoreCase)) found.Add(n);
            found.Sort();
            return found;
        }

        // (with a dot: in mods/ everything else that is no mod is taken for a download)
        static string Mark(string place) => Path.Combine(Path.GetDirectoryName(place), "." + Path.GetFileName(place) + GoneMark);

        static int Gone(string place)
        {
            try { return File.Exists(Mark(place)) && int.TryParse(File.ReadAllText(Mark(place)), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1; }
            catch (IOException) { return -1; }
        }

        /// <summary>Of these files or folders the installed ones: per name the newest that is not deleted.</summary>
        public static List<string> Installed(IEnumerable<string> paths)
        {
            var newest = new Dictionary<string, (int number, string path, int at)>(StringComparer.OrdinalIgnoreCase);
            int at = 0;
            foreach (var p in paths)
            {
                if (p.EndsWith(GoneMark, StringComparison.OrdinalIgnoreCase) || p.EndsWith(ComingMark, StringComparison.OrdinalIgnoreCase)) continue;
                string place = Place(p, out int n);
                at++;
                if (n <= Gone(place)) continue;
                if (!newest.TryGetValue(place, out var had)) newest[place] = (n, p, at);
                else if (n > had.number) newest[place] = (n, p, had.at);
            }
            return newest.Values.OrderBy(x => x.at).Select(x => x.path).ToList();
        }

        /// <summary>The two paths are one import, in place or waiting.</summary>
        public static bool Same(string a, string b) => string.Equals(Place(a, out _), Place(b, out _), StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ changing

        /// <summary>A finished file or folder becomes the installed one of `place`. True: under that name already; false: from the next start on.</summary>
        public static bool Put(string finished, string place)
        {
            place = Place(place, out _);
            lock (gate)
            {
                Wait(finished, place);
                return Settled(place);
            }
        }

        static void Wait(string finished, string place)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(place));
            // (above everything that is there or was deleted: it replaces nothing)
            Rename(finished, Name(place, Math.Max(Gone(place), Numbers(place).DefaultIfEmpty(0).Max()) + 1));
        }

        /// <summary>Deletes an installed file or folder: off the list at once, off the disk now or at the next start.</summary>
        public static bool Delete(string path)
        {
            string place = Place(path, out _);
            lock (gate)
            {
                var numbers = Numbers(place);
                if (numbers.Count == 0) return true;
                string mark = Mark(place), part = mark + ".new";
                Step?.Invoke();
                using (var f = new FileStream(part, FileMode.Create, FileAccess.Write))
                {
                    f.Write(System.Text.Encoding.ASCII.GetBytes(numbers.Max().ToString(CultureInfo.InvariantCulture)));
                    f.Flush(true);
                }
                Step?.Invoke();
                File.Move(part, mark, true);
                return Settled(place);
            }
        }

        static void Rename(string from, string to)
        {
            Step?.Invoke();
            if (Directory.Exists(from)) { MoveFolder(from, to); return; }
            HeldFiles.Changing(from);
            HeldFiles.Changing(to);
            PackFiles.Close(from);
            PackFiles.Close(to);
            if (Path.GetDirectoryName(Path.GetFullPath(from)) != Path.GetDirectoryName(Path.GetFullPath(to)))
            {
                // the working files can be on another disk: then this is a copy, and half a one must not have a name that counts
                File.Move(from, to + ComingMark, true);
                from = to + ComingMark;
                Step?.Invoke();
            }
            File.Move(from, to, true);
        }

        /// <summary>Tests: the rename of a folder, which no system does from one disk to another.</summary>
        internal static Action<string, string> FolderRename = Directory.Move;

        static void MoveFolder(string from, string to)
        {
            if (Path.GetDirectoryName(Path.GetFullPath(from)) == Path.GetDirectoryName(Path.GetFullPath(to))) { FolderRename(from, to); return; }
            try { FolderRename(from, to); return; }
            catch (IOException) when (Directory.Exists(from) && !There(to)) { }
            // another disk (--data elsewhere): copied under a name that does not count, and whole when it gets its own
            string coming = to + ComingMark;
            if (Directory.Exists(coming)) Directory.Delete(coming, true);
            foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories).Prepend(from)) Directory.CreateDirectory(coming + d.Substring(from.Length));
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(f, coming + f.Substring(from.Length));
            Step?.Invoke();
            Directory.Move(coming, to);
            Step?.Invoke();
            Directory.Delete(from, true);
        }

        // a data file under the name it has while it comes: whole, if it was moved within one disk or copied to the end
        static void Adopt(string coming)
        {
            string place = coming.Substring(0, coming.Length - ComingMark.Length);
            bool whole = false;                                         // (a folder never is: it gets its name as soon as it is)
            if (place.EndsWith(PackFile.Extension, StringComparison.OrdinalIgnoreCase))
                try { using var file = PackFile.Read(coming); whole = file.Fact(DataPlaces.Ready) != null && file.Verify().Count == 0; }
                catch (InvalidDataException) { }
            if (whole) Wait(coming, Place(place, out _)); else Erase(coming);
        }

        static void Erase(string path)
        {
            Step?.Invoke();
            HeldFiles.Changing(path);
            if (Directory.Exists(path)) Directory.Delete(path, true);
            else { PackFiles.Close(path); File.Delete(path); }
        }

        // one file or folder of what lies there, if nobody has any of it open
        static bool Settled(string place)
        {
            if (Numbers(place).Any(n => HeldFiles.Holder(Name(place, n)) != null)) return false;
            bool done = false;
            try { if (!DataUse.Alone(() => { Settle(place); done = true; })) return false; }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Log?.Invoke(Path.GetFileName(place) + ": " + x.Message + " The next start of Lustre finishes it."); }
            return done;
        }

        static void Settle(string place)
        {
            var numbers = Numbers(place);
            int gone = Gone(place), best = numbers.Where(n => n > gone).DefaultIfEmpty(-1).Max();
            string mark = Mark(place);
            if (best < 0)
            {
                foreach (int n in numbers) Erase(Name(place, n));
                Step?.Invoke();
                File.Delete(mark);                                      // (last: until then they count as deleted)
                return;
            }
            Step?.Invoke();
            File.Delete(mark);                                          // (first: what it named lies below the best one, which could get its number now)
            foreach (int n in numbers) if (n != best && n != 0) Erase(Name(place, n));
            if (best == 0) return;
            string from = Name(place, best);
            if (Directory.Exists(from) && There(place)) Erase(place);    // (a file is replaced in one step; of a folder half deleted the better one is still there)
            Rename(from, place);
        }

        /// <summary>At the start, before anything is opened: everything that waits in these folders.</summary>
        internal static void SettleAll(params string[] folders)
        {
            foreach (var folder in folders)
            {
                if (folder == null || !Directory.Exists(folder)) continue;
                foreach (var f in Directory.GetFileSystemEntries(folder, "*" + ComingMark))
                    try { Adopt(f); }
                    catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Log?.Invoke(Path.GetFileName(f) + ": " + x.Message); }
                var places = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFileSystemEntries(folder))
                    if (Path.GetFileName(f) is var name && name.StartsWith('.') && name.EndsWith(GoneMark, StringComparison.OrdinalIgnoreCase))
                        places.Add(Path.GetFullPath(Path.Combine(folder, name.Substring(1, name.Length - 1 - GoneMark.Length))));
                    else if (name.StartsWith('.') && name.EndsWith(GoneMark + ".new", StringComparison.OrdinalIgnoreCase)) File.Delete(f);
                    else { string place = Place(f, out int n); if (n > 0) places.Add(place); }
                foreach (var place in places)
                    try { Settle(place); }
                    catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Log?.Invoke(Path.GetFileName(place) + ": " + x.Message); }
            }
        }
    }

    /// <summary>Which windows use a data folder. Each holds the lock "in use" together with the others; the one that wants to change a file has to be
    /// the only one. "changing" is held for the moment in which that is found out, so that nobody else comes in between.</summary>
    public static class DataUse
    {
        static string inUse, changing;
        static FileStream mine;
        static readonly object gate = new object();

        /// <summary>Tests: how long a start waits for its turn.</summary>
        internal static int Patience = 30000;

        /// <summary>At the start of the program, before a data file is opened: what waits is settled when no other window is there. False: another
        /// window has been changing the data all the time; this one is not counted and must not use the data.</summary>
        public static bool Begin(string data, params string[] folders)
        {
            string folder = SetupLock.LockFolder(data, out string mark), use = Path.Combine(folder, mark + "in use.lock");
            lock (gate)
            {
                if (mine != null && use == inUse) return true;                 // (asked again: this window is counted, and has files open by now)
                mine?.Dispose();
                mine = null;
                Directory.CreateDirectory(folder);
                inUse = use;
                changing = Path.Combine(folder, mark + "changing.lock");
                // (another window starting at the same moment needs it for as long as a few renames take)
                FileStream turn = null;
                for (var clock = System.Diagnostics.Stopwatch.StartNew(); (turn = Lock(changing, true)) == null && clock.ElapsedMilliseconds < Patience;) System.Threading.Thread.Sleep(50);
                if (turn == null) return false;
                using (turn)
                {
                    using (var alone = Lock(inUse, true))
                        if (alone != null) InPlace.SettleAll(folders);
                    return (mine = Lock(inUse, false)) != null;
                }
            }
        }

        /// <summary>Runs it while no other window uses the data folder; false: one does, and it did not run.</summary>
        public static bool Alone(Action change)
        {
            lock (gate)
            {
                if (inUse == null) { change(); return true; }             // (a tool without windows)
                using var turn = Lock(changing, true);
                if (turn == null) return false;
                mine?.Dispose();
                try
                {
                    using var alone = Lock(inUse, true);
                    if (alone == null) return false;
                    change();
                    return true;
                }
                finally { mine = Lock(inUse, false); }
            }
        }

        /// <summary>For tests: this program no longer counts as a window.</summary>
        internal static void End() { lock (gate) { mine?.Dispose(); mine = null; inUse = changing = null; } }

        // (a lock across processes on every system, as SetupLock's; null: somebody else has it)
        static FileStream Lock(string path, bool alone)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, alone ? FileAccess.ReadWrite : FileAccess.Read, alone ? FileShare.None : FileShare.Read); }
            catch (IOException x) when (SetupLock.HeldElsewhere(x)) { return null; }
        }
    }
}
