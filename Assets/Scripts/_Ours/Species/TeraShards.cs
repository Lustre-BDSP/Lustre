#if !SWITCH
// National Dex: Tera Shards. Fifty of a type change a Pokemon's own Tera type (TeraTypes) to it. Won raids give them; they lie in a pocket of their own
// (Mega.GimmickBag) and are used from the Bag like the items that change a form (FormItems). Only in Luminescent, and only with names and pictures from the
// player's Scarlet or Violet (PcConvert.TeraShards): the item rows are made here as the game takes in its own, nothing of the import's tables is changed.
// They cannot be sold, tossed or held, as the game's important items.
using System;
using System.Collections.Generic;
using Dpr.Message;
using PcPlatform;
using Pml.PokePara;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace NatDex
{
    public static class TeraShards
    {
        public const int PerChange = 50, Most = 999;
        const int Like = 632;                       // the Shiny Charm: a key item
        const int AsksForPokemon = 15;              // field_func of the items that change a form
        // The shards by the types' numbers, Stellar last: the order of the pocket. (Violet numbers its shards in an order of its own.)
        static readonly int[] s_items = { 1862, 1868, 1871, 1869, 1870, 1874, 1873, 1875, 1878, 1863, 1864, 1866, 1865, 1872, 1867, 1876, 1877, 1879, 2549 };

        static int Place(int type) => type == TeraBattle.Stellar ? 18 : type;
        /// <summary>The shard of a type (TeraBattle.Stellar too).</summary>
        public static int Item(int type) => s_items[Place(type)];
        /// <summary>The type of a shard, -1 for any other item.</summary>
        public static int TypeOf(int item) => Array.IndexOf(s_items, item) is var i && i == 18 ? TeraBattle.Stellar : i;

        // ---- the files

        static string s_from;
        static readonly Dictionary<(string language, string table, int item), string> s_texts = new Dictionary<(string, string, int), string>();
        static readonly HashSet<int> s_named = new HashSet<int>();

        static void Load()
        {
            string path = Lumi.LumiMode.On && ZukanFormEx.Active ? PcMods.ModFilePath("NatDex/tera_shards.tsv") : null;
            if (path == s_from) return;
            s_from = path;
            s_texts.Clear();
            s_named.Clear();
            if (path == null) return;
            try
            {
                foreach (string line in File.ReadAllText(path).Split('\n'))
                {
                    var f = line.TrimEnd('\r').Split('\t');
                    if (f.Length != 4 || !int.TryParse(f[2], out int item) || TypeOf(item) < 0) continue;
                    s_texts[(f[0], f[1], item)] = f[3].Replace("\\n", "\n");
                    if (f[1] == "itemname") s_named.Add(item);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Tera] the shards were not read: " + e.Message); s_texts.Clear(); s_named.Clear(); }
        }

        /// <summary>This National Dex has them.</summary>
        public static bool Present { get { Load(); return s_named.Count > 0; } }
        /// <summary>The shards there are, in the pocket's order (one from an older Violet lacks the Stellar one).</summary>
        internal static IEnumerable<int> Items { get { Load(); foreach (int item in s_items) if (s_named.Contains(item)) yield return item; } }

        /// <summary>The pocket is there: while Terastallization is on, with at least one of them.</summary>
        internal static bool Shown
        {
            get
            {
                if (!Present || !PcGameOptions.On(PcGameOptions.TeraKey)) return false;
                foreach (int item in Items) if (Have(item) > 0) return true;
                return false;
            }
        }
        static int Have(int item) => ItemWork.GetItemInfo(item) is { } i && i.Id == item ? i.count : 0;

        // ---- the item table and its texts

        /// <summary>Before the Bag's lists are built (GimmickBag.Table): their rows.</summary>
        internal static void Table()
        {
            var table = global::Pml.PmlUse.Instance?.Lumi_itemPrmTotal;
            if (table?.Item == null || !Present) return;
            var like = Array.Find(table.Item, r => r != null && r.no == Like);
            if (like == null) return;
            var all = new List<global::XLSXContent.ItemTable.SheetItem>(table.Item);
            foreach (int item in Items)
            {
                if (all.Exists(r => r != null && r.no == item)) continue;
                var row = JsonUtility.FromJson<global::XLSXContent.ItemTable.SheetItem>(JsonUtility.ToJson(like));
                row.no = (short)item;
                row.iconid = PcConvert.MegaItems.Picture + item;
                row.sort = (byte)(Array.IndexOf(s_items, item) + 1);
                row.price = row.bp_price = 0;
                row.field_func = AsksForPokemon;
                row.fld_pocket = Mega.GimmickBag.Shards;
                all.Add(row);
            }
            table.Item = all.ToArray();
        }

        /// <summary>As the game takes in a file of texts ("english_ss_itemname"): their lines. The game finds a line by its place in the file.</summary>
        internal static void Texts(MsbtData data, string file)
        {
            int at = file == null ? -1 : file.IndexOf("_ss_item", StringComparison.OrdinalIgnoreCase);
            if (at < 0 || data?.labelDataArray == null || data.labelDataArray.Length <= Like || !Present) return;
            string language = file.Substring(file.LastIndexOf('/', at) + 1, at - file.LastIndexOf('/', at) - 1).ToLowerInvariant(), table = file.Substring(at + 4).ToLowerInvariant();
            if (table.IndexOf('.') is var dot && dot >= 0) table = table.Substring(0, dot);
            if (!table.StartsWith("itemname", StringComparison.Ordinal) && table != "iteminfo") return;
            var old = data.labelDataArray;
            var lines = old;
            foreach (int item in Items)
            {
                if (!s_texts.TryGetValue((language, table, item), out string text) && !s_texts.TryGetValue((language, "itemname", item), out text)) continue;
                if (lines.Length <= item)
                {
                    int from = lines.Length;
                    Array.Resize(ref lines, item + 1);
                    for (int i = from; i <= item; i++) lines[i] = RiftItem.Blank(old[Like], i, "");
                }
                else if (ReferenceEquals(lines, old)) lines = (LabelData[])old.Clone();
                lines[item] = RiftItem.Blank(old[Like], item, (table == "iteminfo" ? "ITEMINFO_" : "ITEMNAME_") + item);
                lines[item].wordDataArray = RiftItem.Words(text, 1000);
            }
            data.labelDataArray = lines;
        }

        // ---- giving

        /// <summary>Puts so many of a type into the Bag, as many as there is room for. What was put in.</summary>
        internal static int Give(int type, int count)
        {
            if (!Present || !s_named.Contains(Item(type))) return 0;
            int put = Math.Min(count, Most - Have(Item(type)));
            if (put <= 0) return 0;
            ItemWork.AddItem(Item(type), put);
            return put;
        }

        static readonly List<string> s_told = new List<string>();

        /// <summary>A raid was won against a Terastallized boss (RaidBattle.AfterBattle, with the catch): the same for everybody in it.</summary>
        internal static void Won(int type, RaidTable.Difficulty difficulty)
        {
            if (!TeraTypes.On || type < 0) return;
            bool hard = difficulty == RaidTable.Difficulty.Hard;
            Reward(type, hard ? 25 : 10);
            if (hard) Reward(TeraBattle.Stellar, 5);
        }

        /// <summary>A wild Terastallized Pokemon was caught or beaten (TeraWildBattle): the same for each of a team.</summary>
        internal static void WildWon(int type) => Reward(type, TeraWildRules.Shards(type));

        static void Reward(int type, int count)
        {
            int put = Give(type, count);
            PcConfig.Log("TERA SHARDS: " + put + " of " + count + ", type " + type);
            if (put <= 0) return;
            PcTest.Probe("tera_shards_" + type + "_" + put);
            s_told.Add(ItemWork.GetItemInfo(Item(type)).Name + " ×" + put);
        }

        /// <summary>The field, while the player walks about freely (GimmickBag.Tick): what the battle gave.</summary>
        internal static void Tick()
        {
            if (s_told.Count == 0) return;
            Mega.FantinaGift.Show(string.Join("  +  ", s_told));
            s_told.Clear();
        }
        internal static void Forget() => s_told.Clear();

        // ---- using fifty (FormItems)

        /// <summary>Why this shard cannot change this Pokemon, in the player's language; null: it can. An egg has the game's own sentence (FormItems).</summary>
        internal static string Refusal(PokemonParam p, int item)
        {
            int type = TypeOf(item);
            if (!TeraTypes.On) return PcStartMenuWords.W("Tera Shards work while the option Terastallization is set to “Each Pokémon's own”.");
            if (!TeraTypes.CanChange(p) || !TeraTypes.Stored(p).MayWrite) return PcStartMenuWords.W("The Tera Type of {0} cannot be changed.", p.GetNickName());
            if (TeraTypes.Of(p) == type) return PcStartMenuWords.W("{0} already has the Tera Type {1}.", p.GetNickName(), TeraTypes.Word(type));
            int have = Have(item);
            return have < PerChange ? PcStartMenuWords.W("A change of the Tera Type takes {0} of these shards. You have {1}.", PerChange, have) : null;
        }

        internal static string Question(PokemonParam p, int item) =>
            PcStartMenuWords.W("Change {0}'s Tera Type from {1} to {2}? This uses {3} shards.", p.GetNickName(), TeraTypes.Word(TeraTypes.Of(p)), TeraTypes.Word(TypeOf(item)), PerChange);
        internal static string Changed(PokemonParam p) => PcStartMenuWords.W("{0}'s Tera Type is now {1}!", p.GetNickName(), TeraTypes.Word(TeraTypes.Of(p)));

        /// <summary>The change and its price, both or neither.</summary>
        internal static bool Change(PokemonParam p, int item)
        {
            if (Refusal(p, item) != null || !TeraTypes.Set(p, TypeOf(item))) return false;
            ItemWork.SubItem(item, PerChange);
            PcTest.Probe("tera_shard_used_" + TypeOf(item));
            return true;
        }
    }
}
#endif
