namespace Dpr.UI
{
    public partial class ItemSelectAmount
    {
        /// <summary>Raises or lowers the amount; returns whether it changed.</summary>
        public bool ChangeAmount(int value)
        {
            bool hasChanged = indexSelector.Move(value);
            if (hasChanged)
            {
                UpdateAmountValueText();
                NudgeAmountArrow(value > 0);
            }

            return hasChanged;
        }

        /// <summary>Moves the arrow of the direction the amount went.</summary>
        private void NudgeAmountArrow(bool isRaised)
        {
            if (isRaised)
            {
                global::Dpr.UI.UITweener.PlayArrowTween(upArrowRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Up);
            }
            else
            {
                global::Dpr.UI.UITweener.PlayArrowTween(downArrowRectTransform, global::Dpr.UI.UITweener.ArrowDirection.Down);
            }
        }
    }
}
