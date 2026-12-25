#if !SWITCH
// Multiplayer: bounded reads and writes of network bytes (docs/MULTIPLAYER_SECURITY.md rule 3).
//
// MpReader never reads past what arrived and never allocates more than a caller-given maximum: every read returns false (and
// the reader stays failed) on short or out-of-range data, so a parser is a chain of reads ending in End() - which also
// refuses trailing bytes. Nothing here throws on network data.
using System;
using System.Text;

namespace Udpr.Multiplayer
{
    public sealed class MpReader
    {
        readonly byte[] b;
        readonly int end;
        int pos;
        public bool Failed { get; private set; }

        public MpReader(byte[] data, int offset = 0, int count = -1)
        {
            b = data ?? Array.Empty<byte>();
            pos = Math.Max(0, Math.Min(offset, b.Length));
            end = count < 0 ? b.Length : Math.Min(b.Length, pos + Math.Max(0, count));
        }

        public int Left => Failed ? 0 : end - pos;

        bool Need(int n)
        {
            if (Failed || n < 0 || end - pos < n) { Failed = true; return false; }
            return true;
        }

        public bool U8(out byte v) { v = 0; if (!Need(1)) return false; v = b[pos++]; return true; }

        public bool U16(out ushort v)
        {
            v = 0; if (!Need(2)) return false;
            v = (ushort)(b[pos] | (b[pos + 1] << 8)); pos += 2; return true;
        }

        public bool U32(out uint v)
        {
            v = 0; if (!Need(4)) return false;
            v = (uint)(b[pos] | (b[pos + 1] << 8) | (b[pos + 2] << 16) | (b[pos + 3] << 24)); pos += 4; return true;
        }

        /// <summary>Exactly n bytes (n within 0..max).</summary>
        public bool Bytes(int n, int max, out byte[] v)
        {
            v = null;
            if (n < 0 || n > max) { Failed = true; return false; }
            if (!Need(n)) return false;
            v = new byte[n]; Buffer.BlockCopy(b, pos, v, 0, n); pos += n; return true;
        }

        /// <summary>A byte count, then that many bytes (at most max).</summary>
        public bool Bytes8(int max, out byte[] v) { v = null; return U8(out var n) && Bytes(n, max, out v); }

        public bool Bytes16(int max, out byte[] v) { v = null; return U16(out var n) && Bytes(n, max, out v); }

        /// <summary>A UTF-8 string of at most maxBytes bytes (a byte count first); invalid UTF-8 fails.</summary>
        public bool Utf8(int maxBytes, out string v)
        {
            v = null;
            if (!Bytes8(maxBytes, out var raw)) return false;
            try { v = Strict.GetString(raw); return true; }
            catch (DecoderFallbackException) { Failed = true; return false; }
        }

        /// <summary>The bytes equal these (a magic word).</summary>
        public bool Expect(byte[] magic)
        {
            if (!Need(magic.Length)) return false;
            for (int i = 0; i < magic.Length; i++)
                if (b[pos + i] != magic[i]) { Failed = true; return false; }
            pos += magic.Length; return true;
        }

        public bool Skip(int n) { if (!Need(n)) return false; pos += n; return true; }

        /// <summary>Everything read and nothing left over.</summary>
        public bool End() { if (Failed || pos != end) { Failed = true; return false; } return true; }

        internal static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
    }

    public sealed class MpWriter
    {
        byte[] b;
        int n;
        readonly int max;

        public MpWriter(int max) { this.max = max; b = new byte[Math.Min(max, 256)]; }

        void Room(int k)
        {
            if (n + k > max) throw new InvalidOperationException("message larger than " + max + " bytes");
            if (n + k > b.Length) Array.Resize(ref b, Math.Min(max, Math.Max(b.Length * 2, n + k)));
        }

        public MpWriter U8(int v) { Room(1); b[n++] = (byte)v; return this; }
        public MpWriter U16(int v) { Room(2); b[n++] = (byte)v; b[n++] = (byte)(v >> 8); return this; }
        public MpWriter U32(uint v) { Room(4); for (int i = 0; i < 4; i++) b[n++] = (byte)(v >> (8 * i)); return this; }
        public MpWriter Raw(byte[] v) { Room(v.Length); Buffer.BlockCopy(v, 0, b, n, v.Length); n += v.Length; return this; }
        public MpWriter Bytes8(byte[] v) { if (v.Length > 255) throw new ArgumentException("too long"); U8(v.Length); return Raw(v); }
        public MpWriter Bytes16(byte[] v) { if (v.Length > 65535) throw new ArgumentException("too long"); U16(v.Length); return Raw(v); }
        public MpWriter Utf8(string s, int maxBytes)
        {
            var raw = MpReader.Strict.GetBytes(s ?? "");
            if (raw.Length > maxBytes) throw new ArgumentException("text longer than " + maxBytes + " bytes");
            return Bytes8(raw);
        }
        public MpWriter Zeros(int k) { Room(k); n += k; return this; }

        public int Length => n;
        public byte[] ToArray() { var r = new byte[n]; Buffer.BlockCopy(b, 0, r, 0, n); return r; }
    }
}
#endif
