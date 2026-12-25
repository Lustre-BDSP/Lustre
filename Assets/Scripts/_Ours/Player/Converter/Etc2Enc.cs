// The in-player converter: RGBA32 -> ETC2 RGB / ETC2 RGBA8 / EAC R11 / EAC RG11 blocks (2026-11-29). With Bc.cs: BC textures for
// GPUs that read ETC2 but not BC - every Android GPU (ETC2 is part of OpenGL ES 3 / Vulkan there), iPhones and most iPads -
// at the same size (DXT1 -> ETC2 RGB 4 bpp, DXT5 -> ETC2 RGBA8 8 bpp, BC4 -> EAC R11, BC5 -> EAC RG11) instead of the CPU
// decompression Unity does at every load (the Pixel 9's start-up: ~16 s of 24).
//
// Our own encoder, written from the Khronos Data Format specification (the ETC2 / EAC block layouts Etc.cs decodes). Built for
// speed - the game has ~5 gigapixels of BC - in the manner of the fast ETC1 encoders: colour blocks in ETC1's individual /
// differential modes (valid ETC2 blocks: no overflow into T / H / planar), the split (left/right or top/bottom) chosen by the
// smaller colour spread, each half's base colour its average, every pixel's modifier from its mean offset from that base (a
// modifier moves R, G and B alike) and the error from per-pixel sums, all 8 tables tried. EAC blocks: per table, the multiplier
// that spans the block's range and the base that centres it, every pixel's nearest value. One-colour blocks: the colour's own
// 5-bit base with the nearest modifier (close, not always exact). Partial edge blocks repeat the edge pixels.
//
// IL2CPP: no array bounds / null checks in this class (2026-11-29, the phone conversion's hottest code). Every array index inside
// is a fixed loop bound or a table index clamped to its table (t 0-7 / 0-15, distance 0-7); EncodeBlockRow - the one way in -
// checks the caller's buffers and sizes before touching them. Keep it that way when changing anything here.
using System;
using Unity.IL2CPP.CompilerServices;

namespace PcConvert
{
    [Il2CppSetOption(Option.ArrayBoundsChecks, false)]
    [Il2CppSetOption(Option.NullChecks, false)]
    public static unsafe class Etc2Enc
    {
        public const int EAC_R = 41, EAC_RG = 43;

        // (2026-11-29, IL2CPP on the phone) Etc's tables as flat arrays of this class - a 2-D array of another class went through
        // IL2CPP's checked 2-D access on every read - and the small per-block arrays as stack pointers, not Spans: a Span's
        // indexer keeps its bounds check whatever Il2CppSetOption says. The same results, byte for byte.
        static readonly int[] Mod = Flat(Etc.Modifiers), AlphaTab = Flat(Etc.Alpha);
        static int[] Flat(int[,] t)
        {
            var f = new int[t.GetLength(0) * t.GetLength(1)];
            for (int i = 0; i < t.GetLength(0); i++) for (int j = 0; j < t.GetLength(1); j++) f[i * t.GetLength(1) + j] = t[i, j];
            return f;
        }
#if ETC2_PROFILE
        // the desktop test program's stage counters (blocks / ticks): one colour, ETC1 search, planar tried, T/H tried, EAC
        public static long NOne, NEtc1, NPlanar, NTh, NEac, TEtc1, TPlanar, TTh, TEac;
#endif

        /// <summary>One image level of RGBA32 (Unity's data order, w x h) -> the blocks of `fmt` (Etc.ETC2_RGB, Etc.ETC2_RGBA8,
        /// EAC_R from the red channel, EAC_RG from red and green).</summary>
        public static byte[] Encode(byte[] rgba, int w, int h, int fmt)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4, bb = BlockBytes(fmt);
            var outp = new byte[bw * bh * bb];
            var px = new int[16 * 4];
            var ch = new int[16];
            for (int by = 0; by < bh; by++)
                EncodeBlockRow(rgba, w, h, by * 4, fmt, px, ch, outp, by * bw * bb);
            return outp;
        }

        public static int BlockBytes(int fmt) => fmt == Etc.ETC2_RGB || fmt == EAC_R ? 8 : 16;
        public static int EncodedBytes(int w, int h, int fmt) => ((w + 3) / 4) * ((h + 3) / 4) * BlockBytes(fmt);

