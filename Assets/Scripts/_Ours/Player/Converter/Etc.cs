// The in-player converter: ETC1 / ETC2 texture blocks -> RGBA32 (mods only: the game itself uses none).
//
// Our own decoder, written from the Khronos Data Format / OpenGL ES 3.0 specification (ETC1, ETC2 RGB with its T, H and
// planar modes, ETC2 RGBA8 = an EAC alpha block before the colour block). Pixels come out in the order the ASTC decoder writes
// them (Unity's texture data order). Punch-through alpha (ETC2_RGBA1) and the EAC single / two channel formats are not handled.
using System;

namespace PcConvert
{
    public static class Etc
    {
        public const int ETC_RGB4 = 34, ETC2_RGB = 45, ETC2_RGBA1 = 46, ETC2_RGBA8 = 47;

        public static bool Handles(int fmt) => fmt == ETC_RGB4 || fmt == ETC2_RGB || fmt == ETC2_RGBA8;

        public static int BlockBytes(int fmt) => fmt == ETC2_RGBA8 ? 16 : 8;

        internal static readonly int[,] Modifiers = { { 2, 8 }, { 5, 17 }, { 9, 29 }, { 13, 42 }, { 18, 60 }, { 24, 80 }, { 33, 106 }, { 47, 183 } };
        static readonly int[] Distances = { 3, 6, 11, 16, 23, 32, 41, 64 };
        internal static readonly int[,] Alpha =
        {
            { -3, -6, -9, -15, 2, 5, 8, 14 }, { -3, -7, -10, -13, 2, 6, 9, 12 }, { -2, -5, -8, -13, 1, 4, 7, 12 },
            { -2, -4, -6, -13, 1, 3, 5, 12 }, { -3, -6, -8, -12, 2, 5, 7, 11 }, { -3, -7, -9, -11, 2, 6, 8, 10 },
            { -4, -7, -8, -11, 3, 6, 7, 10 }, { -3, -5, -8, -11, 2, 4, 7, 10 }, { -2, -6, -8, -10, 1, 5, 7, 9 },
            { -2, -5, -8, -10, 1, 4, 7, 9 }, { -2, -4, -8, -10, 1, 3, 7, 9 }, { -2, -5, -7, -10, 1, 4, 6, 9 },
            { -3, -4, -7, -10, 2, 3, 6, 9 }, { -1, -2, -3, -10, 0, 1, 2, 9 }, { -4, -6, -8, -9, 3, 5, 7, 8 },
            { -3, -5, -7, -9, 2, 4, 6, 8 },
        };

        static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;
        static int Ext4(int v) => (v << 4) | v;
        static int Ext5(int v) => (v << 3) | (v >> 2);
        static int Ext6(int v) => (v << 2) | (v >> 4);
        static int Ext7(int v) => (v << 1) | (v >> 6);
        static int Bits(ulong v, int hi, int lo) => (int)((v >> lo) & ((1UL << (hi - lo + 1)) - 1));

        static ulong BE64(byte[] b, int o)
        {
            ulong v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i];
            return v;
        }

