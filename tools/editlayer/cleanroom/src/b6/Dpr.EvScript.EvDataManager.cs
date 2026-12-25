// Clean-room implementation of three Dpr.EvScript.EvDataManager members, written only from
// the clean-room batch 6 spec,
// the clean-room batch 6 spec,
// the clean-room batch 6 spec and
// its interface.
// EvCmdUgShopMenuInit's five lambdas (<EvCmdUgShopMenuInit>b__1058_0..4) are ordinary lambdas here.
// EvCmdAzukariyaStoreUI_b__1477_1 is the named form of the compiler lambda <EvCmdAzukariyaStoreUI>b__1477_1 (the onSelected
// callback the existing EvCmdAzukariyaStoreUI passes to BoxWindow.Open); the integrator maps it onto the generated name.

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        /// <summary>Opens one Underground shop / sell / base-expansion window as the single sub-contents menu.</summary>
        private bool EvCmdUgShopMenuInit()
        {
            if (_isOpenSubContentsMenu)
            {
                return true;
            }

            // Set first; never reset here.
            _isOpenSubContentsMenu = true;

            int selector = GetArgInt(_evArg[1]);

            switch (selector)
            {
                case 1:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(
                        OpOpenSubContentsWindow<global::Dpr.UI.UIShopUg>(global::UIWindowID.SHOP_UG, window =>
                        {
                            global::Dpr.UI.UIShopUg.UgShopParam param = new global::Dpr.UI.UIShopUg.UgShopParam();
                            param.shopType = global::Pml.UgFather.UgFatherDataManager.UgShopType.UgShop_S;
                            param.dayOfWeek = GetShopUgWeek();
                            param.randomSheed = global::RandomGroupWork.GetDailyRandom();
                            window.Open(param, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                        }));
                    break;

                case 2:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(
                        OpOpenSubContentsWindow<global::Dpr.UI.UIShopUg>(global::UIWindowID.SHOP_UG, window =>
                        {
                            global::Dpr.UI.UIShopUg.UgShopParam param = new global::Dpr.UI.UIShopUg.UgShopParam();
                            param.shopType = global::Pml.UgFather.UgFatherDataManager.UgShopType.UgShop_L;
                            param.dayOfWeek = GetShopUgWeek();
                            param.randomSheed = global::RandomGroupWork.GetDailyRandom();
                            window.Open(param, global::Dpr.UI.UIWindow.WINDOWID_FIELD);
                        }));
                    break;

                case 3:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(
                        OpOpenSubContentsWindow<global::Dpr.UI.UISellItemUg>(global::UIWindowID.SELL_ITEM_UG,
                            window => window.Open(global::Dpr.UI.UIWindow.WINDOWID_FIELD)));
                    break;

                case 4:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(
                        OpOpenSubContentsWindow<global::Dpr.UI.UISellUgItem>(global::UIWindowID.SELL_UG_ITEM,
                            window => window.Open(global::Dpr.UI.UIWindow.WINDOWID_FIELD)));
                    break;

                case 5:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(
                        OpOpenSubContentsWindow<global::Dpr.UI.UIUGBaseExpansion>(global::UIWindowID.UG_BASE_EXPANSION,
                            window => window.Open(global::Dpr.UI.UIWindow.WINDOWID_FIELD)));
                    break;

                default:
                    // Nothing started; the flag stays true (shipped).
                    break;
            }

            return true;
        }

        /// <summary>Counts one Battle Tower win in the play report, in the counter of the current tower mode (in place).</summary>
        private bool EvCmd_PLAY_REPORT_BTLTOWER_WIN()
        {
            int mode = global::BtlTowerWork.GetMode();
            switch (mode)
            {
                case 0:
                    global::PlayerWork.playReportDataRef.btower_win_single++;
                    break;
                case 1:
                    global::PlayerWork.playReportDataRef.btower_win_double++;
                    break;
                case 2:
                    global::PlayerWork.playReportDataRef.btower_win_single_master++;
                    break;
                case 3:
                    global::PlayerWork.playReportDataRef.btower_win_double_master++;
                    break;
                default:
                    break;
            }

            return true;
        }

        /// <summary>
        /// Named form of the lambda &lt;EvCmdAzukariyaStoreUI&gt;b__1477_1: writes the box selection (count, then per Pokemon
        /// IndexInTray and TrayIndex) into the works named by the command's arguments 1, 2.. (raw .data, no GetArgInt).
        /// </summary>
        private void EvCmdAzukariyaStoreUI_b__1477_1(global::Dpr.UI.BoxWindow window, global::Dpr.UI.BoxWindow.SelectedPokemon[] selected)
        {
            // _evArg[1] is indexed before selected is touched.
            global::FlagWork.SetWork((EvWork.WORK_INDEX)_evArg[1].data, selected.Length);

            for (int i = 0; i < selected.Length; i++)
            {
                global::FlagWork.SetWork((EvWork.WORK_INDEX)_evArg[2 * i + 2].data, selected[i].IndexInTray);
                global::FlagWork.SetWork((EvWork.WORK_INDEX)_evArg[2 * i + 3].data, selected[i].TrayIndex);
            }
        }
    }
}
