#if !SWITCH
// National Dex: the Mega Stones, Primal orbs, Z-Crystals and the Z-Power Ring in the Bag, for as long as the story has no places for them, and the pocket of
// the Tera Shards (NatDex.TeraShards), which are won.
// - Giving: once the player walks about in a new game or a loaded save, whatever of them is nowhere (Bag, party, Boxes, Nursery, the partner
//   inside a fused Pokemon) comes into the Bag, silently, with one small notice. Not Gengarite and the Mega Ring: Fantina gives those.
// - Pockets: "Mega Stones" (10), "Z-Crystals" (11) and "Tera Shards" (12) after the game's own (0-8, 9 = none). The game's lists hold nine, so the item rows say
//   4 (Items) while it builds them, and Build moves the items over afterwards. Only the field's Bag shows the tabs.
// - The save: a game without the National Dex has no such items and would list them without names. Their number is therefore written into two
//   unused bytes of the item's own entry and its count as 0; loading with the National Dex puts it back, anything else leaves it alone.
// Stones and crystals wait for the imported Mega table (MegaTable.Present), not for the option "Mega Evolution"; the shards for their own files.
using System;
using System.Collections.Generic;
using Dpr.Item;
using Dpr.Message;
using PcPlatform;
using UnityEngine;

namespace Mega
{
    public static class GimmickBag
    {
        public const int Stones = 10, Crystals = 11, Shards = 12, Pockets = 13;
        const int None = 9, Items = 4, Treasures = 6;
        const int Gengarite = 656;
        const string PocketFile = "ss_bag_pocket";
        static readonly string[] Names = { "Mega Stones", "Z-Crystals", "Tera Shards" };       // (an import from before the labels, or without that game; the shards' is always ours)
        static string Label(int pocket) => "SS_bag_pocket_0" + pocket;          // as the import names them

        // the pocket of an item and its place in the default order
        static readonly Dictionary<int, (int pocket, int place)> s_items = new Dictionary<int, (int, int)>();

        static void Collect()
        {
            s_items.Clear();
            if (MegaTable.Present)
            {
                foreach (int item in MegaTable.Stones()) s_items[item] = (Stones, s_items.Count);
                foreach (int item in MegaTable.Crystals()) s_items[item] = (Crystals, s_items.Count);
            }
            foreach (int item in NatDex.TeraShards.Items) s_items[item] = (Shards, s_items.Count);
        }

        // An item the table of items has and uses (the game answers row 0 for any other).
        static bool Real(int item)
        {
            var info = item > 0 && item < ItemInfo.ItemSaveSize ? ItemWork.GetItemInfo(item) : null;
            return info != null && info.Id == item;
        }

        // ---------------------------------------------------------------- the pockets (m244)

        /// <summary>Before the Bag's lists are built (ItemWork.Create): the rows get a pocket the game has.</summary>
        public static void Table()
        {
            Collect();
            NatDex.TeraShards.Table();
            var rows = global::Pml.PmlUse.Instance?.Lumi_itemPrmTotal?.Item;
            if (rows == null) return;
            foreach (var row in rows)
            {
                if (row == null || row.fld_pocket <= None) continue;
                if (MegaTable.Present && !s_items.ContainsKey(row.no) && row.fld_pocket < Pockets) s_items[row.no] = (row.fld_pocket, s_items.Count);
                row.fld_pocket = Items;
            }
            MessageDataConstants.POCKET_NAME_LABEL_TABLE[Stones] = Label(Stones);
            MessageDataConstants.POCKET_NAME_LABEL_TABLE[Crystals] = Label(Crystals);
            MessageDataConstants.POCKET_NAME_LABEL_TABLE[Shards] = Label(Shards);
            MessageDataConstants.POCKET_ICON_CODE_TABLE[Shards] = MessageDataConstants.POCKET_ICON_CODE_TABLE[Items];
            MessageDataConstants.POCKET_ICON_CODE_TABLE[Stones] = MessageDataConstants.POCKET_ICON_CODE_TABLE[Items];
            MessageDataConstants.POCKET_ICON_CODE_TABLE[Crystals] = MessageDataConstants.POCKET_ICON_CODE_TABLE[Treasures];
        }

