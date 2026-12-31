// The in-player converter: the symbols of Mega Evolution, Z-Power, Ultra Burst and Terastallization for the battle's move list, as the games
// show them at their own battle buttons. NOT shipped pictures: they come from the player's games, put together the way the games' layouts do
// it (which part is mirrored, where one lies on another, which colours tint it).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class GimmickIcons
    {
        /// <summary>NatDex/icons/gimmick_NAME.png: mega, z, ultra, tera and tera_type_00 to 18 (the games' type numbers; 18 is Stellar), and
        /// NAME_off for one that cannot be used now, where the game has a picture for that. A symbol whose game is not there is left out, the menu
        /// then shows the word alone.</summary>
        internal const string Prefix = "gimmick_";

        const int Stellar = 18, StellarFile = 99;

        internal static void Import(TrinityArchive za, TrinityArchive violet, string ultra, string letsGo, string folder, Action<string> say)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            void Write(string name, TrinityTexture image)
            {
                if (!names.Add(name)) return;
                Directory.CreateDirectory(folder);
                NatDexItems.Png(Path.Combine(folder, Prefix + name + ".png"), image);
            }
            // Both states cut alike, so that the symbol does not move when it lights up.
            void Pair(string name, TrinityTexture lit, TrinityTexture unlit)
            {
                if (names.Contains(name)) return;
                var both = unlit == null ? new[] { lit } : new[] { lit, unlit };
                var cut = Trim(both);
                Write(name, cut[0]);
                if (unlit != null) Write(name + "_off", cut[1]);
            }
            void From(string game, string what, bool there, Action draw)
            {
                if (!there) return;
                int before = names.Count;
                try { draw(); }
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e)) { SourceFiles.Left(say, what, e); }
                if (names.Count > before) say?.Invoke($"Battle symbols from {game}: {string.Join(", ", names.Skip(before))}.");
            }

            From("Legends Z-A", "the Mega Evolution symbol", za != null, () =>
            {
                // The mark as the large plate has it (brightness and transparency; around the mark a glow, which is dark), the button's colours.
                var mark = Open(za, "ui/data/btl_app/btl_app_pokeplate_last_00.arc")("hud_spmg_icon_mark_00");
                var colours = Open(za, "ui/data/btl_app/btl_app_gauge_00.arc")("btl_app_color_mark_00");
                var shape = Mask(mark, (r, g) => Math.Min(r, g));
                Pair("mega", Coloured(shape, colours, -10, 210), Plain(shape));
            });
            From("Ultra Sun/Moon", "the symbols of Z-Power and Ultra Burst", !string.IsNullOrEmpty(ultra), () =>
            {
                byte[] menu = UltraEffects.BattleMenu(ultra);
                if (menu == null) return;
                TrinityTexture Part(string name) => MegaItems.Flim(MegaItems.Member(menu, "timg/" + name + ".bflim"));
                // The emblem is part of the button's drawing; its shape (one half, mirrored) is what lights up over it when it is chosen.
                Pair("z", Emblem(Part("Grpfont_Battle_Zenryoku"), Mirror(Part("Battle_Z_Effect_11"), false), 0.9, -4, 6), null);
                Pair("ultra", Mirror(Part("battle_buttonBG_UB_04"), true), Mirror(Part("battle_buttonBG_UB_03"), true));
                Pair("mega", Part("BG_Logo_Mega"), null);
            });
            string arc = letsGo == null ? null : Path.Combine(letsGo, "app/battle/bin/battle_skill_00.arc");
            From("Let's Go", "the Mega Evolution symbol", arc != null && !names.Contains("mega"), () =>
            {
                var read = Textures(File.ReadAllBytes(arc), SourceFiles.Place(arc));
                var shape = Mask(read("grpfont_battle_megaButton_bg_01"), (r, _) => r);
                // (what changes there when it is chosen is the button behind it)
                Pair("mega", Coloured(shape, read("grpfont_battle_megaButton_bg_02"), -15, 255), null);
            });
            From("Scarlet/Violet", "the symbols of Terastallization", violet != null, () =>
            {
                var gem = Open(violet, "appli/data/btl_app/btl_app_info_pokelist_00.arc")("icon_gem_01");
                var grey = Open(violet, "appli/data/btl_app/btl_app_list_skill_00.arc")("icon_gem_00");
                Pair("tera", gem, Tinted(grey, 160, 255));
            });
            From("Scarlet/Violet", "the symbols of the Tera Types", violet != null, () =>
            {
                const string types = "appli/data/icon_type/type_dummy.arc";
                var all = MegaItems.Combined(MegaItems.Member(violet.Read(types), "timg/__Combined.bntx"));
                for (int type = 0; type <= Stellar; type++)
                {
                    string start = $"grptxt_icon_type_gem_{(type == Stellar ? StellarFile : type):D2}_";
                    string name = all.Keys.SingleOrDefault(k => k.StartsWith(start, StringComparison.Ordinal) && k.EndsWith("_color_00", StringComparison.Ordinal));
                    if (name == null && type == Stellar) break;      // (a game from before the Stellar type)
                    if (name == null) throw new InvalidDataException("No picture " + start + " in " + types);
                    Write($"tera_type_{type:D2}", all[name]());
                }
            });
        }

        static Func<string, TrinityTexture> Open(TrinityArchive game, string file) => Textures(game.Read(file), file);

        static Func<string, TrinityTexture> Textures(byte[] layout, string place)
        {
            var all = MegaItems.Combined(MegaItems.Member(layout, "timg/__Combined.bntx"));
            return name => all.TryGetValue(name, out var image) ? image() : throw new InvalidDataException("No picture " + name + " in " + place);
        }

        // ---- what the layouts do with their pictures ----

        static TrinityTexture Each(int width, int height, Func<int, int, (double r, double g, double b, double a)> colour)
        {
            var pixels = new byte[width * height * 4];
            byte B(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);
            for (int y = 0, to = 0; y < height; y++)
                for (int x = 0; x < width; x++, to += 4)
                {
                    var c = colour(x, y);
                    if (B(c.a) == 0) continue;
                    pixels[to] = B(c.r); pixels[to + 1] = B(c.g); pixels[to + 2] = B(c.b); pixels[to + 3] = B(c.a);
                }
            return new TrinityTexture(width, height, pixels);
        }

        /// <summary>A white picture whose transparency is made of an image's first two channels.</summary>
        internal static TrinityTexture Mask(TrinityTexture image, Func<byte, byte, byte> alpha) => Each(image.Width, image.Height, (x, y) =>
        {
            int at = (y * image.Width + x) * 4;
            return (255, 255, 255, alpha(image.Pixels[at], image.Pixels[at + 1]));
        });

        /// <summary>A symbol that waits, as Legends Z-A has it: white, and a fifth see-through.</summary>
        internal static TrinityTexture Plain(TrinityTexture shape) => Each(shape.Width, shape.Height, (x, y) =>
            (255, 255, 255, shape.Pixels[(y * shape.Width + x) * 4 + 3] * 204 / 255d));

        /// <summary>A shape in the colours of a strip that runs down it: turned by some degrees and half as fast as the shape is high.</summary>
        internal static TrinityTexture Coloured(TrinityTexture shape, TrinityTexture strip, double degrees, int brightness)
        {
            double sin = Math.Sin(degrees * Math.PI / 180), cos = Math.Cos(degrees * Math.PI / 180);
            return Each(shape.Width, shape.Height, (x, y) =>
            {
                double u = (x + .5) / shape.Width - .5, v = (y + .5) / shape.Height - .5;
                double row = Math.Clamp((sin * u + cos * .5 * v + .5) * strip.Height - .5, 0, strip.Height - 1);
                int low = (int)row, high = Math.Min(low + 1, strip.Height - 1);
                double C(int c) => (strip.Pixels[low * strip.Width * 4 + c] * (1 - row + low) + strip.Pixels[high * strip.Width * 4 + c] * (row - low)) * brightness / 255;
                return (C(0), C(1), C(2), shape.Pixels[(y * shape.Width + x) * 4 + 3]);
            });
        }

        /// <summary>A picture of brightness (red) and transparency (green) between two greys.</summary>
        internal static TrinityTexture Tinted(TrinityTexture image, int dark, int bright) => Each(image.Width, image.Height, (x, y) =>
        {
            int at = (y * image.Width + x) * 4;
            double grey = dark + (bright - dark) * image.Pixels[at] / 255d;
            return (grey, grey, grey, image.Pixels[at + 1]);
        });

        /// <summary>The whole of a picture that is kept as its left half, or as its upper left quarter.</summary>
        internal static TrinityTexture Mirror(TrinityTexture part, bool quarter)
        {
            int width = part.Width * 2, height = quarter ? part.Height * 2 : part.Height;
            return Each(width, height, (x, y) =>
            {
                int at = ((y < part.Height ? y : height - 1 - y) * part.Width + (x < part.Width ? x : width - 1 - x)) * 4;
                return (part.Pixels[at], part.Pixels[at + 1], part.Pixels[at + 2], part.Pixels[at + 3]);
            });
        }

        /// <summary>What lies under a shape on a button (the shape's middle is `right` and `up` of the button's, its size `scale`), on a
        /// picture as large as the button.</summary>
        internal static TrinityTexture Emblem(TrinityTexture button, TrinityTexture shape, double scale, double right, double up)
        {
            double Cover(int x, int y)
            {
                double u = (x + .5 - button.Width / 2d - right) / scale + shape.Width / 2d - .5, v = (y + .5 - button.Height / 2d + up) / scale + shape.Height / 2d - .5;
                int left = (int)Math.Floor(u), top = (int)Math.Floor(v);
                double sum = 0;
                for (int i = 0; i < 4; i++)
                {
                    int px = left + (i & 1), py = top + (i >> 1);
                    if ((uint)px < shape.Width && (uint)py < shape.Height)
                        sum += shape.Pixels[(py * shape.Width + px) * 4 + 3] * (1 - Math.Abs(u - px)) * (1 - Math.Abs(v - py));
                }
                return sum;
            }
            return Each(button.Width, button.Height, (x, y) =>
            {
                int at = (y * button.Width + x) * 4;
                return (button.Pixels[at], button.Pixels[at + 1], button.Pixels[at + 2], button.Pixels[at + 3] * Cover(x, y) / 255);
            });
        }

        /// <summary>Pictures of one size without the empty edge around all of them, on a square.</summary>
        internal static TrinityTexture[] Trim(params TrinityTexture[] images)
        {
            const int seen = 8;
            int width = images[0].Width, height = images[0].Height, left = width, top = height, right = -1, bottom = -1;
            if (images.Any(i => i.Width != width || i.Height != height)) throw new InvalidDataException("The states of a symbol differ in size");
            foreach (var image in images)
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        if (image.Pixels[(y * width + x) * 4 + 3] >= seen)
                        {
                            left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                        }
            if (right < 0) throw new InvalidDataException("An empty symbol");
            int side = Math.Max(right - left, bottom - top) + 3, dx = left - (side - (right - left + 1)) / 2, dy = top - (side - (bottom - top + 1)) / 2;
            return images.Select(image => Each(side, side, (x, y) =>
            {
                int px = x + dx, py = y + dy, at = (py * width + px) * 4;
                return (uint)px < width && (uint)py < height ? (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2], image.Pixels[at + 3]) : (0d, 0d, 0d, 0d);
            })).ToArray();
        }
    }
}
