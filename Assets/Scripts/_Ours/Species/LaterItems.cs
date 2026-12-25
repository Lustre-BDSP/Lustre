#if !SWITCH
// National Dex: held items the original battle does not know.
// BTL_POKEPARAM.Setup takes every item from No. 1823 on (ItemNo.DATA_MAX, where BDSP's list ends) off the battler it makes. A battle's
// end writes the battler's item into the party, and only a Trainer's battle then gives the own items back: after a wild battle such an
// item was gone. Items of the later games that are in this game's table stay with their Pokemon; from there on the battle treats them
// as any other (Trick, Knock Off, Fling, link battles).
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;

namespace NatDex
{
    public static class LaterItems
    {
        /// <summary>(BTL_POKEPARAM.Setup, at its end)</summary>
        internal static void Keep(BTL_POKEPARAM made, PokemonParam from)
        {
            ushort item = from.GetItem();
            if (item >= (ushort)ItemNo.DATA_MAX && made.GetItem() == 0 && ItemWork.GetItemData(item)?.no == item) made.SetItem(item);
        }
    }
}
#endif
