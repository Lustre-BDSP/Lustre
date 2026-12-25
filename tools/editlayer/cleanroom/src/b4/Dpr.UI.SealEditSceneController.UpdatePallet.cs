namespace Dpr.UI
{
    public partial class SealEditSceneController
    {
        /// <summary>Shows the selected page of seal categories on the pallet's buttons.</summary>
        private void UpdatePallet()
        {
            int firstOfPage = selectPalletIndex * categoryButtons.Length;

            for (int i = 0; i < categoryButtons.Length; i++)
            {
                var button = categoryButtons[i];
                int place = firstOfPage + i;

                if (place < palletCategoryIds.Length)
                {
                    // The check looks at the category the button has, so it comes second.
                    button.Set(palletCategoryIds[place]);
                    CheckCategoryButtonEnable(button);
                }
                else
                {
                    button.SetNone();
                    button.SetEnable(false);
                }
            }

            UpdateSwitchPalletIconActive();
        }
    }
}
