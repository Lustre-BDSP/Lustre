#if !SWITCH
// National Dex: the key item of the distortion rifts (name, text and number: RiftTable). The game has no such item, so its
// row, its texts and its icon are put in as the game loads its own: nothing is written to the game's data or the import. The save counts
// it like any item (its array holds 3000), so a game without rifts keeps the count and shows nothing.
// It carries the flag of the game's important items (as the Shiny Charm): it cannot be sold, tossed or held; the Bag offers no use for it.
using System;
using Dpr.Message;
using PcPlatform;
using UnityEngine;

namespace NatDex
{
    public static class RiftItem
    {
        const int Id = RiftTable.KeyItem;
        const int Like = 632;       // the Shiny Charm: a key item without a use

        /// <summary>The player has none (there is one at most).</summary>
        public static bool Missing { get { var i = ItemWork.GetItemInfo(Id); return i == null || i.count <= 0; } }

        internal static bool Give()
        {
            var info = ItemWork.GetItemInfo(Id);
            if (info == null || !Row()) return false;
            if (info.count <= 0) ItemWork.AddItem(Id, 1);
            return info.count == 1;
        }

        static bool Row()
        {
            var table = global::Pml.PmlUse.Instance.Lumi_itemPrmTotal;
            return table != null && Array.Exists(table.Item, r => r != null && r.no == Id);
        }

        /// <summary>Before the Bag is built (m224, ItemWork.Create): its row, or none while the National Dex is not in use.</summary>
        public static void Table()
        {
            var table = global::Pml.PmlUse.Instance.Lumi_itemPrmTotal;
            if (table == null || !global::ZukanFormEx.Active || Row()) return;
            var like = Array.Find(table.Item, r => r != null && r.no == Like);
            if (like == null) return;
            var row = JsonUtility.FromJson<global::XLSXContent.ItemTable.SheetItem>(JsonUtility.ToJson(like));
            row.no = Id;
            row.iconid = Id;
            row.sort = 255;
            row.price = row.bp_price = 0;
            var all = new global::XLSXContent.ItemTable.SheetItem[table.Item.Length + 1];
            table.Item.CopyTo(all, 0);
            all[all.Length - 1] = row;
            table.Item = all;
        }

        // The game's own names for our texts, by language (0 English, then RiftWords' order), and the item's own text, which has one in it.
        static readonly string[] giratina = new string[RiftWords.Languages + 1], orb = new string[RiftWords.Languages + 1];
        static readonly LabelData[] about = new LabelData[RiftWords.Languages + 1];
        internal static string Named(string text, int language)
        {
            return text.Replace("{giratina}", giratina[language + 1] ?? (MessageManager.Instance != null ? global::Nuzlocke.NzRules.SpeciesName(487) : "Giratina")).Replace("{orb}", orb[language + 1] ?? "Griseous Orb");
        }

