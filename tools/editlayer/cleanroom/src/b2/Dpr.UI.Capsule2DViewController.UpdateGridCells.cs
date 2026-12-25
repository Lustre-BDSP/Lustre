namespace Dpr.UI
{
    public partial class Capsule2DViewController
    {
        /// <summary>Sets the grid up for the half of the capsule that is shown, with the seals that stick there.</summary>
        private void UpdateGridCells(global::Dpr.BallDeco.AffixSealData[] affixSealDatas, int sealCount)
        {
            int usedSeals = global::System.Math.Min(sealCount, affixSealDatas.Length);
            var emptyColor = isFrontView ? gridFrontColor : gridBackColor;

            foreach (var cell in gridCells)
            {
                // The cell knows its spot only after this.
                cell.Setup(isFrontView, emptyColor, affixedSealGridColor);

                int number = FindShownSealAt(cell.GetSealPosition(), affixSealDatas, usedSeals);
                if (number >= 0)
                {
                    cell.SetAffixSeal(number, affixSealDatas[number].SealId);
                }
                else
                {
                    cell.ClearAffixSeal();
                }
            }
        }

        /// <summary>
        /// Index of the last seal of the shown half that sticks exactly at the spot, or -1.
        /// Only an exact match counts: seals placed freely can lie close to a cell without belonging to it.
        /// </summary>
        private int FindShownSealAt(
            global::UnityEngine.Vector3 spot,
            global::Dpr.BallDeco.AffixSealData[] seals,
            int usedSeals)
        {
            for (int i = usedSeals - 1; i >= 0; i--)
            {
                var position = seals[i].GetPosition();
                bool isOnOtherHalf = isFrontView ? position.z < 0f : position.z > 0f;
                if (!isOnOtherHalf && position.Equals(spot))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
