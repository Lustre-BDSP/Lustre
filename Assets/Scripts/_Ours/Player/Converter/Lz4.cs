// LZ4 block format (no frame): the compression of UnityFS data blocks and block info.
// Decoder: the reference algorithm. Encoder: greedy matching with a 4-byte hash table (LZ4's "fast" level), which
// keeps the format's end rules (the last 5 bytes are literals; no match starts in the last 12 bytes).
using System;
using Unity.IL2CPP.CompilerServices;

namespace PcConvert
{
    public static class Lz4
    {
        public static byte[] Decode(byte[] src, int off, int len, int outSize)
        {
            // (no byte of a block gives more than 255: a size beyond that is damage, found before the memory is taken)
            if (outSize < 0 || outSize > 255L * Math.Max(0, len)) throw new ConvertException("LZ4: more data than the block can hold");
            var dst = new byte[outSize];
            DecodeInto(src, off, len, dst, 0, outSize);
            return dst;
        }

        /// <summary>Decodes one block into dst[dstOff .. dstOff + outSize) (no allocation).</summary>
        public static void DecodeInto(byte[] src, int off, int len, byte[] dst, int dstOff, int outSize)
        {
            int s = off, end = off + len, d = dstOff, dend = dstOff + outSize;
            while (s < end)
            {
                int token = src[s++];
                int lit = token >> 4;
                if (lit == 15)
                {
                    int b;
                    do { if (s >= end) throw new ConvertException("LZ4: literal length past the end"); b = src[s++]; lit += b; } while (b == 255);
                }
                if (s + lit > end || d + lit > dend) throw new ConvertException("LZ4: literals past the end");
                Mem.Copy(src, s, dst, d, lit);
                s += lit; d += lit;
                if (s >= end) break;                       // the last sequence has literals only
                if (s + 2 > end) throw new ConvertException("LZ4: truncated match offset");
                int moff = src[s] | (src[s + 1] << 8);
                s += 2;
                if (moff == 0 || moff > d - dstOff) throw new ConvertException("LZ4: bad match offset");
                int mlen = token & 15;
                if (mlen == 15)
                {
                    int b;
                    do { if (s >= end) throw new ConvertException("LZ4: match length past the end"); b = src[s++]; mlen += b; } while (b == 255);
                }
                mlen += 4;
                if (d + mlen > dend) throw new ConvertException("LZ4: match past the end of the output");
                int m = d - moff;
                if (moff >= mlen) { Mem.Copy(dst, m, dst, d, mlen); d += mlen; }
                else { for (int i = 0; i < mlen; i++) dst[d++] = dst[m++]; }   // overlapping copy
            }
            if (d != dend) throw new ConvertException($"LZ4: decoded {d - dstOff} bytes, expected {outSize}");
        }

        /// <summary>One LZ4 block read from src[start..end) that ends, on a literal run, at exactly `want` bytes of output:
        /// its end position, or -1. Needs no block length (LumiOS-Platinum's prepare_mod._lz4_block, MIT).</summary>
        public static int DecodeUntil(byte[] src, int start, int end, int want, out byte[] output)
        {
            output = null;
            var dst = new byte[want];
            int s = start, d = 0;
            while (s < end)
            {
                int t = src[s++], lit = t >> 4;
                if (lit == 15) { int b; do { if (s >= end) return -1; b = src[s++]; lit += b; } while (b == 255); }
                if (s + lit > end || d + lit > want) return -1;
                Mem.Copy(src, s, dst, d, lit); s += lit; d += lit;
                if (d == want) { output = dst; return s; }
                if (s + 2 > end) return -1;
                int off = src[s] | (src[s + 1] << 8); s += 2;
                int ml = t & 15;
                if (ml == 15) { int b; do { if (s >= end) return -1; b = src[s++]; ml += b; } while (b == 255); }
                ml += 4;
                if (off == 0 || off > d || d + ml > want) return -1;
                int m = d - off;
                for (int i = 0; i < ml; i++) dst[d++] = dst[m++];
            }
            return -1;
        }

        const int MinMatch = 4, LastLiterals = 5, MfLimit = 12, HashLog = 16;