        /// <summary>Rows y0 .. y0 + 3 of `rgba` (w x h RGBA32; rows past h repeat the last one) -> one row of blocks at outp[o..].
        /// px (64) / ch (16) are the caller's scratch. The transcoder calls it on a 4-row strip (h = the strip's rows, y0 = 0), so
        /// no level is ever held whole as RGBA (2026-11-29: the Pixel 9's conversion ran 5634 collections on those arrays).</summary>
        public static void EncodeBlockRow(byte[] rgba, int w, int h, int y0, int fmt, int[] px, int[] ch, byte[] outp, int o)
        {
            int bw = (w + 3) / 4, bb = BlockBytes(fmt);
            // (no bounds checks below: the rows read are y0 .. min(y0 + 3, h - 1), the blocks written o .. o + bw * bb)
            if (rgba == null || outp == null || px == null || ch == null || px.Length < 64 || ch.Length < 16 || w < 1 || h < 1 || y0 < 0
                || (long)Math.Min(h, (long)y0 + 4) * w * 4 > rgba.Length || o < 0 || o + (long)bw * bb > outp.Length)
                throw new ConvertException($"ETC2 / EAC encoder: bad block row ({w}x{h} row {y0}, {rgba?.Length} bytes in, {outp?.Length} out at {o})");
            for (int bx = 0; bx < bw; bx++, o += bb)
                {
                    // the block's pixels, column by column (k = x * 4 + y: ETC's pixel order)
                    for (int x = 0; x < 4; x++)
                        for (int y = 0; y < 4; y++)
                        {
                            int sx = Math.Min(bx * 4 + x, w - 1), sy = Math.Min(y0 + y, h - 1);
                            int s = (sy * w + sx) * 4, k = (x * 4 + y) * 4;
                            px[k] = rgba[s]; px[k + 1] = rgba[s + 1]; px[k + 2] = rgba[s + 2]; px[k + 3] = rgba[s + 3];
                        }
                    switch (fmt)
                    {
                        case Etc.ETC2_RGB:
                            PutBE(outp, o, Colour(px));
                            break;
                        case Etc.ETC2_RGBA8:
                            for (int k = 0; k < 16; k++) ch[k] = px[k * 4 + 3];
                            PutBE(outp, o, Eac(ch, false));
                            HideInvisible(px);
                            PutBE(outp, o + 8, Colour(px));
                            break;
                        case EAC_R:
                            for (int k = 0; k < 16; k++) ch[k] = px[k * 4];
                            PutBE(outp, o, Eac(ch, true));
                            break;
                        case EAC_RG:
                            for (int k = 0; k < 16; k++) ch[k] = px[k * 4];
                            PutBE(outp, o, Eac(ch, true));
                            for (int k = 0; k < 16; k++) ch[k] = px[k * 4 + 1];
                            PutBE(outp, o + 8, Eac(ch, true));
                            break;
                        default:
                            throw new ConvertException($"ETC2 / EAC encoder: format {fmt} is not handled");
                    }
                }
        }

        /// <summary>Fully transparent pixels get the alpha-weighted mean colour of the block's visible ones: what is under alpha 0
        /// is never seen, but would pull the base colours and count as error (a DXT5 icon's thin red outline turned dark red
        /// over its black transparent surroundings). A block with nothing visible becomes one colour (exact, fast).</summary>
        static void HideInvisible(int[] px)
        {
            long sr = 0, sg = 0, sb = 0, sw = 0;
            bool any0 = false;
            for (int k = 0; k < 16; k++)
            {
                int a = px[k * 4 + 3];
                if (a == 0) { any0 = true; continue; }
                sr += px[k * 4] * a; sg += px[k * 4 + 1] * a; sb += px[k * 4 + 2] * a; sw += a;
            }
            if (!any0) return;
            int r = sw > 0 ? (int)(sr / sw) : 0, g = sw > 0 ? (int)(sg / sw) : 0, b = sw > 0 ? (int)(sb / sw) : 0;
            for (int k = 0; k < 16; k++)
                if (px[k * 4 + 3] == 0) { px[k * 4] = r; px[k * 4 + 1] = g; px[k * 4 + 2] = b; }
        }

        static void PutBE(byte[] b, int o, ulong v)
        {
            for (int i = 7; i >= 0; i--) { b[o + i] = (byte)v; v >>= 8; }
        }