        /// <summary>One image level of `w` x `h` pixels from `src` at `off` -> RGBA32.</summary>
        public static byte[] Decode(byte[] src, int off, int w, int h, int fmt)
        {
            if (!Handles(fmt)) throw new ConvertException($"ETC format {fmt} is not handled");
            if (w < 1 || h < 1 || off < 0 || (long)w * h * 4 > int.MaxValue) throw new ConvertException($"ETC {w}x{h}: bad size");
            int bw = (w + 3) / 4, bh = (h + 3) / 4, bb = BlockBytes(fmt);
            if (off + (long)bw * bh * bb > src.Length) throw new ConvertException($"ETC format {fmt} {w}x{h}: data too short");
            var outp = new byte[w * h * 4];
            var px = new int[16 * 4];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int p = off + (by * bw + bx) * bb;
                    int colour = p;
                    if (fmt == ETC2_RGBA8) colour += 8;
                    // (ETC1 with the ETC2 rules, as ETC2 GPUs read it: they differ only on blocks no ETC1 encoder writes)
                    ColourBlock(BE64(src, colour), true, px);
                    if (fmt == ETC2_RGBA8) AlphaBlock(BE64(src, p), px);
                    for (int y = 0; y < 4; y++)
                    {
                        int oy = by * 4 + y;
                        if (oy >= h) break;
                        for (int x = 0; x < 4; x++)
                        {
                            int ox = bx * 4 + x;
                            if (ox >= w) break;
                            int k = (x * 4 + y) * 4, d = (oy * w + ox) * 4;
                            outp[d] = (byte)px[k]; outp[d + 1] = (byte)px[k + 1]; outp[d + 2] = (byte)px[k + 2]; outp[d + 3] = (byte)px[k + 3];
                        }
                    }
                }
            return outp;
        }

        // the 16 pixels of a colour block, column-major (pixel k = x * 4 + y), RGBA in px[k * 4 ..]
        static void ColourBlock(ulong v, bool etc2, int[] px)
        {
            uint idx = (uint)v;
            bool diff = ((v >> 33) & 1) != 0, flip = ((v >> 32) & 1) != 0;
            int r1, g1, b1, r2, g2, b2;
            if (!diff)
            {
                r1 = Ext4(Bits(v, 63, 60)); r2 = Ext4(Bits(v, 59, 56));
                g1 = Ext4(Bits(v, 55, 52)); g2 = Ext4(Bits(v, 51, 48));
                b1 = Ext4(Bits(v, 47, 44)); b2 = Ext4(Bits(v, 43, 40));
            }
            else
            {
                int r = Bits(v, 63, 59), g = Bits(v, 55, 51), b = Bits(v, 47, 43);
                int dr = Signed3(Bits(v, 58, 56)), dg = Signed3(Bits(v, 50, 48)), db = Signed3(Bits(v, 42, 40));
                if (etc2 && (r + dr < 0 || r + dr > 31)) { TMode(v, idx, px); return; }
                if (etc2 && (g + dg < 0 || g + dg > 31)) { HMode(v, idx, px); return; }
                if (etc2 && (b + db < 0 || b + db > 31)) { Planar(v, px); return; }
                r1 = Ext5(r); g1 = Ext5(g); b1 = Ext5(b);
                r2 = Ext5(r + dr); g2 = Ext5(g + dg); b2 = Ext5(b + db);
            }
            int cw1 = Bits(v, 39, 37), cw2 = Bits(v, 36, 34);
            for (int k = 0; k < 16; k++)
            {
                int x = k / 4, y = k % 4;
                bool second = flip ? y >= 2 : x >= 2;
                int msb = (int)((idx >> (k + 16)) & 1), lsb = (int)((idx >> k) & 1);
                int cw = second ? cw2 : cw1;
                int m = Modifiers[cw, lsb];
                if (msb != 0) m = -m;
                px[k * 4] = Clamp((second ? r2 : r1) + m);
                px[k * 4 + 1] = Clamp((second ? g2 : g1) + m);
                px[k * 4 + 2] = Clamp((second ? b2 : b1) + m);
                px[k * 4 + 3] = 255;
            }
        }

        static int Signed3(int v) => v >= 4 ? v - 8 : v;

        static void Paint(uint idx, int[] pr, int[] pg, int[] pb, int[] px)
        {
            for (int k = 0; k < 16; k++)
            {
                int i = (int)(((idx >> (k + 16)) & 1) << 1 | ((idx >> k) & 1));
                px[k * 4] = pr[i]; px[k * 4 + 1] = pg[i]; px[k * 4 + 2] = pb[i]; px[k * 4 + 3] = 255;
            }
        }

        static void TMode(ulong v, uint idx, int[] px)
        {
            int r1 = Ext4((Bits(v, 60, 59) << 2) | Bits(v, 57, 56)), g1 = Ext4(Bits(v, 55, 52)), b1 = Ext4(Bits(v, 51, 48));
            int r2 = Ext4(Bits(v, 47, 44)), g2 = Ext4(Bits(v, 43, 40)), b2 = Ext4(Bits(v, 39, 36));
            int d = Distances[(Bits(v, 35, 34) << 1) | Bits(v, 32, 32)];
            Paint(idx, new[] { r1, Clamp(r2 + d), r2, Clamp(r2 - d) }, new[] { g1, Clamp(g2 + d), g2, Clamp(g2 - d) },
                  new[] { b1, Clamp(b2 + d), b2, Clamp(b2 - d) }, px);
        }

        static void HMode(ulong v, uint idx, int[] px)
        {
            int r1 = Ext4(Bits(v, 62, 59)), g1 = Ext4((Bits(v, 58, 56) << 1) | Bits(v, 52, 52)),
                b1 = Ext4((Bits(v, 51, 51) << 3) | Bits(v, 49, 47));
            int r2 = Ext4(Bits(v, 46, 43)), g2 = Ext4(Bits(v, 42, 39)), b2 = Ext4(Bits(v, 38, 35));
            int order = ((r1 << 16) | (g1 << 8) | b1) >= ((r2 << 16) | (g2 << 8) | b2) ? 1 : 0;
            int d = Distances[(Bits(v, 34, 34) << 2) | (Bits(v, 32, 32) << 1) | order];
            Paint(idx, new[] { Clamp(r1 + d), Clamp(r1 - d), Clamp(r2 + d), Clamp(r2 - d) },
                  new[] { Clamp(g1 + d), Clamp(g1 - d), Clamp(g2 + d), Clamp(g2 - d) },
                  new[] { Clamp(b1 + d), Clamp(b1 - d), Clamp(b2 + d), Clamp(b2 - d) }, px);
        }

        static void Planar(ulong v, int[] px)
        {
            int ro = Ext6(Bits(v, 62, 57)), go = Ext7((Bits(v, 56, 56) << 6) | Bits(v, 54, 49)),
                bo = Ext6((Bits(v, 48, 48) << 5) | (Bits(v, 44, 43) << 3) | Bits(v, 41, 39));
            int rh = Ext6((Bits(v, 38, 34) << 1) | Bits(v, 32, 32)), gh = Ext7(Bits(v, 31, 25)), bh = Ext6(Bits(v, 24, 19));
            int rv = Ext6(Bits(v, 18, 13)), gv = Ext7(Bits(v, 12, 6)), bv = Ext6(Bits(v, 5, 0));
            for (int k = 0; k < 16; k++)
            {
                int x = k / 4, y = k % 4;
                px[k * 4] = Clamp((x * (rh - ro) + y * (rv - ro) + 4 * ro + 2) >> 2);
                px[k * 4 + 1] = Clamp((x * (gh - go) + y * (gv - go) + 4 * go + 2) >> 2);
                px[k * 4 + 2] = Clamp((x * (bh - bo) + y * (bv - bo) + 4 * bo + 2) >> 2);
                px[k * 4 + 3] = 255;
            }
        }

        // the EAC alpha block of ETC2 RGBA8
        static void AlphaBlock(ulong v, int[] px)
        {
            int baseA = Bits(v, 63, 56), mul = Bits(v, 55, 52), table = Bits(v, 51, 48);
            for (int k = 0; k < 16; k++)
            {
                int i = Bits(v, 47 - 3 * k, 45 - 3 * k);
                px[k * 4 + 3] = Clamp(baseA + Alpha[table, i] * mul);
            }
        }
    }
}
