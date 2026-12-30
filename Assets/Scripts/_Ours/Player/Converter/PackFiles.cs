// Lustre: files on disk and files inside a Lustre data file, under one kind of path. Owned code.
//
// "<data>/Brilliant Diamond.lustre/AssetAssistant/Dpr/shaders" names an entry of that data file: a data file is a folder to everything here, so
// code that joins, walks and compares paths works as it does on disk. Every other path is an ordinary file. A real folder with the name of a
// data file is used as it is (an unpacked one, for development).
// PackFiles and PackFolders have the names of System.IO's File and Directory, so a source that reads game data says at its top
//     using File = PcConvert.PackFiles;            // (also files inside Lustre data files)
// and needs no other change.
//
// A game's copy that is no folder (a .nup file: MountedCopy) is read the same way under its own path while it is mounted.
//
// Loose (--loose <folder>, for tests): <folder>/<data file's name, with .lustre>/<path> goes over the entry of that path.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PcConvert
{
    public static class PackFiles
    {
        static readonly Dictionary<string, PackFile> open = new Dictionary<string, PackFile>(Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        /// <summary>A folder whose files go over the data files' entries; null: none.</summary>
        public static string Loose;

        // ------------------------------------------------------------------ which file

        /// <summary>The data file a path leads into and the path inside it ("" for the data file itself); false: an ordinary path.</summary>
        public static bool Split(string path, out string file, out string rel)
        {
            file = rel = null;
            if (path == null) return false;
            for (int at = 0; (at = path.IndexOf(PackFile.Extension, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += PackFile.Extension.Length)
            {
                int after = at + PackFile.Extension.Length;
                if (after < path.Length && path[after] != '/' && path[after] != '\\') continue;
                string f = path.Substring(0, after);
                if (Directory.Exists(f)) continue;                                  // (an unpacked one)
                file = f;
                rel = after >= path.Length ? "" : string.Join("/", path.Substring(after).Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Where(p => p != "."));
                return true;
            }
            return false;
        }

        /// <summary>The open data file of a path to one, opened for reading when it is not open; null when there is none.</summary>
        public static PackFile Mount(string file)
        {
            string key = Path.GetFullPath(file);
            lock (open)
            {
                if (open.TryGetValue(key, out var p)) return p;
                if (!File.Exists(key)) return null;
                p = PackFile.Read(key);
                PackUpdate.Lay(p);                                                  // (a small file beside a game's)
                return open[key] = p;
            }
        }

        /// <summary>Opens a data file for changes: every path into it reads and writes this one until Close.</summary>
        public static PackFile MountForWriting(string file)
        {
            string key = Path.GetFullPath(file);
            lock (open)
            {
                if (open.TryGetValue(key, out var p))
                {
                    if (p.Writable) return p;
                    Close(file);
                }
                return open[key] = PackFile.Write(key);
            }
        }

        /// <summary>Closes a data file (committing nothing); the next use opens it again.</summary>
        public static void Close(string file)
        {
            lock (open)
                if (open.Remove(Path.GetFullPath(file), out var p))
                {
                    PackFolders.Forget(p);
                    p.Dispose();
                }
        }

        /// <summary>The end of a run that wrote a data file: what it put counts, and the file is closed. held: its lock on the folder
        /// (SetupLock); a run that did not get it (null) leaves the file alone, it is open for the one that did.</summary>
        public static void Finish(IDisposable held, string file)
        {
            if (held == null) return;
            var p = Mount(file);
            if (p == null || !p.Writable) return;
            try { p.Commit(); }
            finally { Close(file); }                            // (also when the disk is full: another window may write it then)
        }

        static string LooseFile(string file, string rel)
        {
            if (Loose == null || rel.Length == 0) return null;
            string p = Path.Combine(Loose, Path.GetFileName(file), rel);
            return File.Exists(p) ? p : null;
        }

        // an entry of a path into a data file, or the loose file over it
        static bool Find(string file, string rel, out PackFile pack, out PackEntry entry, out string loose)
        {
            pack = null; entry = null;
            if ((loose = LooseFile(file, rel)) != null) return true;
            pack = Mount(file);
            return pack != null && rel.Length > 0 && pack.TryGet(rel, out entry);
        }

        static FileNotFoundException Missing(string path) => new FileNotFoundException("There is no " + path, path);

        /// <summary>Where a file's data really lies: a file on disk and the place in it (0: the file itself). False: there is no such file.</summary>
        public static bool Locate(string path, out string file, out long offset, out long length)
        {
            offset = length = 0;
            if (!Split(path, out var pf, out var rel))
            {
                file = path;
                if (!File.Exists(path)) return false;
                length = new FileInfo(path).Length;
                return true;
            }
            file = null;
            if (!Find(pf, rel, out var pack, out var e, out var loose)) return false;
            if (loose != null) { file = loose; length = new FileInfo(loose).Length; }
            else { file = pack.FileOf(e); offset = e.Offset; length = e.Length; }
            return true;
        }

        // ------------------------------------------------------------------ reading

        public static bool Exists(string path) => MountedCopy.Find(path, out var copy, out var name) ? copy.Has(name)
            : Split(path, out var f, out var rel) ? Find(f, rel, out _, out _, out _) : File.Exists(path);

        public static byte[] ReadAllBytes(string path)
        {
            if (MountedCopy.Find(path, out var copy, out var name)) return copy.Bytes(name);
            if (!Split(path, out var f, out var rel)) return File.ReadAllBytes(path);
            if (!Find(f, rel, out var pack, out var e, out var loose)) throw Missing(path);
            return loose != null ? File.ReadAllBytes(loose) : pack.Bytes(e);
        }

        public static Stream OpenRead(string path)
        {
            if (MountedCopy.Find(path, out var copy, out var name)) return copy.Open(name);
            if (!Split(path, out var f, out var rel)) return File.OpenRead(path);
            if (!Find(f, rel, out var pack, out var e, out var loose)) throw Missing(path);
            return loose != null ? File.OpenRead(loose) : pack.Open(e);
        }

        public static StreamReader OpenText(string path) => new StreamReader(OpenRead(path), Encoding.UTF8, true);

        public static string ReadAllText(string path)
        {
            using var r = OpenText(path);
            return r.ReadToEnd();
        }

        public static string[] ReadAllLines(string path) => ReadLines(path).ToArray();

        public static IEnumerable<string> ReadLines(string path)
        {
            using var r = OpenText(path);
            for (string l; (l = r.ReadLine()) != null;) yield return l;
        }

        public static long Length(string path) => MountedCopy.Find(path, out var copy, out var name) ? copy.Length(name) : Locate(path, out _, out _, out long n) ? n : throw Missing(path);

        public static DateTime GetLastWriteTimeUtc(string path)
        {
            if (!Split(path, out var f, out var rel)) return File.GetLastWriteTimeUtc(path);
            if (!Find(f, rel, out _, out var e, out var loose)) return File.GetLastWriteTimeUtc(path);
            return loose != null ? File.GetLastWriteTimeUtc(loose) : new DateTime(e.Time, DateTimeKind.Utc);
        }

        /// <summary>A real file with this content, for what takes nothing but a file's path (a movie player, a DLL): the file itself, or a
        /// copy of the entry among the working files, made again only when it is another one.</summary>
        public static string OnDisk(string path, string folder)
        {
            if (!Split(path, out var f, out var rel)) return path;
            if (!Find(f, rel, out var pack, out var e, out var loose)) return path;                 // (the reader says it is missing)
            if (loose != null) return loose;
            string dir = Path.Combine(DataPlaces.Work(folder), Convert.ToHexString(e.Hash, 0, 8).ToLowerInvariant());
            string to = Path.Combine(dir, Path.GetFileName(e.Path));
            if (File.Exists(to) && new FileInfo(to).Length == e.Length) return to;
            Directory.CreateDirectory(dir);
            string part = to + "." + Guid.NewGuid().ToString("N");
            try { File.WriteAllBytes(part, pack.Bytes(e)); File.Move(part, to, true); }
            finally { if (File.Exists(part)) File.Delete(part); }
            return to;
        }

        // ------------------------------------------------------------------ writing (a data file must be mounted for it)

        static PackFile Target(string file)
        {
            var p = Mount(file);
            if (p == null || !p.Writable) throw new InvalidOperationException(file + " is not open for writing");
            return p;
        }

        public static void WriteAllBytes(string path, byte[] data)
        {
            if (Split(path, out var f, out var rel)) Target(f).Put(rel, data);
            else File.WriteAllBytes(path, data);
        }

        /// <summary>UTF-8 without a mark at the start, as File.WriteAllText.</summary>
        public static void WriteAllText(string path, string text) => WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));

        public static void WriteAllLines(string path, IEnumerable<string> lines)
        {
            var b = new StringBuilder();
            foreach (var l in lines) b.Append(l).Append('\n');
            WriteAllText(path, b.ToString());
        }

        /// <summary>A file to write in pieces; inside a data file it is there once the stream is closed.</summary>
        public static Stream Create(string path)
        {
            if (!Split(path, out var f, out var rel)) return File.Create(path);
            return new EntryWriter(Target(f), PackFile.Clean(rel));
        }

        sealed class EntryWriter : MemoryStream
        {
            readonly PackFile pack; readonly string rel; bool closed;
            public EntryWriter(PackFile pack, string rel) { this.pack = pack; this.rel = rel; }
            protected override void Dispose(bool disposing)
            {
                if (disposing && !closed) { closed = true; pack.Put(rel, GetBuffer().AsSpan(0, checked((int)Length))); }
                base.Dispose(disposing);
            }
        }

        public static void AppendAllText(string path, string text)
        {
            if (Split(path, out _, out _)) WriteAllText(path, (Exists(path) ? ReadAllText(path) : "") + text);
            else File.AppendAllText(path, text);
        }

        public static StreamWriter CreateText(string path) => new StreamWriter(Create(path), new UTF8Encoding(false));

        public static void Copy(string from, string to, bool overwrite = false)
        {
            if (!Split(from, out _, out _) && !Split(to, out _, out _)) { File.Copy(from, to, overwrite); return; }
            if (!overwrite && Exists(to)) throw new IOException(to + " is there already");
            WriteAllBytes(to, ReadAllBytes(from));
        }

        public static void Move(string from, string to, bool overwrite = false)
        {
            bool a = Split(from, out var f, out var inside), b = Split(to, out var t, out var target);
            if (!a && !b) { File.Move(from, to, overwrite); return; }
            if (a && b && Path.GetFullPath(f) == Path.GetFullPath(t) && Mount(f)?.TryGet(inside, out _) == true)
            {
                if (!overwrite && Exists(to)) throw new IOException(to + " is there already");
                Target(f).Rename(inside, target);
                return;
            }
            Copy(from, to, overwrite);
            Delete(from);
        }

        public static void Delete(string path)
        {
            if (!Split(path, out var f, out var rel)) File.Delete(path);
            else if (rel.Length == 0) { HeldFiles.Changing(f); Close(f); File.Delete(f); }
            else Target(f).Remove(rel);
        }
    }

    /// <summary>Folders on disk and inside data files (System.IO.Directory's names; PackFiles).</summary>
    public static class PackFolders
    {
        static readonly Dictionary<PackFile, Dictionary<string, List<string>>> trees = new Dictionary<PackFile, Dictionary<string, List<string>>>();

        internal static void Forget(PackFile pack) { lock (trees) trees.Remove(pack); }

        // folder -> the names in it (folders with a "/" behind them), of an open data file. A file being written is listed fresh.
        internal static Dictionary<string, List<string>> Tree(PackFile pack)
        {
            lock (trees)
            {
                if (!pack.Writable && trees.TryGetValue(pack, out var known)) return known;
                var tree = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) { [""] = new List<string>() };
                var missing = new Stack<(string, string)>();
                foreach (var e in pack.Entries)
                {
                    int cut = e.Path.LastIndexOf('/');
                    string dir = cut < 0 ? "" : e.Path.Substring(0, cut);
                    for (string d = dir; !tree.ContainsKey(d);)
                    {
                        tree[d] = new List<string>();
                        int up = d.LastIndexOf('/');
                        string parent = up < 0 ? "" : d.Substring(0, up), name = d.Substring(up + 1) + "/";
                        if (tree.TryGetValue(parent, out var siblings)) { siblings.Add(name); break; }
                        missing.Push((parent, name));
                        d = parent;
                    }
                    while (missing.Count > 0) { var (parent, name) = missing.Pop(); tree[parent].Add(name); }
                    tree[dir].Add(e.Path.Substring(cut + 1));
                }
                if (!pack.Writable) trees[pack] = tree;
                return tree;
            }
        }

        public static bool Exists(string path)
        {
            if (MountedCopy.Find(path, out var copy, out var name)) return copy.HasFolder(name);
            if (!PackFiles.Split(path, out var f, out var rel)) return Directory.Exists(path);
            if (PackFiles.Loose != null && Directory.Exists(Path.Combine(PackFiles.Loose, Path.GetFileName(f), rel))) return true;
            var pack = PackFiles.Mount(f);
            return pack != null && Tree(pack).ContainsKey(rel);
        }

        /// <summary>The files of a folder as full paths. pattern: "*" or "*.ending" (all that is used here).</summary>
        public static string[] GetFiles(string path, string pattern = "*", SearchOption option = SearchOption.TopDirectoryOnly)
        {
            if (MountedCopy.Find(path, out var copy, out var inside))
                return copy.List(inside, option == SearchOption.AllDirectories).Where(n => Fits(n, pattern)).Select(n => path.TrimEnd('/', '\\') + "/" + n).ToArray();
            if (!PackFiles.Split(path, out var f, out var rel)) return Directory.GetFiles(path, pattern, option);
            bool below = option == SearchOption.AllDirectories;
            var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var pack = PackFiles.Mount(f);
            bool any = false;
            if (pack != null)
            {
                var tree = Tree(pack);
                any = tree.ContainsKey(rel);
                var todo = new Stack<string>();
                if (any) todo.Push(rel);
                while (todo.Count > 0)
                {
                    string d = todo.Pop();
                    foreach (var n in tree[d])
                    {
                        string p = d.Length == 0 ? n : d + "/" + n;
                        if (!n.EndsWith("/", StringComparison.Ordinal)) found.Add(p);
                        else if (below) todo.Push(p.TrimEnd('/'));
                    }
                }
            }
            string over = PackFiles.Loose == null ? null : Path.Combine(PackFiles.Loose, Path.GetFileName(f));
            if (over != null && Directory.Exists(Path.Combine(over, rel)))
            {
                any = true;
                foreach (var x in Directory.GetFiles(Path.Combine(over, rel), "*", below ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                    found.Add(x.Substring(over.Length + 1).Replace('\\', '/'));
            }
            if (!any) throw new DirectoryNotFoundException("There is no " + path);
            return found.Where(p => Fits(p, pattern)).Select(p => f + "/" + p).ToArray();
        }

        static bool Fits(string name, string pattern)
        {
            if (pattern == "*") return true;
            if (!pattern.StartsWith("*.", StringComparison.Ordinal) || pattern.IndexOfAny(new[] { '*', '?' }, 1) >= 0) throw new NotSupportedException("pattern " + pattern);
            return name.EndsWith(pattern.Substring(1), StringComparison.OrdinalIgnoreCase);
        }

        public static IEnumerable<string> EnumerateFiles(string path, string pattern = "*", SearchOption option = SearchOption.TopDirectoryOnly) => GetFiles(path, pattern, option);

        /// <summary>The folders in a folder as full paths (pattern: ordinary folders only).</summary>
        public static string[] GetDirectories(string path, string pattern = "*")
        {
            if (MountedCopy.Find(path, out var copy, out var inside))
                return pattern == "*" ? copy.List(inside, false, true).Select(n => path.TrimEnd('/', '\\') + "/" + n).ToArray() : throw new NotSupportedException("pattern " + pattern);
            if (!PackFiles.Split(path, out var f, out var rel)) return Directory.GetDirectories(path, pattern);
            if (pattern != "*") throw new NotSupportedException("pattern " + pattern);
            var pack = PackFiles.Mount(f);
            var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (pack != null && Tree(pack).TryGetValue(rel, out var names))
                foreach (var n in names) if (n.EndsWith("/", StringComparison.Ordinal)) found.Add(n.TrimEnd('/'));
            string over = PackFiles.Loose == null ? null : Path.Combine(PackFiles.Loose, Path.GetFileName(f), rel);
            if (over != null && Directory.Exists(over)) foreach (var d in Directory.GetDirectories(over)) found.Add(Path.GetFileName(d));
            return found.Select(n => f + "/" + (rel.Length == 0 ? "" : rel + "/") + n).ToArray();
        }

        /// <summary>The folder's path. Folders inside a data file come with their files.</summary>
        public static string CreateDirectory(string path) => PackFiles.Split(path, out _, out _) ? path : Directory.CreateDirectory(path).FullName;

        /// <summary>Renames a folder, or a whole data file (which must not be in use any more).</summary>
        public static void Move(string from, string to)
        {
            bool a = PackFiles.Split(from, out var f, out var inside), b = PackFiles.Split(to, out var t, out var target);
            if (!a && !b) { Directory.Move(from, to); return; }
            if (!a || !b || inside.Length > 0 || target.Length > 0) throw new NotSupportedException("moving " + from + " to " + to);
            HeldFiles.Changing(f);
            HeldFiles.Changing(t);
            PackFiles.Close(f);
            PackFiles.Close(t);
            File.Move(f, t);
        }

        /// <summary>A folder with everything in it.</summary>
        public static void Delete(string path, bool all = false)
        {
            if (!PackFiles.Split(path, out _, out _)) { Directory.Delete(path, all); return; }
            foreach (var x in GetFiles(path, "*", SearchOption.AllDirectories)) PackFiles.Delete(x);
        }
    }
}
