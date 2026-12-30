// Lustre: one file that holds a whole prepared game or import ("Brilliant Diamond.lustre"). Owned code. docs/DATA_FILES.md has the format.
//
//   0          a Wwise package table over the sounds in here, so that Wwise opens this file itself (WwiseTable)
//   256 KB     two header slots of 4 KB; the valid one with the higher number counts
//   then       entries: a label (path, length, checksum) and the data; and the index, wherever there was room
//
// Changing it: new data goes where nothing in use lies, is flushed, then a new index, then the header slot that does not count yet. A stop at
// any point leaves the state of the last Commit. Space of replaced entries is used again only after the Commit that dropped it. What a stopped
// session had added after its last Commit is picked up by its labels, in the order it was put (Recover); facts, removals and other names only
// count from a Commit on. Any thread may read, Put and Commit at any time.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace PcConvert
{
    public sealed class PackEntry
    {
        public string Path;            // "AssetAssistant/Dpr/shaders", as written; looked up in any case
        public long Offset, Length;
        public byte[] Hash;            // the first 16 bytes of the data's SHA-256
        public long Time;              // UTC ticks when it was written
        internal PackFile In;          // the file it lies in when that is another one (PackUpdate); null: the one it was asked from
    }

    public sealed class PackFile : IDisposable
    {
        public const string Extension = ".lustre";
        public const int Format = 1;
        /// <summary>Unity bundles start on this (measured: opening one elsewhere takes twice as long); everything else on less.</summary>
        public const int BundleAlign = 4096, SoundAlign = 64, SmallAlign = 16;
        internal const long TableRoom = 256 * 1024, First = TableRoom + 2 * SlotSize;
        const int SlotSize = 4096, LabelSize = 64;
        /// <summary>Wwise works out places in a file in 32 bits: sounds must lie below this.</summary>
        internal const long SoundLimit = 1L << 32;
        const uint LabelMagic = 0x4C42414C, IndexMagic = 0x5844494C;          // "LABL", "LIDX"
        static readonly byte[] SlotMagic = Encoding.ASCII.GetBytes("LUSTRE1\0");
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        readonly SafeFileHandle file;
        FileStream session;                    // writers: "<file>.lock", there while the file is being changed
        readonly object gate = new object();
        Dictionary<string, PackEntry> entries = new Dictionary<string, PackEntry>(StringComparer.OrdinalIgnoreCase);
        SortedDictionary<string, string> facts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        List<(long at, long end)> free = new List<(long, long)>();            // writers: space nothing committed lies in, below `end`
        readonly HashSet<(long at, long end)> writing = new HashSet<(long, long)>();   // ... places whose data is being written right now
        long end = First, sequence, indexAt, indexLength, puts;
        bool changed, soundsChanged, committing;

        public string FilePath { get; }
        public bool Writable { get; }

        PackFile(string path, SafeFileHandle file, bool writable) { FilePath = path; this.file = file; Writable = writable; }

        static Exception Bad(string path, string what) => new InvalidDataException(Path.GetFileName(path) + ": " + what);

        // ------------------------------------------------------------------ opening

        /// <summary>Whether a file is one of ours (its header is there; not whether it is whole).</summary>
        public static bool Is(string path)
        {
            try
            {
                using var f = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Slots(f).Count > 0;
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { return false; }
        }

        /// <summary>A data file whose container is of a later form than this one reads. Told by the header slots' place, mark and version alone; those
        /// never change, whatever a later form does with the rest.</summary>
        public static bool Newer(string path)
        {
            try
            {
                using var f = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Newer(f);
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { return false; }
        }

        static bool Newer(SafeFileHandle f)
        {
            var b = new byte[12];
            for (int i = 0; i < 2; i++)
                if (ReadFully(f, b, TableRoom + i * SlotSize) == b.Length && b.AsSpan(0, 8).SequenceEqual(SlotMagic) && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(8)) > Format) return true;
            return false;
        }

        /// <summary>Why a data file is of no use as it lies there: cut off, its list of contents unreadable, or not one of ours at all. Null when it
        /// is well, not there, nothing yet (a write makes it) or a newer Lustre's. That it cannot be opened just now is no damage: it throws.</summary>
        public static string Damage(string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length < First) return null;
            try { using var p = Read(path); return null; }
            catch (InvalidDataException x) { return Newer(path) ? null : x.Message; }
        }

        /// <summary>What to do about a file of a newer Lustre.</summary>
        public const string NewerText = "it was made by a newer version of Lustre. Please update Lustre.";

        public static PackFile Read(string path)
        {
            var f = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.RandomAccess);
            var p = new PackFile(path, f, false);
            try { p.Load(); return p; }
            catch { f.Dispose(); throw; }
        }

        /// <summary>Opens a file to change it, or makes a new one; one session at a time, whichever Lustre it is (IOException: another
        /// one holds it). What a stopped session had finished since its last Commit is kept (Recovered counts it).</summary>
        public static PackFile Write(string path)
        {
            HeldFiles.Changing(path);
            bool made = !File.Exists(path) || new FileInfo(path).Length < First;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var held = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            SafeFileHandle f;
            try { f = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, FileOptions.RandomAccess); }
            catch { held.Dispose(); throw; }
            var p = new PackFile(path, f, true) { session = held };
            try
            {
                if (made)
                {
                    RandomAccess.SetLength(f, First);
                    p.changed = p.soundsChanged = true;
                    p.Commit();
                }
                else
                {
                    p.Load();
                    p.Recover();
                    p.CheckTable();
                }
                return p;
            }
            catch { p.Dispose(); throw; }
        }

        static List<(int slot, long sequence, long at, long length, byte[] hash, long end)> Slots(SafeFileHandle f)
        {
            var found = new List<(int, long, long, long, byte[], long)>();
            var b = new byte[SlotSize];
            for (int i = 0; i < 2; i++)
            {
                if (ReadFully(f, b, TableRoom + i * SlotSize) < SlotSize) continue;
                if (!b.AsSpan(0, 8).SequenceEqual(SlotMagic) || BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(8)) != Format) continue;
                if (!SHA256.HashData(b.AsSpan(0, 80)).AsSpan().SequenceEqual(b.AsSpan(80, 32))) continue;
                found.Add((i, BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(16)), BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(24)),
                           BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(32)), b.AsSpan(40, 32).ToArray(), BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(72))));
            }
            found.Sort((x, y) => y.Item2.CompareTo(x.Item2));
            return found;
        }

        void Load()
        {
            var slots = Slots(file);
            if (Newer(file)) throw Bad(FilePath, NewerText);
            if (slots.Count == 0) throw Bad(FilePath, "not a Lustre data file, or one of another version");
            // (the newest one counts, whatever is wrong with what it names: it was written last of all, so its list was whole once. The older
            // slot is a state whose space may have been used again.)
            var s = slots[0];
            long size = RandomAccess.GetLength(file);
            if (s.length < 16 || s.length > int.MaxValue || s.at < First) throw Bad(FilePath, Damaged);
            if (s.at + s.length > size) throw Bad(FilePath, CutOff);
            var b = new byte[s.length];
            if (ReadFully(file, b, s.at) < b.Length || !SHA256.HashData(b).AsSpan().SequenceEqual(s.hash)) throw Bad(FilePath, Damaged);
            ParseIndex(b);
            (sequence, indexAt, indexLength, end) = (s.sequence, s.at, s.length, s.end);
            foreach (var e in entries.Values)
                // (an empty one needs no place: the file can end before where it once was)
                if (e.Length != 0 && (e.Offset < First || e.Length < 0 || e.Offset > size - e.Length)) throw Bad(FilePath, CutOff);
        }

        const string CutOff = "the file is cut off. Copy it again.", Damaged = "its list of contents is damaged. Copy the file again, or prepare the game again.";

        // ------------------------------------------------------------------ reading

        public int Count { get { lock (gate) return entries.Count; } }
        public List<PackEntry> Entries { get { lock (gate) return entries.Values.ToList(); } }

        public bool TryGet(string path, out PackEntry entry) { lock (gate) return entries.TryGetValue(path, out entry); }

        public string Fact(string name) { lock (gate) return facts.TryGetValue(name, out var v) ? v : null; }
        public Dictionary<string, string> Facts { get { lock (gate) return new Dictionary<string, string>(facts); } }

        static int ReadFully(SafeFileHandle f, Span<byte> b, long at)
        {
            int done = 0;
            while (done < b.Length)
            {
                int n = RandomAccess.Read(f, b.Slice(done), at + done);
                if (n == 0) break;
                done += n;
            }
            return done;
        }

        PackFile over;                         // a small file laid over this one (PackUpdate): closed with it

        /// <summary>Lays a small file over this one, for reading: its entries and facts win, what it leaves out is gone.</summary>
        internal void Lay(PackFile update)
        {
            if (Writable) throw new InvalidOperationException(FilePath + " is being written");
            lock (gate)
            {
                foreach (var gone in PackUpdate.Gone(update)) entries.Remove(gone);
                foreach (var e in update.Entries)
                {
                    entries.Remove(e.Path);                          // (its spelling too)
                    entries[e.Path] = new PackEntry { Path = e.Path, Offset = e.Offset, Length = e.Length, Hash = e.Hash, Time = e.Time, In = update };
                }
                foreach (var f in update.Facts)
                    if (f.Key != DataPlaces.Kind && f.Key != PackUpdate.Base && f.Key != PackUpdate.Without) facts[f.Key] = f.Value;
                over = update;
            }
        }

        /// <summary>The file on the disk an entry lies in.</summary>
        internal string FileOf(PackEntry e) => (e.In ?? this).FilePath;

        /// <summary>Part of an entry; the number of bytes read (less only at its end).</summary>
        public int ReadAt(PackEntry e, long position, Span<byte> into)
        {
            if (e.In != null && e.In != this) return e.In.ReadAt(e, position, into);
            if (position < 0 || position >= e.Length) return 0;
            if (into.Length > e.Length - position) into = into.Slice(0, (int)(e.Length - position));
            int n = ReadFully(file, into, e.Offset + position);
            if (n < into.Length) throw Bad(FilePath, CutOff);
            return n;
        }

        public byte[] Bytes(PackEntry e)
        {
            var b = new byte[checked((int)e.Length)];
            ReadAt(e, 0, b);
            return b;
        }

        public Stream Open(PackEntry e) => new BufferedStream(new EntryStream(this, e), 64 * 1024);

        sealed class EntryStream : Stream
        {
            readonly PackFile pack; readonly PackEntry entry; long position;
            public EntryStream(PackFile pack, PackEntry entry) { this.pack = pack; this.entry = entry; }
            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => entry.Length;
            public override long Position { get => position; set => position = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }
            public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
            public override int Read(Span<byte> buffer) { int n = pack.ReadAt(entry, position, buffer); position += n; return n; }
            public override long Seek(long offset, SeekOrigin origin) => Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? position : entry.Length);
            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary>The entries whose data is not what was written.</summary>
        public List<string> Verify(Action<int, int> progress = null)
        {
            var bad = new List<string>();
            var all = Entries;
            all.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            for (int i = 0; i < all.Count; i++)
            {
                progress?.Invoke(i, all.Count);
                if (!Whole(all[i])) bad.Add(all[i].Path);
            }
            return bad;
        }

        /// <summary>Its data is what was written. (Read in pieces: some are 100 MB and more. read: how much of it so far, false stops - the
        /// answer means nothing then.)</summary>
        public bool Whole(PackEntry e, Func<int, bool> read = null)
        {
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] piece = System.Buffers.ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max(e.Length, 1), 1 << 20));
            try
            {
                for (long at = 0; at < e.Length;)
                {
                    int n = ReadAt(e, at, piece);
                    sum.AppendData(piece, 0, n);
                    at += n;
                    if (read != null && !read(n)) return false;
                }
                return sum.GetHashAndReset().AsSpan(0, 16).SequenceEqual(e.Hash);
            }
            catch (InvalidDataException) { return false; }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(piece); }
        }

        static byte[] HashOf(ReadOnlySpan<byte> data) => SHA256.HashData(data).AsSpan(0, 16).ToArray();

        // ------------------------------------------------------------------ writing

        /// <summary>What Write took over from a session that stopped before its Commit.</summary>
        public int Recovered { get; private set; }

        /// <summary>The fact of a file whose last Commit is a state of its own: what a stopped session put after it is not taken over.</summary>
        internal const string Settled = "settled";

        /// <summary>Told each path that was put (with its length) or removed (-1) (ImportSteps).</summary>
        internal Action<string, long> Written;

        /// <summary>A path as the file keeps it: "/" between the parts, no empty, "." or ".." part.</summary>
        public static string Clean(string path)
        {
            var parts = path.Replace('\\', '/').Split('/').Where(p => p.Length > 0).ToArray();
            if (parts.Length == 0 || parts.Any(p => p == "." || p == "..")) throw new ArgumentException("not a path inside a data file: " + path);
            return string.Join("/", parts);
        }

        static int AlignOf(string path, ReadOnlySpan<byte> data) =>
            data.Length >= 8 && data.Slice(0, 7).SequenceEqual("UnityFS"u8) ? BundleAlign : WwiseTable.IsSound(path) ? SoundAlign : SmallAlign;

        static long Up(long at, int align) => (at + align - 1) / align * align;

        void NeedWritable() { if (!Writable) throw new InvalidOperationException(FilePath + " is open for reading only"); }

        /// <summary>Puts data under a path, over what is there. It counts from the next Commit on; most of what a session put before it
        /// stopped is found again all the same (Recover).</summary>
        public void Put(string path, ReadOnlySpan<byte> data)
        {
            NeedWritable();
            path = Clean(path);
            var name = Utf8.GetBytes(path);
            var hash = HashOf(data);
            int align = AlignOf(path, data);
            bool sound = WwiseTable.IsSound(path);
            var e = new PackEntry { Path = path, Length = data.Length, Hash = hash, Time = DateTime.UtcNow.Ticks };
            var label = new byte[LabelSize + name.Length];
            (long, long) place;
            lock (gate)
            {
                while (committing) Monitor.Wait(gate);
                long at = Place(label.Length, data.Length, align, sound, out long begin);
                e.Offset = at;
                BinaryPrimitives.WriteUInt32LittleEndian(label, LabelMagic);
                BinaryPrimitives.WriteInt32LittleEndian(label.AsSpan(4), name.Length);
                BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(8), at);
                BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(16), data.Length);
                hash.CopyTo(label.AsSpan(24));
                name.CopyTo(label, LabelSize);
                BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(40), sequence);
                BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(48), ++puts);
                CheckOf(label, name).CopyTo(label, 56);
                RandomAccess.Write(file, label, begin);              // (under the lock: the labels are unbroken rows, whatever is still being written)
                place = (begin, Up(at + data.Length, SmallAlign));
                writing.Add(place);
            }
            try { RandomAccess.Write(file, data, e.Offset); }
            catch { lock (gate) { writing.Remove(place); Monitor.PulseAll(gate); } throw; }
            lock (gate)
            {
                writing.Remove(place);
                Monitor.PulseAll(gate);
                entries[path] = e;
                changed = true;
                soundsChanged |= sound;
            }
            Written?.Invoke(path, data.Length);
        }

        /// <summary>The right bytes into the place of an entry whose data was damaged. false: these are not the ones it was written with.</summary>
        public bool Restore(string path, byte[] data)
        {
            NeedWritable();
            if (!TryGet(path, out var e) || !Is(e, data)) return false;
            RandomAccess.Write(file, data, e.Offset);
            lock (gate) changed = true;                          // (the next Commit brings it to the disk)
            return true;
        }

        /// <summary>This is the data the entry was written with.</summary>
        public static bool Is(PackEntry e, byte[] data) => data.Length == e.Length && HashOf(data).AsSpan().SequenceEqual(e.Hash);

        static byte[] Concat(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) { var r = new byte[a.Length + b.Length]; a.CopyTo(r); b.CopyTo(r.AsSpan(a.Length)); return r; }

        const string SoundRoom = "sound room";           // (a fact: up to where the start of the file is kept for sounds)

        /// <summary>Keeps the start of a file still empty for its sounds, which have to lie in the first 4 GB, when they are put in after
        /// other data.</summary>
        public void KeepRoomForSounds(long bytes)
        {
            NeedWritable();
            lock (gate)
            {
                if (entries.Count > 0 || bytes <= 0) return;
                facts[SoundRoom] = Up(end + bytes, BundleAlign).ToString();
                changed = true;
            }
            Commit();
        }

        long Room => facts.TryGetValue(SoundRoom, out var kept) ? long.Parse(kept) : 0;

        // room for a label and data aligned behind it: in space given up earlier, else at the end
        long Place(int label, long length, int align, bool sound, out long begin)
        {
            long room = sound ? 0 : Room;
            for (int i = 0; i < free.Count; i++)
            {
                var (from, to) = free[i];
                begin = Math.Max(from, room);
                long at = Up(begin + label, align);
                if (at + length > to || (sound && at + length > SoundLimit)) continue;
                long rest = Up(at + length, SmallAlign);
                if (to - rest >= 256) free[i] = (rest, to); else free.RemoveAt(i);
                if (begin > from) free.Insert(i, (from, begin));
                return at;
            }
            if (room > end) { free.Add((end, room)); end = room; }
            begin = end;
            long place = Up(end + label, align);
            if (sound && place + length > SoundLimit)
                throw new IOException("A sound would lie beyond the first 4 GB of " + Path.GetFileName(FilePath) + ", where Wwise cannot read it. Put the sounds in first.");
            end = Up(place + length, SmallAlign);
            return place;
        }

        public bool Remove(string path)
        {
            NeedWritable();
            lock (gate)
            {
                if (!entries.Remove(path, out var e)) return false;
                changed = true;
                soundsChanged |= WwiseTable.IsSound(e.Path);
            }
            Written?.Invoke(path, -1);
            return true;
        }

        /// <summary>Gives an entry another path (over what is there). Its data stays where it is, unless it becomes a sound and does not lie
        /// where Wwise can read it: then it is written again.</summary>
        public void Rename(string from, string to)
        {
            NeedWritable();
            to = Clean(to);
            if (WwiseTable.IsSound(to) && TryGet(from, out var had) && !WwiseTable.Readable(had))
            {
                Put(to, Bytes(had));
                Remove(from);
                return;
            }
            lock (gate)
            {
                if (!entries.Remove(from, out var e)) throw new FileNotFoundException("There is no " + from + " in " + Path.GetFileName(FilePath), from);
                entries[to] = new PackEntry { Path = to, Offset = e.Offset, Length = e.Length, Hash = e.Hash, Time = e.Time };
                changed = true;
                soundsChanged |= WwiseTable.IsSound(e.Path) || WwiseTable.IsSound(to);
            }
            Written?.Invoke(from, -1);
            Written?.Invoke(to, 0);
        }

        public void SetFact(string name, string value)
        {
            NeedWritable();
            lock (gate)
            {
                if ((facts.TryGetValue(name, out var had) ? had : null) == value) return;
                if (value == null) facts.Remove(name); else facts[name] = value;
                changed = true;
            }
        }

        /// <summary>Adds a line to a fact that is a list, and makes it count at once: before the entry it is about is put. A stopped session keeps
        /// the entries it had finished but only the facts of its last Commit, so an entry whose line came later would be missing from the
        /// list for good.</summary>
        public void Note(string list, string line)
        {
            NeedWritable();
            lock (gate)
            {
                var lines = new SortedSet<string>((facts.TryGetValue(list, out var had) ? had : "").Split('\n'), StringComparer.Ordinal);
                lines.Remove("");
                if (!lines.Add(line)) return;
                facts[list] = string.Join("\n", lines);
                changed = true;
            }
            Commit();
        }

        /// <summary>Makes everything put, removed and set so far count, at once. It lets the Puts that are running finish and holds new ones back
        /// meanwhile: one half done would lie before the committed end, where Recover does not look.</summary>
        public void Commit()
        {
            NeedWritable();
            CommitBegins?.Invoke();
            try { MakeCount(); }
            finally { CommitEnds?.Invoke(); }
        }

        /// <summary>Around every Commit: a game that is being closed waits for it, however long the disk takes (PcPlatform.PcClosing).</summary>
        public static Action CommitBegins, CommitEnds;

        void MakeCount()
        {
            RandomAccess.FlushToDisk(file);
            lock (gate)
            {
                while (committing) Monitor.Wait(gate);
                committing = true;
                try
                {
                    while (writing.Count > 0) Monitor.Wait(gate);
                    if (changed) WriteState();
                }
                finally { committing = false; Monitor.PulseAll(gate); }
            }
        }

        void WriteState()
        {
            RandomAccess.FlushToDisk(file);                  // (little is left to do here: the big part went without the lock)
            byte[] table = soundsChanged ? WwiseTable.Build(entries.Values) : null;
            byte[] index = WriteIndex();
            var label = new byte[LabelSize];
            long at = Place(label.Length, index.Length, SmallAlign, false, out long begin);
            BinaryPrimitives.WriteUInt32LittleEndian(label, IndexMagic);
            BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(8), at);
            BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(16), index.Length);
            BinaryPrimitives.WriteInt64LittleEndian(label.AsSpan(40), sequence);
            CheckOf(label, Array.Empty<byte>()).CopyTo(label, 56);
            RandomAccess.Write(file, label, begin);
            RandomAccess.Write(file, index, at);
            if (table != null) RandomAccess.Write(file, table, 0);
            if (RandomAccess.GetLength(file) < end) RandomAccess.SetLength(file, end);
            RandomAccess.FlushToDisk(file);
            sequence++;
            puts = 0;
            var slot = new byte[SlotSize];
            SlotMagic.CopyTo(slot, 0);
            BinaryPrimitives.WriteInt32LittleEndian(slot.AsSpan(8), Format);
            BinaryPrimitives.WriteInt64LittleEndian(slot.AsSpan(16), sequence);
            BinaryPrimitives.WriteInt64LittleEndian(slot.AsSpan(24), at);
            BinaryPrimitives.WriteInt64LittleEndian(slot.AsSpan(32), index.Length);
            SHA256.HashData(index).CopyTo(slot, 40);
            BinaryPrimitives.WriteInt64LittleEndian(slot.AsSpan(72), end);
            SHA256.HashData(slot.AsSpan(0, 80)).CopyTo(slot, 80);
            RandomAccess.Write(file, slot, TableRoom + (sequence & 1) * SlotSize);
            RandomAccess.FlushToDisk(file);
            // from here on the state before is history: what only it used is free
            (indexAt, indexLength) = (at, index.Length);
            FindFree(true);
            changed = soundsChanged = false;
        }

        // The space nothing needs, no entry and not the index, and with it `end`: behind it nothing is used. (A label is only needed until the
        // Commit after it.) The same for a committed state whoever works it out: Recover finds the rows by it. shrink: space at the end goes
        // back to the disk.
        void FindFree(bool shrink)
        {
            var used = entries.Values.Where(e => e.Length > 0).Select(e => (at: e.Offset, end: e.Offset + e.Length)).ToList();
            used.Add((indexAt, indexAt + indexLength));
            used.Sort();
            free = new List<(long, long)>();
            long from = First;
            foreach (var u in used)
            {
                if (u.at - from >= 4 * BundleAlign) free.Add((from, u.at));
                from = Math.Max(from, Up(u.end, SmallAlign));
            }
            end = from;
            if (shrink && RandomAccess.GetLength(file) > end) RandomAccess.SetLength(file, end);
        }

        // a session stopped at the wrong moment may have left another sound table than the committed state's
        void CheckTable()
        {
            if (!entries.Values.Any(e => WwiseTable.IsSound(e.Path))) return;
            byte[] want = WwiseTable.Build(entries.Values), have = new byte[want.Length];
            if (ReadFully(file, have, 0) < have.Length || !have.AsSpan().SequenceEqual(want)) changed = soundsChanged = true;
        }

        /// <summary>Takes over what a stopped session had finished after the last Commit. It put things in unbroken rows of labels, from the start
        /// of each free space on and from the end on, each with a running number from 1 on. Only what comes before the first number that is missing or not
        /// whole counts: so an entry that is there is preceded by everything put before it, also after a power cut, when the disk had written
        /// some blocks and not others. Callers count on that order (a model that is there counts as done, with the copy put before it).</summary>
        void Recover()
        {
            FindFree(false);
            long size = RandomAccess.GetLength(file), room = Room;
            var rows = new List<(long at, long to)>();
            foreach (var (from, to) in free) { rows.Add((from, to)); if (room > from && room < to) rows.Add((room, to)); }
            rows.Add((end, size));
            if (room > end) rows.Add((room, size));
            var found = new SortedDictionary<long, PackEntry>();         // by the number of its Put
            bool any = false;
            var label = new byte[LabelSize];
            foreach (var (from, to) in rows)
                for (long at = from; at + LabelSize <= to && ReadFully(file, label, at) == LabelSize;)
                {
                    uint magic = BinaryPrimitives.ReadUInt32LittleEndian(label);
                    int nameLength = BinaryPrimitives.ReadInt32LittleEndian(label.AsSpan(4));
                    long offset = BinaryPrimitives.ReadInt64LittleEndian(label.AsSpan(8)), length = BinaryPrimitives.ReadInt64LittleEndian(label.AsSpan(16));
                    if (magic != LabelMagic && magic != IndexMagic || nameLength < 0 || nameLength > 4096 || length < 0 || offset < at) break;
                    if (BinaryPrimitives.ReadInt64LittleEndian(label.AsSpan(40)) != sequence) break;       // (of an earlier state: given up long ago)
                    var name = new byte[nameLength];
                    if (ReadFully(file, name, at + LabelSize) < nameLength || !CheckOf(label, name).AsSpan().SequenceEqual(label.AsSpan(56, 8))) break;
                    any = true;
                    if (offset + length > to) break;                         // (the last one in the file, cut off)
                    if (magic == LabelMagic)
                    {
                        var e = new PackEntry { Path = Utf8.GetString(name), Offset = offset, Length = length, Hash = label.AsSpan(24, 16).ToArray(), Time = DateTime.UtcNow.Ticks };
                        if (Whole(e)) found[BinaryPrimitives.ReadInt64LittleEndian(label.AsSpan(48))] = e;
                    }
                    at = Up(offset + length, SmallAlign);
                }
            bool sounds = false;
            if (Fact(Settled) != null) found.Clear();
            while (found.TryGetValue(Recovered + 1, out var e))          // (of two for one path the later one stays)
            {
                entries[e.Path] = e;
                sounds |= WwiseTable.IsSound(e.Path);
                Recovered++;
            }
            FindFree(false);
            if (!any) return;
            changed = true;                                              // (at once: this session's rows start from a state of their own)
            soundsChanged |= sounds;
            Commit();
        }

        static byte[] CheckOf(byte[] label, byte[] name) => SHA256.HashData(Concat(label.AsSpan(0, 56), name)).AsSpan(0, 8).ToArray();

        byte[] WriteIndex()
        {
            var m = new MemoryStream(entries.Count * 128 + 1024);
            using var w = new BinaryWriter(m, Utf8);
            w.Write(IndexMagic); w.Write(Format); w.Write(facts.Count); w.Write(entries.Count);
            foreach (var f in facts) { w.Write(f.Key); w.Write(f.Value); }
            foreach (var e in entries.Values.OrderBy(e => e.Path, StringComparer.Ordinal))
            {
                w.Write(e.Path); w.Write(e.Offset); w.Write(e.Length); w.Write(e.Hash); w.Write(e.Time);
            }
            w.Flush();
            return m.ToArray();
        }

        void ParseIndex(byte[] b)
        {
            try
            {
                using var r = new BinaryReader(new MemoryStream(b), Utf8);
                if (r.ReadUInt32() != IndexMagic || r.ReadInt32() != Format) throw Bad(FilePath, "its list of contents is of another version");
                int nf = r.ReadInt32(), ne = r.ReadInt32();
                facts = new SortedDictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < nf; i++) { string k = r.ReadString(); facts[k] = r.ReadString(); }
                entries = new Dictionary<string, PackEntry>(ne, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < ne; i++)
                {
                    var e = new PackEntry { Path = r.ReadString(), Offset = r.ReadInt64(), Length = r.ReadInt64(), Hash = r.ReadBytes(16), Time = r.ReadInt64() };
                    entries[e.Path] = e;
                }
            }
            catch (EndOfStreamException) { throw Bad(FilePath, Damaged); }
        }

        /// <summary>Space in the file that nothing uses.</summary>
        public long Unused { get { lock (gate) { long n = 0; foreach (var (a, b) in free) n += b - a; return n; } } }

        /// <summary>Closes it. What was put and not committed is not lost, but only a later Write finds it (Recover).</summary>
        public void Dispose()
        {
            over?.Dispose();
            file.Dispose();
            session?.Dispose();
        }
    }

    /// <summary>The table Wwise's file packages have at their start (AkFilePackageLUT.h of its integration): which bank or stream lies
    /// where. Banks by the hash of their name, streams by their number.</summary>
    static class WwiseTable
    {
        const int Block = PackFile.SoundAlign;

        public static bool IsSound(string path) =>
            path.StartsWith("Audio/GeneratedSoundBanks/", StringComparison.OrdinalIgnoreCase) &&
            (path.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".wem", StringComparison.OrdinalIgnoreCase));

        /// <summary>Wwise's number for a name: 32-bit FNV-1 of the lower-case name.</summary>
        public static uint Hash(string name)
        {
            uint h = 2166136261;
            foreach (byte c in Encoding.UTF8.GetBytes(name.ToLowerInvariant())) h = unchecked(h * 16777619) ^ c;
            return h;
        }

        /// <summary>Whether Wwise can read an entry where it lies: it counts in blocks of 64 bytes, and in 32 bits.</summary>
        public static bool Readable(PackEntry e) => e.Offset % Block == 0 && e.Offset + e.Length <= 1L << 32;

        public static byte[] Build(IEnumerable<PackEntry> entries)
        {
            var banks = new SortedDictionary<uint, PackEntry>();
            var streams = new SortedDictionary<uint, PackEntry>();
            foreach (var e in entries)
            {
                if (!IsSound(e.Path)) continue;
                if (e.Length > 0 && !Readable(e)) throw new IOException(e.Path + " does not lie where Wwise can read it");
                string name = Path.GetFileNameWithoutExtension(e.Path);
                if (e.Path.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase)) banks[Hash(name)] = e;
                else if (uint.TryParse(name, out uint id)) streams[id] = e;
            }
            var m = new MemoryStream();
            using var w = new BinaryWriter(m);
            int Size(int n) => 4 + 20 * n;
            w.Write(Encoding.ASCII.GetBytes("AKPK"));
            w.Write(5 * 4 + 4 + Size(banks.Count) + Size(streams.Count) + 4);
            w.Write(1); w.Write(4); w.Write(Size(banks.Count)); w.Write(Size(streams.Count)); w.Write(4);
            w.Write(0);                                                    // (no languages: BDSP's sounds have none)
            foreach (var table in new[] { banks, streams })
            {
                w.Write(table.Count);
                foreach (var t in table)
                {
                    w.Write(t.Key); w.Write(Block); w.Write(checked((uint)t.Value.Length)); w.Write(checked((uint)(t.Value.Offset / Block))); w.Write(0);
                }
            }
            w.Write(0);
            w.Flush();
            if (m.Length > PackFile.TableRoom) throw new IOException("more sounds than the file's table holds (" + (banks.Count + streams.Count) + ")");
            return m.ToArray();
        }
    }
}