        /// <summary>After the Bag's lists are built (ItemWork.Create and EnableDummyWork): our pockets.</summary>
        public static void Build()
        {
            var work = ItemWork._instance;
            if (work == null || s_items.Count == 0 || Ready) return;
            var lists = new List<ItemInfo>[Pockets];
            work._categorizedItems.CopyTo(lists, 0);
            for (int i = work._categorizedItems.Length; i < Pockets; i++) lists[i] = new List<ItemInfo>();
            foreach (var pair in s_items)
            {
                if (!Real(pair.Key)) continue;
                var info = work._items[pair.Key];
                lists[(int)info.Category].Remove(info);
                info._categoryType = (ItemInfo.CategoryType)pair.Value.pocket;
                lists[pair.Value.pocket].Add(info);
            }
            work._categorizedItems = lists;
            for (int pocket = Stones; pocket < Pockets; pocket++)
            {
                lists[pocket].Sort((x, y) => { int c = x.SaveSortNumber.CompareTo(y.SaveSortNumber); return c != 0 ? c : Place(x).CompareTo(Place(y)); });
                Number(lists[pocket]);
            }
        }

        static bool Ready => ItemWork._instance?._categorizedItems != null && ItemWork._instance._categorizedItems.Length >= Pockets;

        static int Place(ItemInfo item) => s_items.TryGetValue(item.Id, out var at) ? at.place : int.MaxValue;

