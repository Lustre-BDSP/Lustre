// The in-player converter: transcoded textures kept by their source bytes for the rest of a conversion (2026-11-29). 70% of the
// base game's BC texture area is the same data again in another bundle (24,690 BC textures, 18,132 of them repeats - the
// Underground's 1024 x 1024 maps 84 times each): the ETC2 encoding of a texture is done once and the copies read it back.
// On disk (the unique results are ~1.5 GB - more than a phone's heap can spare), in a folder of the conversion that is
// deleted when it ends; its name carries Version, so results of an older encoder are never used.
//
// Key: a 128-bit hash of the texture's data (two independent 64-bit lanes) with its format, size, mip and image counts and
// the data's length. Entry: the result's format (4 bytes, little-endian) and data. Written to a temporary name and moved, so a
// reader sees a whole entry or none; two threads converting the same texture at once both write the same bytes.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public sealed class TextureCache
    {
        /// <summary>Bump when the transcoders' output changes (Bc, Crunch, Etc2Enc, Textures.BcToEtc2).</summary>
        public const int Version = 1;
        /// <summary>Textures under this many pixels (level 0) are not kept: encoding them costs less than the file.</summary>
        public const int MinPixels = 128 * 128;

        public readonly string Dir;
        public long Hits, Misses, HitBytes;
        readonly bool off;                                      // the folder could not be made: every texture is encoded

        public TextureCache(string parent)
        {
            Dir = Path.Combine(parent, "texcache-v" + Version);
            // (the cache only saves time: a folder it cannot use turns it off, it never stops the conversion)
            try { Directory.CreateDirectory(Dir); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { off = true; }
        }

        public static bool Worth(int w, int h) => (long)w * h >= MinPixels;

        public static string Key(int fmt, int w, int h, int mips, int images, byte[] data)
        {
            ulong a = 0x9E3779B97F4A7C15UL ^ (ulong)data.Length, b = 0xC2B2AE3D27D4EB4FUL + (ulong)data.Length;
            var words = MemoryMarshal.Cast<byte, ulong>(new ReadOnlySpan<byte>(data, 0, data.Length & ~7));
            foreach (ulong v in words)
            {
                a = Rotl((a ^ v) * 0x87C37B91114253D5UL, 31) * 0x4CF5AD432745937FUL;
                b = Rotl(b + v * 0xFF51AFD7ED558CCDUL, 27) * 0x9FB21C651E98DF25UL + a;
            }
            ulong tail = 0;
            for (int i = data.Length & ~7; i < data.Length; i++) tail = tail << 8 | data[i];
            a = Mix(a ^ tail ^ (ulong)fmt << 32 ^ (ulong)(uint)mips);
            b = Mix(b + tail + ((ulong)(uint)w << 32 | (uint)h) + (ulong)(uint)images * 0x9E3779B97F4A7C15UL);
            return a.ToString("x16") + b.ToString("x16") + "_" + fmt + "_" + w + "x" + h + "_" + mips + "_" + images + "_" + data.Length;
        }

        static ulong Rotl(ulong x, int r) => x << r | x >> (64 - r);

        static ulong Mix(ulong x)
        {
            x ^= x >> 33; x *= 0xFF51AFD7ED558CCDUL; x ^= x >> 33; x *= 0xC4CEB9FE1A85EC53UL; x ^= x >> 33;
            return x;
        }

        /// <summary>The kept result of the texture with this key, or false. An entry whose format or length does not fit the
        /// texture the key names (cut short by a crash before a resume) is a miss: the encoder writes it again.</summary>
        public bool TryGet(string key, out int fmt, out byte[] data)
        {
            fmt = 0; data = null;
            if (off) { Interlocked.Increment(ref Misses); return false; }
            string p = Path.Combine(Dir, key);
            byte[] all;
            try { if (!File.Exists(p)) { Interlocked.Increment(ref Misses); return false; } all = File.ReadAllBytes(p); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Interlocked.Increment(ref Misses); return false; }
            int f = all.Length < 4 ? 0 : all[0] | all[1] << 8 | all[2] << 16 | all[3] << 24;
            if (all.Length < 4 || ExpectedBytes(key, f) != all.Length - 4L)
            {
                // (gone, so the encoder's Put can publish the whole entry in its place)
                try { File.Delete(p); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                fmt = 0; Interlocked.Increment(ref Misses); return false;
            }
            fmt = f;
            data = new byte[all.Length - 4];
            Buffer.BlockCopy(all, 4, data, 0, data.Length);
            Interlocked.Increment(ref Hits);
            Interlocked.Add(ref HitBytes, data.Length);
            return true;
        }

        /// <summary>The length of the transcoder's result (Textures.BcToEtc2) in format `fmt` for the texture the key names
        /// (its fields: hash_format_WxH_mips_images_length), or -1 when `fmt` is not one it writes or the key does not parse.</summary>
        static long ExpectedBytes(string key, int fmt)
        {
            if (fmt != Etc.ETC2_RGB && fmt != Etc.ETC2_RGBA8 && fmt != Etc2Enc.EAC_R && fmt != Etc2Enc.EAC_RG) return -1;
            var parts = key.Split('_');
            if (parts.Length != 6) return -1;
            var size = parts[2].Split('x');
            if (size.Length != 2 || !int.TryParse(size[0], out int w) || !int.TryParse(size[1], out int h)
                || !int.TryParse(parts[3], out int mips) || !int.TryParse(parts[4], out int images)
                || w < 1 || h < 1 || mips < 1 || mips > 31 || images < 1) return -1;
            long per = 0;
            for (int m = 0; m < mips; m++) per += Etc2Enc.EncodedBytes(Math.Max(1, w >> m), Math.Max(1, h >> m), fmt);
            return per * images;
        }

        public void Put(string key, int fmt, byte[] data)
        {
            if (off) return;
            string p = Path.Combine(Dir, key), tmp = p + "." + Environment.CurrentManagedThreadId + ".part";
            try
            {
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    f.Write(new[] { (byte)fmt, (byte)(fmt >> 8), (byte)(fmt >> 16), (byte)(fmt >> 24) }, 0, 4);
                    f.Write(data, 0, data.Length);
                }
                if (File.Exists(p)) File.Delete(tmp);
                else File.Move(tmp, p);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                try { File.Delete(tmp); } catch (Exception e2) when (e2 is IOException || e2 is UnauthorizedAccessException) { }
            }
        }

        /// <summary>The cache's folder away (the conversion ended).</summary>
        public void Remove()
        {
            try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
