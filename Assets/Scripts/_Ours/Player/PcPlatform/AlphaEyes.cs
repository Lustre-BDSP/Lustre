// PC platform layer: finds the eyes in a Pokemon's own eye texture and turns them red, for Alpha Pokemon (PcAlphaLook). Pure C# on RGBA
// bytes: no Unity, checked outside the game. Nothing is drawn new: every colour starts from the model's own picture.
//
// Most of BDSP's eye textures are a sheet of eye states painted on the skin's colour (2 x 4 cells, one of them pure red and unused);
// some faces have a second skin colour in the sheet. The eye is what differs from the skin: thin strokes (lashes, closed lids) and areas
// that reach the sheet's side or cover much of it (the second colour) are left out. A layer that holds only the eyeball needs none of this.
using System;
using System.Collections.Generic;

namespace PcPlatform
{
    public static class AlphaEyes
    {
        const int Small = 128;          // the sheet's short side while looking for the eyes

        static readonly string[] others = { "lid", "brow", "blow", "lash", "lush", "shadow", "line", "cover", "close", "high", "hig", "fire" };

        /// <summary>A material or mesh by that name is an eyeball: "eye", but no lid, brow, lash or the like around it.</summary>
        public static bool IsEye(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            // "LEye", "l_eye", not "BodyNutreyEnv"
            int at = name.IndexOf("Eye", StringComparison.Ordinal);
            for (int i = 0; at < 0 && (i = name.IndexOf("eye", i, StringComparison.Ordinal)) >= 0; i += 3) if (i == 0 || !char.IsLetter(name[i - 1])) at = i;
            if (at < 0) return false;
            foreach (string other in others)
                if (name.IndexOf(other, at + 3, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        /// <summary>The newer games' eye shaders draw an eyeball and nothing else; other pictures may hold skin around the eyes.</summary>
        public static bool Eyeball(string shader) => shader is "EyeClearCoat" or "Eye" or "IkCharacter" or "IkCharacterTransparent";

        /// <summary>The eye materials of an imported model: by name; where none is named so, the ones its eye shader draws, else the ones
        /// that only draw eye meshes.</summary>
        public static HashSet<string> Materials(IEnumerable<(string material, string shader, string mesh)> parts)
        {
            HashSet<string> named = new(), shaded = new(), drawn = new(), mixed = new();
            foreach (var (material, shader, mesh) in parts)
            {
                if (IsEye(material)) named.Add(material);
                if (shader is "EyeClearCoat" or "Eye") shaded.Add(material);
                if (IsEye(mesh)) drawn.Add(material); else mixed.Add(material);
            }
            drawn.ExceptWith(mixed);
            return named.Count > 0 ? named : shaded.Count > 0 ? shaded : drawn;
        }

        /// <summary>The eyes' coverage, one byte per texel (0 skin, 255 eye), or null when the sheet shows none.</summary>
        public static byte[] Find(byte[] rgba, int width, int height)
        {
            if (rgba == null || width < 8 || height < 8 || rgba.Length < width * height * 4) return null;
            int step = Math.Max(1, Math.Min(width, height) / Small);
            int w = width / step, h = height / step;
            var c = new byte[w * h * 3];
            var skip = new bool[w * h];
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i++)
                {
                    int s = ((y * step + step / 2) * width + x * step + step / 2) * 4;
                    c[i * 3] = rgba[s]; c[i * 3 + 1] = rgba[s + 1]; c[i * 3 + 2] = rgba[s + 2];
                    skip[i] = rgba[s] > 250 && rgba[s + 1] < 6 && rgba[s + 2] < 6;
                }
            bool[] found = null;
            // the usual contrast; pale eyes on pale skin; eyes only a few texels wide
            foreach (var (limit, radius) in new[] { (36, .022f), (20, .022f), (36, .008f) })
            {
                found = Look(c, skip, w, h, limit, Math.Max(1, (int)Math.Round(Math.Min(w, h) * radius)));
                if (Count(found) > w * h * .0012f) break;
            }
            if (Count(found) == 0) return null;
            var full = new byte[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = Math.Min(h - 1, Math.Max(0f, (y + .5f) / step - .5f));
                int y0 = (int)v, y1 = Math.Min(h - 1, y0 + 1);
                for (int x = 0; x < width; x++)
                {
                    float u = Math.Min(w - 1, Math.Max(0f, (x + .5f) / step - .5f));
                    int x0 = (int)u, x1 = Math.Min(w - 1, x0 + 1);
                    float a = (found[y0 * w + x0] ? 1 - (u - x0) : 0) + (found[y0 * w + x1] ? u - x0 : 0);
                    float b = (found[y1 * w + x0] ? 1 - (u - x0) : 0) + (found[y1 * w + x1] ? u - x0 : 0);
                    full[y * width + x] = (byte)(255 * Math.Min(1f, a + (b - a) * (v - y0)) + .5f);
                }
            }
            return full;
        }

        /// <summary>The same, knowing which part of the picture the eyes' mesh shows (corners: u, v of its triangles): what lies along that
        /// patch's edge is skin, everything else in it is eye. The sheet's other states, shown while it blinks, go by Find alone.
        /// native: one of BDSP's own sheets, which Find reads well; there the patch only helps where Find saw a pupil and nothing more.</summary>
        public static byte[] Find(byte[] rgba, int width, int height, float[] corners, bool mirrorU, bool mirrorV, bool native = false)
        {
            var cover = Find(rgba, width, height);
            if (corners == null || corners.Length < 6 || rgba == null || rgba.Length < width * height * 4) return cover;
            var used = Used(corners, width, height, mirrorU, mirrorV);
            var eye = Inside(rgba, used, width, height);
            if (eye == null) return cover;
            // An eye that fills its patch meets the edge too, and its own colour counted as skin: Find sees far more there. Where that is more
            // than half of the patch but not all of it, Find has taken the skin.
            if (cover != null)
            {
                int all = 0, wide = 0, narrow = 0;
                var seen = new int[2];      // ... by Find in the left and the right half: the two eyes of most sheets
                var there = new int[2];
                for (int i = 0; i < cover.Length; i++)
                    if (used[i])
                    {
                        int half = i % width * 2 / width;
                        all++;
                        if (cover[i] > 127) { wide++; seen[half]++; }
                        if (eye[i]) { narrow++; there[half]++; }
                    }
                bool missing = seen[0] * 20 < there[0] && there[0] * 2 > there[1] || seen[1] * 20 < there[1] && there[1] * 2 > there[0];
                if (native ? narrow <= wide * 3 && !missing : wide > narrow * 2 && (wide < all * .57f || wide > all * .95f)) return cover;
            }
            cover ??= new byte[width * height];
            for (int i = 0; i < cover.Length; i++) if (used[i]) cover[i] = eye[i] ? (byte)255 : (byte)0;
            return cover;
        }

        /// <summary>The texels those triangles show.</summary>
        public static bool[] Used(float[] corners, int w, int h, bool mirrorU, bool mirrorV)
        {
            var used = new bool[w * h];
            static int Wrap(int i, int n, bool mirror)
            {
                if (!mirror) return (i % n + n) % n;
                i = (i % (2 * n) + 2 * n) % (2 * n);
                return i < n ? i : 2 * n - 1 - i;
            }
            for (int t = 0; t + 5 < corners.Length; t += 6)
            {
                float ax = corners[t] * w, ay = corners[t + 1] * h, bx = corners[t + 2] * w, by = corners[t + 3] * h, cx = corners[t + 4] * w, cy = corners[t + 5] * h;
                float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                int x0 = (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))), x1 = (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)));
                int y0 = (int)Math.Floor(Math.Min(ay, Math.Min(by, cy))), y1 = (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy)));
                if (Math.Abs(area) < 1e-6f || x1 - x0 > 4 * w || y1 - y0 > 4 * h) continue;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        float px = x + .5f, py = y + .5f;
                        float v = ((px - ax) * (cy - ay) - (cx - ax) * (py - ay)) / area, u = ((bx - ax) * (py - ay) - (px - ax) * (by - ay)) / area;
                        if (u >= 0 && v >= 0 && u + v <= 1) used[Wrap(y, h, mirrorV) * w + Wrap(x, w, mirrorU)] = true;
                    }
            }
            return used;
        }

        static bool[] Inside(byte[] rgba, bool[] used, int w, int h)
        {
            int reach = Math.Max(1, Math.Min(w, h) / 128), all = Count(used), ring = 0;
            if (all < 64) return null;
            var edge = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!used[y * w + x]) continue;
                    bool inner = true;
                    for (int k = 1; inner && k <= reach; k++)
                        inner = x >= k && x + k < w && y >= k && y + k < h && used[y * w + x - k] && used[y * w + x + k] && used[(y - k) * w + x] && used[(y + k) * w + x];
                    if (!inner) { edge[y * w + x] = true; ring++; }
                }
            var c = new byte[w * h * 3];
            for (int i = 0; i < w * h; i++) { c[i * 3] = rgba[i * 4]; c[i * 3 + 1] = rgba[i * 4 + 1]; c[i * 3 + 2] = rgba[i * 4 + 2]; }
            // the colours the edge is made of; one that only crosses it (a lash, a corner of the eye) is not skin
            var skins = new List<(int r, int g, int b)>();
            bool Skin(int i)
            {
                foreach (var s in skins)
                    if (Math.Max(Math.Abs(c[i * 3] - s.r), Math.Max(Math.Abs(c[i * 3 + 1] - s.g), Math.Abs(c[i * 3 + 2] - s.b))) <= 30) return true;
                return false;
            }
            for (int round = 0; round < 6 && Common(c, edge, out var next); round++)
            {
                skins.Add(next);
                int n = 0;
                for (int i = 0; i < edge.Length; i++) if (edge[i] && Skin(i)) { edge[i] = false; n++; }
                if (n >= ring * .12f) continue;
                if (skins.Count > 1) { skins.RemoveAt(skins.Count - 1); }
                break;
            }
            var eye = new bool[w * h];
            for (int i = 0; i < eye.Length; i++) eye[i] = used[i] && !Skin(i);
            int found = Count(eye);
            if (found < all * .004f || found > all * .85f) return null;
            // without the thin strokes around it, unless there is nothing else (an eye drawn as a line)
            var thick = Open(eye, w, h, reach);
            return Count(thick) >= found * .3f ? thick : eye;
        }

        static int Count(bool[] map) { int n = 0; if (map != null) foreach (bool b in map) if (b) n++; return n; }

        static bool[] Look(byte[] c, bool[] skip, int w, int h, int limit, int radius)
        {
            int area = w * h;
            var skins = new List<(int r, int g, int b)>();
            var everywhere = new bool[area];
            for (int i = 0; i < area; i++) everywhere[i] = !skip[i];
            if (!Common(c, everywhere, out var skin)) return new bool[area];
            skins.Add(skin);
            bool[] best = null;
            for (int round = 0; round < 4; round++)
            {
                var differs = new bool[area];
                for (int i = 0; i < area; i++)
                {
                    if (skip[i]) continue;
                    int near = 255;
                    foreach (var s in skins)
                        near = Math.Min(near, Math.Max(Math.Abs(c[i * 3] - s.r), Math.Max(Math.Abs(c[i * 3 + 1] - s.g), Math.Abs(c[i * 3 + 2] - s.b))));
                    differs[i] = near > limit;
                }
                var thick = Open(differs, w, h, radius);
                var parts = Parts(thick, w, h);
                List<int> wide = null;
                var keep = new bool[area];
                foreach (var part in parts)
                {
                    bool skinToo = part.Count > .16f * area;
                    foreach (int i in part) if (i % w == 0 || i % w == w - 1) { skinToo = true; break; }
                    if (!skinToo) foreach (int i in part) keep[i] = true;
                    else if (wide == null || part.Count > wide.Count) wide = part;
                }
                int kept = Count(keep);
                if (best == null || kept > .001f * area) best = kept > 0 ? keep : thick;
                if (wide == null || wide.Count < .004f * area) break;
                var there = new bool[area];
                foreach (int i in wide) there[i] = true;
                if (!Common(c, there, out var next)) break;
                skins.Add(next);
            }
            return best;
        }

        // The most frequent colour (5 bits per channel) of the marked texels, averaged.
        static bool Common(byte[] c, bool[] at, out (int r, int g, int b) colour)
        {
            var count = new int[32768];
            int top = -1;
            for (int i = 0; i < at.Length; i++)
                if (at[i])
                {
                    int k = Key(c, i);
                    count[k]++;
                    if (top < 0 || count[k] > count[top]) top = k;
                }
            colour = default;
            if (top < 0) return false;
            long r = 0, g = 0, b = 0;
            for (int i = 0; i < at.Length; i++)
                if (at[i] && Key(c, i) == top) { r += c[i * 3]; g += c[i * 3 + 1]; b += c[i * 3 + 2]; }
            int n = count[top];
            colour = ((int)(r / n), (int)(g / n), (int)(b / n));
            return true;
        }

        static int Key(byte[] c, int i) => (c[i * 3] >> 3) << 10 | (c[i * 3 + 1] >> 3) << 5 | c[i * 3 + 2] >> 3;

        // Opening with a disc, then grown back by the disc within the original: thin strokes go, the shapes keep their edge.
        static bool[] Open(bool[] map, int w, int h, int radius)
        {
            var disc = new List<(int x, int y)>();
            for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                    if (x * x + y * y <= radius * radius) disc.Add((x, y));
            var core = new bool[map.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool all = map[y * w + x];
                    for (int k = 0; all && k < disc.Count; k++)
                    {
                        int px = x + disc[k].x, py = y + disc[k].y;
                        all = px >= 0 && py >= 0 && px < w && py < h && map[py * w + px];
                    }
                    core[y * w + x] = all;
                }
            for (int pass = 0; pass < 2; pass++)
            {
                var grown = new bool[map.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (core[y * w + x])
                            foreach (var d in disc)
                            {
                                int px = x + d.x, py = y + d.y;
                                if (px >= 0 && py >= 0 && px < w && py < h && map[py * w + px]) grown[py * w + px] = true;
                            }
                core = grown;
            }
            return core;
        }

        static List<List<int>> Parts(bool[] map, int w, int h)
        {
            var parts = new List<List<int>>();
            var seen = new bool[map.Length];
            var stack = new Stack<int>();
            for (int start = 0; start < map.Length; start++)
            {
                if (!map[start] || seen[start]) continue;
                var part = new List<int>();
                seen[start] = true;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(), x = i % w, y = i / w;
                    part.Add(i);
                    void Visit(int n) { if (map[n] && !seen[n]) { seen[n] = true; stack.Push(n); } }
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (y > 0) Visit(i - w);
                    if (y < h - 1) Visit(i + w);
                }
                parts.Add(part);
            }
            return parts;
        }

        /// <summary>The covered texels in red, in place: dark ones deep, bright ones light, so the pupil and the glint stay readable.
        /// cover null: the whole picture is eye. Alpha is kept.</summary>
        public static void Redden(byte[] rgba, byte[] cover)
        {
            for (int i = 0, p = 0; p + 3 < rgba.Length; i++, p += 4)
            {
                float a = cover == null ? 1f : cover[i] / 255f;
                if (a <= 0f) continue;
                float light = (rgba[p] * .3f + rgba[p + 1] * .59f + rgba[p + 2] * .11f) / 255f;
                Mix(ref rgba[p], 215 + 40 * light, a);
                Mix(ref rgba[p + 1], 75 * light, a);
                Mix(ref rgba[p + 2], 65 * light, a);
            }
        }

        static void Mix(ref byte to, float value, float a) => to = (byte)(to + (value - to) * a + .5f);

        /// <summary>The emission mask of the covered texels: red = coverage, as the game's shader reads it; the rest is left at the
        /// values that switch nothing on (green, its rim and specular mask, full).</summary>
        public static byte[] Mask(byte[] cover, int texels)
        {
            var mask = new byte[texels * 4];
            for (int i = 0; i < texels; i++)
            {
                mask[i * 4] = cover == null ? (byte)255 : cover[i];
                mask[i * 4 + 1] = mask[i * 4 + 2] = mask[i * 4 + 3] = 255;
            }
            return mask;
        }

        /// <summary>A sheet that lies over a second layer is clear where the eyeball shows through: that is the eye.</summary>
        public static byte[] Holes(byte[] rgba)
        {
            var cover = new byte[rgba.Length / 4];
            for (int i = 0; i < cover.Length; i++) cover[i] = (byte)(255 - rgba[i * 4 + 3]);
            return cover;
        }
    }
}
