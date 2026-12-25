// The in-player converter: BC1 (DXT1) / BC3 (DXT5) / BC4 / BC5 texture blocks -> RGBA32, for GPUs without BCn (2026-11-29:
// phones - Mali, Adreno and PowerVR read ASTC / ETC2, not BC; Unity then decompresses every BC texture on the CPU while it
// uploads it, at every load: the Pixel 9's start-up spent ~16 s of 24 in Async.UploadTexture / Gfx.CopyTextureData).
// Decoding once at conversion costs no GPU memory over that (Unity's fallback is RGBA32 too) - only the files grow.
//
// Our own decoder, from the D3D10/11 block compression specification (BC1 colour block with its 3-colour + transparent mode
// when color0 <= color1, BC3 = a BC4 alpha block + a BC1 colour block always in 4-colour mode, BC4 = 8 levels or 6 + 0 / 1,
// BC5 = two BC4 blocks for red and green). Pixels come out in the order Etc / Astc write them (Unity's texture data order).
// BC4 sampled gives (r, 0, 0, 1) and BC5 (r, g, 0, 1): written as such in RGBA32. BC7 (2026-11-29, the 951 environment textures):
// its 8 modes (1-3 subsets, 64 partitions each for 2 and 3 subsets with their anchor pixels, unique / shared p-bits, mode 4 / 5's
// separate colour and alpha indices, index selection and channel rotation), checked byte for byte against texture2ddecoder on
// the game's BC7 textures. A reserved mode (first byte 0) decodes as transparent black, as the specification says.
// BC6H (HDR) is not handled (copied).
//
// IL2CPP: no array bounds / null checks in this class (2026-11-29, see Etc2Enc). DecodeBlockRow and Dxt1Transparent - the ways in -
// check the source, destination and scratch sizes first; inside, every index is a fixed loop bound or a 2- / 3-bit index into a
// 4 / 8 entry table. Keep it that way when changing anything here.
using System;
using Unity.IL2CPP.CompilerServices;

namespace PcConvert
{
    [Il2CppSetOption(Option.ArrayBoundsChecks, false)]
    [Il2CppSetOption(Option.NullChecks, false)]
    public static class Bc
    {
        // Conversion-only tag. Unity has no DXT3 texture format.
        internal const int DXT3 = -3;
        public const int DXT1 = 10, DXT5 = 12, BC4 = 26, BC5 = 27, BC7 = 25;

        public static bool Handles(int fmt) => fmt == DXT3 || fmt == DXT1 || fmt == DXT5 || fmt == BC4 || fmt == BC5 || fmt == BC7;
        public static int BlockBytes(int fmt) => fmt == DXT1 || fmt == BC4 ? 8 : 16;

        public static byte[] Decode(byte[] src, int off, int w, int h, int fmt)
        {
            if (!Handles(fmt)) throw new ConvertException($"BC format {fmt} is not handled");
            var outp = new byte[w * h * 4];
            var px = new byte[16 * 4];
            var a = new byte[16];
            for (int by = 0; by < (h + 3) / 4; by++)
                DecodeBlockRow(src, off, w, h, by, fmt, outp, 0, px, a);
            return outp;
        }

