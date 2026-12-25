// Clean-room implementation of Pml.Personal.EvolveTableExtensions.GetEvolutionCondition(this SheetEvolve, MonsNo) (the MonsNo
// overload), written only from the clean-room batch 4 spec and
// its interface.

namespace Pml.Personal
{
    public static partial class EvolveTableExtensions
    {
        /// <summary>The condition of the first evolution route of self that leads to next_monsno; NONE if none does.</summary>
        public static EvolveCond GetEvolutionCondition(this global::XLSXContent.EvolveTable.SheetEvolve self, global::Pml.MonsNo next_monsno)
        {
            byte routeNum = GetEvolutionRouteNum(self);
            for (int i = 0; i < routeNum; i++)
            {
                if (GetEvolvedMonsNo(self, i) == next_monsno)
                {
                    // The existing int overload.
                    return GetEvolutionCondition(self, i);
                }
            }

            return EvolveCond.NONE;
        }
    }
}