        static int Hash(uint v) => (int)((v * 2654435761u) >> (32 - HashLog));
        [Il2CppSetOption(Option.ArrayBoundsChecks, false), Il2CppSetOption(Option.NullChecks, false)]
        static uint Read32(byte[] b, int i) => (uint)(b[i] | (b[i + 1] << 8) | (b[i + 2] << 16) | (b[i + 3] << 24));

        public static byte[] Encode(byte[] src, int off, int len)
        {
            var w = new BinWriter(len + len / 255 + 16);
            EncodeInto(src, off, len, w);
            return w.ToArray();
        }

        // the match table, one per thread and reused: a fresh 256 KB table for every 128 KB block was most of what a
        // conversion allocated (and IL2CPP's collector stops every worker to free it)
        [ThreadStatic] static int[] tableCache;
        // the table is not cleared for each block (256 KB of writes per 128 KB block): an entry holds position - off + gen, and
        // gen moves past the block's positions for the next one, so an older block's entries read as empty - the same matches,
        // the same bytes as a cleared table (2026-11-29). Cleared for real only when gen would overflow.
        [ThreadStatic] static int genCache;

        /// <summary>The compressed block appended to `w`; returns its length. No bounds checks inside (IL2CPP): every index stays in
        /// src[off, off + len) - the search runs to end - 12, matches start at or after off and before p, the table index is a
        /// 16-bit hash - and the arguments are checked here first. (The decoders keep their checks: they read mods' data.)</summary>
        [Il2CppSetOption(Option.ArrayBoundsChecks, false), Il2CppSetOption(Option.NullChecks, false)]
        public static int EncodeInto(byte[] src, int off, int len, BinWriter w)
        {
            if (src == null || w == null || off < 0 || len < 0 || (long)off + len > src.Length) throw new ConvertException("LZ4: bad block bounds");
            int start = w.Length;
            var table = tableCache ?? (tableCache = new int[1 << HashLog]);
            int gen = genCache;
            if (gen > int.MaxValue - len - 2 || gen == 0)
            {
                // (a plain loop: in the IL2CPP player Vector128 is not hardware accelerated, and the BCL's vector paths measured
                // about 10x slower than scalar loops there)
                for (int i = 0; i < table.Length; i++) table[i] = -1;
                gen = 1;
            }
            genCache = gen + len + 1;
            int end = off + len, anchor = off, p = off;
            int matchLimit = end - LastLiterals, mfLimit = end - MfLimit;
            if (len >= MfLimit + 1)
            {
                while (p < mfLimit)
                {
                    uint seq = Read32(src, p);
                    int h = Hash(seq);
                    int stored = table[h];
                    int cand = stored < gen ? -1 : stored - gen + off;
                    table[h] = p - off + gen;
                    if (cand < 0 || p - cand > 65535 || Read32(src, cand) != seq) { p++; continue; }
                    // extend backwards over literals
                    while (p > anchor && cand > off && src[p - 1] == src[cand - 1]) { p--; cand--; }
                    int mlen = MinMatch;
                    while (p + mlen < matchLimit && src[p + mlen] == src[cand + mlen]) mlen++;
                    EmitSequence(w, src, anchor, p - anchor, p - cand, mlen);
                    p += mlen;
                    anchor = p;
                    if (p < mfLimit) table[Hash(Read32(src, p - 2))] = p - 2 - off + gen;
                }
            }
            EmitLast(w, src, anchor, end - anchor);
            return w.Length - start;
        }

        static void WriteLength(BinWriter w, int n)
        {
            while (n >= 255) { w.U8(255); n -= 255; }
            w.U8((byte)n);
        }

        static void EmitSequence(BinWriter w, byte[] src, int litStart, int lit, int moff, int mlen)
        {
            int ml = mlen - MinMatch;
            w.U8((byte)(((lit >= 15 ? 15 : lit) << 4) | (ml >= 15 ? 15 : ml)));
            if (lit >= 15) WriteLength(w, lit - 15);
            w.Bytes(src, litStart, lit);
            w.U8((byte)moff); w.U8((byte)(moff >> 8));
            if (ml >= 15) WriteLength(w, ml - 15);
        }

        static void EmitLast(BinWriter w, byte[] src, int litStart, int lit)
        {
            w.U8((byte)((lit >= 15 ? 15 : lit) << 4));
            if (lit >= 15) WriteLength(w, lit - 15);
            w.Bytes(src, litStart, lit);
        }
    }
}