        /// <summary>Block row `by` of the level at src[off..] (w x h) -> its pixel rows by * 4 .. (those under h), written to dst
        /// as rows (oy - dstY0) of width w: dstY0 = 0 for a whole level, by * 4 for a 4-row strip. px (64) / a (16): scratch.</summary>
        public static void DecodeBlockRow(byte[] src, int off, int w, int h, int by, int fmt, byte[] dst, int dstY0, byte[] px, byte[] a)
        {
            if (!Handles(fmt)) throw new ConvertException($"BC format {fmt} is not handled");
            int bw = (w + 3) / 4, bb = BlockBytes(fmt);
            // (no bounds checks below: the blocks read are off + by * bw * bb .. + bw * bb, the rows written by * 4 .. min(by * 4 + 3, h - 1))
            if (src == null || dst == null || px == null || a == null || px.Length < 64 || a.Length < 16 || w < 1 || h < 1 || by < 0
                || (long)by * 4 >= h || dstY0 < 0 || dstY0 > by * 4 || off < 0 || off + ((long)by + 1) * bw * bb > src.Length
                || (Math.Min(h, (long)by * 4 + 4) - dstY0) * w * 4 > dst.Length)
                throw new ConvertException($"BC format {fmt}: bad block row ({w}x{h} row {by}, {src?.Length} bytes at {off}, {dst?.Length} out from row {dstY0})");
                for (int bx = 0; bx < bw; bx++)
                {
                    int p = off + (by * bw + bx) * bb;
                    switch (fmt)
                    {
                        case DXT1:
                            Colour(src, p, false, px);
                            break;
                        case DXT3:
                            Colour(src, p + 8, true, px);
                            for (int i = 0; i < 16; i++)
                                px[i * 4 + 3] = (byte)(17 * ((src[p + i / 2] >> (4 * (i % 2))) & 15));
                            break;
                        case DXT5:
                            Colour(src, p + 8, true, px);
                            Single(src, p, a);
                            for (int i = 0; i < 16; i++) px[i * 4 + 3] = a[i];
                            break;
                        case BC7:
                            Bc7(src, p, px);
                            break;
                        case BC4:
                            Single(src, p, a);
                            for (int i = 0; i < 16; i++) { px[i * 4] = a[i]; px[i * 4 + 1] = 0; px[i * 4 + 2] = 0; px[i * 4 + 3] = 255; }
                            break;
                        default:                                // BC5: red block, then green block
                            Single(src, p, a);
                            for (int i = 0; i < 16; i++) { px[i * 4] = a[i]; px[i * 4 + 2] = 0; px[i * 4 + 3] = 255; }
                            Single(src, p + 8, a);
                            for (int i = 0; i < 16; i++) px[i * 4 + 1] = a[i];
                            break;
                    }
                    for (int y = 0; y < 4; y++)
                    {
                        int oy = by * 4 + y;
                        if (oy >= h) break;
                        for (int x = 0; x < 4; x++)
                        {
                            int ox = bx * 4 + x;
                            if (ox >= w) break;
                            int k = (y * 4 + x) * 4, d = ((oy - dstY0) * w + ox) * 4;
                            dst[d] = px[k]; dst[d + 1] = px[k + 1]; dst[d + 2] = px[k + 2]; dst[d + 3] = px[k + 3];
                        }
                    }
                }
        }

        /// <summary>Whether a BC7 level at s[off..] (w x h) has a pixel with alpha under 255 inside the image (decoded block by block).</summary>
        public static bool Bc7Transparent(byte[] s, int off, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            if (s == null || w < 1 || h < 1 || off < 0 || off + (long)bw * bh * 16 > s.Length)
                throw new ConvertException($"BC7: bad level ({w}x{h}, {s?.Length} bytes at {off})");
            var px = new byte[64];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int p = off + (by * bw + bx) * 16;
                    if ((s[p] & 0x0F) != 0) continue;      // modes 0-3 (lowest set bit 0-3): no alpha, opaque
                    Bc7(s, p, px);
                    for (int i = 0; i < 16; i++)
                        if (px[i * 4 + 3] != 255 && bx * 4 + (i & 3) < w && by * 4 + (i >> 2) < h) return true;
                }
            return false;
        }

