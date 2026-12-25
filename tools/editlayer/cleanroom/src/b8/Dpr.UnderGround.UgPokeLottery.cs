// Clean-room implementation of four lambdas of Dpr.UnderGround.UgPokeLottery whose host methods stay generated, written only from
// the clean-room batch 8 spec,
// the clean-room batch 8 spec and its interface.
// NAMED static methods; the captured closure fields are parameters.
// - GetFilteredListWithTypeAndSize (closure <>c__DisplayClass13_0): b__0 picks the matching entries, b__1 collects from each of
//   them.
// - CreateSlots (closures 14_0 per type and 14_1 per slot): b__0 asks whether a type has any entry, b__1 picks its entries.

namespace Dpr.UnderGround
{
    public partial class UgPokeLottery
    {
        /// <summary>&lt;GetFilteredListWithTypeAndSize&gt;b__0: the pair's key equals slot.ts by TypeAndSize.Equals(object).</summary>
        private static bool GetFilteredListWithTypeAndSize_b__0(
            global::System.Collections.Generic.KeyValuePair<global::Dpr.UnderGround.UgPokeLottery.TypeAndSize, int> x,
            global::Dpr.UnderGround.UgPokeLottery.PokeSlot slot)
        {
            return x.Key.Equals((object)slot.ts);
        }

        /// <summary>&lt;GetFilteredListWithTypeAndSize&gt;b__1: appends the row of list at the pair's index.</summary>
        private static void GetFilteredListWithTypeAndSize_b__1(
            global::System.Collections.Generic.KeyValuePair<global::Dpr.UnderGround.UgPokeLottery.TypeAndSize, int> x,
            global::System.Collections.Generic.List<global::XLSXContent.UgEncount.Sheettable> rows,
            global::XLSXContent.UgEncount.Sheettable[] list)
        {
            rows.Add(list[x.Value]);
        }

        /// <summary>&lt;CreateSlots&gt;b__0 (closure 14_0): the pair's key type equals the captured type.</summary>
        private static bool CreateSlots_b__0(
            global::System.Collections.Generic.KeyValuePair<global::Dpr.UnderGround.UgPokeLottery.TypeAndSize, int> x,
            global::Pml.PokeType type)
        {
            return x.Key.type == type;
        }

        /// <summary>&lt;CreateSlots&gt;b__1 (closure 14_1): the pair's key type equals the captured (drawn) type.</summary>
        private static bool CreateSlots_b__1(
            global::System.Collections.Generic.KeyValuePair<global::Dpr.UnderGround.UgPokeLottery.TypeAndSize, int> x,
            global::Pml.PokeType type)
        {
            return x.Key.type == type;
        }
    }
}
