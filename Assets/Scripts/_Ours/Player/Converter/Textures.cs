// Switch texture data -> data our player samples (rules of uDPRE's converter/udpre/textures.py, MIT, u2-bot):
//  - formats PC GPUs read as they are (DXT, BC4-7, uncompressed) are copied byte for byte;
//  - ASTC: decoded level by level into RGBA32 where the GPU lacks ASTC (desktop), kept as it is where it has it (phones
//    and tablets - BDSP stores a third of its textures in ASTC 6x6);
//  - DXT1/DXT5 Crunched stay crunched: every Unity player unpacks crunch on load (checked on the a20 Linux player);
//  - ETC1 / ETC2 RGB / ETC2 RGBA8 (mods only; desktop GPUs lack them): decoded into RGBA32 (Etc);
//  - DXT1 / DXT5 / BC4 / BC5 / BC7 where the GPU lacks BC but reads ETC2 (phones, iPhones - 2026-11-29): transcoded to ETC2 RGB
//    (ETC2 RGBA8 when the DXT1 / BC7 has transparency) / ETC2 RGBA8 / EAC R11 / EAC RG11, the same size or smaller (Bc + Etc2Enc)
//    - else Unity decompresses each on the CPU at every load (the Pixel 9's start-up: ~16 s of 24). Crunched DXT1 / DXT5 there: unpacked
//    (Crunch) and transcoded the same way. BC6H stays as it is;
//  - ASTC HDR (mods only, e.g. Coronet Platinum): the same blocks as ASTC, decoded as LDR - into RGBA32 everywhere.
using System;
using System.Collections.Generic;

namespace PcConvert
{
    public static class Textures
    {
        public const int RGBA32 = 4;
        static readonly HashSet<int> Native = new HashSet<int> { 1, 3, 4, 5, 7, 9, 10, 12, 13, 14, 15, 16, 17, 18, 19, 20, 24, 25, 26, 27, 62, 63, 72, 73, 74 };
        static readonly HashSet<int> Crunched = new HashSet<int> { 28, 29 };
        static readonly Dictionary<int, (int w, int h)> AstcBlocks = new Dictionary<int, (int, int)>
        {
            { 48, (4, 4) }, { 49, (5, 5) }, { 50, (6, 6) }, { 51, (8, 8) }, { 52, (10, 10) }, { 53, (12, 12) },
            { 54, (4, 4) }, { 55, (5, 5) }, { 56, (6, 6) }, { 57, (8, 8) }, { 58, (10, 10) }, { 59, (12, 12) },
            { 66, (4, 4) }, { 67, (5, 5) }, { 68, (6, 6) }, { 69, (8, 8) }, { 70, (10, 10) }, { 71, (12, 12) },     // ASTC HDR
        };

        public static bool IsAstc(int fmt) => AstcBlocks.ContainsKey(fmt);

        static int AstcImageBytes(int fmt, int w, int h, int mips)
        {
            var (bw, bh) = AstcBlocks[fmt];
            int n = 0;
            for (int m = 0; m < mips; m++)
            {
                int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                n += ((lw + bw - 1) / bw) * ((lh + bh - 1) / bh) * 16;
            }
            return n;
        }

