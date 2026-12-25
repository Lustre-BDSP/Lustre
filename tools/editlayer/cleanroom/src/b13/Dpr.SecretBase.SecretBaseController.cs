// Clean-room implementation of Dpr.SecretBase.SecretBaseController.ShowPcContextMenu(), written only from
// the clean-room batch 13 spec and its interface.
// Whole-method replacement; the click and close callbacks are source lambdas here (replacing the shipped
// <ShowPcContextMenu>b__28_* members, which are neither written nor called). Ours: the menu anchor (#if !SWITCH).

using System.Linq;

namespace Dpr.SecretBase
{
    public partial class SecretBaseController
    {
        /// <summary>Opens the secret base PC's context menu and installs the callbacks acting on the choice.</summary>
        private void ShowPcContextMenu()
        {
            global::Dpr.UI.ContextMenuWindow.Param param = new global::Dpr.UI.ContextMenuWindow.Param();

            bool isEffective = global::Dpr.UnderGround.UgFieldManager.Instance.GetNowSecretBaseEffective(); // asked once
            if (isMineSecretBase)
            {
                if (!isEffective)
                {
                    param.itemParams = new global::Dpr.UI.ContextMenuItem.Param[]
                    {
                        NewItem(global::ContextMenuID.PLACE_STONE_STATUE),
                        NewItem(global::ContextMenuID.VIEW_EFFECT),
                        NewItem(global::ContextMenuID.ACTIVATE_THIS_SECRETBASE),
                        NewItem(global::ContextMenuID.CANCEL),
                    };
                }
                else
                {
                    param.itemParams = new global::Dpr.UI.ContextMenuItem.Param[]
                    {
                        NewItem(global::ContextMenuID.PLACE_STONE_STATUE),
                        NewItem(global::ContextMenuID.VIEW_EFFECT),
                        NewItem(global::ContextMenuID.CANCEL),
                    };
                }
            }
            else
            {
                param.itemParams = new global::Dpr.UI.ContextMenuItem.Param[]
                {
                    NewItem(global::ContextMenuID.VIEW_EFFECT),
                    NewItem(isEffective ? global::ContextMenuID.DEACTIVATE_THIS_SECRETBASE : global::ContextMenuID.ACTIVATE_THIS_SECRETBASE),
                    NewItem(global::ContextMenuID.CANCEL),
                };
            }

#if !SWITCH
            // OURS: the Switch UI point (1280, 420) mapped to the PC screen.
            global::UnityEngine.Vector2 anchor = global::PcPlatform.PcSafeArea.UiPoint(new global::UnityEngine.Vector2(1280f, 420f));
            param.position = new global::UnityEngine.Vector3(anchor.x, anchor.y, 0f);
#else
            param.position = new global::UnityEngine.Vector3(1280f, 420f, 0f);
#endif
            param.pivot = new global::UnityEngine.Vector2(1f, 1f);
            param.useLoopAndRepeat = false;

            global::Dpr.UI.ContextMenuWindow window =
                global::Dpr.UI.UIManager.Instance.CreateUIWindow<global::Dpr.UI.ContextMenuWindow>(global::UIWindowID.CONTEXTMENU);
            selectedItem = null;

            window.onClicked = item =>
            {
                selectedItem = item;
                return true;
            };

            window.onClosed = _ =>
            {
                if (selectedItem == null) // Unity null test
                {
                    SetState(State.SecretBase);
                }
                else
                {
                    switch (selectedItem.param.menuId)
                    {
                        case global::ContextMenuID.CANCEL:
                            SetState(State.SecretBase);
                            break;

                        case global::ContextMenuID.PLACE_STONE_STATUE:
                            global::PlayerWork.SetTransitionZone(global::PlayerWork.zoneID, 0); // always, before the test
                            if (isHaveState)
                            {
                                global::Dpr.SecretBase.SecretBaseSaveDataWork.ViewMode = false;
                                SetState(State.StatuePlacementEdit);
                            }
                            else
                            {
                                global::Dpr.SecretBase.SecretBaseMessage.ShowDontHaveStatue(
                                    () => SetState(State.IdleMessage),
                                    () => SetState(State.PcMenu));
                            }
                            break;

                        case global::ContextMenuID.VIEW_EFFECT:
                            {
                                global::DPData.UgStoneStatue[] statues = global::Dpr.SecretBase.SecretBaseSaveDataWork.statues;
                                if (statues != null && statues.Any(statue => statue.pedestalId != 0) && isHaveState)
                                {
                                    SetState(State.StatueEffectWindow);
                                }
                                else
                                {
                                    global::Dpr.SecretBase.SecretBaseMessage.ShowNothingStatueEffect(
                                        () => SetState(State.IdleMessage),
                                        () => SetState(State.PcMenu));
                                }
                            }
                            break;

                        case global::ContextMenuID.ACTIVATE_THIS_SECRETBASE:
                            if (!isMineSecretBase)
                            {
                                global::Dpr.UnderGround.UgFieldManager.Instance.SetEffectiveBase(global::Dpr.UnderGround.UgFieldManager.Instance.nowBaseModel);
                            }
                            else
                            {
                                global::Dpr.UnderGround.UgFieldManager.Instance.EffectiveMyBase();
                            }
                            global::ExtensionMethods.SetActive(namePlate, false);
                            global::Dpr.SecretBase.SecretBaseMessage.ShowSetThisSecretBase(
                                () => SetState(State.IdleMessage),
                                () => SetState(State.SecretBase));
                            break;

                        case global::ContextMenuID.DEACTIVATE_THIS_SECRETBASE:
                            global::Dpr.UnderGround.UgFieldManager.Instance.EffectiveMyBase();
                            global::ExtensionMethods.SetActive(namePlate, false);
                            global::Dpr.SecretBase.SecretBaseMessage.ShowUnsetThisSecretBase(
                                () => SetState(State.IdleMessage),
                                () => SetState(State.SecretBase));
                            break;
                    }
                }

                selectedItem = null;
            };

            window.Open(param);

            // Static local function (not a host member): a menu item with only menuId set.
            static global::Dpr.UI.ContextMenuItem.Param NewItem(global::ContextMenuID menuId)
            {
                global::Dpr.UI.ContextMenuItem.Param item = new global::Dpr.UI.ContextMenuItem.Param();
                item.menuId = menuId;
                return item;
            }
        }
    }
}
