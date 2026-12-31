namespace Dpr.UI
{
    public partial class UIPofinCase
    {
        /// <summary>Scroll-view row data callback: sets the row's item button up with its poffin and name.</summary>
        private void OnRequiredItemData(global::Dpr.UI.IUIButton button)
        {
            global::Dpr.UI.UIPofinCase_ItemButton itemButton = button as global::Dpr.UI.UIPofinCase_ItemButton;
            if (itemButton == null)
            {
                return;
            }

            global::DPData.PoffinData poffin = poffinDatas[button.GetIndex()];
            itemButton.Setup(poffin, GetPoffinNameStr((int)poffin.MstID));
        }

        /// <summary>
        /// Named form of ShowItemContextMenu's b__1 (ContextMenuWindow.onClicked). poffinData is the closure's shared
        /// "chosen poffin" slot; onSelected is the host's b__4 delegate (used on the GIVE path without a preset Pokemon).
        /// </summary>
        private bool ShowItemContextMenu_b__1(global::Dpr.UI.ContextMenuItem item, ref global::DPData.PoffinData poffinData,
            global::UnityEngine.Events.UnityAction<int> onSelected)
        {
            global::ContextMenuID menuId = item.param.menuId;
            if (menuId == global::ContextMenuID.POFFINCASE_GIVE)
            {
                if (selectedPokemonParam != null)
                {
                    // Ours: a Pokemon the National Dex import lacks gets no Poffin; the text says why, then the list goes on.
                    if (global::NatDex.Missing.RefusesService(selectedPokemonParam, () => { ShowPoffinListControls(); _input.inputEnabled = true; }))
                    {
                        return true;
                    }
                    poffinData = poffinDatas[selectedIndex];
                    global::PlayerWork.poffinSaveData.DelPoffin(poffinData); // before the demo (shipped)
                    PlayEatPoffinDemo(selectedPokemonParam, poffinData, result =>
                    {
                        Close(onClosed, _prevWindowId);
                        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.UI_COMMON_MENU_CLOSE,
                            (global::UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);
                        if (onResultCallback != null)
                        {
                            onResultCallback.Invoke(result);
                        }
                    });
                }
                else
                {
                    global::Dpr.UI.PokemonSelectWindow selectWindow =
                        global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.PokemonSelectWindow>(global::UIWindowID.POKEMON_SELECT);
                    selectWindow.onClosed += window => { };
                    global::Dpr.UI.PokemonSelectWindow.Param selectParam = new global::Dpr.UI.PokemonSelectWindow.Param();
                    selectParam.selectType = global::Dpr.UI.PokemonSelectWindow.Param.SelectType.PofinEat;
                    selectParam.onSelected = onSelected;
                    selectWindow.Open(selectParam, global::Dpr.UI.UIWindow.WINDOWID_PARENT);
                }
            }
            else if (menuId == global::ContextMenuID.POFFINCASE_DROP)
            {
                poffinData = poffinDatas[selectedIndex];
                DropPoffin(poffinData);
            }
            else
            {
                cursor.SetFrameSprite(0);
                _input.inputEnabled = true;
            }
            return true;
        }

        /// <summary>Shows the Poffin of the row the cursor has moved to.</summary>
        private void OnSelectItemScrollViewItem(global::Dpr.UI.IUIButton button)
        {
            if (!button.GetActive())
            {
                return;
            }

            var row = (global::Dpr.UI.UIPofinCase_ItemButton)button;
            int index = row.GetIndex();
            var poffin = poffinDatas[index];

            currentItemButton = row;
            selectedIndex = index;
            scrollPos = scrollView.GetScrollPosition();

            row.Setup(poffin, GetPoffinNameStr(poffin.MstID));
            row.Select();

            var cursorTransform = cursor.transform;
            cursorTransform.SetParent(row.GetRectTransform(), false);
            cursorTransform.SetAsFirstSibling();

            SetTaste(poffin);
            LoadPoffin3DModel(poffin);

            RestartNewMarkWait(row, index, poffin);
        }

        /// <summary>Lets the "new" mark of a row go after a moment; a row that was only passed keeps its mark.</summary>
        private void RestartNewMarkWait(global::Dpr.UI.UIPofinCase_ItemButton row, int index, global::DPData.PoffinData poffin)
        {
            if (removeNewIconCoroutine != null)
            {
                global::SmartPoint.AssetAssistant.Sequencer.Stop(removeNewIconCoroutine);
            }

            removeNewIconCoroutine = global::Dpr.UI.UITweener.StartRemoveNewIcon(() => ClearNewMark(row, index, poffin));
        }

        /// <summary>Marks a Poffin as seen in the save, in the list and on its row.</summary>
        private void ClearNewMark(global::Dpr.UI.UIPofinCase_ItemButton row, int index, global::DPData.PoffinData poffin)
        {
            removeNewIconCoroutine = null;

            // The save looks for equal values, so it gets the Poffin with its flag still unchanged.
            global::PlayerWork.poffinSaveData.SetNewFlag(poffin, false);

            // The list can be shorter by now, when a Poffin was eaten during the wait.
            if (index < poffinDatas.Length)
            {
                poffinDatas[index].IsNew = false;
            }

            if (row != null)
            {
                row.SetNewIconEnable(false);
            }
        }

        /// <summary>Gives the selected Poffin to the chosen party Pokemon, or goes back to the list.</summary>
        private void ShowItemContextMenu_b__4(int index, ref global::DPData.PoffinData poffinData)
        {
            selectPartyIndex = index;

            var pokemon = index < 0 ? null : global::PlayerWork.playerParty.GetMemberPointer((uint)index);
            if (pokemon == null)
            {
                ShowPoffinListControls();
                _input.inputEnabled = true;
                return;
            }

            // Ours: a Pokemon the National Dex import lacks gets no Poffin; the text says why, then the list goes on.
            if (global::NatDex.Missing.RefusesService(pokemon, () => { ShowPoffinListControls(); _input.inputEnabled = true; }))
            {
                return;
            }

            poffinData = poffinDatas[selectedIndex];

            // Out of the case before the demo starts, so that it cannot be eaten twice.
            global::PlayerWork.poffinSaveData.DelPoffin(poffinData);
            PlayEatPoffinDemo(
                pokemon,
                poffinData,
                conditionParam => OpenPokemonStatusWindow(pokemon, conditionParam, ReturnToListAfterFeeding));
        }

        /// <summary>Brings the case up to date after a Poffin was eaten.</summary>
        private void ReturnToListAfterFeeding()
        {
            ReloadScrollView(selectedIndex, scrollPos);
            ShowPoffinListControls();

            // The demo switched the Poffin's camera off.
            poffin3DModel.cameraController.cam.enabled = true;
        }

        /// <summary>Shows the key guide and the normal cursor of the list.</summary>
        private void ShowPoffinListControls()
        {
            UpdateKeyGuide();
            cursor.SetFrameSprite(0);
        }
    }
}