        /// <summary>As the game takes in a file of texts: the item's own line. The game finds a line by its place in the file.</summary>
        public static void Texts(MsbtData data, string file)
        {
            if (data == null || file == null || data.labelDataArray == null || !global::ZukanFormEx.Active) return;
            var old = data.labelDataArray;
            int language = RiftWords.Index((int)data.langID, data.isKanji);
            if (file.IndexOf("ss_monsname", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                giratina[language + 1] = One(old, "MONSNAME_487") ?? giratina[language + 1];
                if (about[language + 1] != null) About(language);
                return;
            }
            bool info = file.IndexOf("ss_iteminfo", StringComparison.OrdinalIgnoreCase) >= 0;
            bool many = file.IndexOf("ss_itemname_plural", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!info && file.IndexOf("ss_itemname", StringComparison.OrdinalIgnoreCase) < 0) return;
            if (!info && file.IndexOf("ss_itemname_", StringComparison.OrdinalIgnoreCase) < 0) orb[language + 1] = One(old, "ITEMNAME_112") ?? orb[language + 1];
            if (old.Length <= Like || old.Length > Id && old[Id] != null && !string.IsNullOrEmpty(old[Id].labelName)) return;
            var lines = new LabelData[Math.Max(old.Length, Id + 1)];
            old.CopyTo(lines, 0);
            for (int i = old.Length; i < lines.Length; i++) lines[i] = Blank(old[Like], i, "");
            lines[Id] = Blank(old[Like], Id, (info ? "ITEMINFO_" : "ITEMNAME_") + Id);
            if (info) { about[language + 1] = lines[Id]; About(language); }
            else lines[Id].wordDataArray = Words(RiftWords.In(language, many ? RiftTable.ItemPlural : RiftTable.ItemName), 1000);
            data.labelDataArray = lines;
        }

        static void About(int language) { about[language + 1].wordDataArray = Words(Named(RiftWords.In(language, RiftTable.ItemInfo), language), 52); }

        static string One(LabelData[] lines, string label)
        {
            foreach (var l in lines)
                if (l != null && l.labelName == label && l.wordDataArray != null)
                {
                    string all = "";
                    foreach (var w in l.wordDataArray) all += w.str;
                    return all.Length > 0 ? all : null;
                }
            return null;
        }

        internal static LabelData Blank(LabelData like, int index, string name)
        {
            return new LabelData
            {
                labelIndex = index, arrayIndex = index, labelName = name, styleInfo = like.styleInfo, attributeValueArray = like.attributeValueArray,
                tagDataArray = Array.Empty<TagData>(), wordDataArray = Array.Empty<WordData>(),
            };
        }

        // Lines of at most so many letters.
        internal static WordData[] Words(string text, int most)
        {
            var lines = new System.Collections.Generic.List<string> { "" };
            foreach (string word in text.Replace("\n", " \n ").Split(' '))
            {
                if (word == "\n") { lines.Add(""); continue; }
                string now = lines[lines.Count - 1];
                if (now.Length > 0 && now.Length + 1 + word.Length > most) lines.Add(word);
                else lines[lines.Count - 1] = now.Length == 0 ? word : now + " " + word;
            }
            var words = new WordData[lines.Count];
            for (int i = 0; i < words.Length; i++)
            {
                bool last = i == words.Length - 1;
                words[i] = new WordData
                {
                    patternID = last ? MessageEnumData.WordDataPatternID.Str : MessageEnumData.WordDataPatternID.Event,
                    eventID = last ? MessageEnumData.MsgEventID.End : MessageEnumData.MsgEventID.NewLine, str = lines[i], strWidth = -1f,
                };
            }
            return words;
        }

        // ---- the icon: our own drawing, a dark flute with golden bands and a red stone

        const int Side = 128;
        static Sprite icon;
        /// <summary>For NatDexIcons: the item's picture, or null for another name.</summary>
        public static Sprite Icon(string key)
        {
            if (key != "item_" + Id.ToString("0000")) return null;
            if (icon != null) return icon;
            var picture = new Texture2D(Side, Side, TextureFormat.RGBA32, false) { name = key, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    Color sum = Color.clear;
                    for (int s = 0; s < 4; s++)
                    {
                        var c = Paint(x + .25f + .5f * (s & 1) - Side * .5f, y + .25f + .5f * (s >> 1) - Side * .5f);
                        sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a) * .25f;
                    }
                    pixels[y * Side + x] = sum.a > 0f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : Color.clear;
                }
            picture.SetPixels32(pixels);
            picture.Apply(false, true);
            icon = Sprite.Create(picture, new Rect(0, 0, Side, Side), new Vector2(.5f, .5f), 100f);
            icon.name = key;
            return icon;
        }

        static readonly Color Body = new Color(.36f, .38f, .46f), Light = new Color(.72f, .76f, .86f), Dark = new Color(.13f, .12f, .19f),
            Gold = new Color(.93f, .74f, .27f), Stone = new Color(.84f, .13f, .2f);

        // One point of it, from the middle: along runs from the mouthpiece (low left) to the end (top right).
        static Color Paint(float x, float y)
        {
            float along = (x + y) * .7071f, over = (y - x) * .7071f;
            float wide = Mathf.Lerp(8.5f, 11.5f, (along + 58f) / 116f);
            if (along > 44f) wide += (along - 44f) * .45f;             // it opens towards the end
            float edge = Mathf.Max(Mathf.Abs(over) - wide, Mathf.Abs(along) - 58f);
            if (edge > 2.5f) return Color.clear;
            if (edge > 0f) return Dark;
            float round = over / wide;                                  // -1 low side .. 1 high side
            var color = Color.Lerp(Color.Lerp(Dark, Body, Mathf.Clamp01(1.25f + round)), Light, Mathf.Clamp01(1f - Mathf.Abs(round - .45f) * 3.2f));
            foreach (float band in new[] { -48f, -26f, 42f, 54f })
                if (Mathf.Abs(along - band) < 3.2f) color = Color.Lerp(Color.Lerp(Dark, Gold, Mathf.Clamp01(1.3f + round)), Color.white, Mathf.Clamp01(.6f - Mathf.Abs(round - .45f) * 3f));
            float stone = Mathf.Sqrt((along + 37f) * (along + 37f) + over * over);
            if (stone < 7f) return stone > 5.4f ? Gold : Color.Lerp(Stone, Color.white, Mathf.Clamp01(.8f - Mathf.Sqrt((along + 38.5f) * (along + 38.5f) + (over - 2f) * (over - 2f)) * .45f));
            for (int i = 0; i < 5; i++)
            {
                float hole = Mathf.Sqrt((along + 14f - i * 11.5f) * (along + 14f - i * 11.5f) + (over - 1f) * (over - 1f));
                if (hole < 3.4f) return new Color(.05f, .04f, .08f);
            }
            return color;
        }
    }
}
#endif
