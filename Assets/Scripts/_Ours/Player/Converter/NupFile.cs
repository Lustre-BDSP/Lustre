// A game kept as one .nup file: the open, unencrypted package format of https://github.com/a55uka/nup (SPEC.md, version 1). It can hold the game,
// its update and its DLC. Unpack writes the two folders Lustre works from: exefs/ and romfs/, the game's with its newest update over it. Nothing is
// decrypted here: the format has no encrypted content. Everything read is checked before it is used, and every file against its own hash.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PcConvert
{
    public sealed class NupFile
    {
        public const string Extension = ".nup";

        struct Extent { public long Size, At, Stored; public byte[] Hash; public byte Codec; }

        const int Header = 0x80, PackageSize = 0x40, DirSize = 0x18, FileSize = 0x50;
        const uint None = 0xFFFFFFFF;
        const long MostPaths = 100_000_000;     // characters, and 100 for each path: about half a million files (the game has 18,000)

        readonly string path;
        readonly SortedDictionary<string, Extent> files = new SortedDictionary<string, Extent>(StringComparer.Ordinal);

        /// <summary>What the unpacked folders take.</summary>
        public long Size => files.Values.Sum(f => f.Size);

        /// <summary>The files' names, below the two folders ("exefs/main").</summary>
        public IEnumerable<string> Names => files.Keys;

        public static bool Is(string path) => string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(path);

        /// <summary>Reads the table of contents. Throws InvalidDataException with a sentence for the player when it is no whole .nup file.</summary>
        public NupFile(string path)
        {
            this.path = path;
            using var f = File.OpenRead(path);
            var head = new byte[Header];
            if (!Fill(f, head) || head[0] != 'N' || head[1] != 'U' || head[2] != 'P') throw Bad("it is no .nup file");
            if (head[3] != 1 || U32(head, 0x4C) != 0) throw Bad("it is of a newer kind than Lustre knows");
            long tocAt = Long(head, 0x08), tocSize = Long(head, 0x10), blob = Long(head, 0x38);
            if (Long(head, 0x40) != f.Length) throw Bad("it is not complete");
            if (tocAt < Header || tocAt > f.Length || tocSize < 0x30 || tocSize > int.MaxValue / 2 || tocSize > f.Length - tocAt || blob < tocAt + tocSize || blob > f.Length) throw Bad("its table of contents is damaged");
            var toc = new byte[tocSize];
            f.Position = tocAt;
            if (!Fill(f, toc) || !SHA256.HashData(toc).AsSpan().SequenceEqual(head.AsSpan(0x18, 32))) throw Bad("its table of contents is damaged");
            try { Read(toc, blob, f.Length); }
            catch (Exception e) when (e is ArgumentException || e is IndexOutOfRangeException || e is OverflowException) { throw Bad("its table of contents is damaged"); }
            if (files.Count == 0) throw Bad("it holds no game, perhaps only an update or DLC");
        }

        static InvalidDataException Bad(string why) => new InvalidDataException("This .nup file cannot be used: " + why + ".");

        static bool Fill(Stream s, byte[] b)
        {
            for (int n = 0, got; n < b.Length; n += got) if ((got = s.Read(b, n, b.Length - n)) <= 0) return false;
            return true;
        }

        static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at, 4));
        static long Long(byte[] b, int at)
        {
            ulong n = BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(at, 8));
            return n <= long.MaxValue ? (long)n : throw Bad("its table of contents is damaged");
        }

        void Read(byte[] toc, long blob, long end)
        {
            if (toc[0] != 'T' || toc[1] != 'O' || toc[2] != 'C' || toc[3] != 1) throw Bad("its table of contents is damaged");
            int packages = checked((int)U32(toc, 4)), dirs = checked((int)Long(toc, 0x08)), count = checked((int)Long(toc, 0x10));
            int names = checked((int)Long(toc, 0x18)), namesSize = checked((int)Long(toc, 0x20));
            int dirAt = checked(0x30 + packages * PackageSize), fileAt = checked(dirAt + dirs * DirSize), childAt = checked(fileAt + count * FileSize);
            if (packages < 1 || childAt > names || (long)names + namesSize > toc.Length) throw Bad("its table of contents is damaged");
            string Name(int record)
            {
                uint at = U32(toc, record), length = U32(toc, record + 4);
                if ((ulong)at + length > (ulong)namesSize) throw Bad("its table of contents is damaged");
                return Encoding.UTF8.GetString(toc, names + (int)at, (int)length);
            }

            // (a folder may name another's files: a small table could stand for more paths than fit into memory)
            long room = MostPaths;
            string Under(string at, int record)
            {
                string whole = at + "/" + Safe(Name(record));
                return (room -= whole.Length + 100) >= 0 ? whole : throw Bad("its table of contents is damaged");
            }

            void Tree(string folder, uint root)
            {
                if (root == None) return;
                var seen = new HashSet<uint>();
                var left = new Stack<(uint dir, string at)>();
                left.Push((root, folder));
                while (left.Count > 0)
                {
                    var (dir, at) = left.Pop();
                    if (dir >= dirs || !seen.Add(dir)) throw Bad("its table of contents is damaged");
                    int record = dirAt + (int)dir * DirSize;
                    long first = U32(toc, record + 8), children = U32(toc, record + 12);
                    if (childAt + (first + children) * 4 > names) throw Bad("its table of contents is damaged");
                    for (long i = first; i < first + children; i++)
                    {
                        uint node = U32(toc, (int)(childAt + i * 4));
                        if (node < dirs)
                        {
                            left.Push((node, Under(at, dirAt + (int)node * DirSize)));
                            continue;
                        }
                        if (node - (uint)dirs >= count) throw Bad("its table of contents is damaged");
                        int file = fileAt + (int)(node - (uint)dirs) * FileSize;
                        var e = new Extent { Size = Long(toc, file + 8), At = Long(toc, file + 0x10), Stored = Long(toc, file + 0x18),
                                             Hash = toc.AsSpan(file + 0x20, 32).ToArray(), Codec = toc[file + 0x40] };
                        if (e.Codec > 1) throw Bad("it is packed in a way Lustre does not know");
                        if (e.Codec == 0 && e.Stored != e.Size || e.Stored > 0 && (e.At < blob || e.At > end - e.Stored)) throw Bad("its table of contents is damaged");
                        files[Under(at, file)] = e;
                    }
                }
            }

            // (kind 0: the game; 1: an update, whole folders of its own - the newest goes over the game; the rest is DLC)
            int game = -1, update = -1;
            for (int i = 0; i < packages; i++)
            {
                int at = 0x30 + i * PackageSize, kind = toc[at + 0x18];
                if (kind == 0) game = at;
                else if (kind == 1 && (update < 0 || U32(toc, at + 0x14) > U32(toc, update + 0x14))) update = at;
            }
            foreach (int at in new[] { game, update })
            {
                if (at < 0) continue;
                Tree("exefs", U32(toc, at + 0x0C));
                Tree("romfs", U32(toc, at + 0x10));
            }
        }

        // (a name is one name, never a way to somewhere else)
        static string Safe(string name)
        {
            if (name.Length == 0 || name == "." || name == ".." || name.IndexOfAny(new[] { '/', '\\', ':', '\0' }) >= 0) throw Bad("it names a file outside itself");
            return name;
        }

        /// <summary>Writes exefs/ and romfs/ into `folder`. False: `cancelled` said so. Throws InvalidDataException when a file in it is damaged.</summary>
        public bool Unpack(string folder, Func<bool> cancelled = null, Action<int, int> progress = null)
        {
            foreach (string dir in files.Keys.Select(n => Path.GetDirectoryName(n)).Distinct()) Directory.CreateDirectory(Path.Combine(folder, dir));
            int done = 0;
            bool stop = false;
            try
            {
                // (the large ones first; a few at a time: the disk is the limit)
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(files.OrderByDescending(f => f.Value.Size).ToList(), true),
                    new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 6) }, (f, state) =>
                {
                    if (stop || cancelled != null && cancelled()) { stop = true; state.Stop(); return; }
                    if (!Write(f.Value, Path.Combine(folder, f.Key), cancelled)) { stop = true; state.Stop(); return; }
                    progress?.Invoke(Interlocked.Increment(ref done), files.Count);
                });
            }
            catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw(); }
            return !stop;
        }

        bool Write(Extent e, string to, Func<bool> cancelled)
        {
            using var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            from.Position = e.Stored > 0 ? e.At : 0;
            using var packed = new Part(from, e.Stored);
            using Stream data = e.Codec == 1 && e.Stored > 0 ? new SharpCompress.Compressors.ZStandard.DecompressionStream(packed) : packed;
            using var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 20];
            long written = 0;
            try
            {
                for (int n; (n = data.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    if (cancelled != null && cancelled()) return false;
                    if ((written += n) > e.Size) break;
                    hash.AppendData(buffer, 0, n);
                    o.Write(buffer, 0, n);
                }
            }
            catch (Exception x) when (x is SharpCompress.Compressors.ZStandard.ZstdException || x is EndOfStreamException) { written = -1; }
            if (written != e.Size || !hash.GetHashAndReset().AsSpan().SequenceEqual(e.Hash)) throw Bad(Path.GetFileName(to) + " in it is damaged");
            return true;
        }

        /// <summary>The next `left` bytes of a file.</summary>
        sealed class Part : Stream
        {
            readonly Stream from;
            long left;
            public Part(Stream from, long left) { this.from = from; this.left = left; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = from.Read(buffer, offset, (int)Math.Min(count, left));
                left -= n;
                return n;
            }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
