#if !SWITCH
// National Dex: which items make a Pokemon's forms, and whether the player has one already. One place for whoever
// hands them out (the distortion rifts give each Pokemon's item once): ItemsOf(species), then Has(item).
using System;
using System.Collections.Generic;
using System.Linq;
using Pml.PokePara;

namespace NatDex
{
    public static class FormItemTable
    {
        static readonly Dictionary<int, int[]> Items = new Dictionary<int, int[]>
        {
            [646] = new[] { 628 },                                  // Kyurem: DNA Splicers
            [800] = new[] { 943, 944 },                             // Necrozma: N-Solarizer, N-Lunarizer
            [898] = new[] { 1590 },                                 // Calyrex: Reins of Unity
            [720] = new[] { 765 },                                  // Hoopa: Prison Bottle
            [641] = new[] { 638 }, [642] = new[] { 638 }, [645] = new[] { 638 }, [905] = new[] { 638 },   // Reveal Glass, one for all four
            [718] = new[] { 847 },                                  // Zygarde: Zygarde Cube
            [649] = Enumerable.Range(116, 4).ToArray(),             // Genesect: the Drives
            [772] = Enumerable.Range(904, 17).ToArray(),            // Type: Null and Silvally: the Memories
            [773] = Enumerable.Range(904, 17).ToArray(),
            [888] = new[] { 1103 }, [889] = new[] { 1104 },         // Zacian: Rusted Sword, Zamazenta: Rusted Shield
            [1017] = new[] { 2406, 2407, 2408 },                    // Ogerpon: Cornerstone, Wellspring, Hearthflame Mask
        };

        /// <summary>The items that make this species' other forms; empty for a species without any, and for an item this game does not
        /// have (an import from other dumps, or one from before the items).</summary>
        public static int[] ItemsOf(int species) => global::ZukanFormEx.Active && Items.TryGetValue(species, out var items)
            ? Array.FindAll(items, Known) : Array.Empty<int>();

        /// <summary>The item can be handed out: it is in the item table and switched on.</summary>
        public static bool Known(int item) => ItemWork.GetItemData((ushort)item)?.no == item;

        /// <summary>The player has the item: in the Bag (a fusion item also as its "separate" twin, which it is while a fusion exists)
        /// or held by a Pokemon in the party, in a box or stored in a
        /// fusion.</summary>
        public static bool Has(int item)
        {
            if (InBag(item)) return true;
            foreach (var r in Fusion.Rules)
                if (r.Fuse == item && InBag(r.Split) || r.Split == item && InBag(r.Fuse)) return true;
            var party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
                if (party.GetMemberPointer(i).GetItem() == item) return true;
            for (int tray = 0; tray < Dpr.Box.BoxWork.TRAY_MAX; tray++)
                for (int pos = 0; pos < 30; pos++)
                {
                    var p = Dpr.Box.BoxPokemonWork.GetPokemon(tray, pos);
                    if (p != null && !p.IsNull() && p.GetItem() == item) return true;
                }
            return Fusion.PartnerHolds(item);
        }

        static bool InBag(int item) => ItemWork.GetItemInfo(item)?.count > 0;
    }
}
#endif
