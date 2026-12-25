// Byte readers / writers for the converter (Unity files mix big-endian headers with little-endian data).
// Plain managed code: runs under IL2CPP and CoreCLR alike, no unsafe code (Assembly-CSharp compiles without /unsafe).
using System;
using System.Buffers.Binary;
using System.Text;

namespace PcConvert
{
    public class ConvertException : Exception
    {
        public ConvertException(string message) : base(message) { }
    }

    public sealed class BinReader
    {
        public readonly byte[] Data;
        public readonly int Start, End;
        public int Pos;
        public bool Big;

        public BinReader(byte[] data, bool big = false) : this(data, 0, data.Length, big) { }

        public BinReader(byte[] data, int start, int length, bool big = false)
        {
            Data = data; Start = start; End = start + length; Pos = start; Big = big;
        }

        public int Remaining => End - Pos;
        public int Offset { get => Pos - Start; set => Pos = Start + value; }

        void Need(int n)
        {
            if (n < 0 || Pos > End || n > End - Pos) throw new ConvertException($"read past the end ({n} bytes at {Pos - Start} of {End - Start})");
        }

        ReadOnlySpan<byte> Take(int n) { Need(n); var s = new ReadOnlySpan<byte>(Data, Pos, n); Pos += n; return s; }

        public byte U8() { Need(1); return Data[Pos++]; }
        public sbyte S8() => (sbyte)U8();
        public bool Bool() => U8() != 0;
        public short S16() { var s = Take(2); return Big ? BinaryPrimitives.ReadInt16BigEndian(s) : BinaryPrimitives.ReadInt16LittleEndian(s); }
        public ushort U16() { var s = Take(2); return Big ? BinaryPrimitives.ReadUInt16BigEndian(s) : BinaryPrimitives.ReadUInt16LittleEndian(s); }
        public int S32() { var s = Take(4); return Big ? BinaryPrimitives.ReadInt32BigEndian(s) : BinaryPrimitives.ReadInt32LittleEndian(s); }
        public uint U32() { var s = Take(4); return Big ? BinaryPrimitives.ReadUInt32BigEndian(s) : BinaryPrimitives.ReadUInt32LittleEndian(s); }
        public long S64() { var s = Take(8); return Big ? BinaryPrimitives.ReadInt64BigEndian(s) : BinaryPrimitives.ReadInt64LittleEndian(s); }
        public ulong U64() { var s = Take(8); return Big ? BinaryPrimitives.ReadUInt64BigEndian(s) : BinaryPrimitives.ReadUInt64LittleEndian(s); }
        public float F32() => BitConverter.Int32BitsToSingle(S32());
        public double F64() => BitConverter.Int64BitsToDouble(S64());

        public byte[] Bytes(int n) { Need(n); var b = new byte[n]; Mem.Copy(Data, Pos, b, 0, n); Pos += n; return b; }

        public string CString()
        {
            int e = Array.IndexOf(Data, (byte)0, Pos, End - Pos);
            if (e < 0) throw new ConvertException("unterminated string");
            var s = Encoding.UTF8.GetString(Data, Pos, e - Pos);
            Pos = e + 1;
            return s;
        }

        /// <summary>Unity's serialized string: int length, UTF-8 bytes, aligned to 4.</summary>
        public string AlignedString()
        {
            int n = S32();
            Need(n);
            var s = Encoding.UTF8.GetString(Data, Pos, n);
            Pos += n;
            Align(4);
            return s;
        }

        public void Align(int a)
        {
            int off = Pos - Start, pad = (a - off % a) % a;
            Need(pad);
            Pos += pad;
        }
    }

    /// <summary>Byte copies without Buffer.BlockCopy. In the IL2CPP player BlockCopy looks up typeof(byte[]) on every call
    /// (Type.GetTypeFromHandle -> il2cpp FindBoundedArrayClass: a hash map behind a process-wide lock): 72% of the converter
    /// workers' running time with 3 workers, and why more workers made it slower (measured with a sampling profiler). Short copies
    /// (LZ4 literals and matches) loop; longer ones go through Span (value-type span: no type check) to Memmove.
    /// Overlapping ranges in one array are copied as BlockCopy copies them (as if through a temporary).</summary>
    public static class Mem
    {
        public static void Copy(byte[] src, int srcOff, byte[] dst, int dstOff, int n)
        {
            if (src == null || dst == null) throw new ArgumentNullException(src == null ? nameof(src) : nameof(dst));
            if (n < 0 || srcOff < 0 || dstOff < 0 || srcOff > src.Length - n || dstOff > dst.Length - n)
                throw new ArgumentOutOfRangeException(nameof(n));
            if (n <= 32)
            {
                if (ReferenceEquals(src, dst) && dstOff > srcOff && dstOff < srcOff + n)
                    for (int i = n - 1; i >= 0; i--) dst[dstOff + i] = src[srcOff + i];
                else
                    for (int i = 0; i < n; i++) dst[dstOff + i] = src[srcOff + i];
                return;
            }
            new ReadOnlySpan<byte>(src, srcOff, n).CopyTo(new Span<byte>(dst, dstOff, n));
        }
    }