        /// <summary>-> (format, data, kind) for one Texture2D / Cubemap payload; kind = "copy" | "decoded".</summary>
        public static (int fmt, byte[] data, string kind) Convert(int fmt, int w, int h, int mips, int images, byte[] data, bool gpuHasAstc, bool gpuHasBc = true)
        {
            if (!gpuHasBc && Bc.Handles(fmt)) return BcToEtc2(fmt, w, h, mips, images, data);
            if (!gpuHasBc && Crunched.Contains(fmt))
            {
                // crunched DXT1 / DXT5 on a GPU without BC: unpacked here (Crunch) and transcoded like any DXT. Anything unexpected - a
                // stream the port does not take, sizes or levels other than the texture's - keeps it crunched (Unity unpacks it at load)
                try
                {
                    var (dfmt, cw, chh, levels, dxt) = Crunch.Unpack(data, w, h, mips);
                    if (images == 1 && cw == w && chh == h && levels == mips) return BcToEtc2(dfmt, w, h, mips, 1, dxt);
                }
                catch (Exception) { }
                return (fmt, data, "copy");
            }
            if (Native.Contains(fmt) || Crunched.Contains(fmt)) return (fmt, data, "copy");
            if (AstcBlocks.TryGetValue(fmt, out var blk))
            {
                if (gpuHasAstc && fmt < 66) return (fmt, data, "copy");
                CheckDecodeSize("ASTC", fmt, w, h, mips, images);
                int per = AstcImageBytes(fmt, w, h, mips);
                if (data.Length < (long)per * images) throw new ConvertException($"ASTC format {fmt} {w}x{h} x{mips} x{images}: {data.Length} bytes, needs {(long)per * images}");
                int outPer = 0;
                for (int m = 0; m < mips; m++) outPer += Math.Max(1, w >> m) * Math.Max(1, h >> m) * 4;
                var result = new byte[outPer * images];
                int o = 0;
                for (int img = 0; img < images; img++)
                {
                    int src = img * per;
                    for (int m = 0; m < mips; m++)
                    {
                        int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                        var rgba = Astc.Decode(data, src, lw, lh, blk.w, blk.h);
                        Mem.Copy(rgba, 0, result, o, rgba.Length);
                        o += rgba.Length;
                        src += ((lw + blk.w - 1) / blk.w) * ((lh + blk.h - 1) / blk.h) * 16;
                    }
                }
                return (RGBA32, result, "decoded");
            }
            if (Etc.Handles(fmt))
            {
                CheckDecodeSize("ETC", fmt, w, h, mips, images);
                int bb = Etc.BlockBytes(fmt), per = 0, outPer = 0;
                for (int m = 0; m < mips; m++)
                {
                    int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                    per += ((lw + 3) / 4) * ((lh + 3) / 4) * bb;
                    outPer += lw * lh * 4;
                }
                if (data.Length < (long)per * images) throw new ConvertException($"ETC format {fmt} {w}x{h} x{mips} x{images}: {data.Length} bytes, needs {(long)per * images}");
                var result = new byte[outPer * images];
                int o = 0;
                for (int img = 0; img < images; img++)
                {
                    int src = img * per;
                    for (int m = 0; m < mips; m++)
                    {
                        int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                        var rgba = Etc.Decode(data, src, lw, lh, fmt);
                        Mem.Copy(rgba, 0, result, o, rgba.Length);
                        o += rgba.Length;
                        src += ((lw + 3) / 4) * ((lh + 3) / 4) * bb;
                    }
                }
                return (RGBA32, result, "decoded");
            }
            throw new ConvertException($"texture format {fmt} has no conversion yet");
        }

        // Model albedos must be writable even when a device samples their
        // compressed format directly. Preserve the original mip ordering.
        internal static byte[] Albedo(int fmt,int w,int h,int mips,byte[] data)
        {
            if (IsAstc(fmt)) return Convert(fmt,w,h,mips,1,data,false).data;
            CheckDecodeSize("albedo",fmt,w,h,mips,1);
            int length=0;
            for (int m=0;m<mips;m++) length+=Math.Max(1,w>>m)*Math.Max(1,h>>m)*4;
            if (fmt==RGBA32 && data.Length==length) return (byte[])data.Clone();
            if (fmt!=Bc.DXT1 && fmt!=Bc.DXT5 && fmt!=Bc.BC7) return null;
            var result=new byte[length];
            int src=0,dst=0;
            for (int m=0;m<mips;m++)
            {
                int x=Math.Max(1,w>>m), y=Math.Max(1,h>>m);
                int bytes=((x+3)/4)*((y+3)/4)*Bc.BlockBytes(fmt);
                if (data.Length-src<bytes) throw new ConvertException("Truncated BC albedo");
                var mip=Bc.Decode(data,src,x,y,fmt);
                Mem.Copy(mip,0,result,dst,mip.Length);
                src+=bytes;
                dst+=mip.Length;
            }
            return result;
        }

        /// <summary>Sizes from the bundle (a mod's too) bounded before a decode sizes or allocates anything: the decoded RGBA32 of
        /// every level and image must fit one array (and so must the compressed data, which is never larger).</summary>
        static void CheckDecodeSize(string kind, int fmt, int w, int h, int mips, int images)
        {
            if (w < 1 || h < 1 || w > 16384 || h > 16384 || mips < 1 || mips > 15 || images < 1 || images > 4096)
                throw new ConvertException($"{kind} format {fmt}: unexpected size {w}x{h} x{mips} x{images}");
            long outPer = 0;
            for (int m = 0; m < mips; m++) outPer += (long)Math.Max(1, w >> m) * Math.Max(1, h >> m) * 4;
            if (outPer * images > int.MaxValue) throw new ConvertException($"{kind} format {fmt} {w}x{h} x{mips} x{images}: too large to decode");
        }

