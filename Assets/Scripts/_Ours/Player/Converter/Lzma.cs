// The in-player converter: LZMA decoding for UnityFS blocks (compression 1).
//
// Bundles written by mod tools (UnityPy's default, Unity's own LZMA build option) compress each block as LZMA: 5 property bytes
// (lc/lp/pb, dictionary size) and the raw stream, with the block's uncompressed size known from the block table. Our own code,
// written from the LZMA algorithm as Igor Pavlov's LZMA SDK specifies it (lzma-specification.txt; the SDK is public domain).
// The output buffer is the dictionary: a block is decoded whole, and no match reaches before its start.
using System;

namespace PcConvert
{
    public static class Lzma
    {
        const int NumStates = 12, PosBitsMax = 4, LenToPosStates = 4, EndPosModelIndex = 14, FullDistances = 128, AlignBits = 4;
        const ushort ProbInit = 1024;

        sealed class RangeDecoder
        {
            readonly byte[] b;
            int p;
            readonly int end;
            uint range = 0xFFFFFFFF, code;

            public RangeDecoder(byte[] b, int p, int end)
            {
                this.b = b; this.p = p; this.end = end;
                if (Next() != 0) throw new ConvertException("LZMA: bad stream start");
                for (int i = 0; i < 4; i++) code = (code << 8) | Next();
                if (code == range) throw new ConvertException("LZMA: bad stream start");
            }

            // A valid stream never needs a byte past its end (the encoder flushes them), so running out means it was cut short.
            byte Next() => p < end ? b[p++] : throw new ConvertException("LZMA: stream ends early");

            public int Bit(ushort[] probs, int i)
            {
                uint prob = probs[i];
                uint bound = (range >> 11) * prob;
                int bit;
                if (code < bound)
                {
                    range = bound;
                    probs[i] = (ushort)(prob + ((2048 - prob) >> 5));
                    bit = 0;
                }
                else
                {
                    range -= bound;
                    code -= bound;
                    probs[i] = (ushort)(prob - (prob >> 5));
                    bit = 1;
                }
                if (range < (1u << 24)) { range <<= 8; code = (code << 8) | Next(); }
                return bit;
            }

            public uint Direct(int count)
            {
                uint res = 0;
                while (count-- > 0)
                {
                    range >>= 1;
                    code -= range;
                    uint t = 0u - (code >> 31);         // all ones when code went below 0
                    code += range & t;
                    res = (res << 1) + (t + 1);
                    if (range < (1u << 24)) { range <<= 8; code = (code << 8) | Next(); }
                }
                return res;
            }

            public int Tree(ushort[] probs, int baseIndex, int bits)
            {
                int m = 1;
                for (int i = 0; i < bits; i++) m = (m << 1) + Bit(probs, baseIndex + m);
                return m - (1 << bits);
            }

            public int ReverseTree(ushort[] probs, int baseIndex, int bits)
            {
                int m = 1, sym = 0;
                for (int i = 0; i < bits; i++)
                {
                    int bit = Bit(probs, baseIndex + m);
                    m = (m << 1) + bit;
                    sym |= bit << i;
                }
                return sym;
            }
        }

        sealed class LenDecoder
        {
            readonly ushort[] choice = Probs(2), low = Probs(1 << PosBitsMax << 3), mid = Probs(1 << PosBitsMax << 3), high = Probs(256);

            public int Decode(RangeDecoder rc, int posState)
            {
                if (rc.Bit(choice, 0) == 0) return rc.Tree(low, posState << 3, 3);
                if (rc.Bit(choice, 1) == 0) return 8 + rc.Tree(mid, posState << 3, 3);
                return 16 + rc.Tree(high, 0, 8);
            }
        }

        static ushort[] Probs(int n)
        {
            var a = new ushort[n];
            for (int i = 0; i < n; i++) a[i] = ProbInit;
            return a;
        }

        /// <summary>Decodes a UnityFS LZMA block (5 property bytes, then the stream) of `size` bytes.</summary>
        public static byte[] Decode(byte[] src, int off, int len, int size)
        {
            var dst = new byte[size];
            DecodeInto(src, off, len, dst, 0, size);
            return dst;
        }