    public sealed class BinWriter
    {
        byte[] buf;
        public int Length;
        public bool Big;

        public BinWriter(int capacity = 256, bool big = false) { buf = new byte[Math.Max(16, capacity)]; Big = big; }

        void Grow(int n)
        {
            if (Length + n <= buf.Length) return;
            int c = buf.Length;
            while (c < Length + n) c = c < (1 << 30) ? c * 2 : int.MaxValue;
            Array.Resize(ref buf, c);
        }

        Span<byte> Put(int n) { Grow(n); var s = new Span<byte>(buf, Length, n); Length += n; return s; }

        public void U8(byte v) { Grow(1); buf[Length++] = v; }
        public void S8(sbyte v) => U8((byte)v);
        public void Bool(bool v) => U8(v ? (byte)1 : (byte)0);
        public void S16(short v) { var s = Put(2); if (Big) BinaryPrimitives.WriteInt16BigEndian(s, v); else BinaryPrimitives.WriteInt16LittleEndian(s, v); }
        public void U16(ushort v) { var s = Put(2); if (Big) BinaryPrimitives.WriteUInt16BigEndian(s, v); else BinaryPrimitives.WriteUInt16LittleEndian(s, v); }
        public void S32(int v) { var s = Put(4); if (Big) BinaryPrimitives.WriteInt32BigEndian(s, v); else BinaryPrimitives.WriteInt32LittleEndian(s, v); }
        public void U32(uint v) { var s = Put(4); if (Big) BinaryPrimitives.WriteUInt32BigEndian(s, v); else BinaryPrimitives.WriteUInt32LittleEndian(s, v); }
        public void S64(long v) { var s = Put(8); if (Big) BinaryPrimitives.WriteInt64BigEndian(s, v); else BinaryPrimitives.WriteInt64LittleEndian(s, v); }
        public void U64(ulong v) { var s = Put(8); if (Big) BinaryPrimitives.WriteUInt64BigEndian(s, v); else BinaryPrimitives.WriteUInt64LittleEndian(s, v); }
        public void F32(float v) => S32(BitConverter.SingleToInt32Bits(v));
        public void F64(double v) => S64(BitConverter.DoubleToInt64Bits(v));

        public void Bytes(byte[] b) => Bytes(b, 0, b.Length);
        public void Bytes(byte[] b, int off, int n) { Grow(n); Mem.Copy(b, off, buf, Length, n); Length += n; }
        public void Bytes(ReadOnlySpan<byte> s) { s.CopyTo(Put(s.Length)); }

        public void CString(string s) { Bytes(Encoding.UTF8.GetBytes(s)); U8(0); }

        public void AlignedString(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            S32(b.Length);
            Bytes(b);
            Align(4);
        }

        public void Align(int a)
        {
            int pad = (a - Length % a) % a;
            Grow(pad);
            for (int i = 0; i < pad; i++) buf[Length++] = 0;
        }

        /// <summary>Overwrites bytes already written (sizes known only at the end).</summary>
        public void PatchU32BE(int at, uint v) => BinaryPrimitives.WriteUInt32BigEndian(new Span<byte>(buf, at, 4), v);
        public void PatchS64BE(int at, long v) => BinaryPrimitives.WriteInt64BigEndian(new Span<byte>(buf, at, 8), v);

        public byte[] ToArray() { var b = new byte[Length]; Mem.Copy(buf, 0, b, 0, Length); return b; }
        /// <summary>The bytes written: the buffer itself when it is exactly full (no copy; the writer is spent), else a copy.</summary>
        public byte[] Detach() { if (Length != buf.Length) return ToArray(); var b = buf; buf = new byte[16]; Length = 0; return b; }

        /// <summary>Empty again, keeping its buffer (a writer reused for scratch work).</summary>
        public void Reset() => Length = 0;

        /// <summary>The bytes written so far (valid until the next write).</summary>
        public ReadOnlySpan<byte> Written => new ReadOnlySpan<byte>(buf, 0, Length);

        /// <summary>The buffer's size (a reused scratch writer that grew very large is let go).</summary>
        public int Capacity => buf.Length;
        public ReadOnlySpan<byte> Span => new ReadOnlySpan<byte>(buf, 0, Length);
    }
}