        /// <summary>BC1 / BC3 / BC4 / BC5 / BC7 -> ETC2 RGB or RGBA8 / ETC2 RGBA8 / EAC R11 / EAC RG11 / ETC2 RGB or RGBA8, level by level (the same block grid, so
        /// the same sizes - but a DXT1 with transparency becomes ETC2 RGBA8, twice its size).</summary>
        static (int fmt, byte[] data, string kind) BcToEtc2(int fmt, int w, int h, int mips, int images, byte[] data)
        {
            // (sizes from the bundle - a mod's too: bounded first, so the int offsets below cannot overflow)
            if (w < 1 || h < 1 || w > 16384 || h > 16384 || mips < 1 || mips > 15 || images < 1 || images > 4096)
                throw new ConvertException($"BC format {fmt}: unexpected size {w}x{h} x{mips} x{images}");
            int bb = Bc.BlockBytes(fmt), per = 0;
            for (int m = 0; m < mips; m++) per += ((Math.Max(1, w >> m) + 3) / 4) * ((Math.Max(1, h >> m) + 3) / 4) * bb;
            if (data == null || data.Length < (long)per * images) throw new ConvertException($"BC format {fmt} {w}x{h} x{mips} x{images}: {data?.Length} bytes, needs {(long)per * images}");
            if ((long)per * images * 2 > int.MaxValue) throw new ConvertException($"BC format {fmt} {w}x{h} x{mips} x{images}: too large");
            // DXT1 / BC7: ETC2 RGB when no pixel of any level is transparent, else RGBA8 (BC7: 4 bpp then instead of 8)
            bool alpha = false;
            if (fmt == Bc.DXT1 || fmt == Bc.BC7)
                for (int img = 0, src = 0; img < images && !alpha; img++)
                    for (int m = 0; m < mips && !alpha; m++)
                    {
                        int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                        alpha = fmt == Bc.DXT1 ? Bc.Dxt1Transparent(data, src, lw, lh) : Bc.Bc7Transparent(data, src, lw, lh);
                        src += ((lw + 3) / 4) * ((lh + 3) / 4) * bb;
                    }
            int target = fmt == Bc.DXT1 || fmt == Bc.BC7 ? (alpha ? Etc.ETC2_RGBA8 : Etc.ETC2_RGB) : fmt == Bc.DXT5 ? Etc.ETC2_RGBA8
                : fmt == Bc.BC4 ? Etc2Enc.EAC_R : Etc2Enc.EAC_RG;
            int outPer = 0, ob = Etc2Enc.BlockBytes(target);
            for (int m = 0; m < mips; m++) outPer += Etc2Enc.EncodedBytes(Math.Max(1, w >> m), Math.Max(1, h >> m), target);
            // straight into the result, 4 pixel rows at a time: the only big allocation is the result itself (2026-11-29: decoding
            // every level whole first, then an array per encoded level, kept the Pixel 9's collector busy: 5634 collections)
            var result = new byte[outPer * images];
            var strip = new byte[Math.Max(1, w) * 16];
            var bpx = new byte[64]; var ba = new byte[16]; var epx = new int[64]; var ech = new int[16];
            for (int img = 0, src = 0, o = 0; img < images; img++)
                for (int m = 0; m < mips; m++)
                {
                    int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m), bw = (lw + 3) / 4, bh = (lh + 3) / 4;
                    for (int by = 0; by < bh; by++)
                    {
                        Bc.DecodeBlockRow(data, src, lw, lh, by, fmt, strip, by * 4, bpx, ba);
                        Etc2Enc.EncodeBlockRow(strip, lw, Math.Min(4, lh - by * 4), 0, target, epx, ech, result, o + by * bw * ob, padTransparentRgb: fmt == Bc.DXT1);
                    }
                    o += bw * bh * ob;
                    src += bw * bh * bb;
                }
            return (target, result, "transcoded");
        }
    }
}
