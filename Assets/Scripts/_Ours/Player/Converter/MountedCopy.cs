// A copy of a game that is no ordinary folder, read where it lies: a .nup file (NupFile), or on Android a folder or file chosen with the system's chooser
// (PcChosenCopy). While it is mounted, PackFiles and PackFolders read its files under Root like a folder's; nothing can be written there. Owned code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcConvert
{
    /// <summary>The copy itself is damaged or not what it should be: a sentence for the player. Nothing goes on with such a copy.</summary>
    public sealed class BadCopyException : IOException
    {
        public BadCopyException(string message) : base(message) { }
    }

    public abstract class MountedCopy : IDisposable
    {
        static readonly object gate = new object();
        static volatile MountedCopy[] all = Array.Empty<MountedCopy>();         // (nearly always none: every path is asked here)

        /// <summary>The path its files are named under. Nothing has to lie there on the disk.</summary>
        public readonly string Root;
        readonly Dictionary<string, long> sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly Dictionary<string, List<string>> folders = new Dictionary<string, List<string>>(StringComparer.Ordinal) { [""] = new List<string>() };       // (a folder's name with a "/" behind it)

        protected MountedCopy(string root, IEnumerable<(string name, long size)> files)
        {
            Root = Path.GetFullPath(root).TrimEnd('/', '\\');
            foreach (var (name, size) in files)
            {
                sizes[name] = size;
                Folder(Parent(name)).Add(Last(name));
            }
        }

        static string Parent(string name) => name.Substring(0, Math.Max(0, name.LastIndexOf('/')));
        static string Last(string name) => name.Substring(name.LastIndexOf('/') + 1);

        List<string> Folder(string name)
        {
            if (folders.TryGetValue(name, out var there)) return there;
            Folder(Parent(name)).Add(Last(name) + "/");
            return folders[name] = new List<string>();
        }

        public void Mount()
        {
            lock (gate) if (Array.IndexOf(all, this) < 0) all = all.Append(this).ToArray();
        }

        public virtual void Dispose()
        {
            lock (gate) all = all.Where(m => m != this).ToArray();
        }

        /// <summary>Whether a path leads into a mounted copy, and to what in it ("" for the copy itself).</summary>
        public static bool Find(string path, out MountedCopy copy, out string name)
        {
            copy = null; name = null;
            foreach (var m in all)                  // (a package can lie in a mounted folder and be mounted itself: the innermost)
                if ((copy == null || m.Root.Length > copy.Root.Length) && path != null && path.StartsWith(m.Root, StringComparison.Ordinal) && (path.Length == m.Root.Length || path[m.Root.Length] == '/' || path[m.Root.Length] == '\\'))
                {
                    copy = m;
                    name = path.Substring(m.Root.Length).Replace('\\', '/').Trim('/');
                }
            return copy != null;
        }

        /// <summary>The bytes of all its files.</summary>
        public long Size => sizes.Values.Sum();
        public int Count => sizes.Count;
        public bool Has(string name) => sizes.ContainsKey(name);
        public bool HasFolder(string name) => folders.ContainsKey(name);
        public long Length(string name) => sizes.TryGetValue(name, out long n) ? n : throw Missing(name);

        FileNotFoundException Missing(string name) { string path = Root + "/" + name; return new FileNotFoundException("There is no " + path, path); }

        /// <summary>The names below a folder, from it on; folders: these instead of files, only the ones right in it.</summary>
        public List<string> List(string folder, bool below, bool wantFolders = false)
        {
            if (!folders.ContainsKey(folder)) throw new DirectoryNotFoundException("There is no " + Root + "/" + folder);
            var found = new List<string>();
            var todo = new Stack<string>();
            todo.Push("");
            while (todo.Count > 0)
            {
                string at = todo.Pop();
                foreach (string n in folders[folder.Length == 0 ? at.TrimEnd('/') : (folder + "/" + at).TrimEnd('/')])
                {
                    bool dir = n.EndsWith("/", StringComparison.Ordinal);
                    if (dir == wantFolders) found.Add(at + n.TrimEnd('/'));
                    if (dir && below) todo.Push(at + n);
                }
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        /// <summary>A whole file.</summary>
        public byte[] Bytes(string name) => Read(name, Length(name));

        /// <summary>A file to read from its start; it can be moved in, which is quick only for what lies open.</summary>
        public Stream Open(string name) { long size = Length(name); return new Reader(() => Start(name), size); }

        protected virtual byte[] Read(string name, long size)
        {
            var data = new byte[size];
            using var s = Start(name);
            for (int n = 0, got; n < data.Length; n += got)
                if ((got = s.Read(data, n, data.Length - n)) <= 0) throw new EndOfStreamException(Root + "/" + name + " ends too early");
            return data;
        }

        /// <summary>The file's content from its start on. Several can be read at once, on any thread.</summary>
        protected abstract Stream Start(string name);

        sealed class Reader : Stream
        {
            readonly Func<Stream> start;
            readonly long length;
            Stream now;
            long at, wanted;                            // (where `now` stands, and where the next read shall be)
            public Reader(Func<Stream> start, long length) { this.start = start; this.length = length; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (now == null || wanted < at) { now?.Dispose(); now = start(); at = 0; }
                if (wanted > at)
                {
                    if (now.CanSeek) { now.Seek(wanted - at, SeekOrigin.Current); at = wanted; }
                    else
                    {
                        var skipped = new byte[(int)Math.Min(1 << 16, wanted - at)];
                        while (at < wanted) { int n = now.Read(skipped, 0, (int)Math.Min(skipped.Length, wanted - at)); if (n <= 0) return 0; at += n; }
                    }
                }
                int got = now.Read(buffer, offset, (int)Math.Min(count, Math.Max(0, length - at)));
                wanted = at += got;
                return got;
            }
            public override long Seek(long offset, SeekOrigin origin)
            {
                long to = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? wanted : length);
                return to >= 0 ? wanted = to : throw new IOException("before the start of a file");
            }
            public override long Position { get => wanted; set => Seek(value, SeekOrigin.Begin); }
            public override long Length => length;
            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            protected override void Dispose(bool disposing) { if (disposing) now?.Dispose(); base.Dispose(disposing); }
        }
    }
}