        // The places in the list as the save keeps them, for the items that have one.
        static void Number(List<ItemInfo> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].SaveSortNumber != ushort.MaxValue && list[i].SaveSortNumber != i) list[i].SaveSortNumber = (ushort)i;
        }

        /// <summary>ItemWork.SortItemInfosByCategory for our pockets (true: done). "Type" is the rows' sort number, or the Mega table's
        /// order where the rows have none. The shards keep the order of the types.</summary>
        public static bool Sort(int pocket, ItemInfo.SortType type)
        {
            if (pocket <= None) return false;
            if (!Ready || pocket >= Pockets || pocket == Shards) return true;
            var list = ItemWork._instance._categorizedItems[pocket];
            var names = new Dictionary<ItemInfo, string>();
            if (type == ItemInfo.SortType.Name)
                foreach (var item in list) names[item] = item.Name ?? "";
            list.Sort((x, y) =>
            {
                int c = type switch
                {
                    ItemInfo.SortType.Name => string.Compare(names[x], names[y], StringComparison.CurrentCulture),
                    ItemInfo.SortType.New => y.bIsNew.CompareTo(x.bIsNew),
                    ItemInfo.SortType.Favorite => y.bIsFavorite.CompareTo(x.bIsFavorite),
                    _ => 0,
                };
                if (c == 0) c = x.SortId.CompareTo(y.SortId);
                return c != 0 ? c : Place(x).CompareTo(Place(y));
            });
            ItemWork._instance._isShowWazaName = false;
            Number(list);
            return true;
        }

        /// <summary>Room for the last place in each of the pockets (every ItemListMemory).</summary>
        public static void Memory(ItemListMemory memory)
        {
            if (memory.Indexes.Length >= Pockets) return;
            memory.Indexes = new int[Pockets];
            memory.ScrollPositions = new float[Pockets];
        }

        /// <summary>The names of the pockets, by number, as BagItemPanel reads them.</summary>
        public static string[] Labels(string[] labels)
        {
            var all = new string[Pockets];
            for (int i = 0; i < all.Length; i++) all[i] = i < labels.Length ? labels[i] : i > None ? Label(i) : "";
            return all;
        }

        /// <summary>As the game takes in its pocket names: ours after them, where the import brought none.</summary>
        public static void Texts(MsbtData data, string file)
        {
            NatDex.TeraShards.Texts(data, file);
            if (data?.labelDataArray == null || data.labelDataArray.Length == 0 || file == null || !MegaTable.Present && !NatDex.TeraShards.Present ||
                file.IndexOf(PocketFile, StringComparison.OrdinalIgnoreCase) < 0) return;
            var old = data.labelDataArray;
            var like = Array.Find(old, l => l != null && l.labelName == "SS_bag_pocket_020") ?? old[0];
            var lines = new List<LabelData>(old);
            for (int i = 0; i < Names.Length; i++)
            {
                if (lines.Exists(l => l != null && l.labelName == Label(Stones + i))) continue;
                var line = NatDex.RiftItem.Blank(like, lines.Count, Label(Stones + i));
                line.wordDataArray = NatDex.RiftItem.Words(PcStartMenuWords.In((int)data.langID, Names[i]), 1000);
                lines.Add(line);
            }
            if (lines.Count > old.Length) data.labelDataArray = lines.ToArray();
        }

        /// <summary>The Bag's picture has no such pockets: Items and Treasures light up.</summary>
        public static Sprite[] Pictures(Sprite[] pockets)
        {
            if (pockets == null || pockets.Length <= Treasures || pockets.Length >= Pockets) return pockets;
            var all = new Sprite[Pockets];
            for (int i = 0; i < all.Length; i++) all[i] = pockets[i < pockets.Length ? i : i == Crystals ? Treasures : Items];
            return all;
        }

        // An event's "put it into the ... Pocket": its script knows the game's pockets only, so it is told Items, and the name put in after that
        // is the right one.
        static int s_said;
        public static void EventPocket(int item)
        {
            var info = Ready ? ItemWork.GetItemInfo(item) : null;
            s_said = info != null && (int)info.Category > None ? (int)info.Category : 0;
        }
        public static bool PocketName(int tag, int pocket)
        {
            int real = s_said;
            if (pocket != Items || real == 0) return false;
            s_said = 0;
            MessageWordSetHelper.SetPocketNameWord(tag, real);
            return true;
        }

        // ---------------------------------------------------------------- the two tabs

        const string TabName = "LustrePocket";

        /// <summary>UIBag.SetupBagItemPanel (before it): the field Bag's tabs, copies of the game's with our pictures, in front of
        /// the Key Items: those stay one step to the left of the first.</summary>
        public static void Tabs(global::Dpr.UI.UIBag bag)
        {
            var row = bag.bagItemPanel?.categoryButtonSelector?.buttonsParentTransform;
            if (row == null) return;
            var ours = new List<GameObject>();
            foreach (Transform t in row)
                if (t.name.StartsWith(TabName, StringComparison.Ordinal)) ours.Add(t.gameObject);
            var wanted = new List<int>();
            for (int pocket = Stones; Ready && pocket < Pockets; pocket++)
                if (pocket == Shards ? NatDex.TeraShards.Shown : MegaTable.Present) wanted.Add(pocket);
            string now = string.Join(",", wanted);
            // (the Bag remembers its tab by its place in the row: after a change it opens on the first)
            if (s_tabs != null && s_tabs != now) foreach (var memory in ItemWork._instance._itemListMemories) memory?.Reset();
            s_tabs = now;
            if (string.Join(",", ours.ConvertAll(t => t.name.Substring(TabName.Length))) == now) return;
            foreach (var tab in ours) UnityEngine.Object.DestroyImmediate(tab);
            if (row.childCount == 0) return;
            foreach (int pocket in wanted)
            {
                var tab = UnityEngine.Object.Instantiate(row.GetChild(0).gameObject, row, false);
                tab.name = TabName + pocket;
                tab.transform.SetSiblingIndex(row.childCount - 2);
                var button = tab.GetComponent<global::Dpr.UI.BagCategoryButton>();
                button.id = pocket;
                button.rectTransform = null;
                button.unSelectSprite = Draw(pocket, false);
                button.selectSprite = Draw(pocket, true);
            }
        }

        static string s_tabs;

        /// <summary>UIBag.SetupBagItemPanel (after it): with ours in it the tabs stand closer together; the battle's and the other short rows as ever.</summary>
        public static void Row(global::Dpr.UI.UIBag bag)
        {
            var row = bag.bagItemPanel?.categoryButtonSelector?.buttonsParentTransform;
            var layout = row != null ? row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>() : null;
            if (layout == null) return;
            int tabs = 0;
            bool more = false;
            foreach (Transform t in row)
                if (t.gameObject.activeSelf) { tabs++; more |= t.name.StartsWith(TabName, StringComparison.Ordinal); }
            // ten stand 45 apart and are 53 wide; the others share the same width
            float apart = more ? 450f / Math.Max(tabs, 9) : 60f, size = more ? Math.Min((apart + 8f) / 60f, 1f) : 1f;
            if (!s_spacing.HasValue) s_spacing = layout.spacing;
            layout.spacing = more ? apart - 60f : s_spacing.Value;
            foreach (Transform t in row) t.localScale = new Vector3(size, size, 1f);
        }
        static float? s_spacing;

        // Our own drawings in the manner of the game's tabs: a white card with a line drawing, red and framed when chosen.
        static readonly Sprite[] s_pictures = new Sprite[6];
        const int Side = 60, Fine = 3;
        static Sprite Draw(int pocket, bool chosen)
        {
            int at = (pocket - Stones) * 2 + (chosen ? 1 : 0);
            if (s_pictures[at] != null) return s_pictures[at];
            int n = Side * Fine;
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = TabName + at, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var pixels = new Color32[n * n];
            var line = chosen ? new Color(.988f, .282f, .263f) : new Color(.498f, .498f, .827f);
            var card = new Color(.957f, .957f, .957f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2((x + .5f) / Fine - Side * .5f, (y + .5f) / Fine - Side * .5f);
                    var shadow = chosen ? line : Color.black;
                    float body = Cover(Card(p, chosen ? 26f : 22f, chosen ? 6f : 3.5f));
                    float soft = Mathf.Clamp01(1f - Card(p + Vector2.up, chosen ? 26f : 22f, 5f) / 4f);
                    var color = Color.Lerp(chosen ? line : card, card, Cover(Card(p, 22f, 3.5f)));
                    color = Color.Lerp(color, line, Cover((pocket == Stones ? Stone(p) : pocket == Crystals ? Crystal(p) : Shard(p)) - 1.1f));
                    color.a = 1f;
                    shadow.a = soft * soft * .16f;
                    pixels[y * n + x] = Color.Lerp(shadow, color, body);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f * Fine);
            sprite.name = texture.name;
            sprite.hideFlags = texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return s_pictures[at] = sprite;
        }

        static float Cover(float distance) => Mathf.Clamp01(.5f - distance * Fine);
        static float Card(Vector2 p, float half, float round)
        {
            var q = new Vector2(Mathf.Abs(p.x) - half + round, Mathf.Abs(p.y) - half + round);
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - round;
        }
        // a ball with two strands wound around each other
        static float Stone(Vector2 p)
        {
            float ring = Mathf.Abs(p.magnitude - 15.5f);
            if (p.magnitude > 15.5f) return ring;
            float along = (p.x + p.y) * .7071f, over = (p.y - p.x) * .7071f, turn = along * .22f;
            float steep = Mathf.Sqrt(1f + Mathf.Pow(5.5f * .22f * Mathf.Cos(turn), 2f));
            float strands = Mathf.Min(Mathf.Abs(over - 5.5f * Mathf.Sin(turn)), Mathf.Abs(over + 5.5f * Mathf.Sin(turn))) / steep;
            return Mathf.Min(ring, strands);
        }
        // a cut crystal with its letter
        static readonly Vector2[] s_crystal = { new(0, 17.5f), new(12, 9.5f), new(12, -9.5f), new(0, -17.5f), new(-12, -9.5f), new(-12, 9.5f), new(0, 17.5f) };
        static readonly Vector2[] s_letter = { new(-5, 6), new(5, 6), new(-5, -6), new(5, -6) };
        static float Crystal(Vector2 p) => Mathf.Min(Lines(p, s_crystal), Lines(p, s_letter) - .5f);
        // a broken piece of crystal: long, pointed, its facets meeting on one edge
        static readonly Vector2[] s_shard = { new(5, 18), new(12, 8), new(8, -9), new(-3, -18), new(-11, -7), new(-7, 8), new(5, 18), new(0, 3), new(-3, -18) }, s_facet = { new(-7, 8), new(0, 3), new(12, 8) };
        static float Shard(Vector2 p) => Mathf.Min(Lines(p, s_shard), Lines(p, s_facet));
        static float Lines(Vector2 p, Vector2[] line)
        {
            float best = float.MaxValue;
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 a = line[i - 1], ab = line[i] - a;
                best = Mathf.Min(best, (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude);
            }
            return best;
        }

        // ---------------------------------------------------------------- giving

        static bool s_due;

        /// <summary>A save has been read or a new game begins.</summary>
        public static void Begin() { s_due = true; NatDex.TeraShards.Forget(); Unpack(); }

        /// <summary>The field, while the player walks about freely.</summary>
        public static void Tick()
        {
            NatDex.TeraShards.Tick();
            if (!s_due) return;
            s_due = false;
            if (!Ready) return;
            try { Unpack(); if (MegaTable.Present) Give(); }
            catch (Exception e) { Debug.LogWarning("[Mega] the stones and crystals were not checked: " + e); }
        }

        static void Give()
        {
            var held = Held();
            int stones = 0, crystals = 0;
            foreach (var pair in s_items)
                if (pair.Key != Gengarite && pair.Value.pocket != Shards && Put(pair.Key, held))
                    if (pair.Value.pocket == Stones) stones++; else crystals++;
            int ring = MegaTable.ZRingItem;
            bool ringToo = ring != 0 && Put(ring, held);
            Debug.Log("[Mega] Bag: " + stones + " Mega Stones and orbs, " + crystals + " Z-Crystals" + (ringToo ? ", the Z-Power Ring" : "") + " put in");
            if (stones + crystals == 0 && !ringToo) return;
            PcTest.Probe("gimmick_bag");
            var names = new List<string>();
            if (stones > 0) names.Add(PcStartMenuWords.W(Names[0]));
            if (crystals > 0) names.Add(PcStartMenuWords.W(Names[1]));
            if (ringToo) names.Add(ItemWork.GetItemInfo(ring).Name);
            FantinaGift.Show(string.Join("  +  ", names));
        }

        /// <summary>A script gives an item (m271): one the player has from here is not there twice. Luminescent's Steven gives the two
        /// Primal orbs, which are in the Bag from the start.</summary>
        public static int Gift(int item, int count)
        {
            if (MegaTable.Present && s_items.TryGetValue(item, out var at) && at.pocket != Shards && Real(item))
            {
                int have = ItemWork.GetItemInfo(item).count;
                if (have > 0 || NatDex.Fusion.PartnerHolds(item) || Held().Contains(item)) return have;
            }
            return ItemWork.AddItem(item, count);
        }

        static bool Put(int item, HashSet<int> held)
        {
            if (!Real(item) || held.Contains(item)) return false;
            var info = ItemWork.GetItemInfo(item);
            if (info.count > 0 || NatDex.Fusion.PartnerHolds(item) || !ItemWork.IsAddItem(item, 1)) return false;
            ItemWork.AddItem(item, 1);
            info.bIsNew = false;
            return true;
        }

        // What the party, the Boxes and the Nursery hold.
        static HashSet<int> Held()
        {
            var held = new HashSet<int>();
            var party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++) held.Add(party.GetMemberPointer(i).GetItem());
            var one = new Pml.PokePara.PokemonParam();
            for (int tray = 0; tray < Dpr.Box.BoxPokemonWork.TRAY_MAX; tray++)
                for (int pos = 0; pos < Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
                {
                    Dpr.Box.BoxPokemonWork.GetPokemon(one, tray, pos);
                    if (!one.IsNull()) held.Add(one.GetItem());
                }
            for (int i = 0; i < 2; i++)
            {
                var child = PlayerWork.AzukariyaData.Get(i);
                if (child != null && !child.IsNull()) held.Add(child.GetItem());
            }
            return held;
        }

        // ---------------------------------------------------------------- the save

        // Every item only the National Dex has. Not the orbs: Luminescent has them itself.
        static IEnumerable<int> Own()
        {
            foreach (var r in MegaTable.Rows)
                if (r.item > 0 && r.item < ItemInfo.ItemSaveSize && r.kind != MegaTable.Kind.Primal) yield return r.item;
            foreach (int item in MegaTable.Crystals())
                if (item < ItemInfo.ItemSaveSize) yield return item;
            foreach (int item in NatDex.TeraShards.Items) yield return item;
        }

        static readonly Dictionary<int, SaveItem> s_live = new Dictionary<int, SaveItem>();

        /// <summary>Before the save is written: the numbers go into the unused bytes. Saved puts the running game's back.</summary>
        public static void Saving()
        {
            s_live.Clear();
            foreach (int item in Own())
            {
                if (s_live.ContainsKey(item)) continue;
                var entry = PlayerWork.GetItem(item);
                if (entry.Count <= 0) continue;
                s_live[item] = entry;
                PlayerWork.SetItem(item, Packed(entry));
            }
        }

        public static void Saved()
        {
            foreach (var pair in s_live) PlayerWork.SetItem(pair.Key, pair.Value);
            s_live.Clear();
        }

        static void Unpack()
        {
            if (PlayerWork.instance?._saveData.saveItem == null) return;
            foreach (int item in Own())
            {
                var entry = PlayerWork.GetItem(item);
                if (entry.Dummy1 != 0 || entry.Dummy2 != 0) PlayerWork.SetItem(item, Unpacked(entry));
            }
        }

        internal static SaveItem Packed(SaveItem entry)
        {
            int count = Math.Min(entry.Count, ItemInfo.ItemMaxCount);
            entry.Dummy1 = (byte)count;
            entry.Dummy2 = (byte)(count >> 8);
            entry.Count = 0;
            return entry;
        }

        internal static SaveItem Unpacked(SaveItem entry)
        {
            int count = entry.Dummy1 | entry.Dummy2 << 8;
            if (entry.Count == 0 && count <= ItemInfo.ItemMaxCount) entry.Count = count;
            entry.Dummy1 = entry.Dummy2 = 0;
            return entry;
        }
    }
}
#endif