        public static void DecodeInto(byte[] src, int off, int len, byte[] dst, int dstOff, int size)
        {
            if (len < 5) throw new ConvertException("LZMA: block too short");
            int d = src[off];
            if (d >= 9 * 5 * 5) throw new ConvertException("LZMA: bad properties");
            int lc = d % 9; d /= 9;
            int lp = d % 5, pb = d / 5;
            var rc = new RangeDecoder(src, off + 5, off + len);

            var literal = Probs(0x300 << (lc + lp));
            var isMatch = Probs(NumStates << PosBitsMax);
            var isRep = Probs(NumStates);
            var isRepG0 = Probs(NumStates);
            var isRepG1 = Probs(NumStates);
            var isRepG2 = Probs(NumStates);
            var isRep0Long = Probs(NumStates << PosBitsMax);
            var posSlot = Probs(LenToPosStates << 6);
            var posDecoders = Probs(1 + FullDistances - EndPosModelIndex);
            var align = Probs(1 << AlignBits);
            var lenDecoder = new LenDecoder();
            var repLenDecoder = new LenDecoder();

            int pbMask = (1 << pb) - 1, lpMask = (1 << lp) - 1;
            int state = 0;
            uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
            int pos = 0;                                         // within this block
            while (pos < size)
            {
                int posState = pos & pbMask;
                if (rc.Bit(isMatch, (state << PosBitsMax) + posState) == 0)
                {
                    int prev = pos > 0 ? dst[dstOff + pos - 1] : 0;
                    int baseIndex = 0x300 * (((pos & lpMask) << lc) + (prev >> (8 - lc)));
                    int symbol = 1;
                    if (state >= 7)
                    {
                        if (rep0 >= pos) throw new ConvertException("LZMA: distance before the block start");
                        int matchByte = dst[dstOff + pos - (int)rep0 - 1];
                        do
                        {
                            int matchBit = (matchByte >> 7) & 1;
                            matchByte <<= 1;
                            int bit = rc.Bit(literal, baseIndex + ((1 + matchBit) << 8) + symbol);
                            symbol = (symbol << 1) | bit;
                            if (matchBit != bit) break;
                        }
                        while (symbol < 0x100);
                    }
                    while (symbol < 0x100) symbol = (symbol << 1) | rc.Bit(literal, baseIndex + symbol);
                    dst[dstOff + pos++] = (byte)symbol;
                    state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                    continue;
                }
                int length;
                if (rc.Bit(isRep, state) != 0)
                {
                    if (pos == 0) throw new ConvertException("LZMA: repeat at the block start");
                    if (rc.Bit(isRepG0, state) == 0)
                    {
                        if (rc.Bit(isRep0Long, (state << PosBitsMax) + posState) == 0)
                        {
                            state = state < 7 ? 9 : 11;
                            dst[dstOff + pos] = dst[dstOff + pos - (int)rep0 - 1];
                            pos++;
                            continue;
                        }
                    }
                    else
                    {
                        uint dist;
                        if (rc.Bit(isRepG1, state) == 0) dist = rep1;
                        else
                        {
                            if (rc.Bit(isRepG2, state) == 0) dist = rep2;
                            else { dist = rep3; rep3 = rep2; }
                            rep2 = rep1;
                        }
                        rep1 = rep0;
                        rep0 = dist;
                    }
                    length = repLenDecoder.Decode(rc, posState);
                    state = state < 7 ? 8 : 11;
                }
                else
                {
                    rep3 = rep2; rep2 = rep1; rep1 = rep0;
                    length = lenDecoder.Decode(rc, posState);
                    state = state < 7 ? 7 : 10;
                    // the distance
                    int lenState = Math.Min(length, LenToPosStates - 1);
                    int slot = rc.Tree(posSlot, lenState << 6, 6);
                    if (slot < 4) rep0 = (uint)slot;
                    else
                    {
                        int direct = (slot >> 1) - 1;
                        uint dist = (uint)((2 | (slot & 1)) << direct);
                        if (slot < EndPosModelIndex) dist += (uint)rc.ReverseTree(posDecoders, (int)dist - slot, direct);
                        else
                        {
                            dist += rc.Direct(direct - AlignBits) << AlignBits;
                            dist += (uint)rc.ReverseTree(align, 0, AlignBits);
                        }
                        rep0 = dist;
                    }
                    if (rep0 == 0xFFFFFFFF) break;                // the end marker
                    if (rep0 >= pos) throw new ConvertException("LZMA: distance before the block start");
                }
                length += 2;
                if (length > size - pos) throw new ConvertException("LZMA: match past the block end");
                int from = dstOff + pos - (int)rep0 - 1;
                for (int i = 0; i < length; i++) dst[dstOff + pos + i] = dst[from + i];
                pos += length;
            }
            if (pos != size) throw new ConvertException($"LZMA: {pos} of {size} bytes");
        }
    }
}
