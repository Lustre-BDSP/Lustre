using System;
using System.Collections.Generic;
using System.Linq;
using PcPlatform;

// Alpha Pokemon: the rules, the mark's place in the 328-byte data, and the eye finder on pictures drawn here.
static class AlphaChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("Alpha: " + what); }

    public static void Run()
    {
        Odds();
        Levels();
        Perfect();
        Special();
        Size();
        Mark();
        Eyes();
        Sound();
    }

    static void Sound()
    {
        byte[] Wave(int channels, params short[] samples)
        {
            var b = new byte[44 + samples.Length * 2];
            void Put(int at, int value, int size) { for (int i = 0; i < size; i++) b[at + i] = (byte)(value >> (8 * i)); }
            Put(0, 0x46464952, 4); Put(4, b.Length - 8, 4); Put(8, 0x45564157, 4); Put(12, 0x20746d66, 4); Put(16, 16, 4); Put(20, 1, 2);
            Put(22, channels, 2); Put(24, 48000, 4); Put(28, 48000 * channels * 2, 4); Put(32, channels * 2, 2); Put(34, 16, 2);
            Put(36, 0x61746164, 4); Put(40, samples.Length * 2, 4);
            Buffer.BlockCopy(samples, 0, b, 44, samples.Length * 2);
            return b;
        }
        var two = Wave(2, 1, 2, 3, 4);
        Check(PcConvert.AlphaSounds.Stereo(two) == two, "two channels stay");
        var (rate, channels, pcm) = PcConvert.NatDexMoveMedia.Wave(PcConvert.AlphaSounds.Stereo(Wave(4, 1400, -1400, 0, 0, 0, 0, 1400, short.MaxValue)));
        Check(rate == 48000 && channels == 2 && pcm.SequenceEqual(new short[] { 1000, -1000, 700, 16383 }), "four channels fold to two: " + string.Join(" ", pcm));
    }

    // (what a player saved as "On" is "1", the odds of 1.1)
    static void Odds()
    {
        int[] Of(bool visible) => new[] { "0", "1/4", "1/2", "1", "2", "4" }.Select(v => AlphaRules.OneIn(v, visible)).ToArray();
        Check(Of(true).SequenceEqual(new[] { 0, 240, 120, 60, 30, 15 }) && Of(false).SequenceEqual(new[] { 0, 400, 200, 100, 50, 25 }) && AlphaRules.OneIn(null, true) == 0, "the odds");
    }

    static void Levels()
    {
        for (int level = 1; level <= 100; level++)
            for (int roll = 0; roll <= 5; roll++)
            {
                int plain = AlphaRules.Level(level, roll);
                Check(plain >= Math.Min(100, level + 2) && plain <= Math.Min(100, level + AlphaRules.MaxBonus), $"level {level} roll {roll} gives {plain}");
                if (level >= 24 && level <= 90) Check(plain == level + 5 + roll, $"the full bonus at {level}");
                for (int cap = 1; cap <= 100; cap++)
                {
                    int held = AlphaRules.Level(level, roll, cap);
                    Check(held <= plain && held >= level && (held <= cap || held == level), $"cap {cap} at {level} gives {held}");
                }
            }
        Check(AlphaRules.Level(3, 5) == 5 && AlphaRules.Level(5, 5) == 7 && AlphaRules.Level(10, 5) == 14, "the first routes");
        Check(AlphaRules.Level(100, 5) == 100 && AlphaRules.Level(20, 5, 14) == 20, "the ends");
    }

    static void Perfect()
    {
        var random = new Random(7);
        for (int n = 0; n < 2000; n++)
        {
            var ivs = Enumerable.Range(0, 6).Select(_ => random.Next(3) == 0 ? 31 : random.Next(32)).ToArray();
            int before = ivs.Count(v => v == 31);
            var raise = AlphaRules.Raise(ivs, random.Next);
            Check(raise.Distinct().Count() == raise.Count && raise.All(i => ivs[i] < 31), "raises each stat once, never a perfect one");
            Check(before + raise.Count == Math.Max(before, 3), $"{before} perfect and {raise.Count} raised");
        }
        var hit = new int[6];
        for (int n = 0; n < 6000; n++) foreach (int i in AlphaRules.Raise(new int[6], random.Next)) hit[i]++;
        Check(hit.All(c => c > 2700 && c < 3300), "every stat as often: " + string.Join(" ", hit));
    }

    static void Special()
    {
        AlphaRules.Move M(int id, int power, bool own) => new AlphaRules.Move { Id = id, Power = power, Damages = power > 0, OwnType = own };
        var random = new Random(3);
        var moves = new List<AlphaRules.Move> { M(1, 0, true), M(2, 40, true), M(3, 80, false), M(4, 90, true), M(5, 100, true), M(5, 100, true) };
        var seen = new HashSet<int>();
        for (int i = 0; i < 200; i++) seen.Add(AlphaRules.Special(moves, new[] { 0 }, random.Next));
        Check(seen.SetEquals(new[] { 4, 5 }), "strong moves of its own type first");
        Check(AlphaRules.Special(moves, new[] { 4, 5 }, random.Next) == 3, "then another strong one");
        Check(AlphaRules.Special(moves, new[] { 3, 4, 5 }, random.Next) == 2, "then a weak one");
        Check(AlphaRules.Special(moves, new[] { 2, 3, 4, 5 }, random.Next) == 1, "then one without damage");
        Check(AlphaRules.Special(moves, new[] { 1, 2, 3, 4, 5 }, random.Next) == 0, "none it does not know");
        Check(AlphaRules.Special(new[] { M(0, 90, true), M(-1, 90, true) }, new int[0], random.Next) == 0, "no empty rows");
    }

    static void Size()
    {
        float last = 0;
        for (float h = .05f; h < 25f; h *= 1.02f)
        {
            float k = AlphaRules.Growth(h);
            Check(k >= AlphaRules.LeastGrowth && k <= AlphaRules.MostGrowth, $"growth {k} at {h} m");
            Check(h * k > last - .001f, "a bigger species is never drawn smaller");
            Check(h * k <= Math.Max(AlphaRules.Tallest + .001f, h * AlphaRules.LeastGrowth + .001f), $"{h * k} m tall");
            last = h * k;
        }
        for (float h = .2f; h < 15f; h *= 1.05f)
        {
            float k = AlphaRules.Growth(h, AlphaRules.TallestStaged);
            Check(k <= AlphaRules.Growth(h) && k >= AlphaRules.LeastGrowth && h * k <= Math.Max(AlphaRules.TallestStaged + .001f, h * AlphaRules.LeastGrowth + .001f), $"on stage {h} m x {k}");
        }
        Check(AlphaEyes.IsEye("pm0025_00_00-LEye") && AlphaEyes.IsEye("l_eye_a") && AlphaEyes.IsEye("AEye") && !AlphaEyes.IsEye("eyelid_upper_mesh")
            && !AlphaEyes.IsEye("left_eyefire_mesh") && !AlphaEyes.IsEye("body_a") && !AlphaEyes.IsEye("pm0120_00_00-BodyNutreyEnv") && !AlphaEyes.IsEye(null), "eye names");
        var parts = new[] { ("body_a_01", "EyeClearCoat", "body_mesh"), ("body_a_02", "SSS", "body_mesh"), ("body_b", "Standard", "eye_mesh") };
        Check(AlphaEyes.Materials(parts).SetEquals(new[] { "body_a_01" }), "no named eye: the eye shader's material");
        Check(AlphaEyes.Materials(new[] { parts[1], parts[2] }).SetEquals(new[] { "body_b" }), "nor that: the eye mesh's");
        Check(AlphaEyes.Materials(new[] { parts[0], ("l_eye", "IkCharacter", "eye_mesh") }).SetEquals(new[] { "l_eye" }), "a jewel with the eye shader is no eye");
        Check(AlphaEyes.Eyeball("IkCharacter") && !AlphaEyes.Eyeball("PokeDefaultShader") && !AlphaEyes.Eyeball("SSS"), "eyeball shaders");
        // a patch of two skin colours with an eye: white, a dark pupil, a thin outline; the pupil alone is not enough
        const int n = 128;
        var sheet = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double r = Math.Sqrt((x - 32) * (x - 32) + (y - 32) * (y - 32));
                var (cr, cg, cb) = r < 6 ? (20, 20, 20) : r < 16 ? (240, 240, 240) : y < 32 ? (210, 40, 40) : (240, 150, 60);
                int i = (y * n + x) * 4;
                (sheet[i], sheet[i + 1], sheet[i + 2], sheet[i + 3]) = ((byte)cr, (byte)cg, (byte)cb, 255);
            }
        var quad = new[] { .05f, .05f, .45f, .05f, .45f, .45f, .05f, .05f, .45f, .45f, .05f, .45f };
        var shown = AlphaEyes.Find(sheet, n, n, quad, false, false);
        Check(shown != null && shown[32 * n + 32] == 255 && shown[32 * n + 43] == 255 && shown[12 * n + 32] == 0 && shown[52 * n + 32] == 0, "the whole eye of a patch, not its skins");
        var used = AlphaEyes.Used(quad, n, n, false, false);
        Check(used[32 * n + 32] && !used[90 * n + 90], "the patch");
        for (int k = 0; k < quad.Length; k += 2) quad[k] = 2f - quad[k];
        Check(AlphaEyes.Used(quad, n, n, true, false)[32 * n + 32], "a mirrored patch");
        var icon = AlphaIcon.Draw(64);
        int middle = (32 * 64 + 32) * 4, corner = 0, eye = (31 * 64 + 16) * 4;   // (beside the slit)
        Check(icon.Length == 64 * 64 * 4 && icon[corner + 3] == 0 && icon[middle + 3] == 255, "the mark's picture is a disc");
        Check(icon[eye] > 180 && icon[middle] < icon[eye], "with eyes brighter than its field");
        foreach (float bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Check(AlphaRules.Growth(bad) == AlphaRules.Growth(1f), "a model without a height");
        Check(AlphaRules.Body(.4f, 2f) == .8f && AlphaRules.Body(3f, 1.5f) == 4f, "body radius");
    }

    // The ribbon fields of the Pokemon's data: four of 32 bits; BDSP lists 0 to 99.
    static void Mark()
    {
        Check(AlphaRules.MarkRibbon > 99 && AlphaRules.MarkRibbon < 128, "a bit the game stores and never lists");
    }

    static void Eyes()
    {
        const int w = 128, h = 256;
        byte[] Sheet((byte, byte, byte) skin, Action<Action<int, int, (byte, byte, byte)>> draw)
        {
            var p = new byte[w * h * 4];
            void Dot(int x, int y, (byte r, byte g, byte b) c)
            {
                int i = (y * w + x) * 4;
                p[i] = c.r; p[i + 1] = c.g; p[i + 2] = c.b; p[i + 3] = 255;
            }
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Dot(x, y, x >= w / 2 && y >= h * 3 / 4 ? ((byte)255, (byte)0, (byte)0) : skin);
            draw(Dot);
            return p;
        }
        void Disc(Action<int, int, (byte, byte, byte)> dot, int cx, int cy, int r, (byte, byte, byte) c)
        {
            for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) if (x * x + y * y <= r * r) dot(cx + x, cy + y, c);
        }
        int At(byte[] cover, int x, int y) => cover[y * w + x];

        var plain = Sheet((240, 215, 120), dot =>
        {
            Disc(dot, 32, 32, 14, (30, 25, 25));            // an open eye
            Disc(dot, 28, 28, 4, (250, 250, 250));          // its glint
            for (int x = 80; x < 112; x++) dot(x, 96, (30, 25, 25));    // a closed lid: a stroke
        });
        var cover = AlphaEyes.Find(plain, w, h);
        Check(cover != null && At(cover, 32, 32) > 200 && At(cover, 28, 28) > 200, "finds the eye and its glint");
        Check(At(cover, 5, 5) == 0 && At(cover, 96, 96) == 0 && At(cover, 100, 230) == 0, "leaves skin, lid and the red cell");
        var red = (byte[])plain.Clone();
        AlphaEyes.Redden(red, cover);
        int eye = (32 * w + 32) * 4, skinAt = (5 * w + 5) * 4;
        Check(red[eye] > 200 && red[eye + 1] < 40 && red[eye + 2] < 40 && red[eye + 3] == 255, "red eyes");
        Check(red[skinAt] == 240 && red[skinAt + 1] == 215 && red[skinAt + 2] == 120, "the skin as it was");
        Check(red[(28 * w + 28) * 4 + 1] > 60, "the glint stays lighter");

        var band = Sheet((180, 140, 200), dot =>
        {
            for (int y = 40; y < 64; y++) for (int x = 0; x < w; x++) dot(x, y, (245, 235, 200));    // a second skin colour across
            Disc(dot, 32, 40, 12, (200, 30, 30));
        });
        cover = AlphaEyes.Find(band, w, h);
        Check(cover != null && At(cover, 32, 40) > 200 && At(cover, 100, 52) == 0, "a second skin colour is not an eye");

        var none = Sheet((200, 200, 200), dot => { });
        Check(AlphaEyes.Find(none, w, h) == null, "no eye in a plain sheet");
        Check(AlphaEyes.Find(new byte[16], 2, 2) == null && AlphaEyes.Find(null, 64, 64) == null && AlphaEyes.Find(new byte[8], 64, 64) == null, "unusable input");

        var holes = AlphaEyes.Holes(new byte[] { 1, 2, 3, 0, 1, 2, 3, 255 });
        Check(holes[0] == 255 && holes[1] == 0, "a clear texel shows the eyeball below");
        var mask = AlphaEyes.Mask(holes, 2);
        Check(mask[0] == 255 && mask[4] == 0 && mask[5] == 255, "the emission mask is in red");
        var whole = new byte[] { 0, 0, 0, 9 };
        AlphaEyes.Redden(whole, null);
        Check(whole[0] == 215 && whole[3] == 9, "a whole eyeball, its alpha kept");
    }
}
