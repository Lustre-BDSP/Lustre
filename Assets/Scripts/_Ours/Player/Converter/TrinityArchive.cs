// PC platform layer: local Trinity archives and the separate desktop decoder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal interface IKrakenDecoder
    {
        byte[] Decode(byte[] compressed, int length);
    }

    // The helper is missing, or the system does not let it run (an antivirus program can remove or block it, also in the middle of an
    // import): the import stops with this, naming the file. It is not an IOException, so the importers' per-form "skip what cannot be
    // read" filters (NatDexImport.Recoverable ...) never swallow it: forms are never left out silently because of it.
    internal sealed class KrakenHelperException : Exception
    {
        public KrakenHelperException(string exe, string problem = null) : base(
            (problem == null ? "The file " + Path.GetFileName(exe) + " is missing. It belongs to Lustre: " + exe + "."
                : "The file " + exe + " " + problem + ".") +
            " Scarlet/Violet, Legends: Arceus and Legends: Z-A cannot be imported without it." +
            (Path.DirectorySeparatorChar == '\\' ? " An antivirus program may have removed or blocked it: allow the file there, or copy it from the download again." : "") +
            " Nothing was changed.") { }
    }

    // No native imports. The helper is installed with the application, never resolved
    // from PATH, a mod, or the dump. Only use for explicitly selected local game dumps.
    //
    // One helper process decodes block after block over its stdin and stdout (native/ooz/lustre_ooz.cpp has the protocol): an import
    // asks for tens of thousands of blocks, and starting a program for each took hours on Windows. A thread that asks while another waits
    // gets a process of its own. A block is written whole, then its answer read whole, and the helper answers only a complete block:
    // the two never write at each other. A helper ends when its stdin closes, so none outlives the player, however that ends.
    internal sealed class DesktopKraken : IKrakenDecoder, IDisposable
    {
        internal int Patience = 60000;           // ms for one block
        readonly string exe;
        readonly Stack<Helper> idle = new Stack<Helper>();
        bool disposed;

        /// <summary>How often the helper was started, and how many blocks it was asked for (reports, tests).</summary>
        public int Started, Blocks;

        /// <summary>folder: where Lustre keeps the helper (PcPaths.Helpers).</summary>
        public DesktopKraken(string folder)
        {
            exe = Path.GetFullPath(Path.Combine(folder, Path.DirectorySeparatorChar == '\\' ? "ooz.exe" : "ooz"));
        }

        /// <summary>Before an import that reads Kraken-compressed archives (Scarlet/Violet, Legends: Arceus, Legends: Z-A; Sword/Shield's
        /// are LZ4): stop at once, naming the helper that is missing or may not run, rather than part-way through.</summary>
        public void Require() => Return(Rent());

        public byte[] Decode(byte[] compressed, int length)
        {
            if (!TrinityArchive.IsKrakenBlock(compressed,length))
                throw new InvalidDataException("Unexpected Kraken block");
            System.Threading.Interlocked.Increment(ref Blocks);
            for (bool again = false; ; again = true)
            {
                var helper = Rent();
                byte[] data;
                Helper.Answer answer;
                try { answer = helper.Ask(compressed, length, out data); }
                catch { helper.Dispose(); throw; }
                if (answer == Helper.Answer.Data) { Return(helper); return data; }
                helper.Dispose();                // (it ends itself after a block it refuses)
                if (answer == Helper.Answer.Refused) throw new InvalidDataException("Damaged compressed data");
                if (answer == Helper.Answer.Late) throw new TimeoutException("Compressed data took too long to unpack");
                // (it is gone: ended by something else, or by this block. Once more with a new one)
                if (again) throw new InvalidDataException("Compressed data that cannot be unpacked");
            }
        }

        Helper Rent()
        {
            lock (idle)
            {
                if (disposed) throw new ObjectDisposedException(nameof(DesktopKraken));
                if (idle.Count > 0) return idle.Pop();
            }
            if (!File.Exists(exe)) throw new KrakenHelperException(exe);
            System.Threading.Interlocked.Increment(ref Started);
            return new Helper(exe, Patience);
        }

        void Return(Helper helper)
        {
            lock (idle) if (!disposed) { idle.Push(helper); return; }
            helper.Dispose();
        }

        /// <summary>Ends the helpers. A thread that still decodes ends its own.</summary>
        public void Dispose()
        {
            var all = new List<Helper>();
            lock (idle) { disposed = true; all.AddRange(idle); idle.Clear(); }
            foreach (var helper in all) helper.Dispose();
        }

        sealed class Helper : IDisposable
        {
            internal enum Answer { Data, Refused, Late, Gone }
            const string Greeting = "LUSTOOZ1";
            readonly Process child;
            readonly Stream to, from;
            readonly System.Threading.Timer watch;
            readonly int patience;
            volatile bool late;

            internal Helper(string exe, int patience)
            {
                this.patience = patience;
                var start = new ProcessStartInfo(exe, "serve")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                      WorkingDirectory = Path.GetDirectoryName(exe) };
                try { child = Process.Start(start); }
                catch (System.ComponentModel.Win32Exception e)
                {
                    if (!File.Exists(exe)) throw new KrakenHelperException(exe);
                    throw new KrakenHelperException(exe, "could not be started (" + new System.ComponentModel.Win32Exception(e.NativeErrorCode).Message + ")");
                }
                to = child.StandardInput.BaseStream;
                from = child.StandardOutput.BaseStream;
                watch = new System.Threading.Timer(_ => { late = true; Kill(); });
                var hello = new byte[Greeting.Length];
                bool greeted = false;
                Watch(true);
                try { from.ReadExactly(hello); greeted = Encoding.ASCII.GetString(hello) == Greeting; }
                catch (IOException) { }
                Watch(false);
                if (greeted) return;
                Dispose();
                if (!File.Exists(exe)) throw new KrakenHelperException(exe);
                throw new KrakenHelperException(exe, "ended at once or is not this version's");
            }

            internal Answer Ask(byte[] block, int length, out byte[] data)
            {
                data = null;
                var number = new byte[8];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(number, block.Length);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(number.AsSpan(4), length);
                Watch(true);
                try
                {
                    to.Write(number, 0, 8);
                    to.Write(block, 0, block.Length);
                    to.Flush();
                    from.ReadExactly(number, 0, 4);
                    if (BitConverter.ToInt32(number, 0) != 0) return Answer.Refused;
                    var result = new byte[length];
                    from.ReadExactly(result, 0, length);
                    data = result;
                    return Answer.Data;
                }
                catch (IOException) { return late ? Answer.Late : Answer.Gone; }        // (EndOfStreamException is one)
                finally { Watch(false); }
            }

            void Watch(bool on) => watch.Change(on ? patience : System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

            void Kill()
            {
                try { child.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }

            public void Dispose()
            {
                watch.Dispose();
                try { to.Dispose(); } catch (IOException) { }           // (its end of input: it leaves by itself)
                if (!child.WaitForExit(2000)) { Kill(); child.WaitForExit(2000); }
                from.Dispose();
                child.Dispose();
            }
        }
    }

    // FlatBuffer offsets are relative to the address of each pointer. A table
    // can share a vtable with another table, including one at a higher address.
    internal readonly struct TrinityTable
    {
        readonly byte[] bytes;
        readonly int table, vtable;
        public TrinityTable(byte[] data, int ptr = 0)
        {
            bytes = data;
            table = checked(ptr + BitConverter.ToInt32(data, ptr));
            vtable = checked(table - BitConverter.ToInt32(data, table));
        }
        int Field(int index)
        {
            int offset = 4 + 2 * index;
            if (offset >= BitConverter.ToUInt16(bytes, vtable)) return 0;
            int relative = BitConverter.ToUInt16(bytes, checked(vtable + offset));
            return relative == 0 ? 0 : checked(table + relative);
        }
        public int U8(int field, int delta = 0) => Field(field) is int p && p != 0 ? bytes[checked(p + delta)] : 0;
        public int U16(int field, int delta = 0) => Field(field) is int p && p != 0 ? BitConverter.ToUInt16(bytes, checked(p + delta)) : 0;
        public ulong U64(int field) => Field(field) is int p && p != 0 ? BitConverter.ToUInt64(bytes, p) : 0;
        int Vector(int index)
        {
            int p = Field(index);
            if (p == 0) throw new InvalidDataException("Missing Trinity vector");
            return checked(p + BitConverter.ToInt32(bytes, p));
        }
        public int Count(int index, int stride = 4)
        {
            int pos = Vector(index);
            int n = BitConverter.ToInt32(bytes, pos);
            if (n < 0 || n > (bytes.Length - pos - 4) / stride)
                throw new InvalidDataException("Truncated Trinity vector");
            return n;
        }
        public TrinityTable Child(int field, int i) => new TrinityTable(bytes, checked(Vector(field) + 4 + 4 * i));
        public ulong Hash(int field, int i) => BitConverter.ToUInt64(bytes, checked(Vector(field) + 4 + 8 * i));
        public string Name(int field, int i)
        {
            int p = checked(Vector(field) + 4 + 4 * i);
            p = checked(p + BitConverter.ToInt32(bytes, p));
            return Encoding.UTF8.GetString(bytes, p + 4, BitConverter.ToInt32(bytes, p));
        }
        public byte[] Elements(int field, int width) => bytes.AsSpan(Vector(field) + 4, checked(Count(field, width) * width)).ToArray();
        public byte[] Inline(int field, int length) => bytes.AsSpan(Field(field), length).ToArray();
        public byte[] Blob(int field) => bytes.AsSpan(Vector(field) + 4, Count(field, 1)).ToArray();
        public bool Has(int field) => Field(field) != 0;
        // The absolute position of an inline field (0 when absent), for writing a value in place.
        public int Offset(int field) => Field(field);
        public int Int(int field, int fallback = 0)
        {
            int p = Field(field);
            return p == 0 ? fallback : BitConverter.ToInt32(bytes, p);
        }
        public double[] Floats(int field, int count, double fallback = 0)
        {
            int p = Field(field);
            var result = new double[count];
            for (int i = 0; i < count; i++)
                result[i] = p == 0 ? fallback : BitConverter.ToSingle(bytes, checked(p + i * 4));
            return result;
        }
        public string Text(int field)
        {
            int p = Field(field);
            if (p == 0) return "";
            p = checked(p + BitConverter.ToInt32(bytes, p));
            return Encoding.UTF8.GetString(bytes, checked(p + 4), BitConverter.ToInt32(bytes, p));
        }
        // Only on a private conversion copy. Preserve the FlatBuffer layout and terminator.
        internal void ReplaceText(int field,string value)
        {
            int p=Vector(field);
            var replacement=Encoding.UTF8.GetBytes(value);
            if (replacement.Length!=BitConverter.ToInt32(bytes,p)) throw new InvalidDataException("Changed Trinity text width");
            replacement.CopyTo(bytes,checked(p+4));
        }
        public TrinityTable Table(int field)
        {
            int p = Field(field);
            if (p == 0) throw new InvalidDataException("Missing nested table");
            return new TrinityTable(bytes, p);
        }
        public IEnumerable<TrinityTable> Children(int field)
        {
            if (Has(field))
                for (int i = 0, n = Count(field); i < n; i++) yield return Child(field, i);
        }
    }

    // Read only the requested packs. The footer maps pack name hashes to 64-bit file offsets.
    internal sealed class TrinityArchive : IDisposable
    {
        readonly Stream stream;
        readonly IKrakenDecoder decoder;
        readonly TrinityTable index;
        readonly string container;
        readonly Dictionary<ulong, int> files = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, long> offsets = new Dictionary<ulong, long>();
        int cached = -1;
        TrinityTable pack;

        // Short companion tracks can be stored verbatim inside a single
        // framed block. Keep decoding in the separate desktop helper.
        internal static bool IsKrakenBlock(byte[] bytes,int length) =>
            length>0 && length<=268435456 && bytes.Length>=2 &&
            (bytes[0]==0x8c || bytes[0]==0xcc && bytes[1]==6 && length<=262144 && bytes.Length==length+2);

        /// <summary>A block that did not get smaller is kept as it is, behind two bytes: the mark and which compression was tried (6 Kraken, 10 the
        /// faster one that Legends Z-A mostly uses). Null for any other.</summary>
        internal static byte[] Stored(byte[] bytes,int length) =>
            length>0 && length<=262144 && bytes.Length==length+2 && bytes[0]==0xcc && bytes[1] is (6 or 10) ? bytes[2..] : null;

        internal static ulong Hash(string name)
        {
            // Trinity uses a variant seed, distinct from the standard FNV-1a offset basis.
            ulong value = 0xcbf29ce484222645UL;
            foreach (byte b in Encoding.UTF8.GetBytes(name)) value = unchecked((value ^ b) * 1099511628211UL);
            return value;
        }

        public TrinityArchive(string arc, IKrakenDecoder kraken)
        {
            decoder = kraken;
            container = Path.Combine(arc, "data.trpfs");
            string table = Path.Combine(arc, "data.trpfd");
            var bytes = File.ReadAllBytes(table);
            try
            {
                index = new TrinityTable(bytes);
                int count = index.Count(0, 8);
                if (count != index.Count(2) || index.Count(1) != index.Count(3)) throw new InvalidDataException("Invalid Trinity index");
                for (int i = 0; i < count; i++) files[index.Hash(0, i)] = i;
            }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(SourceFiles.Place(table), e); }
            stream = File.OpenRead(container);
            try
            {
                var head = ReadRange(0, 16);
                if (Encoding.ASCII.GetString(head, 0, 7) != "ONEPACK") throw new InvalidDataException("Expected ONEPACK");
                long footer = BitConverter.ToInt64(head, 8);
                var end = new TrinityTable(ReadRange(footer, checked(stream.Length - footer)));
                int n = end.Count(0, 8);
                if (n != end.Count(1, 8)) throw new InvalidDataException("Invalid pack offsets");
                for (int i = 0; i < n; i++) offsets[end.Hash(0, i)] = checked((long)end.Hash(1, i));
            }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { stream.Dispose(); throw SourceFiles.Damaged(SourceFiles.Place(container), e); }
            catch { stream.Dispose(); throw; }
        }
        public void Dispose() => stream.Dispose();

        // (a pack of the container, for the messages: "Scarlet/Violet: arc/... in romfs/arc/data.trpfs")
        string PackPlace(int id)
        {
            string place = SourceFiles.Place(container), name = (uint)id < (uint)index.Count(1) ? index.Name(1, id) : "a pack";
            int at = place.IndexOf(": ", StringComparison.Ordinal);
            return at < 0 ? name + " in " + place : place.Substring(0, at + 2) + name + " in " + place.Substring(at + 2);
        }

        byte[] ReadRange(long offset, long length)
        {
            if (offset < 0 || length <= 0 || length > 536870912 || offset > stream.Length - length)
                throw new InvalidDataException("Invalid pack range");
            stream.Position = offset;
            var data = new byte[(int)length];
            stream.ReadExactly(data);
            return data;
        }

        public bool Has(string name) => files.ContainsKey(Hash(name));
        internal Dictionary<int,int> NationalNumbers()
        {
            var numbers=new Dictionary<int,int>();
            foreach (var row in new TrinityTable(Read("avalon/data/personal_array.bin")).Children(0))
                if (row.U16(0,4)>0) numbers[row.U16(0)]=row.U16(0,4);
            return numbers;
        }

        public byte[] Read(string name)
        {
            ulong hash = Hash(name);
            if (!files.TryGetValue(hash, out int file)) throw SourceFiles.Absent(name + " in " + SourceFiles.Place(container));
            int id = checked((int)index.Child(2, file).U64(0));
            int n = LoadPack(id);
            for (int i = 0; i < n; i++)
                if (pack.Hash(0, i) == hash) return Decode(pack.Child(1, i), name);
            throw new InvalidDataException("Pack does not contain " + name);
        }

        // Animation banks refer to clips by name even when the filesystem
        // stores only hashes. Read the owning model pack, never a global scan.
        internal IEnumerable<string> MotionNames(string stem)
        {
            if (!files.TryGetValue(Hash(stem+".trmdl"),out int file)) yield break;
            int count=LoadPack(checked((int)index.Child(2,file).U64(0)));
            var current=pack;
            string prefix=Path.GetFileName(stem)+"_";
            var pattern=new System.Text.RegularExpressions.Regex(prefix+@"([0-9]{5}_[a-z0-9_]+)");
            var seen=new HashSet<string>();
            for (int i=0;i<count;i++)
            {
                var entry=current.Child(1,i);
                if (entry.U64(3)>4<<20) continue;
                var data=Decode(entry,stem);
                string text=Encoding.ASCII.GetString(data,0,Math.Min(200000,data.Length));
                foreach (System.Text.RegularExpressions.Match match in pattern.Matches(text))
                {
                    string id=match.Groups[1].Value;
                    if (seen.Add(id) && Has(stem+"_"+id+".tranm")) yield return id;
                }
            }
        }

        // Some effect variants live in separate packs and are referenced by
        // hash alone. Preserve every member, including unnamed dependencies.
        // unreadable: told instead of an exception, and the rest of that pack is left out.
        internal IEnumerable<(string name, ulong hash, byte[] data)> Members(Func<string,bool> select,Action<string,Exception> unreadable=null)
        {
            for (int id = 0, count = index.Count(1); id < count; id++)
            {
                string name = index.Name(1, id);
                if (!select(name)) continue;
                int n;
                try { n = LoadPack(id); }
                catch (InvalidDataException e) when (unreadable != null) { unreadable(name, e); continue; }
                var current = pack;
                for (int i = 0; i < n; i++)
                {
                    byte[] data;
                    try { data = Decode(current.Child(1, i), name); }
                    catch (InvalidDataException e) when (unreadable != null) { unreadable(name, e); break; }
                    yield return (name, current.Hash(0, i), data);
                }
            }
        }

        int LoadPack(int id)
        {
            if (id >= index.Count(1)) throw new InvalidDataException("Unknown Trinity pack");
            try
            {
                if (id != cached)
                {
                    cached = -1;
                    long offset = offsets[Hash(index.Name(1, id))];
                    pack = new TrinityTable(ReadRange(offset, checked((long)index.Child(3, id).U64(0))));
                    cached = id;
                }
                int n = pack.Count(0, 8);
                if (n != pack.Count(1)) throw new InvalidDataException("Invalid file list");
                return n;
            }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(PackPlace(id), e); }
        }

        byte[] Decode(TrinityTable entry, string name)
        {
            try
            {
                int size = checked((int)entry.U64(3));
                var data = entry.Blob(4);
                if (size == 0 || size == data.Length) return data;
                if (Stored(data,size) is { } plain) return plain;
                if (!IsKrakenBlock(data,size)) throw new InvalidDataException("Unsupported compression for " + name);
                return decoder.Decode(data, size);
            }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(PackPlace(cached), e); }
        }
    }
}
