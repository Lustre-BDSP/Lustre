// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.BagItemPanel.MoveCategorySelect(int), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.UI
{
    public partial class BagItemPanel
    {
        /// <summary>Moves the pocket selection by <paramref name=value/>; arrow nudge + sound only when it moved.</summary>
        public void MoveCategorySelect(int value)
        {
            if (!categoryButtonSelector.MoveSelect(value))
            {
                return;
            }

            // Negative = left arrow, zero or positive = right arrow.
            if (value < 0)
            {
                global::Dpr.UI.UITweener.PlayArrowTween(categoryLeftArrowRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Left);
            }
            else
            {
                global::Dpr.UI.UITweener.PlayArrowTween(categoryRightArrowRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Right);
            }

            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_BAG_CATEGORY, null);
        }
    }
}