        // ------------------------------------------------------------------ colour (ETC1 modes)
        static ulong Colour(int[] px)
        {
#if ETC2_PROFILE
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            // one colour: differential mode, both halves the same, the table / modifier that lands closest
            bool one = true;
            for (int k = 1; k < 16 && one; k++)
                one = px[k * 4] == px[0] && px[k * 4 + 1] == px[1] && px[k * 4 + 2] == px[2];
            if (one)
            {
                // direct: the 5-bit colour (both halves, difference 0) and the one table / modifier that lands nearest - every
                // pixel the same index (a third of a game texture's blocks are one colour)
                ulong v = OneColour(px[0], px[1], px[2]);
#if ETC2_PROFILE
                TEtc1 += System.Diagnostics.Stopwatch.GetTimestamp() - t0; NOne++;
#endif
                return v;
            }
            // the split: the one whose halves vary least
            bool flip = Spread(px, true) < Spread(px, false);
            int* sum0 = stackalloc int[3], sum1 = stackalloc int[3];
            for (int k = 0; k < 16; k++)
            {
                bool second = Second(k, flip);
                var s = second ? sum1 : sum0;
                s[0] += px[k * 4]; s[1] += px[k * 4 + 1]; s[2] += px[k * 4 + 2];
            }
            // differential: 5-bit bases, the second within -4..3 of the first; individual: 4-bit bases
            int* q0 = stackalloc int[3], q1 = stackalloc int[3], d = stackalloc int[3], i0 = stackalloc int[3], i1 = stackalloc int[3];
            bool fits = true;
            for (int c = 0; c < 3; c++)
            {
                q0[c] = Quant(sum0[c], 8, 31);
                q1[c] = Quant(sum1[c], 8, 31);
                d[c] = q1[c] - q0[c];
                if (d[c] < -4 || d[c] > 3) { fits = false; d[c] = Math.Max(-4, Math.Min(3, d[c])); }
                i0[c] = Quant(sum0[c], 8, 15);
                i1[c] = Quant(sum1[c], 8, 15);
            }
            int* b0 = stackalloc int[3], b1 = stackalloc int[3];
            for (int c = 0; c < 3; c++) { b0[c] = Ext5(q0[c]); b1[c] = Ext5(q0[c] + d[c]); }
            long eDiff = Half(px, flip, false, b0, out int tD0, out uint mD0) + Half(px, flip, true, b1, out int tD1, out uint mD1);
            // the differential result first (exact for one colour); the individual mode when the halves differ too much for it
            // or it was not exact
            ulong best = Pack(true, flip, q0, d, tD0, tD1, mD0 | mD1);
            long bestErr = eDiff;
            if (!one && !fits)
            {
                for (int c = 0; c < 3; c++) { b0[c] = Ext4(i0[c]); b1[c] = Ext4(i1[c]); }
                long eInd = Half(px, flip, false, b0, out int tI0, out uint mI0) + Half(px, flip, true, b1, out int tI1, out uint mI1);
                if (eInd < bestErr)
                {
                    best = Pack(false, flip, i0, i1, tI0, tI1, mI0 | mI1);
                    bestErr = eInd;
                }
            }
            // ETC2's planar mode: a smooth gradient over the block (skies, UI backdrops - ETC1's flat halves band there). Only for
            // gentle blocks (every channel within 64 levels) that ETC1 did not already get nearly right (over ~2 levels per pixel):
            // at hard edges a plane never wins, and the fit is the encoder's most expensive step
#if ETC2_PROFILE
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); TEtc1 += t1 - t0; if (one) NOne++; else NEtc1++;
#endif
            if (!one && bestErr > 16 * 7 * 4 && Range(px) <= 64)
            {
#if ETC2_PROFILE
                NPlanar++; long tp = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                ulong pl = Planar(px, out long ePl);
#if ETC2_PROFILE
                TPlanar += System.Diagnostics.Stopwatch.GetTimestamp() - tp;
#endif
                if (ePl < bestErr) { best = pl; bestErr = ePl; }
            }
            // ETC2's T and H modes: blocks of two distinct colours (outlines, icons, text edges - ETC1's halves and a plane can't
            // hold a red line beside a white glow). Only where the rest left a mean error over ~6 levels per pixel: they cost most
            if (!one && bestErr > 16 * 7 * 36)
            {
#if ETC2_PROFILE
                NTh++; long tt = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                ulong th = TwoColour(px, out long eTh);
#if ETC2_PROFILE
                TTh += System.Diagnostics.Stopwatch.GetTimestamp() - tt;
#endif
                if (eTh < bestErr) best = th;
            }
            return best;
        }

        // ------------------------------------------------------------------ ETC2 T / H modes
        // Two colours from the block (its two most different pixels as seeds, each pixel to the nearer, means, twice), RGB444.
        // H: paints c1 + d, c1 - d, c2 + d, c2 - d; the distance's lowest bit is not stored but is 1 when c1 >= c2 (packed RGB),
        // so the colours are swapped (with the pixel indices) to match. T: c1 alone, c2 + d, c2, c2 - d - each cluster as the
        // lone one. The free bits make red overflow (T) or red fit and green overflow (H), which is how a decoder tells them.
        static ulong TwoColour(int[] px, out long err)
        {
            // seeds: the two pixels farthest apart
            int sa = 0, sb = 1; long far = -1;
            for (int i = 0; i < 16; i++)
                for (int j = i + 1; j < 16; j++)
                {
                    long dd = Dist(px, i, j);
                    if (dd > far) { far = dd; sa = i; sb = j; }
                }
            int* ca = stackalloc int[3], cb = stackalloc int[3];
            for (int c = 0; c < 3; c++) { ca[c] = px[sa * 4 + c]; cb[c] = px[sb * 4 + c]; }
            for (int it = 0; it < 2; it++)
            {
                int* na = stackalloc int[4], nb = stackalloc int[4];
                for (int k = 0; k < 16; k++)
                {
                    long da = 0, db = 0;
                    for (int c = 0; c < 3; c++) { int x = px[k * 4 + c] - ca[c], y = px[k * 4 + c] - cb[c]; da += x * x; db += y * y; }
                    var n = da <= db ? na : nb;
                    n[0] += px[k * 4]; n[1] += px[k * 4 + 1]; n[2] += px[k * 4 + 2]; n[3]++;
                }
                for (int c = 0; c < 3; c++)
                {
                    if (na[3] > 0) ca[c] = na[c] / na[3];
                    if (nb[3] > 0) cb[c] = nb[c] / nb[3];
                }
            }
            // each cluster's mean distance from its centre (as the paints move all channels alike: the weighted mean offset)
            long spA = 0, spB = 0; int nA = 0, nB = 0;
            for (int k = 0; k < 16; k++)
            {
                long da = 0, db = 0;
                for (int c = 0; c < 3; c++) { int x = px[k * 4 + c] - ca[c], y = px[k * 4 + c] - cb[c]; da += x * x; db += y * y; }
                if (da <= db) { spA += Math.Abs(2 * (px[k * 4] - ca[0]) + 4 * (px[k * 4 + 1] - ca[1]) + (px[k * 4 + 2] - ca[2])); nA++; }
                else { spB += Math.Abs(2 * (px[k * 4] - cb[0]) + 4 * (px[k * 4 + 1] - cb[1]) + (px[k * 4 + 2] - cb[2])); nB++; }
            }
            int dA = NearestDistance(nA > 0 ? spA / (7.0 * nA) : 0), dB = NearestDistance(nB > 0 ? spB / (7.0 * nB) : 0);
            int dH = NearestDistance(nA + nB > 0 ? (spA + spB) / (7.0 * (nA + nB)) : 0);
            int* qa = stackalloc int[3], qb = stackalloc int[3];
            for (int c = 0; c < 3; c++) { qa[c] = Math.Max(0, Math.Min(15, (ca[c] * 15 + 127) / 255)); qb[c] = Math.Max(0, Math.Min(15, (cb[c] * 15 + 127) / 255)); }
            err = long.MaxValue;
            ulong best = 0;
            int* pr = stackalloc int[4], pg = stackalloc int[4], pbb = stackalloc int[4];
            // H mode: the distance nearest both clusters' spread, and its neighbours
            for (int di = Math.Max(0, dH - 1); di <= Math.Min(7, dH + 1); di++)
            {
                // the lowest distance bit is the colour order: c1 >= c2 for an odd distance index, c1 < c2 for an even one
                bool aFirst = (Pack444(qa) >= Pack444(qb)) == ((di & 1) == 1);
                var c1 = aFirst ? qa : qb; var c2 = aFirst ? qb : qa;
                if (Pack444(c1) == Pack444(c2) && (di & 1) == 0) continue;      // equal colours: only odd distances encodable
                int d = Distances(di);
                for (int c = 0; c < 3; c++)
                {
                    int v1 = Ext4(c1[c]), v2 = Ext4(c2[c]);
                    Set(c, pr, pg, pbb, 0, Clamp(v1 + d)); Set(c, pr, pg, pbb, 1, Clamp(v1 - d));
                    Set(c, pr, pg, pbb, 2, Clamp(v2 + d)); Set(c, pr, pg, pbb, 3, Clamp(v2 - d));
                }
                long e = PaintErr(px, pr, pg, pbb, out uint idx);
                if (e < err)
                {
                    err = e;
                    ulong v = 1UL << 33;
                    v |= (ulong)c1[0] << 59;
                    v |= (ulong)(c1[1] >> 1) << 56 | (ulong)(c1[1] & 1) << 52;
                    v |= (ulong)(c1[2] >> 3) << 51 | (ulong)(c1[2] & 7) << 47;
                    v |= (ulong)c2[0] << 43 | (ulong)c2[1] << 39 | (ulong)c2[2] << 35;
                    v |= (ulong)((di >> 2) & 1) << 34 | (ulong)((di >> 1) & 1) << 32;
                    // red: r = bit 63 + R1, dr = G1[3:1] - no overflow
                    if (c1[0] + Signed3(c1[1] >> 1) < 0) v |= 1UL << 63;
                    // green: g = bits 55..53 + G1[0] B1[3], dg = bit 50 + B1[2:1] - overflow
                    if ((((c1[1] & 1) << 1) | (c1[2] >> 3)) + ((c1[2] >> 1) & 3) > 3) v |= 7UL << 53;
                    else v |= 1UL << 50;
                    best = v | idx;
                }
            }
            // T mode: either cluster as the lone colour
            for (int pick = 0; pick < 2; pick++)
            {
                var c1 = pick == 0 ? qa : qb; var c2 = pick == 0 ? qb : qa;
                int dT = pick == 0 ? dB : dA;                       // the spread of the cluster that gets the +-d paints
                for (int di = Math.Max(0, dT - 1); di <= Math.Min(7, dT + 1); di++)
                {
                    int d = Distances(di);
                    for (int c = 0; c < 3; c++)
                    {
                        int v1 = Ext4(c1[c]), v2 = Ext4(c2[c]);
                        Set(c, pr, pg, pbb, 0, v1); Set(c, pr, pg, pbb, 1, Clamp(v2 + d));
                        Set(c, pr, pg, pbb, 2, v2); Set(c, pr, pg, pbb, 3, Clamp(v2 - d));
                    }
                    long e = PaintErr(px, pr, pg, pbb, out uint idx);
                    if (e < err)
                    {
                        err = e;
                        ulong v = 1UL << 33;
                        v |= (ulong)(c1[0] >> 2) << 59 | (ulong)(c1[0] & 3) << 56;
                        v |= (ulong)c1[1] << 52 | (ulong)c1[2] << 48;
                        v |= (ulong)c2[0] << 44 | (ulong)c2[1] << 40 | (ulong)c2[2] << 36;
                        v |= (ulong)(di >> 1) << 34 | (ulong)(di & 1) << 32;
                        // red: r = bits 63..61 + R1[3:2], dr = bit 58 + R1[1:0] - overflow
                        if ((c1[0] >> 2) + (c1[0] & 3) > 3) v |= 7UL << 61;
                        else v |= 1UL << 58;
                        best = v | idx;
                    }
                }
            }
            return best;
        }

        static long Dist(int[] px, int i, int j)
        {
            long s = 0;
            for (int c = 0; c < 3; c++) { int d = px[i * 4 + c] - px[j * 4 + c]; s += d * d; }
            return s;
        }

        /// <summary>The distance index whose distance is nearest `spread`.</summary>
        static int NearestDistance(double spread)
        {
            int bi = 0;
            for (int i = 1; i < 8; i++) if (Math.Abs(Distances(i) - spread) < Math.Abs(Distances(bi) - spread)) bi = i;
            return bi;
        }

        static int Pack444(int* q) => (q[0] << 8) | (q[1] << 4) | q[2];
        static int Distances(int i) => i switch { 0 => 3, 1 => 6, 2 => 11, 3 => 16, 4 => 23, 5 => 32, 6 => 41, _ => 64 };

        static void Set(int c, int* pr, int* pg, int* pb, int i, int v)
        {
            if (c == 0) pr[i] = v; else if (c == 1) pg[i] = v; else pb[i] = v;
        }

        /// <summary>Each pixel's nearest of the 4 paint colours: the error and the index bits (high bit of pixel k at k + 16).</summary>
        static long PaintErr(int[] px, int* pr, int* pg, int* pb, out uint idx)
        {
            long err = 0; idx = 0;
            for (int k = 0; k < 16; k++)
            {
                int bi = 0; long be = long.MaxValue;
                for (int i = 0; i < 4; i++)
                {
                    int dr = px[k * 4] - pr[i], dg = px[k * 4 + 1] - pg[i], db = px[k * 4 + 2] - pb[i];
                    long e = dr * dr * 2 + dg * dg * 4 + db * db;
                    if (e < be) { be = e; bi = i; }
                }
                err += be;
                if ((bi & 1) != 0) idx |= 1u << k;
                if ((bi & 2) != 0) idx |= 1u << (k + 16);
            }
            return err;
        }

        static ulong OneColour(int r, int g, int b)
        {
            int* q = stackalloc int[3], d = stackalloc int[3], bc = stackalloc int[3];
            q[0] = Quant(r * 8, 8, 31); q[1] = Quant(g * 8, 8, 31); q[2] = Quant(b * 8, 8, 31);
            for (int c = 0; c < 3; c++) bc[c] = Ext5(q[c]);
            int bt = 0, bi = 0; long be = long.MaxValue;
            for (int t = 0; t < 8; t++)
                for (int i = 0; i < 4; i++)
                {
                    int m = i == 0 ? Mod[t * 2 + 0] : i == 1 ? Mod[t * 2 + 1] : i == 2 ? -Mod[t * 2 + 0] : -Mod[t * 2 + 1];
                    long e = Err(r, g, b, bc, m);
                    if (e < be) { be = e; bt = t; bi = i; }
                }
            uint idx = 0;
            if ((bi & 1) != 0) idx |= 0xFFFFu;
            if ((bi & 2) != 0) idx |= 0xFFFFu << 16;
            return Pack(true, false, q, d, bt, bt, idx);
        }

        /// <summary>The largest per-channel range (max - min) of the block's RGB.</summary>
        static int Range(int[] px)
        {
            int r = 0;
            for (int c = 0; c < 3; c++)
            {
                int mn = 255, mx = 0;
                for (int k = 0; k < 16; k++) { int v = px[k * 4 + c]; if (v < mn) mn = v; if (v > mx) mx = v; }
                if (mx - mn > r) r = mx - mn;
            }
            return r;
        }

        // ------------------------------------------------------------------ ETC2 planar mode
        // The decoder: c(x, y) = (x * (H - O) + y * (V - O) + 4 * O + 2) >> 2 per channel, O / H / V 6-7-6 bits. Least squares for
        // O, H, V with the basis (1 - x/4 - y/4, x/4, y/4) over the 16 pixels - its 3x3 normal matrix is the same for every block.
        static readonly double[,] PlanarInv = PlanarInverse();

        static double[,] PlanarInverse()
        {
            var m = new double[3, 3];
            for (int k = 0; k < 16; k++)
            {
                double x = k / 4, y = k % 4;
                double[] f = { 1 - x / 4 - y / 4, x / 4, y / 4 };
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i, j] += f[i] * f[j];
            }
            double det = m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
            var inv = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    int i1 = (j + 1) % 3, i2 = (j + 2) % 3, j1 = (i + 1) % 3, j2 = (i + 2) % 3;
                    inv[i, j] = (m[i1, j1] * m[i2, j2] - m[i1, j2] * m[i2, j1]) / det;
                }
            return inv;
        }

        static ulong Planar(int[] px, out long err)
        {
            int* o = stackalloc int[3], hh = stackalloc int[3], vv = stackalloc int[3];
            for (int c = 0; c < 3; c++)
            {
                double r0 = 0, r1 = 0, r2 = 0;
                for (int k = 0; k < 16; k++)
                {
                    double x = k / 4, y = k % 4, val = px[k * 4 + c];
                    r0 += (1 - x / 4 - y / 4) * val; r1 += x / 4 * val; r2 += y / 4 * val;
                }
                double fo = PlanarInv[0, 0] * r0 + PlanarInv[0, 1] * r1 + PlanarInv[0, 2] * r2;
                double fh = PlanarInv[1, 0] * r0 + PlanarInv[1, 1] * r1 + PlanarInv[1, 2] * r2;
                double fv = PlanarInv[2, 0] * r0 + PlanarInv[2, 1] * r1 + PlanarInv[2, 2] * r2;
                int max = c == 1 ? 127 : 63;
                o[c] = Q(fo, max); hh[c] = Q(fh, max); vv[c] = Q(fv, max);
            }
            // the error of what the decoder makes of it
            err = 0;
            int ro = Ext6(o[0]), go = Ext7(o[1]), bo = Ext6(o[2]), rh = Ext6(hh[0]), gh = Ext7(hh[1]), bh = Ext6(hh[2]);
            int rv = Ext6(vv[0]), gv = Ext7(vv[1]), bv = Ext6(vv[2]);
            for (int k = 0; k < 16; k++)
            {
                int x = k / 4, y = k % 4;
                int dr = px[k * 4] - Clamp((x * (rh - ro) + y * (rv - ro) + 4 * ro + 2) >> 2);
                int dg = px[k * 4 + 1] - Clamp((x * (gh - go) + y * (gv - go) + 4 * go + 2) >> 2);
                int db = px[k * 4 + 2] - Clamp((x * (bh - bo) + y * (bv - bo) + 4 * bo + 2) >> 2);
                err += dr * dr * 2 + dg * dg * 4 + db * db;
            }
            // the bits (the decoder's layout), with the free bits set so red and green do not overflow their differential
            // and blue does - that is how a decoder tells planar mode
            ulong v = 1UL << 33;
            int RO = o[0], GO = o[1], BO = o[2], RH = hh[0];
            v |= (ulong)RO << 57;
            v |= (ulong)(GO >> 6) << 56 | (ulong)(GO & 63) << 49;
            v |= (ulong)(BO >> 5) << 48 | (ulong)((BO >> 3) & 3) << 43 | (ulong)(BO & 7) << 39;
            v |= (ulong)(RH >> 1) << 34 | (ulong)(RH & 1) << 32;
            v |= (ulong)hh[1] << 25 | (ulong)hh[2] << 19 | (ulong)vv[0] << 13 | (ulong)vv[1] << 6 | (ulong)vv[2];
            // red: r = bit 63 + RO[5:2], dr = RO[1:0] GO[6] - no overflow
            if ((RO >> 2) + Signed3(((RO & 3) << 1) | (GO >> 6)) < 0) v |= 1UL << 63;
            // green: g = bit 55 + GO[5:2], dg = GO[1:0] BO[5] - no overflow
            if (((GO >> 2) & 15) + Signed3(((GO & 3) << 1) | (BO >> 5)) < 0) v |= 1UL << 55;
            // blue: b = bits 47..45 + BO[4:3], db = bit 42 + BO[2:1] - overflow: 111/0 when BO[4:3] + BO[2:1] > 3, else 000/1
            if (((BO >> 3) & 3) + ((BO >> 1) & 3) > 3) v |= 7UL << 45;
            else v |= 1UL << 42;
            return v;
        }

        static int Q(double v, int max) => Math.Max(0, Math.Min(max, (int)Math.Round(v * max / 255.0)));
        static int Ext6(int v) => (v << 2) | (v >> 4);
        static int Ext7(int v) => (v << 1) | (v >> 6);
        static int Signed3(int v) => v >= 4 ? v - 8 : v;

        static bool Second(int k, bool flip) => flip ? (k % 4) >= 2 : (k / 4) >= 2;

        // the 8 pixels of each half: [flip, second] - no left/right (flip 0) or top/bottom (flip 1) test per pixel in the loops
        static readonly int[][] HalfPixels = MakeHalves();
        static int[][] MakeHalves()
        {
            var h = new int[4][];
            for (int f = 0; f < 2; f++)
                for (int s = 0; s < 2; s++)
                {
                    var l = new System.Collections.Generic.List<int>();
                    for (int k = 0; k < 16; k++) if (Second(k, f == 1) == (s == 1)) l.Add(k);
                    h[f * 2 + s] = l.ToArray();
                }
            return h;
        }

        /// <summary>The summed squared deviation from each half's mean for one split.</summary>
        static long Spread(int[] px, bool flip)
        {
            long e = 0;
            for (int half = 0; half < 2; half++)
            {
                long sr = 0, sg = 0, sb = 0, qq = 0;
                foreach (int k in HalfPixels[(flip ? 2 : 0) + half])
                {
                    int r = px[k * 4], g = px[k * 4 + 1], b = px[k * 4 + 2];
                    sr += r; sg += g; sb += b; qq += r * r + g * g + b * b;
                }
                e += qq - (sr * sr + sg * sg + sb * sb) / 8;
            }
            return e;
        }

        /// <summary>The mean of 8 values (their sum) as a `max`-level value (4 or 5 bits).</summary>
        static int Quant(int sum, int n, int max) => Math.Max(0, Math.Min(max, (sum * max * 2 + n * 255) / (n * 255 * 2)));

        static int Ext4(int v) => (v << 4) | v;
        static int Ext5(int v) => (v << 3) | (v >> 2);
        static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        /// <summary>One half against base colour `b`: the best table, its error and the index bits (both 16-bit halves of the
        /// 32-bit index word, ETC's layout: the high bit of pixel k at k + 16, the low bit at k).</summary>
        static long Half(int[] px, bool flip, bool second, int* b, out int table, out uint bits)
        {
            table = 0; bits = 0;
            long best = long.MaxValue;
            // the table whose modifiers fit the half's mean distance from the base best, and its neighbours (not all 8)
            int sumAbs = 0;
            var pix = HalfPixels[(flip ? 2 : 0) + (second ? 1 : 0)];
            foreach (int k in pix)
            {
                int off = 2 * (px[k * 4] - b[0]) + 4 * (px[k * 4 + 1] - b[1]) + (px[k * 4 + 2] - b[2]);
                sumAbs += off < 0 ? -off : off;
            }
            double meanAbs = sumAbs / (8.0 * 7.0);
            int t0 = 0;
            for (int t = 1; t < 8; t++)
                if (Math.Abs((Mod[t * 2 + 0] + Mod[t * 2 + 1]) / 2.0 - meanAbs) < Math.Abs((Mod[t0 * 2 + 0] + Mod[t0 * 2 + 1]) / 2.0 - meanAbs)) t0 = t;
            for (int t = Math.Max(0, t0 - 1); t <= Math.Min(7, t0 + 1); t++)
            {
                int small = Mod[t * 2 + 0], large = Mod[t * 2 + 1];
                long err = 0;
                uint tb = 0;
                foreach (int k in pix)
                {
                    int r = px[k * 4], g = px[k * 4 + 1], bl = px[k * 4 + 2];
                    // the modifier nearest the pixel's offset from the base (weighted as the error is), then its exact error
                    int off = (2 * (r - b[0]) + 4 * (g - b[1]) + (bl - b[2])) * 2;      // 14 x the weighted mean offset
                    int mid = 7 * (small + large);                                          // 14 x the midpoint between the two
                    int idx = off >= 0 ? (off > mid ? 1 : 0) : (-off > mid ? 3 : 2);
                    err += Err(r, g, bl, b, idx == 0 ? small : idx == 1 ? large : idx == 2 ? -small : -large);
                    // idx 0: +small (msb 0, lsb 0), 1: +large (0, 1), 2: -small (1, 0), 3: -large (1, 1)
                    if ((idx & 1) != 0) tb |= 1u << k;
                    if ((idx & 2) != 0) tb |= 1u << (k + 16);
                    if (err >= best) break;
                }
                if (err < best) { best = err; table = t; bits = tb; }
            }
            return best;
        }

        static long Err(int r, int g, int b, int* bc, int m)
        {
            int dr = r - Clamp(bc[0] + m), dg = g - Clamp(bc[1] + m), db = b - Clamp(bc[2] + m);
            return dr * dr * 2 + dg * dg * 4 + db * db;      // (green weighs most, as the eye sees it)
        }

        /// <summary>The 64-bit colour block. diff: a = 5-bit base, bOrD = signed differences; else a / bOrD = the 4-bit bases.</summary>
        static ulong Pack(bool diff, bool flip, int* a, int* bOrD, int t0, int t1, uint idx)
        {
            ulong v = 0;
            if (diff)
            {
                v |= (ulong)a[0] << 59 | (ulong)(bOrD[0] & 7) << 56;
                v |= (ulong)a[1] << 51 | (ulong)(bOrD[1] & 7) << 48;
                v |= (ulong)a[2] << 43 | (ulong)(bOrD[2] & 7) << 40;
            }
            else
            {
                v |= (ulong)a[0] << 60 | (ulong)bOrD[0] << 56;
                v |= (ulong)a[1] << 52 | (ulong)bOrD[1] << 48;
                v |= (ulong)a[2] << 44 | (ulong)bOrD[2] << 40;
            }
            v |= (ulong)t0 << 37 | (ulong)t1 << 34;
            if (diff) v |= 1UL << 33;
            if (flip) v |= 1UL << 32;
            return v | idx;
        }

        // ------------------------------------------------------------------ EAC (alpha of ETC2 RGBA8, R11 / RG11)
        /// <summary>16 values (0..255, ETC pixel order) -> an EAC block. r11: the 11-bit R / RG layout (value = base * 8 + 4 +
        /// modifier * multiplier * 8), written from the same 8-bit choice; else ETC2's 8-bit alpha (base + modifier * multiplier).</summary>
        static ulong Eac(int[] v, bool r11)
        {
#if ETC2_PROFILE
            NEac++; long te = System.Diagnostics.Stopwatch.GetTimestamp();
            try {
#endif
            int mn = 255, mx = 0;
            for (int k = 0; k < 16; k++) { if (v[k] < mn) mn = v[k]; if (v[k] > mx) mx = v[k]; }
            if (mn == mx)
            {
                // table 13 holds a 0 (index 4): every pixel exactly the base
                ulong one = (ulong)mn << 56 | 1UL << 52 | 13UL << 48;
                for (int k = 0; k < 16; k++) one |= 4UL << (45 - 3 * k);
                return one;
            }
            ulong best = 0;
            long bestErr = long.MaxValue;
            for (int t = 0; t < 16; t++)
            {
                int lo = AlphaTab[t * 8 + 3], hi = AlphaTab[t * 8 + 7];
                int mul = Math.Max(1, Math.Min(15, (int)Math.Ceiling((mx - mn) / (double)(hi - lo))));
                for (int m = mul; m <= mul; m++)
                {
                    int bas = Math.Max(0, Math.Min(255, (int)Math.Round((mn + mx) / 2.0 - (lo + hi) / 2.0 * m)));
                    // the 8 values this base / table / multiplier gives: indices 0-3 below the base (going down), 4-7 above
                    int* val = stackalloc int[8];
                    for (int i = 0; i < 8; i++) val[i] = Clamp(bas + AlphaTab[t * 8 + i] * m);
                    long err = 0;
                    ulong idx = 0;
                    for (int k = 0; k < 16 && err < bestErr; k++)
                    {
                        // only the side of the base the pixel is on (4 values, not 8)
                        int x = v[k], first = x < bas ? 0 : 4;
                        int bi = first; long be = long.MaxValue;
                        for (int i = first; i < first + 4; i++)
                        {
                            int dv = x - val[i];
                            long e = dv * dv;
                            if (e < be) { be = e; bi = i; }
                        }
                        // (the other side's nearest value can still win next to the base - check it)
                        int o = first == 0 ? 4 : 0, dvo = x - val[o];
                        if ((long)dvo * dvo < be) { be = (long)dvo * dvo; bi = o; }
                        err += be;
                        idx |= (ulong)bi << (45 - 3 * k);
                    }
                    if (err < bestErr) { bestErr = err; best = (ulong)bas << 56 | (ulong)m << 52 | (ulong)t << 48 | idx; }
                }
            }
            return best;
#if ETC2_PROFILE
            } finally { TEac += System.Diagnostics.Stopwatch.GetTimestamp() - te; }
#endif
        }
    }
}
