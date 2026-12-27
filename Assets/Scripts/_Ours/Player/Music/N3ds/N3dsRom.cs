// Reads the files of a 3DS game in place: out of a decrypted copy (.3ds / .cci, .cxi / .ncch) or an unpacked folder. Owned code.
//
// A copy is a container (NCSD) of parts (NCCH); the first is the game: its program (ExeFS) and its files (RomFS, with a table of folders and files). Nothing is
// unpacked; only the tables are kept in memory. Lustre does not decrypt: an encrypted copy is refused.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal sealed class N3dsRom : IDisposable
    {
        public const string Encrypted = "This copy is encrypted. Lustre can only read a decrypted one.";
        const int LargestTable = 32 << 20, LargestProgram = 64 << 20;
        const int MostPaths = 16 << 20;   // characters of all paths together (the games: 0.3 million)

        readonly Stream stream;       // null: a folder
        readonly string folder;
        readonly Dictionary<string, (long place, long size)> files = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        readonly long program = -1;   // the ExeFS
        readonly bool packed;

        /// <summary>Is this a 3DS game's file or folder at all, and which game does its (never encrypted) header name? A few reads.</summary>
        public static string ProductCode(string path)
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            var h = new byte[0x200];
            long part = FindPart(s, h);
            return part < 0 ? null : Encoding.ASCII.GetString(h, 0x150, 16).TrimEnd('\0');
        }

        // the header of the game's part, or -1
        static long FindPart(Stream s, byte[] h)
        {
            if (!TryRead(s, 0, h, h.Length)) return -1;
            long part = 0;
            if (Magic(h, 0x100, "NCSD"))
            {
                part = U32(h, 0x120) * 0x200L;
                if (part < 0x200 || !TryRead(s, part, h, h.Length)) return -1;
            }
            return Magic(h, 0x100, "NCCH") ? part : -1;
        }

        public N3dsRom(string path)
        {
            if (Directory.Exists(path))
            {
                folder = Directory.Exists(Path.Combine(path, "romfs")) ? Path.Combine(path, "romfs") : path;
                return;
            }
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            try
            {
                var h = new byte[0x200];
                long part = FindPart(stream, h);
                if (part < 0) throw new InvalidDataException("This is not a copy of a 3DS game.");
                bool open = (h[0x18F] & 4) != 0;
                long exe = U32(h, 0x1A0) * 0x200L, rom = U32(h, 0x1B0) * 0x200L;
                if (rom == 0) throw new InvalidDataException("There are no files in this copy.");
                var ivfc = new byte[0x60];
                if (!TryRead(stream, part + rom, ivfc, ivfc.Length)) throw CutOff();
                // (decrypted copies do not always say so in their header: what counts is whether the files can be read)
                if (!Magic(ivfc, 0, "IVFC")) throw new InvalidDataException(open ? "This copy is damaged: its table of files cannot be read." : Encrypted);
                if (part + rom + U32(h, 0x1B4) * 0x200L > stream.Length) throw CutOff();
                if (exe > 0) program = part + exe;
                var extra = new byte[0x10];
                packed = TryRead(stream, part + 0x200, extra, extra.Length) && (extra[0xD] & 1) != 0;

                int log = (int)U32(ivfc, 0x4C);
                if (log < 4 || log > 24) throw Damaged();
                long align = 1L << log, first = part + rom + (0x60 + U32(ivfc, 8) + align - 1) / align * align;
                ReadTables(first);
            }
            catch { stream.Dispose(); throw; }
        }

        void ReadTables(long first)
        {
            var h = new byte[0x28];
            if (!TryRead(stream, first, h, h.Length)) throw CutOff();
            byte[] dirs = Load(first + U32(h, 0x0C), U32(h, 0x10), LargestTable), list = Load(first + U32(h, 0x1C), U32(h, 0x20), LargestTable);
            long data = first + U32(h, 0x24);
            var open = new Stack<(uint dir, string path)>();
            open.Push((0, ""));
            int budget = dirs.Length / 0x18 + list.Length / 0x20 + 2;   // so many can there be: a ring in the table ends here
            int letters = MostPaths;                                   // (and here, when each round makes the path longer)
            while (open.Count > 0)
            {
                var (d, path) = open.Pop();
                if (--budget < 0 || d > dirs.Length - 0x18) throw Damaged();
                uint sibling = U32(dirs, (int)d + 4), child = U32(dirs, (int)d + 8), file = U32(dirs, (int)d + 0xC);
                string here = path + Name(dirs, (int)d + 0x14);
                if (here.Length > 0) here += "/";
                if ((letters -= here.Length) < 0) throw Damaged();
                if (sibling != uint.MaxValue) open.Push((sibling, path));
                if (child != uint.MaxValue) open.Push((child, here));
                while (file != uint.MaxValue)
                {
                    if (--budget < 0 || file > list.Length - 0x20) throw Damaged();
                    long place = I64(list, (int)file + 8), size = I64(list, (int)file + 0x10);
                    if (place < 0 || size < 0 || place > 1L << 40 || size > 1L << 40) throw Damaged();
                    string name = here + Name(list, (int)file + 0x1C);
                    if ((letters -= name.Length) < 0) throw Damaged();
                    files[name] = (data + place, size);
                    file = U32(list, (int)file + 4);
                }
            }
        }

        static string Name(byte[] b, int at)
        {
            uint size = U32(b, at);
            if (size > 1024 || size > b.Length - at - 4) throw Damaged();
            return Encoding.Unicode.GetString(b, at + 4, (int)size);
        }

        /// <summary>The size of a file, or -1 when there is none.</summary>
        public long Size(string path)
        {
            if (stream != null) return files.TryGetValue(path, out var f) ? f.size : -1;
            var info = new FileInfo(Path.Combine(folder, path));
            return info.Exists ? info.Length : -1;
        }

        /// <summary>The names of the files in a folder of the game, sorted.</summary>
        public List<string> Names(string dir)
        {
            var names = new List<string>();
            if (stream != null)
            {
                foreach (string p in files.Keys)
                    if (p.Length > dir.Length + 1 && p.StartsWith(dir, StringComparison.Ordinal) && p[dir.Length] == '/' && p.IndexOf('/', dir.Length + 1) < 0) names.Add(p.Substring(dir.Length + 1));
            }
            else if (Directory.Exists(Path.Combine(folder, dir)))
                foreach (string p in Directory.GetFiles(Path.Combine(folder, dir))) names.Add(Path.GetFileName(p));
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>A whole file.</summary>
        public byte[] Read(string path, int largest)
        {
            long size = Size(path);
            if (size < 0) throw new InvalidDataException("The file " + path + " is missing in this copy.");
            return Read(path, 0, size, largest);
        }

        /// <summary>A part of a file.</summary>
        public byte[] Read(string path, long start, long count, int largest)
        {
            long size = Size(path);
            if (size < 0 || start < 0 || count < 0 || start > size - count) throw Damaged();
            if (stream != null) return Load(files[path].place + start, count, largest);
            using var s = new FileStream(Path.Combine(folder, path), FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            return Load(s, start, count, largest);
        }

        /// <summary>The game's program, unpacked, or null when it is not there.</summary>
        public byte[] Program()
        {
            if (stream == null)
            {
                foreach (string name in new[] { "code.bin", ".code" })
                {
                    string p = Path.Combine(folder, "..", "exefs", name);
                    if (!File.Exists(p)) continue;
                    using var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
                    var b = Load(s, 0, s.Length, LargestProgram);
                    return Unpack(b) ?? b;   // (tools write it either way)
                }
                return null;
            }
            if (program < 0) return null;
            var h = Load(program, 0x200, 0x200);
            for (int i = 0; i < 10; i++)
                if (Magic(h, i * 16, ".code\0\0\0"))
                {
                    var b = Load(program + 0x200 + U32(h, i * 16 + 8), U32(h, i * 16 + 12), LargestProgram);
                    return packed ? Unpack(b) : b;
                }
            return null;
        }

        // Programs are packed from the end to the start: the last 8 bytes say how much of it, and how long it gets. Null: it is not packed so.
        static byte[] Unpack(byte[] b)
        {
            if (b.Length < 8) return null;
            uint a = U32(b, b.Length - 8), more = U32(b, b.Length - 4);
            int foot = (int)(a >> 24), whole = (int)(a & 0xFFFFFF);
            if (foot < 8 || foot > 11 || whole < foot || whole > b.Length || more > LargestProgram) return null;
            var o = new byte[b.Length + (int)more];
            Buffer.BlockCopy(b, 0, o, 0, b.Length);
            int from = b.Length - foot, to = o.Length, stop = b.Length - whole;
            while (from > stop)
            {
                int flags = o[--from];
                for (int bit = 0x80; bit != 0 && from > stop; bit >>= 1)
                {
                    if ((flags & bit) == 0) { if (to <= from - 1) return null; o[--to] = o[--from]; continue; }
                    if (from - 2 < stop) return null;
                    from -= 2;
                    int w = o[from] | o[from + 1] << 8, count = (w >> 12) + 3, back = (w & 0xFFF) + 3;
                    if (to - count < from || to + back > o.Length) return null;
                    while (count-- > 0) { to--; o[to] = o[to + back]; }
                }
            }
            return o;
        }

        byte[] Load(long at, long count, int largest) => Load(stream, at, count, largest);

        static byte[] Load(Stream s, long at, long count, int largest)
        {
            if (count > largest) throw Damaged();
            if (at < 0 || at > s.Length - count) throw CutOff();
            var b = new byte[count];
            if (!TryRead(s, at, b, b.Length)) throw CutOff();
            return b;
        }

        static bool TryRead(Stream s, long at, byte[] to, int count)
        {
            s.Position = at;
            return AacTrack.ReadSome(s, to, 0, count) == count;
        }

        static bool Magic(byte[] b, int at, string word)
        {
            for (int i = 0; i < word.Length; i++) if (b[at + i] != word[i]) return false;
            return true;
        }

        static uint U32(byte[] b, int at) => (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        static long I64(byte[] b, int at) => (long)((ulong)U32(b, at + 4) << 32 | U32(b, at));
        static InvalidDataException Damaged() => new InvalidDataException("This copy is damaged: its table of files cannot be read.");
        static InvalidDataException CutOff() => new InvalidDataException("This copy is not complete: the file is cut off.");

        public void Dispose() => stream?.Dispose();
    }

    /// <summary>Archives of numbered files inside the games (GARC), their packing (LZ11) and their texts.</summary>
    internal sealed class N3dsArchive
    {
        const int Largest = 8 << 20;
        const int MostText = 8 << 20;     // characters of one text file, with all that point to the same place (the games: 0.1 million)
        readonly N3dsRom rom;
        readonly string path;
        readonly long data;
        readonly uint[] start, size;

        public int Count => start.Length;

        public N3dsArchive(N3dsRom rom, string path)
        {
            this.rom = rom;
            this.path = path;
            var h = rom.Read(path, 0, 0x1C, 0x1C);
            if (h[0] != 'C' || h[1] != 'R' || h[2] != 'A' || h[3] != 'G') throw Broken();
            int head = (int)Math.Min(U32(h, 4), 256);
            data = U32(h, 0x10);
            var b = rom.Read(path, 0, data, Largest);
            // a table of places, then for each number up to 32 files: a word of bits says which there are; the first one counts here
            if (head > b.Length - 12) throw Broken();
            int count = b[head + 8] | b[head + 9] << 8;
            long table = head + 12L, entries = head + (long)U32(b, head + 4) + 12;
            if (table + count * 4L > b.Length || entries > b.Length) throw Broken();
            start = new uint[count];
            size = new uint[count];
            for (int i = 0; i < count; i++)
            {
                long e = entries + U32(b, (int)table + i * 4);
                if (e > b.Length - 16) { if (e <= b.Length - 4 && U32(b, (int)e) == 0) continue; throw Broken(); }
                if (U32(b, (int)e) == 0) continue;
                start[i] = U32(b, (int)e + 4);
                size[i] = U32(b, (int)e + 12);
            }
        }

        /// <summary>A file, unpacked when it is packed. `plain`: these files never are.</summary>
        public byte[] Get(int number, bool plain = false)
        {
            if (number < 0 || number >= start.Length) throw Broken();
            var b = rom.Read(path, data + start[number], size[number], Largest);
            return !plain && b.Length > 8 && b[0] == 0x11 ? Unpack(b) : b;
        }

        static byte[] Unpack(byte[] d)
        {
            int size = d[1] | d[2] << 8 | d[3] << 16, p = 4, n = 0;
            if (size == 0 || size > Largest) return d;
            var o = new byte[size];
            while (n < size)
            {
                if (p >= d.Length) throw Broken();
                int flags = d[p++];
                for (int bit = 0x80; bit != 0 && n < size; bit >>= 1)
                {
                    if ((flags & bit) == 0) { if (p >= d.Length) throw Broken(); o[n++] = d[p++]; continue; }
                    if (p > d.Length - 2) throw Broken();
                    int kind = d[p] >> 4, count, extra = kind == 0 ? 1 : kind == 1 ? 2 : 0;
                    if (p > d.Length - 2 - extra) throw Broken();
                    if (kind == 0) count = ((d[p] & 15) << 4 | d[p + 1] >> 4) + 0x11;
                    else if (kind == 1) count = ((d[p] & 15) << 12 | d[p + 1] << 4 | d[p + 2] >> 4) + 0x111;
                    else count = kind + 1;
                    p += extra;
                    int back = ((d[p] & 15) << 8 | d[p + 1]) + 1;
                    p += 2;
                    if (back > n) throw Broken();
                    for (; count > 0 && n < size; count--, n++) o[n] = o[n - back];
                }
            }
            return o;
        }

        /// <summary>The lines of a text file. Variables inside a line are left out.</summary>
        public List<string> Lines(int number)
        {
            var b = Get(number);
            if (b.Length < 0x14) throw Broken();
            int count = b[2] | b[3] << 8;
            long section = U32(b, 12);
            if (section + 4 + count * 8L > b.Length) throw Broken();
            var lines = new List<string>(count);
            var text = new StringBuilder();
            long all = 0;
            for (int i = 0; i < count; i++)
            {
                int entry = (int)section + 4 + i * 8, key = 0x7C89 + i * 0x2983 & 0xFFFF, skip = 0;
                long at = section + U32(b, entry), length = b[entry + 4] | b[entry + 5] << 8;
                if (at + length * 2 > b.Length || (all += length) > MostText) throw Broken();
                text.Clear();
                bool counts = false;
                for (int k = 0; k < length; k++, at += 2)
                {
                    int c = (b[at] | b[at + 1] << 8) ^ key;
                    key = (key << 3 | key >> 13) & 0xFFFF;
                    if (counts) { skip = c; counts = false; }
                    else if (skip > 0) skip--;
                    else if (c == 0) break;
                    else if (c == 0x10) counts = true;
                    else if (c >= 0x20 && (c < 0xD800 || c >= 0xF900)) text.Append((char)c);   // (the games' own signs lie between)
                }
                lines.Add(text.ToString().Trim());
            }
            return lines;
        }

        static uint U32(byte[] b, int at) => (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        static InvalidDataException Broken() => new InvalidDataException("An archive in this copy is damaged.");
    }
}
