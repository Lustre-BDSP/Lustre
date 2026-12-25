// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the coroutine Dpr.UI.TvRankingWindow.OpOpen(Param, UIWindowID), written only from
// the clean-room batch 8 spec and its interface.
// C# iterator method replacing <OpOpen>d__20; the Where predicate (captures param) and the static sort comparison are inline
// lambdas (the compiler makes <>c__DisplayClass20_0 and <>c); the base call produces <>n__0.

using System.Linq;

namespace Dpr.UI
{
    public partial class TvRankingWindow
    {
        /// <summary>Fills the ranking menu for the requested type and category, plays the open animation, enables input.</summary>
        public global::System.Collections.IEnumerator OpOpen(global::Dpr.UI.TvRankingWindow.Param param, global::UIWindowID prevWindowId)
        {
            _param = param;
            base.OnOpen(prevWindowId);
            SetupKeyguide();

            // Titles (out-of-range type / category: IndexOutOfRangeException, shipped).
            string[] titleIds = new string[] { global::PcPlatform.PcGameText.Lit(17463), global::PcPlatform.PcGameText.Lit(17464) };
            _title.SetupMessage((string)null, titleIds[(int)param.rankingType]);
            string[] categoryIds = new string[] { global::PcPlatform.PcGameText.Lit(17465), global::PcPlatform.PcGameText.Lit(17466), global::PcPlatform.PcGameText.Lit(17467) };
            _subTitie.SetupMessage((string)null, categoryIds[(int)param.rankingCategory]);

            // Data sources, read once.
            global::DPData.RECORD_ARRAY record = global::PlayerWork.record;
            global::DPData.RECORD_ADD_DATA recordAddData = global::PlayerWork.recordAddData;
            global::XLSXContent.UIDatabase.SheetRankingDisplay[] rankingRows = global::Dpr.UI.UIManager.Instance.database.RankingDisplay
                .Where(x => x.Category == (int)param.rankingCategory)
                .ToArray();
            global::Dpr.UI.TvRankingMenuItem[] menuComponents =
                _menuItemRoot.GetComponentsInChildren<global::Dpr.UI.TvRankingMenuItem>(true);
            _menuItems.Clear();

            for (int i = 0; i < rankingRows.Length; i++)
            {
                global::XLSXContent.UIDatabase.SheetRankingDisplay row = rankingRows[i];
                global::System.Collections.Generic.List<global::Dpr.UI.TvRankingMenuItem.RankParam> rankParams =
                    new global::System.Collections.Generic.List<global::Dpr.UI.TvRankingMenuItem.RankParam>();
                int flagIndex = GetRankingFlagIndex(row.RankingId, param.rankingType);

                // Candidates: MINE, then DATA0 .. DATA9 (MYUSE never listed).
                for (int n = -1; n < 10; n++)
                {
                    global::DPData.RANDOMGROUP group = n < 0
                        ? global::DPData.RANDOMGROUP.RANDOMGROUP_MINE
                        : (global::DPData.RANDOMGROUP)((int)global::DPData.RANDOMGROUP.RANDOMGROUP_DATA0 + n);

                    if (group != global::DPData.RANDOMGROUP.RANDOMGROUP_MINE && recordAddData.head[(int)group].uniqueID == 0)
                    {
                        continue;
                    }
                    if (group != global::DPData.RANDOMGROUP.RANDOMGROUP_MINE)
                    {
                        bool entered = global::RandomGroupWork.EntryCheck(group);
                        if (param.rankingType == global::Dpr.UI.TvRankingWindow.Param.RankingType.Group && !entered)
                        {
                            continue;
                        }
                    }
                    if (global::RecordWork.GetRankingActive(group, flagIndex) == 1)
                    {
                        continue;
                    }

                    global::Dpr.UI.TvRankingMenuItem.RankParam rankParam = new global::Dpr.UI.TvRankingMenuItem.RankParam();
                    rankParam.groupId = group;
                    rankParam.value = record.records[(int)group].record[(int)row.RecordId];
                    rankParam.timeStamp = global::RandomGroupWork.GetTimeStmp(group);
                    rankParams.Add(rankParam);
                }

                // Higher value first (unsigned), then later time stamp first; equal entries compare as 0.
                rankParams.Sort((a, b) =>
                {
                    if (a.value != b.value)
                    {
                        return a.value > b.value ? -1 : 1;
                    }
                    if (a.timeStamp != b.timeStamp)
                    {
                        return a.timeStamp > b.timeStamp ? -1 : 1;
                    }
                    return 0;
                });
                SetupRankParamRanks(rankParams);

                global::Dpr.UI.TvRankingMenuItem menuItem = menuComponents[i];
                menuItem.gameObject.SetActive(true);
                menuItem.Setup(row, rankParams);
                _menuItems.Add(menuItem);
            }

            for (int i = rankingRows.Length; i < menuComponents.Length; i++)
            {
                menuComponents[i].gameObject.SetActive(false);
            }

            _rankItems.Clear();
            global::Dpr.UI.TvRankingRankItem[] rankComponents =
                _rankItemRoot.GetComponentsInChildren<global::Dpr.UI.TvRankingRankItem>(true);
            for (int i = 0; i < rankComponents.Length; i++)
            {
                _rankItems.Add(rankComponents[i]);
            }

            _titleBg.sprite = _rankingParam[(int)param.rankingType].titleBg;
            SetActiveList(true);
            SetSelectRankingIndex(0, true);
            SetSelectMenuIndex(0, true);

            yield return OpPlayOpenWindowAnimation(prevWindowId, null);

            global::SmartPoint.AssetAssistant.Sequencer.update += OnUpdate;
            _input.inputEnabled = true;
        }
    }
}
