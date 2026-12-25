using System.Linq;

namespace Dpr.DigFossil
{
    public partial class DigItemResult
    {
        // Ends a round of digging: hands the player the items that came out of the wall, one message
        // after another, then blacks out the screen and lets the caller continue.
        public global::System.Collections.IEnumerator ResultCommonItems(global::UnityEngine.Vector2 fadeTime, global::System.Action onFinishedCallback)
        {
            var foundItems = board.DepositPlacementInfos
                .Where(info => info.dugOutOrder > 0 && !info.deposit.IsStoneBox)
                .OrderBy(info => info.dugOutOrder)
                .Select(info => (global::Dpr.DigFossil.DigMasterDataManager.DepositItemData)info.deposit);

            // Every row is made up front: the layout would shift if rows were added between messages.
            foreach (var item in foundItems)
            {
                AddHiddenResultRow(item);
            }

            if (resultItems.Count == 0)
            {
                onFinishedCallback?.Invoke();
                yield break;
            }

            yield return new global::UnityEngine.WaitForSeconds(0.4f);

            bool isReportedToTv = false;

            foreach (var row in resultItems)
            {
                bool isItemMessageClosed = false;

                row.Show();
                yield return ShowMessageUntilConfirmed(onTextShown =>
                    message.ShowResultCommonItemMessage(row.LabelID, onTextShown, () => isItemMessageClosed = true));

                var ugItems = global::Pml.Item.UgItemManager.Instance;

                if (global::UgItemWork.IsAddItem(row.UgItemId))
                {
                    global::UgItemWork.AddUgItem(row.UgItemId);

                    if (!isReportedToTv && !ugItems.IsTama(row.UgItemId))
                    {
                        global::TvWork.Kasekihori(row.UgItemId);
                        isReportedToTv = true;
                    }

                    while (!isItemMessageClosed)
                    {
                        yield return null;
                    }
                }
                else
                {
                    // A flag of its own: the item's message may still report its closing during this one.
                    bool isFullMessageClosed = false;
                    global::System.Action onClosed = () => isFullMessageClosed = true;

                    yield return ShowMessageUntilConfirmed(onTextShown =>
                    {
                        if (ugItems.IsExclusiveUseUG(row.UgItemId))
                        {
                            message.ShowUgItemMaxMessage(onTextShown, onClosed);
                        }
                        else
                        {
                            message.ShowItemMaxMessage(onTextShown, onClosed);
                        }
                    });

                    while (!isFullMessageClosed)
                    {
                        yield return null;
                    }
                }
            }

            yield return new global::UnityEngine.WaitForSeconds(fadeTime.x);

            bool isBlack = false;
            fade.FadeStart(
                global::Dpr.DigFossil.DigFade.Type.OverEffect,
                global::UnityEngine.Color.clear,
                global::UnityEngine.Color.black,
                fadeTime.y,
                () =>
                {
                    DestroyResultItems();
                    isBlack = true;
                });

            while (!isBlack)
            {
                yield return null;
            }

            // The rows are really gone only after the end of the frame, and the caller moves the camera.
            yield return null;

            onFinishedCallback?.Invoke();
        }

        private void AddHiddenResultRow(global::Dpr.DigFossil.DigMasterDataManager.DepositItemData item)
        {
            var rowObject = global::UnityEngine.Object.Instantiate(resultItemPrefab, itemsRoot);
            rowObject.SetActive(true);

            global::Dpr.DigFossil.IDigResultItem row = rowObject.GetComponent<global::Dpr.DigFossil.DigResultItem>();
            row.Initialize(global::PcPlatform.PcAtlas.GetSprite(atlas, item.ResultTextureName), item);
            resultItems.Add(row);
        }

        // Shows one message and closes it once the player has confirmed its complete text.
        // Ends in the frame of that button press, without waiting for the window to be gone.
        private global::System.Collections.IEnumerator ShowMessageUntilConfirmed(global::System.Action<global::System.Action> show)
        {
            bool isTextShown = false;
            show(() => isTextShown = true);

            // The wait comes first: the press that closed the previous message may still be on in this frame.
            do
            {
                yield return null;
            }
            while (!isTextShown || !global::Dpr.DigFossil.DigInput.Dig);

            audioManager.PlaySe(global::Dpr.DigFossil.DigAudioManager.SeId.Decide);

            // Also when another message follows: only closing gives back the buttons the window has taken.
            message.Close();
        }
    }
}
