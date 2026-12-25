// Lustre: the curl-noise particle field (FCLN) of the Trinity particle runtime and the vector table it samples.
// The table lives in the game's executable, not in its romfs, so the National Dex import reads it from the user's
// exefs/main (an NSO) and writes it into the layer; nothing of it ships with Lustre.
using System;
using System.IO;
using System.Security.Cryptography;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    /// <summary>The cube of signed-byte vectors FCLN samples (its size is 32 in Violet).</summary>
    internal sealed class CurlTable
    {
        internal readonly int Size;
        readonly sbyte[] vectors;

        /// <summary>Where the import writes the table in the National Dex layer.</summary>
        internal const string LayerPath = "NatDex/Effects/curl_noise.bin";
        const uint Magic = 0x4C525543;   // "CURL"

        internal CurlTable(int size, byte[] data, int offset = 0)
        {
            if (size is < 2 or > 64) throw new InvalidDataException("Invalid curl table size");
            int length = size * size * size * 3;
            if (data == null || offset < 0 || data.Length - offset < length) throw new InvalidDataException("Truncated curl table");
            Size = size;
            vectors = new sbyte[length];
            Buffer.BlockCopy(data, offset, vectors, 0, length);
        }

        internal byte[] Save()
        {
            var file = new byte[8 + vectors.Length];
            BitConverter.TryWriteBytes(file.AsSpan(0, 4), Magic);
            BitConverter.TryWriteBytes(file.AsSpan(4, 4), Size);
            Buffer.BlockCopy(vectors, 0, file, 8, vectors.Length);
            return file;
        }

        /// <summary>Battle load of the layer's table (file = its path, or null when the layer has none). Never throws: a
        /// layer imported before output version 4 has no table, and a damaged one is no better. Returns null with the problem
        /// (naming the re-import) and the caller leaves the curl field out of the effect.</summary>
        internal static CurlTable TryLoad(string file, out string problem)
        {
            problem = null;
            if (file == null || !File.Exists(file))
            {
                problem = "no " + LayerPath + " (a National Dex layer from before output version 4). Curl-noise fields are left out " +
                    "until the National Dex is imported again with the Scarlet/Violet or Legends Z-A dump";
                return null;
            }
            try { return Load(File.ReadAllBytes(file)); }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                problem = LayerPath + " unreadable (" + SourceFiles.Why(e) + "). Curl-noise fields are left out until the National Dex is imported again";
                return null;
            }
        }

        internal static CurlTable Load(byte[] file)
        {
            if (file == null || file.Length < 8 || BitConverter.ToUInt32(file, 0) != Magic) throw new InvalidDataException("Not a curl table");
            var table = new CurlTable(BitConverter.ToInt32(file, 4), file, 8);
            if (file.Length != 8 + table.vectors.Length) throw new InvalidDataException("Curl table has extra data");
            return table;
        }

        /// <summary>The shape every copy of the table has: whole-range signed components around zero in all three axes.
        /// A pointer that lands anywhere else (code, strings, another table) fails it.</summary>
        internal static bool Plausible(CurlTable table)
        {
            var sum = new double[3];
            var squares = new double[3];
            int min = 0, max = 0, n = table.vectors.Length / 3;
            for (int i = 0; i < table.vectors.Length; i++)
            {
                int v = table.vectors[i];
                sum[i % 3] += v; squares[i % 3] += (double)v * v;
                min = Math.Min(min, v); max = Math.Max(max, v);
            }
            for (int a = 0; a < 3; a++)
            {
                double mean = sum[a] / n, spread = Math.Sqrt(squares[a] / n - mean * mean);
                if (Math.Abs(mean) > 2 || spread < 16 || spread > 100) return false;
            }
            return min <= -120 && max >= 120;
        }

        internal string Fingerprint()
        {
            var bytes = new byte[vectors.Length];
            Buffer.BlockCopy(vectors, 0, bytes, 0, bytes.Length);
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()[..16];
        }

        (float x, float y, float z) Cell(int x, int y, int z)
        {
            int i = 3 * ((Wrap(x) * Size + Wrap(y)) * Size + Wrap(z));
            return ((float)(vectors[i] / 127.0), (float)(vectors[i + 1] / 127.0), (float)(vectors[i + 2] / 127.0));
        }

        // The runtime takes |i| mod size per axis.
        int Wrap(int i) => (int)(Math.Abs((long)i) % Size);

        /// <summary>Without interpolation: the cell of the truncated coordinates.</summary>
        internal (float x, float y, float z) Nearest(float x, float y, float z) => Cell((int)x, (int)y, (int)z);

        /// <summary>Trilinear between the truncated cell i and i + 1 per axis, weighted by c - i (negative below 0,
        /// as the runtime computes it), x first, then y, then z.</summary>
        internal (float x, float y, float z) Smooth(float x, float y, float z)
        {
            int ix = (int)x, iy = (int)y, iz = (int)z;
            float fx = x - ix, fy = y - iy, fz = z - iz;
            (float, float, float) L((float x, float y, float z) a, (float x, float y, float z) b, float f) =>
                (a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f, a.z + (b.z - a.z) * f);
            (float, float, float) Plane(int k) =>
                L(L(Cell(ix, iy, k), Cell(ix + 1, iy, k), fx), L(Cell(ix, iy + 1, k), Cell(ix + 1, iy + 1, k), fx), fy);
            return L(Plane(iz), Plane(iz + 1), fz);
        }

        /// <summary>Find the table in an executable (exefs/main, an NSO): by the code that installs it (in Violet:
        /// <c>mov wS,#size; adrp xT; add xT,xT,#lo; str wS,[xP]; ... str xT,[xP,#8]</c>), not by a fixed address, then check
        /// its shape. Returns null when no single install site is found or the data fails the shape check.</summary>
        internal static CurlTable FromExecutable(byte[] nso, out string note)
        {
            var image = NsoImage.Read(nso);
            CurlTable found = null;
            int sites = 0;
            var text = image.Text;
            for (int i = 0; i + 8 * 4 <= text.Length; i += 4)
            {
                uint mov = Word(text, i);
                if ((mov & 0xFFE0_0000) != 0x5280_0000) continue;            // movz w, #imm16
                int size = (int)((mov >> 5) & 0xFFFF), s = (int)(mov & 31);
                if (size is < 2 or > 64) continue;
                uint adrp = Word(text, i + 4), add = Word(text, i + 8), str = Word(text, i + 12);
                int t = (int)(adrp & 31);
                if ((adrp & 0x9F00_0000) != 0x9000_0000) continue;
                if ((add & 0xFF80_0000) != 0x9100_0000 || (add & 31) != t || ((add >> 5) & 31) != t) continue;
                if ((str & 0xFFFF_FC00) != 0xB900_0000 || (str & 31) != s) continue;
                int p = (int)((str >> 5) & 31);
                bool pointer = false;
                for (int k = 16; k <= 28 && !pointer; k += 4)
                    pointer = Word(text, i + k) == (0xF900_0400u | ((uint)p << 5) | (uint)t);   // str xT, [xP, #8]
                if (!pointer) continue;
                long pc = image.TextAddress + i + 4;
                long immhi = (adrp >> 5) & 0x7FFFF, immlo = (adrp >> 29) & 3;
                long page = ((immhi << 2) | immlo) << 12;
                if ((page & (1L << 32)) != 0) page -= 1L << 33;
                long address = (pc & ~0xFFFL) + page + (((add >> 22) & 1) != 0 ? ((add >> 10) & 0xFFF) << 12 : (add >> 10) & 0xFFF);
                int offset = (int)(address - image.RodataAddress);
                if (offset < 0 || (long)offset + size * size * size * 3 > image.Rodata.Length) continue;
                var table = new CurlTable(size, image.Rodata, offset);
                if (!Plausible(table)) continue;
                sites++;
                found = table;
            }
            if (sites != 1)
            {
                note = sites == 0 ? "no curl table install site in the executable" : $"{sites} curl table install sites (expected one)";
                return null;
            }
            note = $"curl table {found.Size}^3 ({found.Fingerprint()})";
            return found;
        }

        static uint Word(byte[] b, int i) => BitConverter.ToUInt32(b, i);

        /// <summary>National Dex import: the table from the first dump root whose exefs/main has it (Scarlet/Violet, then
        /// Legends Z-A; both carry the same table), written to NatDex/Effects in the layer being built.</summary>
        internal static bool Import(string[] roots, string natDexDir, Action<string> say)
        {
            foreach (string root in roots)
            {
                string main = root == null ? null : Path.Combine(root, "exefs", "main");
                if (main == null || !File.Exists(main)) continue;
                CurlTable table;
                string note;
                try { table = FromExecutable(File.ReadAllBytes(main), out note); }
                catch (InvalidDataException e) { say("Curl noise table unreadable: " + SourceFiles.Why(e)); continue; }
                if (table == null) { say("Curl noise table: " + note); continue; }
                string file = Path.Combine(natDexDir, "Effects", "curl_noise.bin");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, table.Save());
                say("Particle " + note + ".");
                return true;
            }
            say("No curl noise table (exefs/main of Scarlet/Violet or Legends Z-A). Moves with curl-noise particles stay unavailable.");
            return false;
        }
    }

    /// <summary>The text and read-only segments of a Switch executable (NSO0), decompressed.</summary>
    internal sealed class NsoImage
    {
        internal byte[] Text, Rodata;
        internal long TextAddress, RodataAddress;

        internal static NsoImage Read(byte[] nso)
        {
            if (nso == null || nso.Length < 0x100 || BitConverter.ToUInt32(nso, 0) != 0x304F534E) throw new InvalidDataException("Not an NSO executable");
            uint flags = BitConverter.ToUInt32(nso, 0x0C);
            byte[] Segment(int header, int compressedAt, int bit, out long address)
            {
                int file = BitConverter.ToInt32(nso, header), size = BitConverter.ToInt32(nso, header + 8);
                address = BitConverter.ToUInt32(nso, header + 4);
                int stored = (flags & (1u << bit)) != 0 ? BitConverter.ToInt32(nso, compressedAt) : size;
                if (file < 0x100 || size < 0 || stored < 0 || (long)file + stored > nso.Length) throw new InvalidDataException("Truncated NSO segment");
                if (size > 256 << 20) throw new InvalidDataException("Oversized NSO segment");
                if ((flags & (1u << bit)) != 0) return Lz4.Decode(nso, file, stored, size);
                var plain = new byte[size];
                Buffer.BlockCopy(nso, file, plain, 0, size);
                return plain;
            }
            var image = new NsoImage();
            image.Text = Segment(0x10, 0x60, 0, out image.TextAddress);
            image.Rodata = Segment(0x20, 0x64, 1, out image.RodataAddress);
            return image;
        }
    }

    /// <summary>FCLN (CPU update). Each update samples the curl table at the particle's
    /// position and adds the sample times the strength to its velocity.</summary>
    internal sealed class CurlField
    {
        internal readonly bool Smooth, RandomOffset, World;
        internal readonly (float x, float y, float z) Scroll, Strength;
        internal readonly float Frequency, Offset;

        internal CurlField(byte[] bytes, int at, int available)
        {
            if (available < 0x24) throw new InvalidDataException("Truncated curl field");
            float F(int o) => BitConverter.ToSingle(bytes, at + o);
            Smooth = (bytes[at] & 1) != 0;
            RandomOffset = (bytes[at + 1] & 1) != 0;
            // +2 samples in world space (the emitter or birth matrix, by follow type) and turns the sample back.
            World = bytes[at + 2] != 0;
            Scroll = (F(4), F(8), F(12));
            Strength = (F(0x10), F(0x14), F(0x18));
            Frequency = F(0x1C);
            Offset = F(0x20);
            if (!float.IsFinite(Frequency) || !float.IsFinite(Offset)) throw new InvalidDataException("Invalid curl field");
        }

        /// <summary>The velocity change of one update at position p (bank axes), emitter time t and the particle's random x;
        /// none without a table.
        /// Lustre departure: World fields sample in bank axes too; their battle positions differ from the source's anyway.</summary>
        internal (float x, float y, float z) Step(CurlTable table, (float x, float y, float z) p, int emitterTime, float random)
        {
            // No table (TryLoad): the field is left out of the effect.
            if (table == null) return (0, 0, 0);
            float offset = RandomOffset ? Offset * random : Offset;
            float x = offset + Scroll.x * emitterTime + p.x * Frequency;
            float y = offset + Scroll.y * emitterTime + p.y * Frequency;
            float z = offset + Scroll.z * emitterTime + p.z * Frequency;
            var v = Smooth ? table.Smooth(x, y, z) : table.Nearest(x, y, z);
            return (v.x * Strength.x, v.y * Strength.y, v.z * Strength.z);
        }
    }
}
