// PC platform layer: the Bag's items of the transformations: Mega Stones and orbs, Z-Crystals and the two rings.
//
// Luminescent's item table keeps a row with a name and texts for every item up to Sword and Shield's, most of these switched off. The import turns
// on the ones its rules know, gives them the two pockets of their own and a picture (the stones Legends Z-A's, crystals and rings Luminescent's
// own), and names the pockets with the words Legends Z-A and Ultra Sun use for theirs. What the player gets of them is the game side's (MegaTable reads the rows Write adds).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal sealed class MegaItems
    {
        internal const int MegaRing = 696, ZPowerRing = 933;
        /// <summary>fld_pocket of the two pockets; the game's own end with 8 (Key Items), 9 is none.</summary>
        internal const int KeyPocket = 8, StonePocket = 10, CrystalPocket = 11;
        /// <summary>The pockets' names: a label of the game's pocket table (ss_bag_pocket) with the pocket's number.</summary>
        internal const string PocketLabel = "SS_bag_pocket_0";
        /// <summary>An imported picture is item_(this + the item's number in its own game): the game asks its sprite atlas for item_(iconid) first
        /// and for the mod's pictures only when that has none, and the atlas holds small drawings of most stones.</summary>
        internal const int Picture = 10000;

        /// <summary>Stones and orbs in the order of their Pokemon, each item once, in the numbers of the games they come from.</summary>
        internal readonly List<int> Stones;
        internal readonly List<int> Crystals;
        /// <summary>The stones and orbs that got a picture.</summary>
        internal readonly HashSet<int> Pictured = new();

        internal MegaItems(IEnumerable<MegaRule> rules, IEnumerable<UltraEffects.Signature> signatures, bool typeCrystals)
        {
            var all = rules.Where(r => r.Item != 0).ToList();
            Stones = all.Where(r => !r.Ultra).OrderBy(r => r.Primal).ThenBy(r => r.Species).ThenBy(r => r.To).Select(r => r.Item).Distinct().ToList();
            Crystals = all.Where(r => r.Ultra).Select(r => r.Item).Concat((signatures ?? Array.Empty<UltraEffects.Signature>()).Select(z => z.Item))
                .Concat(typeCrystals ? Enumerable.Range(776, 18) : Array.Empty<int>()).Distinct().OrderBy(i => i).ToList();
        }

        /// <summary>The item numbers the player's Bag needs beside the transformations' own rows, for mega_table.tsv.</summary>
        internal void Write(TextWriter table)
        {
            if (Crystals.Count == 0) return;
            table.WriteLine($"zring\t0\t0\t0\t{ZPowerRing}\t0");
            foreach (int item in Crystals) table.WriteLine($"crystal\t0\t0\t0\t{item}\t0");
        }

        // ---- the item table ----

        static int Number(Row row, string key) => Convert.ToInt32(row[key]);

        static void TurnOn(Row row) => row["flags0"] = Convert.ToUInt32(row["flags0"]) & 0x7fffffffu;

        /// <summary>slot: where a stone only Legends Z-A has lies in this table (the item's own number for all others).</summary>
        internal void Apply(List<object> items, Func<int, int> slot)
        {
            Row Own(int number)
            {
                if (number >= items.Count || Number((Row)items[number], "no") != number) throw new InvalidDataException("No item slot for " + number);
                return (Row)items[number];
            }
            // The rings lie in no pocket in this table; theirs is that of the other key items.
            var key = Own(428);
            foreach (int ring in Crystals.Count > 0 ? new[] { MegaRing, ZPowerRing } : new[] { MegaRing })
            {
                var row = Own(ring);
                if (Number(row, "type") != Number(key, "type")) throw new InvalidDataException("No ring in item slot " + ring);
                row["fld_pocket"] = KeyPocket;
                TurnOn(row);
            }
            var held = Own(270);
            void Hold(int item, int pocket, int place)
            {
                int number = slot(item);
                var row = Own(number);
                if (number != item)
                {
                    if ((Convert.ToUInt32(row["flags0"]) & 0x80000000u) == 0) throw new InvalidDataException("Occupied Mega Stone slot " + number);
                    items[number] = row = new Row(Own(659)) { ["no"] = number, ["iconid"] = Picture + item };
                }
                TurnOn(row);
                row["type"] = held["type"];
                row["battle_func"] = held["battle_func"];
                row["fld_pocket"] = pocket;
                row["price"] = row["bp_price"] = 0;                 // (nobody buys what nobody sells)
                row["sort"] = place;                                // (255 in all of them: "by type" would leave them as they came)
                if (Pictured.Contains(item)) row["iconid"] = Picture + item;
            }
            for (int i = 0; i < Stones.Count; i++) Hold(Stones[i], StonePocket, Math.Min(i + 1, 255));
            for (int i = 0; i < Crystals.Count; i++)
            {
                Hold(Crystals[i], CrystalPocket, i + 1);
                ((Row)items[Crystals[i]])["iconid"] = Drawing(Crystals[i]);
            }
        }

        // ---- the pictures ----

        /// <summary>The icon in Luminescent's atlas that shows a Z-Crystal large and with its sign. A crystal is two items in Ultra Sun, the key item in
        /// the Bag and the small one a Pokemon holds; here the held one is in the Bag, so it takes the key item's drawing. The atlas numbers three of
        /// the pairs the other way round, and the rows of the held Solganium Z and the five after it name Tera Shards.</summary>
        internal static int Drawing(int crystal) => crystal switch
        {
            >= 776 and <= 794 => crystal + 31, >= 798 and <= 806 => crystal + 28, 836 or >= 921 and <= 923 => crystal, >= 924 and <= 926 => crystal + 6,
            _ => throw new InvalidDataException("No Z-Crystal: " + crystal)
        };

        /// <summary>Which picture of Ultra Sun's item icons (a/0/6/1) a stone or orb has; the game keeps the list in its program.</summary>
        internal static int UltraIcon(int item) => item switch
        {
            534 or 535 => item - 127, >= 656 and <= 685 => item - 135, >= 752 and <= 764 or >= 767 and <= 770 => item - 146, _ => -1
        };

        /// <summary>Draws the stones and orbs: from Legends Z-A (160 pixels). A player without it gets those of the older games: Ultra Sun's pixel
        /// drawings, Sword and Shield's (the same with a white rim), or the few Let's Go has. One no game has a picture of keeps the atlas' own.</summary>
        internal void Pictures(TrinityArchive za, string ultra, string shield, string letsGo, string folder, Func<int, int> slot, Action<string> say)
        {
            var from = new Dictionary<string, int>();
            void Take(int item, string game, TrinityTexture image)
            {
                if (image == null || !Pictured.Add(item)) return;
                Directory.CreateDirectory(folder);
                NatDexItems.Png(Path.Combine(folder, $"item_{Picture + item}.png"), image);
                from[game] = from.GetValueOrDefault(game) + 1;
            }
            foreach (int item in Stones)
            {
                string key = $"ui/tex/icon_item/item_{item:D4}/item_{item:D4}.bntx";
                if (za != null && za.Has(key)) Take(item, "Legends Z-A", NatDexItems.Picture("icons of Mega Stones", "Legends Z-A: " + key, () => za.Read(key), say));
                else if (za != null && slot(item) != item) say?.Invoke("Legends Z-A has no picture of item " + item + ".");
            }
            int[] Open() => Stones.Where(i => !Pictured.Contains(i)).ToArray();
            void Drawings(string game, int times, Func<Func<int, TrinityTexture>> open)
            {
                if (Open().Length == 0) return;
                try
                {
                    var read = open();
                    if (read != null) foreach (int item in Open()) Take(item, game, read(item) is { } image ? Enlarge(image, times) : null);
                }
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e)) { SourceFiles.Left(say, "icons of Mega Stones", e); }
            }
            Drawings("Ultra Sun/Moon", 4, () => UltraEffects.ItemIcons(ultra) is { } icon
                ? item => UltraIcon(item) is >= 0 and var at ? Flim(icon(at)) : null : null);
            string icons = shield == null ? null : Path.Combine(shield, "romfs", "bin", "appli", "icon_item");
            if (icons != null)
                Drawings("Sword/Shield", 2, () => item =>
                {
                    string file = Path.Combine(icons, $"item_{item:D4}.bntx");
                    return File.Exists(file) ? NatDexItems.Picture("icons of Mega Stones", SourceFiles.Place(file), () => File.ReadAllBytes(file), say) : null;
                });
            string arc = letsGo == null ? null : Path.Combine(letsGo, "app/icon_item/itemdummy.arc");
            if (arc != null)
                Drawings("Let's Go", 4, () =>
                {
                    byte[] bytes = File.ReadAllBytes(arc);
                    try
                    {
                        var drawings = Combined(Member(bytes, "timg/__Combined.bntx"));
                        return item => drawings.TryGetValue($"item_{item:D4}", out var image) ? image() : null;
                    }
                    catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(SourceFiles.Place(arc), e); }
                });
            foreach (var (game, count) in from.OrderByDescending(f => f.Value).Select(f => (f.Key, f.Value)))
                say?.Invoke($"Item pictures from {game}: {count} of the Mega Stones and orbs.");
            var plain = Open();
            if (plain.Length > 0) say?.Invoke("Mega Stones that keep the game's own small picture: " + string.Join(",", plain));
        }

        /// <summary>Each pixel n by n times: these are pixel drawings, and the Bag shows them larger than they are.</summary>
        internal static TrinityTexture Enlarge(TrinityTexture image, int n)
        {
            var pixels = new byte[image.Pixels.Length * n * n];
            for (int y = 0; y < image.Height * n; y++)
                for (int x = 0; x < image.Width * n; x++)
                    Buffer.BlockCopy(image.Pixels, (y / n * image.Width + x / n) * 4, pixels, (y * image.Width * n + x) * 4, 4);
            return new TrinityTexture(image.Width * n, image.Height * n, pixels);
        }

        /// <summary>A 3DS layout picture (BFLIM): in tiles of eight by eight, its rows along the screen's height, so turned by a quarter or mirrored
        /// over the diagonal. The formats of the icons and the battle menu: RGB5A1, ETC1 with transparency, brightness and transparency or
        /// transparency alone in four bits.</summary>
        internal static TrinityTexture Flim(byte[] file)
        {
            int size = file.Length - 40;
            if (size < 0 || Encoding.ASCII.GetString(file, size, 4) != "FLIM") throw new InvalidDataException("Not a layout picture");
            int width = BitConverter.ToUInt16(file, size + 28), height = BitConverter.ToUInt16(file, size + 30), format = file[size + 34], turn = file[size + 35];
            int bits = format switch { 2 or 11 => 8, 7 => 16, 13 => 4, _ => 0 };
            int Stored(int side) { int power = 8; while (power < side) power *= 2; return power; }
            int across = Stored(height), down = Stored(width);
            if (width == 0 || height == 0 || bits == 0 || turn is not (4 or 8) || (long)across * down * bits / 8 != size)
                throw new InvalidDataException("Unexpected layout picture format");
            var pixels = new byte[width * height * 4];
            void Set(int x, int y, int r, int g, int b, int a)
            {
                int row = turn == 4 ? across - 1 - x : x, to = (row * width + y) * 4;
                if (row >= height || y >= width || a == 0) return;
                pixels[to] = (byte)r; pixels[to + 1] = (byte)g; pixels[to + 2] = (byte)b; pixels[to + 3] = (byte)a;
            }
            if (format == 11)
            {
                var block = new byte[8];
                for (int i = 0; i < size / 16; i++)
                {
                    // four blocks a tile; in each the transparency, column by column, and then the colours, the last byte first
                    int left = i / 4 % (across / 8) * 8 + (i & 1) * 4, top = i / 4 / (across / 8) * 8 + (i >> 1 & 1) * 4;
                    for (int k = 0; k < 8; k++) block[k] = file[i * 16 + 15 - k];
                    var colours = Etc.Decode(block, 0, 4, 4, Etc.ETC_RGB4);
                    for (int k = 0; k < 16; k++)
                    {
                        int x = k / 4, y = k % 4, at = (y * 4 + x) * 4;
                        Set(left + x, top + y, colours[at], colours[at + 1], colours[at + 2], (file[i * 16 + k / 2] >> 4 * (k & 1) & 15) * 17);
                    }
                }
                return new TrinityTexture(width, height, pixels);
            }
            for (int i = 0; i < across * down; i++)
            {
                // the pixels of a tile in Morton order
                int x = i / 64 % (across / 8) * 8 + (i & 1 | i >> 1 & 2 | i >> 2 & 4), y = i / 64 / (across / 8) * 8 + (i >> 1 & 1 | i >> 2 & 2 | i >> 3 & 4);
                if (format == 7)
                {
                    int value = BitConverter.ToUInt16(file, i * 2);
                    int Five(int shift) => (value >> shift & 31) * 255 / 31;
                    Set(x, y, Five(11), Five(6), Five(1), (value & 1) * 255);
                }
                else if (format == 2) { int light = (file[i] >> 4) * 17; Set(x, y, light, light, light, (file[i] & 15) * 17); }
                else Set(x, y, 255, 255, 255, (file[i / 2] >> 4 * (i & 1) & 15) * 17);
            }
            return new TrinityTexture(width, height, pixels);
        }

        /// <summary>A file in a SARC archive.</summary>
        internal static byte[] Member(byte[] sarc, string name)
        {
            if (sarc.Length < 32 || Encoding.ASCII.GetString(sarc, 0, 4) != "SARC") throw new InvalidDataException("Not a SARC archive");
            int count = BitConverter.ToUInt16(sarc, 26), names = 32 + 16 * count + 8, data = BitConverter.ToInt32(sarc, 12);
            for (int i = 0; i < count; i++)
            {
                int node = 32 + 16 * i, at = names + (BitConverter.ToInt32(sarc, node + 4) & 0xffffff) * 4;
                if (Encoding.ASCII.GetString(sarc, at, Math.Min(name.Length + 1, sarc.Length - at)) != name + "\0") continue;
                return sarc[(data + BitConverter.ToInt32(sarc, node + 8))..(data + BitConverter.ToInt32(sarc, node + 12))];
            }
            throw new InvalidDataException("No " + name + " in the archive");
        }

        /// <summary>The pictures of a texture file that holds many, by name ("item_0656^j": what follows the ^ is their format).</summary>
        internal static Dictionary<string, Func<TrinityTexture>> Combined(byte[] bntx)
        {
            var result = new Dictionary<string, Func<TrinityTexture>>(StringComparer.Ordinal);
            var mark = Encoding.ASCII.GetBytes("BRTI");
            for (int at = 0; ;)
            {
                int next = bntx.AsSpan(at).IndexOf(mark);
                if (next < 0) break;
                int header = at + next;
                at = header + 4;
                int name = checked((int)BitConverter.ToInt64(bntx, header + 96)), start = checked((int)BitConverter.ToInt64(bntx, checked((int)BitConverter.ToInt64(bntx, header + 112))));
                int end = checked(start + BitConverter.ToInt32(bntx, header + 80));
                result.TryAdd(Encoding.UTF8.GetString(bntx, name + 2, BitConverter.ToUInt16(bntx, name)).Split('^')[0], () => new TrinityTexture(bntx, header, start, end));
            }
            return result;
        }

        // ---- the pockets' names ----

        // Ultra Sun's names of its pockets: a message file of eight, the third is Z-Crystals.
        const int UltraPockets = 2, UltraCrystals = 2;

        /// <summary>The two pockets' names in a language, from Legends Z-A and Ultra Sun; without a game its pocket's label is not there.</summary>
        internal void PocketNames(List<object> labels, TrinityArchive za, string ultra, string language)
        {
            double width = MegaMessages.AverageWidth(labels.Cast<Row>());
            void Name(int pocket, ushort[] line)
            {
                string label = PocketLabel + pocket;
                if (line == null || line.Length == 0 || labels.Cast<Row>().Any(r => (string)r["labelName"] == label)) return;
                labels.Add(MegaMessages.ConvertLine(line, label, labels.Count, (Row)labels[0], width, plain: true, kana: language == "JPN"));
            }
            if (za != null && Stones.Count > 0)
                Name(StonePocket, NatDexLabels.Lines(za, "ik_message/dat/" + language + "/common/bag_pocket", null).GetValueOrDefault((10, -1)));
            int index = Array.FindIndex(MegaMessages.Languages, l => l.source == language);
            if (Crystals.Count == 0 || string.IsNullOrEmpty(ultra) || UltraEffects.UltraText(ultra, index, UltraPockets) is not { } text) return;
            if (BitConverter.ToUInt16(text, 2) != 8) throw new InvalidDataException("Unexpected Ultra Sun pocket names for " + language);
            Name(CrystalPocket, MegaMessages.Decode(text, UltraCrystals));
        }
    }
}