        /// <summary>Whether a BC1 level at s[off..] (w x h) has a transparent pixel: a 3-colour block (color0 <= color1) with index
        /// 3 on a pixel inside the image - what decoding and testing alpha != 255 finds, without decoding.</summary>
        public static bool Dxt1Transparent(byte[] s, int off, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            if (s == null || w < 1 || h < 1 || off < 0 || off + (long)bw * bh * 8 > s.Length)
                throw new ConvertException($"BC1: bad level ({w}x{h}, {s?.Length} bytes at {off})");
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int p = off + (by * bw + bx) * 8;
                    if ((s[p] | s[p + 1] << 8) > (s[p + 2] | s[p + 3] << 8)) continue;
                    uint bits = (uint)(s[p + 4] | s[p + 5] << 8 | s[p + 6] << 16 | s[p + 7] << 24);
                    for (int i = 0; i < 16; i++)
                        if (((bits >> (2 * i)) & 3) == 3 && bx * 4 + (i & 3) < w && by * 4 + (i >> 2) < h) return true;
                }
            return false;
        }

        /// <summary>A BC1 colour block at p -> 16 RGBA pixels (row by row). fourColour: BC2 / BC3's colour part (always 4 colours).</summary>
        static void Colour(byte[] s, int p, bool fourColour, byte[] px)
        {
            int c0 = s[p] | s[p + 1] << 8, c1 = s[p + 2] | s[p + 3] << 8;
            uint bits = (uint)(s[p + 4] | s[p + 5] << 8 | s[p + 6] << 16 | s[p + 7] << 24);
            Span<int> r = stackalloc int[4], g = stackalloc int[4], b = stackalloc int[4], al = stackalloc int[4];
            Rgb565(c0, out r[0], out g[0], out b[0]);
            Rgb565(c1, out r[1], out g[1], out b[1]);
            al[0] = al[1] = al[2] = al[3] = 255;
            if (c0 > c1 || fourColour)
            {
                r[2] = (2 * r[0] + r[1]) / 3; g[2] = (2 * g[0] + g[1]) / 3; b[2] = (2 * b[0] + b[1]) / 3;
                r[3] = (r[0] + 2 * r[1]) / 3; g[3] = (g[0] + 2 * g[1]) / 3; b[3] = (b[0] + 2 * b[1]) / 3;
            }
            else
            {
                r[2] = (r[0] + r[1]) / 2; g[2] = (g[0] + g[1]) / 2; b[2] = (b[0] + b[1]) / 2;
                r[3] = g[3] = b[3] = 0; al[3] = 0;
            }
            for (int i = 0; i < 16; i++)
            {
                int k = (int)(bits >> (2 * i)) & 3;
                px[i * 4] = (byte)r[k]; px[i * 4 + 1] = (byte)g[k]; px[i * 4 + 2] = (byte)b[k]; px[i * 4 + 3] = (byte)al[k];
            }
        }

        static void Rgb565(int c, out int r, out int g, out int b)
        {
            r = (c >> 11) & 31; g = (c >> 5) & 63; b = c & 31;
            r = (r << 3) | (r >> 2); g = (g << 2) | (g >> 4); b = (b << 3) | (b >> 2);
        }

        /// <summary>A BC4 block (also BC3's alpha, BC5's channels) at p -> 16 values (row by row).</summary>
        static void Single(byte[] s, int p, byte[] outv)
        {
            int a0 = s[p], a1 = s[p + 1];
            Span<int> v = stackalloc int[8];
            v[0] = a0; v[1] = a1;
            if (a0 > a1)
                for (int i = 1; i < 7; i++) v[i + 1] = ((7 - i) * a0 + i * a1) / 7;
            else
            {
                for (int i = 1; i < 5; i++) v[i + 1] = ((5 - i) * a0 + i * a1) / 5;
                v[6] = 0; v[7] = 255;
            }
            ulong bits = 0;
            for (int i = 0; i < 6; i++) bits |= (ulong)s[p + 2 + i] << (8 * i);
            for (int i = 0; i < 16; i++) outv[i] = (byte)v[(int)(bits >> (3 * i)) & 7];
        }

        // ------------------------------------------------------------------ BC7
        // per mode: subsets, partition bits, rotation bits, index selection bits, colour bits, alpha bits, endpoint p-bits,
        // shared p-bits, index bits, second index bits
        static readonly byte[] M_NS = { 3, 2, 3, 2, 1, 1, 1, 2 }, M_PB = { 4, 6, 6, 6, 0, 0, 0, 6 }, M_RB = { 0, 0, 0, 0, 2, 2, 0, 0 },
            M_ISB = { 0, 0, 0, 0, 1, 0, 0, 0 }, M_CB = { 4, 6, 5, 7, 5, 7, 7, 5 }, M_AB = { 0, 0, 0, 0, 6, 8, 7, 5 },
            M_EPB = { 1, 0, 0, 1, 0, 0, 1, 1 }, M_SPB = { 0, 1, 0, 0, 0, 0, 0, 0 }, M_IB = { 3, 3, 2, 2, 2, 2, 4, 2 }, M_IB2 = { 0, 0, 0, 0, 3, 2, 0, 0 };
        static readonly int[] W2 = { 0, 21, 43, 64 }, W3 = { 0, 9, 18, 27, 37, 46, 55, 64 }, W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        /// <summary>n (<= 8) bits of the 128-bit block (lo, hi) from bit pos, which moves on.</summary>
        static int Take(ulong lo, ulong hi, ref int pos, int n)
        {
            ulong v = pos >= 64 ? hi >> (pos - 64) : pos + n <= 64 ? lo >> pos : (lo >> pos) | (hi << (64 - pos));
            pos += n;
            return (int)(v & ((1UL << n) - 1));
        }

        static int Weight(int bits, int i) => bits == 2 ? W2[i] : bits == 3 ? W3[i] : W4[i];

        /// <summary>A BC7 block at p -> 16 RGBA pixels (row by row).</summary>
        static void Bc7(byte[] s, int p, byte[] px)
        {
            ulong lo = 0, hi = 0;
            for (int i = 7; i >= 0; i--) { lo = lo << 8 | s[p + i]; hi = hi << 8 | s[p + 8 + i]; }
            int mode = 0;
            while (mode < 8 && ((lo >> mode) & 1) == 0) mode++;
            if (mode == 8) { for (int i = 0; i < 64; i++) px[i] = 0; return; }
            int pos = mode + 1;
            int ns = M_NS[mode], part = Take(lo, hi, ref pos, M_PB[mode]), rot = Take(lo, hi, ref pos, M_RB[mode]), isb = Take(lo, hi, ref pos, M_ISB[mode]);
            int cb = M_CB[mode], ab = M_AB[mode];
            Span<int> ep = stackalloc int[24];                 // [subset * 2 + end] * 4 + channel
            for (int c = 0; c < 3; c++)
                for (int e = 0; e < ns * 2; e++) ep[e * 4 + c] = Take(lo, hi, ref pos, cb);
            if (ab > 0)
                for (int e = 0; e < ns * 2; e++) ep[e * 4 + 3] = Take(lo, hi, ref pos, ab);
            Span<int> pb = stackalloc int[6];
            bool hasP = M_EPB[mode] != 0 || M_SPB[mode] != 0;
            if (M_EPB[mode] != 0) for (int e = 0; e < ns * 2; e++) pb[e] = Take(lo, hi, ref pos, 1);
            if (M_SPB[mode] != 0) for (int sub = 0; sub < ns; sub++) pb[sub * 2] = pb[sub * 2 + 1] = Take(lo, hi, ref pos, 1);
            for (int e = 0; e < ns * 2; e++)
                for (int c = 0; c < 4; c++)
                {
                    int bits = c == 3 ? ab : cb;
                    if (bits == 0) { ep[e * 4 + c] = 255; continue; }
                    int v = ep[e * 4 + c];
                    if (hasP) { v = v << 1 | pb[e]; bits++; }
                    v <<= 8 - bits;
                    ep[e * 4 + c] = v | v >> bits;
                }
            // indices: the subsets' anchor pixels have one bit fewer (its top bit is 0)
            int ib = M_IB[mode], ib2 = M_IB2[mode];
            int a1 = ns == 2 ? A2[part] : ns == 3 ? A3a[part] : 0, a2 = ns == 3 ? A3b[part] : 0;
            Span<int> i1 = stackalloc int[16], i2 = stackalloc int[16], sub16 = stackalloc int[16];
            for (int i = 0; i < 16; i++)
            {
                int sb = ns == 2 ? P2[part * 16 + i] : ns == 3 ? P3[part * 16 + i] : 0;
                sub16[i] = sb;
                bool anchor = i == 0 || (sb == 1 && i == a1) || (sb == 2 && i == a2);
                i1[i] = Take(lo, hi, ref pos, anchor ? ib - 1 : ib);
            }
            if (ib2 > 0) for (int i = 0; i < 16; i++) i2[i] = Take(lo, hi, ref pos, i == 0 ? ib2 - 1 : ib2);
            for (int i = 0; i < 16; i++)
            {
                int e0 = sub16[i] * 8, e1 = e0 + 4;
                int ci, cbits, ai, abits;
                if (ib2 == 0) { ci = ai = i1[i]; cbits = abits = ib; }
                else if (isb == 0) { ci = i1[i]; cbits = ib; ai = i2[i]; abits = ib2; }
                else { ci = i2[i]; cbits = ib2; ai = i1[i]; abits = ib; }
                int wc = Weight(cbits, ci), wa = Weight(abits, ai);
                int r = ((64 - wc) * ep[e0] + wc * ep[e1] + 32) >> 6;
                int g = ((64 - wc) * ep[e0 + 1] + wc * ep[e1 + 1] + 32) >> 6;
                int b = ((64 - wc) * ep[e0 + 2] + wc * ep[e1 + 2] + 32) >> 6;
                int al = ((64 - wa) * ep[e0 + 3] + wa * ep[e1 + 3] + 32) >> 6;
                switch (rot)
                {
                    case 1: { int t = al; al = r; r = t; break; }
                    case 2: { int t = al; al = g; g = t; break; }
                    case 3: { int t = al; al = b; b = t; break; }
                }
                px[i * 4] = (byte)r; px[i * 4 + 1] = (byte)g; px[i * 4 + 2] = (byte)b; px[i * 4 + 3] = (byte)al;
            }
        }

        // the partitions (pixel -> subset, row by row) and each partition's anchor pixel of subset 1 / 2 - the specification's tables
        static readonly byte[] P2 = {
            0,0,1,1,0,0,1,1,0,0,1,1,0,0,1,1, 0,0,0,1,0,0,0,1,0,0,0,1,0,0,0,1, 0,1,1,1,0,1,1,1,0,1,1,1,0,1,1,1, 0,0,0,1,0,0,1,1,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,1,0,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,1,0,1,1,1,1,1,1,1, 0,0,0,1,0,0,1,1,0,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,1,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,0,0,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,1,0,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,0,0,0,1,0,1,1,1,
            0,0,0,1,0,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,1,1,1,1,1,1,1,1, 0,0,0,0,1,1,1,1,1,1,1,1,1,1,1,1, 0,0,0,0,0,0,0,0,0,0,0,0,1,1,1,1,
            0,0,0,0,1,0,0,0,1,1,1,0,1,1,1,1, 0,1,1,1,0,0,0,1,0,0,0,0,0,0,0,0, 0,0,0,0,0,0,0,0,1,0,0,0,1,1,1,0, 0,1,1,1,0,0,1,1,0,0,0,1,0,0,0,0,
            0,0,1,1,0,0,0,1,0,0,0,0,0,0,0,0, 0,0,0,0,1,0,0,0,1,1,0,0,1,1,1,0, 0,0,0,0,0,0,0,0,1,0,0,0,1,1,0,0, 0,1,1,1,0,0,1,1,0,0,1,1,0,0,0,1,
            0,0,1,1,0,0,0,1,0,0,0,1,0,0,0,0, 0,0,0,0,1,0,0,0,1,0,0,0,1,1,0,0, 0,1,1,0,0,1,1,0,0,1,1,0,0,1,1,0, 0,0,1,1,0,1,1,0,0,1,1,0,1,1,0,0,
            0,0,0,1,0,1,1,1,1,1,1,0,1,0,0,0, 0,0,0,0,1,1,1,1,1,1,1,1,0,0,0,0, 0,1,1,1,0,0,0,1,1,0,0,0,1,1,1,0, 0,0,1,1,1,0,0,1,1,0,0,1,1,1,0,0,
            0,1,0,1,0,1,0,1,0,1,0,1,0,1,0,1, 0,0,0,0,1,1,1,1,0,0,0,0,1,1,1,1, 0,1,0,1,1,0,1,0,0,1,0,1,1,0,1,0, 0,0,1,1,0,0,1,1,1,1,0,0,1,1,0,0,
            0,0,1,1,1,1,0,0,0,0,1,1,1,1,0,0, 0,1,0,1,0,1,0,1,1,0,1,0,1,0,1,0, 0,1,1,0,1,0,0,1,0,1,1,0,1,0,0,1, 0,1,0,1,1,0,1,0,1,0,1,0,0,1,0,1,
            0,1,1,1,0,0,1,1,1,1,0,0,1,1,1,0, 0,0,0,1,0,0,1,1,1,1,0,0,1,0,0,0, 0,0,1,1,0,0,1,0,0,1,0,0,1,1,0,0, 0,0,1,1,1,0,1,1,1,1,0,1,1,1,0,0,
            0,1,1,0,1,0,0,1,1,0,0,1,0,1,1,0, 0,0,1,1,1,1,0,0,1,1,0,0,0,0,1,1, 0,1,1,0,0,1,1,0,1,0,0,1,1,0,0,1, 0,0,0,0,0,1,1,0,0,1,1,0,0,0,0,0,
            0,1,0,0,1,1,1,0,0,1,0,0,0,0,0,0, 0,0,1,0,0,1,1,1,0,0,1,0,0,0,0,0, 0,0,0,0,0,0,1,0,0,1,1,1,0,0,1,0, 0,0,0,0,0,1,0,0,1,1,1,0,0,1,0,0,
            0,1,1,0,1,1,0,0,1,0,0,1,0,0,1,1, 0,0,1,1,0,1,1,0,1,1,0,0,1,0,0,1, 0,1,1,0,0,0,1,1,1,0,0,1,1,1,0,0, 0,0,1,1,1,0,0,1,1,1,0,0,0,1,1,0,
            0,1,1,0,1,1,0,0,1,1,0,0,1,0,0,1, 0,1,1,0,0,0,1,1,0,0,1,1,1,0,0,1, 0,1,1,1,1,1,1,0,1,0,0,0,0,0,0,1, 0,0,0,1,1,0,0,0,1,1,1,0,0,1,1,1,
            0,0,0,0,1,1,1,1,0,0,1,1,0,0,1,1, 0,0,1,1,0,0,1,1,1,1,1,1,0,0,0,0, 0,0,1,0,0,0,1,0,1,1,1,0,1,1,1,0, 0,1,0,0,0,1,0,0,0,1,1,1,0,1,1,1 };
        static readonly byte[] P3 = {
            0,0,1,1,0,0,1,1,0,2,2,1,2,2,2,2, 0,0,0,1,0,0,1,1,2,2,1,1,2,2,2,1, 0,0,0,0,2,0,0,1,2,2,1,1,2,2,1,1, 0,2,2,2,0,0,2,2,0,0,1,1,0,1,1,1,
            0,0,0,0,0,0,0,0,1,1,2,2,1,1,2,2, 0,0,1,1,0,0,1,1,0,0,2,2,0,0,2,2, 0,0,2,2,0,0,2,2,1,1,1,1,1,1,1,1, 0,0,1,1,0,0,1,1,2,2,1,1,2,2,1,1,
            0,0,0,0,0,0,0,0,1,1,1,1,2,2,2,2, 0,0,0,0,1,1,1,1,1,1,1,1,2,2,2,2, 0,0,0,0,1,1,1,1,2,2,2,2,2,2,2,2, 0,0,1,2,0,0,1,2,0,0,1,2,0,0,1,2,
            0,1,1,2,0,1,1,2,0,1,1,2,0,1,1,2, 0,1,2,2,0,1,2,2,0,1,2,2,0,1,2,2, 0,0,1,1,0,1,1,2,1,1,2,2,1,2,2,2, 0,0,1,1,2,0,0,1,2,2,0,0,2,2,2,0,
            0,0,0,1,0,0,1,1,0,1,1,2,1,1,2,2, 0,1,1,1,0,0,1,1,2,0,0,1,2,2,0,0, 0,0,0,0,1,1,2,2,1,1,2,2,1,1,2,2, 0,0,2,2,0,0,2,2,0,0,2,2,1,1,1,1,
            0,1,1,1,0,1,1,1,0,2,2,2,0,2,2,2, 0,0,0,1,0,0,0,1,2,2,2,1,2,2,2,1, 0,0,0,0,0,0,1,1,0,1,2,2,0,1,2,2, 0,0,0,0,1,1,0,0,2,2,1,0,2,2,1,0,
            0,1,2,2,0,1,2,2,0,0,1,1,0,0,0,0, 0,0,1,2,0,0,1,2,1,1,2,2,2,2,2,2, 0,1,1,0,1,2,2,1,1,2,2,1,0,1,1,0, 0,0,0,0,0,1,1,0,1,2,2,1,1,2,2,1,
            0,0,2,2,1,1,0,2,1,1,0,2,0,0,2,2, 0,1,1,0,0,1,1,0,2,0,0,2,2,2,2,2, 0,0,1,1,0,1,2,2,0,1,2,2,0,0,1,1, 0,0,0,0,2,0,0,0,2,2,1,1,2,2,2,1,
            0,0,0,0,0,0,0,2,1,1,2,2,1,2,2,2, 0,2,2,2,0,0,2,2,0,0,1,2,0,0,1,1, 0,0,1,1,0,0,1,2,0,0,2,2,0,2,2,2, 0,1,2,0,0,1,2,0,0,1,2,0,0,1,2,0,
            0,0,0,0,1,1,1,1,2,2,2,2,0,0,0,0, 0,1,2,0,1,2,0,1,2,0,1,2,0,1,2,0, 0,1,2,0,2,0,1,2,1,2,0,1,0,1,2,0, 0,0,1,1,2,2,0,0,1,1,2,2,0,0,1,1,
            0,0,1,1,1,1,2,2,2,2,0,0,0,0,1,1, 0,1,0,1,0,1,0,1,2,2,2,2,2,2,2,2, 0,0,0,0,0,0,0,0,2,1,2,1,2,1,2,1, 0,0,2,2,1,1,2,2,0,0,2,2,1,1,2,2,
            0,0,2,2,0,0,1,1,0,0,2,2,0,0,1,1, 0,2,2,0,1,2,2,1,0,2,2,0,1,2,2,1, 0,1,0,1,2,2,2,2,2,2,2,2,0,1,0,1, 0,0,0,0,2,1,2,1,2,1,2,1,2,1,2,1,
            0,1,0,1,0,1,0,1,0,1,0,1,2,2,2,2, 0,2,2,2,0,1,1,1,0,2,2,2,0,1,1,1, 0,0,0,2,1,1,1,2,0,0,0,2,1,1,1,2, 0,0,0,0,2,1,1,2,2,1,1,2,2,1,1,2,
            0,2,2,2,0,1,1,1,0,1,1,1,0,2,2,2, 0,0,0,2,1,1,1,2,1,1,1,2,0,0,0,2, 0,1,1,0,0,1,1,0,0,1,1,0,2,2,2,2, 0,0,0,0,0,0,0,0,2,1,1,2,2,1,1,2,
            0,1,1,0,0,1,1,0,2,2,2,2,2,2,2,2, 0,0,2,2,0,0,1,1,0,0,1,1,0,0,2,2, 0,0,2,2,1,1,2,2,1,1,2,2,0,0,2,2, 0,0,0,0,0,0,0,0,0,0,0,0,2,1,1,2,
            0,0,0,2,0,0,0,1,0,0,0,2,0,0,0,1, 0,2,2,2,1,2,2,2,0,2,2,2,1,2,2,2, 0,1,0,1,2,2,2,2,2,2,2,2,2,2,2,2, 0,1,1,1,2,0,1,1,2,2,0,1,2,2,2,0 };
        static readonly byte[] A2 = {
            15,15,15,15,15,15,15,15, 15,15,15,15,15,15,15,15, 15, 2, 8, 2, 2, 8, 8,15,  2, 8, 2, 2, 8, 8, 2, 2,
            15,15, 6, 8, 2, 8,15,15,  2, 8, 2, 2, 2,15,15, 6,  6, 2, 6, 8,15,15, 2, 2, 15,15,15,15,15, 2, 2,15 };
        static readonly byte[] A3a = {
             3, 3,15,15, 8, 3,15,15,  8, 8, 6, 6, 6, 5, 3, 3,  3, 3, 8,15, 3, 3, 6,10,  5, 8, 8, 6, 8, 5,15,15,
             8,15, 3, 5, 6,10, 8,15, 15, 3,15, 5,15,15,15,15,  3,15, 5, 5, 5, 8, 5,10,  5,10, 8,13,15,12, 3, 3 };
        static readonly byte[] A3b = {
            15, 8, 8, 3,15,15, 3, 8, 15,15,15,15,15,15,15, 8, 15, 8,15, 3,15, 8,15, 8,  3,15, 6,10,15,15,10, 8,
            15, 3,15,10,10, 8, 9,10,  6,15, 8,15, 3, 6, 6, 8, 15, 3,15,15,15,15,15,15, 15,15,15,15, 3,15,15, 8 };
    }
}
