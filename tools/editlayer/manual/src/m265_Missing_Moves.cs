// MANUAL (edit layer, ours - National Dex): a move of a Pokemon in the save that the installed import does not have (Gen 9's come with Scarlet or Violet).
// The game reads its table of moves by the move's number without looking, so one past the table's end stopped whatever was running: after a lost battle the
// party and the Boxes are healed, and with such a move in a Box the screen stayed black. The table gets rows for these numbers as it has them for the moves
// that Brilliant Diamond and Shining Pearl left out: not usable, which every page and the battle know how to show.
using Pml.PokePara;
using Pml.WazaData;
using XLSXContent;

namespace NatDex
{
    internal static class patch_Missing_m265
    {
        const int Rows = 1024;           // (Gen 9 ends at 919)

        public static void Loaded__m265(Pml.PmlUse self)
        {
            var table = WazaDataSystem.s_wazaTable;
            if (table?.Waza == null || table.Waza.Length >= Rows) return;
            int had = table.Waza.Length;
            var all = table.Waza;
            System.Array.Resize(ref all, Rows);
            for (int i = had; i < Rows; i++) all[i] = new WazaTable.SheetWaza { wazaNo = i };
            table.Waza = all;
        }

        // Nobody knows its PP here: they stay as they are, whatever would fill them up.
        public static uint MaxPP__m265(CoreParam self, byte index, uint result) =>
            result == 0 && self.GetWazaNo(index) != Pml.WazaNo.NULL ? self.GetWazaPP(index) : result;
    }
}
