#if !SWITCH
// Multiplayer stage 3: the wardrobe table - every character a player can wear, in one order that is the same on every game of
// a session (MpContent's check makes the mod list the same). Other players' looks travel as a POSITION in it (MpWorld profile),
// never as a file name or path (docs/MULTIPLAYER_SECURITY.md rule 3). Real outfits show everywhere, and nothing is
// unknown when players share the same mod list: an unknown position is refused.
//
// Order: the game's outfits (CharacterDressData rows with a field + battle model, first row per field graphic - PcCharacters'
// Outfits), then the characters of every character pack that is on (PcCharacters.Packs: pack order, then folder order).
// A player WEARS a character, not a slot: with Dechibified's character choice a slot (fc0001_12) can hold another character
// (fc0002_15, or "<pack>/<c>"), so the look sent is the character the player's current outfit slot holds.
using System;
using System.Collections.Generic;

namespace Udpr.Multiplayer
{
    public static class MpWardrobe
    {
        static List<string> table;                    // character ids: field graphics ("fc0001_12") and pack ids ("<pack>/<c>")
        static Dictionary<string, int> index;
        static object builtFor;

        static void Build()
        {
            var data = GameData.DataManager.CharacterDressData;
            object key = data;
            if (table != null && ReferenceEquals(builtFor, key)) return;
            table = new List<string>();
            index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in PcPlatform.PcCharacters.Outfits()) Add(o.Field);
            if (PcPlatform.PcCharacters.Available)
                foreach (var p in PcPlatform.PcCharacters.Packs())
                    foreach (var c in p.Chars) Add(c.Id);
            builtFor = key;
        }

        static void Add(string id)
        {
            if (string.IsNullOrEmpty(id) || index.ContainsKey(id)) return;
            index[id] = table.Count;
            table.Add(id);
        }

        /// <summary>How many characters the table has (0 before the game's data is loaded).</summary>
        public static int Count { get { Build(); return table.Count; } }

        /// <summary>The character at a position, null outside the table.</summary>
        public static string At(int i) { Build(); return i >= 0 && i < table.Count ? table[i] : null; }

        public static int IndexOf(string character) { Build(); return character != null && index.TryGetValue(character, out var i) ? i : -1; }

        /// <summary>The character this player wears now: the one its outfit's slot holds.</summary>
        public static string MyCharacter()
        {
            var dress = GameData.DataManager.GetCharacterDressData(PlayerWork.playerFashion);
            if (dress == null || string.IsNullOrEmpty(dress.FieldGraphic)) return null;
            return PcPlatform.PcCharacters.Any ? PcPlatform.PcCharacters.In(dress.FieldGraphic) : dress.FieldGraphic;
        }

        public static int MyLook() => IndexOf(MyCharacter());

        /// <summary>The bundle path (relative to AssetAssistant) that loads a character's field model here, null when this
        /// game cannot load it without a slot of its own (MpWorldAvatars then shows the default outfit and says so).
        /// A character in one of this game's slots loads through that slot (the slot's bundle reads the character's files);
        /// a game outfit no slot took from it loads as itself.</summary>
        public static string FieldBundle(string character)
        {
            if (string.IsNullOrEmpty(character)) return null;
            if (PcPlatform.PcCharacters.Any)
            {
                foreach (var o in PcPlatform.PcCharacters.Outfits())
                    if (string.Equals(PcPlatform.PcCharacters.In(o.Field), character, StringComparison.OrdinalIgnoreCase))
                        return "persons/field/" + o.Field;
                return null;                          // (a pack character no slot holds, or a game outfit whose slot holds another)
            }
            return character.IndexOf('/') < 0 ? "persons/field/" + character : null;
        }

        /// <summary>The CharacterDressData index (= PlayerWork.playerFashion) that shows a character here - for the dress's own
        /// sprites (the Town Map icon). -1 when no outfit of this game shows it.</summary>
        public static int DressOf(string character)
        {
            if (string.IsNullOrEmpty(character)) return -1;
            bool slots = PcPlatform.PcCharacters.Any;
            foreach (var o in PcPlatform.PcCharacters.Outfits())
                if (string.Equals(slots ? PcPlatform.PcCharacters.In(o.Field) : o.Field, character, StringComparison.OrdinalIgnoreCase))
                    return o.Index;
            return -1;
        }

        /// <summary>The default outfit's field bundle for a protagonist (the game's first dress of that sex).</summary>
        public static string DefaultBundle(bool male)
        {
            var dress = GameData.DataManager.GetCharacterDressData(male ? 0 : 100);
            return dress != null && !string.IsNullOrEmpty(dress.FieldGraphic) ? "persons/field/" + dress.FieldGraphic : null;
        }
    }
}
#endif
