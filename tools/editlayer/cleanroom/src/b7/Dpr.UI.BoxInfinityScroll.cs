// Clean-room implementation of Dpr.UI.BoxInfinityScroll.SetSelect(int, List<int>), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class BoxInfinityScroll
    {
        /// <summary>isForceSelect of every item of row `index` = selectIndexes non-null and contains the item position.</summary>
        public void SetSelect(int index, System.Collections.Generic.List<int> selectIndexes)
        {
            // The row is looked up again on every loop test (shipped).
            for (int i = 0; i < _params[index].itemParams.Count; i++)
            {
                _params[index].itemParams[i].itemParam.isForceSelect = selectIndexes != null && selectIndexes.Contains(i);
            }
        }
    }
}
