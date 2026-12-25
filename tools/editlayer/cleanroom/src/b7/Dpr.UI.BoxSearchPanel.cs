// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.BoxSearchPanel.CreateSearchDataListCore(int, MessageMsgFile), written only from
// the clean-room batch 7 spec and its interface.
// Its one lambda (sprite-loaded callback, capturing this and defaultMsgFile) is inline; the compiler makes <>c__DisplayClass53_0.

namespace Dpr.UI
{
    public partial class BoxSearchPanel
    {
        /// <summary>Fills the candidate list for the current search category (word tag 0 + AddSearchList per candidate).</summary>
        private void CreateSearchDataListCore(int indexGroup, global::Dpr.Message.MessageMsgFile defaultMsgFile)
        {
            // "The name label" = BoxWindow.SearchMsgData[CurrentIndex].Item3, read afresh at every use.
            switch (SearchType)
            {
                case global::Dpr.UI.BoxWindow.SearchType.Pokemon:
                {
                    global::Dpr.Message.MessageMsgFile monsNameFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(3402));
                    LastSelectValues = new System.Collections.Generic.List<int>();
                    global::XLSXContent.SearchIndexData.SheetMonsterName[] rows = global::Dpr.UI.BoxWindow.SearchIndexData.MonsterName;
                    for (int i = 0; i < rows.Length; i++)
                    {
                        global::XLSXContent.SearchIndexData.SheetMonsterName row = rows[i];
                        if (row.IndexGroup != indexGroup && MaxDepth != 0)
                        {
                            continue;
                        }
                        int monsNo;
                        int.TryParse(row.MessageID.Substring(row.MessageID.Length - 3), out monsNo);
                        if (!global::ZukanWork.IsGet((uint)monsNo))
                        {
                            continue;
                        }

                        global::Dpr.Message.MessageWordSetHelper.SetGlossaryWordFromMsgFile(0, monsNameFile, row.MessageID);
                        int sex = global::Dpr.UI.UIManager.Instance.GetSearchPokeIconSex((global::Pml.MonsNo)monsNo);
                        // Entries appear when the loads finish (label read when the callback runs).
                        global::Dpr.UI.UIManager.Instance.LoadSpritePokemon((global::Pml.MonsNo)monsNo, 0, (global::Pml.Sex)sex,
                            global::Pml.PokePara.RareType.NOT_RARE, false,
                            (global::UnityEngine.Sprite sprite) => AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, sprite));
                        LastSelectValues.Add(monsNo);
                    }
                    break;
                }

                case global::Dpr.UI.BoxWindow.SearchType.Type1:
                case global::Dpr.UI.BoxWindow.SearchType.Type2:
                    for (int type = 0; type < (int)global::Pml.PokeType.NUMS; type++)
                    {
                        global::Dpr.Message.MessageWordSetHelper.SetWazaTypeWord(0, (global::Pml.PokeType)type);
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                    }
                    break;

                case global::Dpr.UI.BoxWindow.SearchType.Waza:
                {
                    global::Dpr.Message.MessageMsgFile wazaNameFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(3143));
                    LastSelectValues = new System.Collections.Generic.List<int>();
                    global::XLSXContent.SearchIndexData.SheetWazaName[] rows = global::Dpr.UI.BoxWindow.SearchIndexData.WazaName;
                    for (int i = 0; i < rows.Length; i++)
                    {
                        global::XLSXContent.SearchIndexData.SheetWazaName row = rows[i];
                        if (row.IndexGroup != indexGroup && MaxDepth != 0)
                        {
                            continue;
                        }
                        if (!global::Dpr.UI.UIManager.Instance.IsDisplayWazaString(row.MessageID))
                        {
                            continue;
                        }
                        global::Dpr.Message.MessageWordSetHelper.SetGlossaryWordFromMsgFile(0, wazaNameFile, row.MessageID);
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                        int wazaNo;
                        int.TryParse(row.MessageID.Substring(row.MessageID.Length - 3), out wazaNo);
                        LastSelectValues.Add(wazaNo);
                    }
                    break;
                }

                case global::Dpr.UI.BoxWindow.SearchType.Machine:
                {
                    LastSelectValues = new System.Collections.Generic.List<int>();
                    for (int machine = 0; (uint)machine < global::Pml.Item.ItemData.GetWazaMashineMax(); machine++)
                    {
                        global::Pml.ItemNo itemNo = global::Pml.Item.ItemData.GetWazaMashineItemNo((byte)machine);
                        if (!global::Pml.Item.ItemData.IsValid((ushort)itemNo))
                        {
                            continue;
                        }
                        global::Dpr.Message.MessageWordSetHelper.SetWazaNameWord(0, global::Pml.Item.ItemData.GetWazaMashineWaza((byte)machine));
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                        LastSelectValues.Add(machine);
                    }
                    break;
                }

                case global::Dpr.UI.BoxWindow.SearchType.Tokusei:
                {
                    global::Dpr.Message.MessageMsgFile tokuseiFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(3287));
                    LastSelectValues = new System.Collections.Generic.List<int>();
                    global::XLSXContent.SearchIndexData.SheetTokusei[] rows = global::Dpr.UI.BoxWindow.SearchIndexData.Tokusei;
                    for (int i = 0; i < rows.Length; i++)
                    {
                        global::XLSXContent.SearchIndexData.SheetTokusei row = rows[i];
                        if (row.IndexGroup != indexGroup && MaxDepth != 0)
                        {
                            continue;
                        }
                        if (!global::Dpr.UI.UIManager.Instance.IsDisplayTokuseiString(row.MessageID))
                        {
                            continue;
                        }
                        global::Dpr.Message.MessageWordSetHelper.SetGlossaryWordFromMsgFile(0, tokuseiFile, row.MessageID);
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                        int tokuseiNo;
                        int.TryParse(row.MessageID.Substring(row.MessageID.Length - 3), out tokuseiNo);
                        LastSelectValues.Add(tokuseiNo);
                    }
                    break;
                }

                case global::Dpr.UI.BoxWindow.SearchType.Personality:
                    for (int seikaku = 0; seikaku < (int)global::Pml.PokePara.Seikaku.NUM; seikaku++)
                    {
                        global::Dpr.Message.MessageWordSetHelper.SetSeikakuWord(0, (global::Pml.PokePara.Seikaku)seikaku);
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                    }
                    break;

                case global::Dpr.UI.BoxWindow.SearchType.Sex:
                    for (int sex = 0; sex < (int)global::Pml.Sex.NUM; sex++)
                    {
                        AddSearchList(defaultMsgFile, GetCalcTextID(global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, sex), null);
                    }
                    break;

                case global::Dpr.UI.BoxWindow.SearchType.Item:
                    for (int value = 0; value < (int)global::Dpr.UI.BoxWindow.SearchItem.MAX; value++)
                    {
                        AddSearchList(defaultMsgFile, GetCalcTextID(global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, value), null);
                    }
                    break;

                case global::Dpr.UI.BoxWindow.SearchType.Mark:
                {
                    // Labels = 2-bit colour of each mark inside SearchData.mark (read each time).
                    for (int mark = 0; mark < (int)global::Pml.PokePara.BoxMark.MARK_NUM; mark++)
                    {
                        int color = (SearchData.mark >> (2 * mark)) & 3;
                        SearchItemList.Add(new global::Dpr.UI.BoxWindow.SearchItemData(string.Format("{0}", color), null));
                    }

                    // Mark sprites from the Mark category button (explicit cast; foreach disposes).
                    foreach (global::Dpr.UI.IUIButton scrollItem in _searchTypeScroller.ScrollItems)
                    {
                        global::Dpr.UI.BoxSearchItem searchItem = (global::Dpr.UI.BoxSearchItem)scrollItem;
                        if (searchItem.GetIndex() == (int)global::Dpr.UI.BoxWindow.SearchType.Mark)
                        {
                            global::UnityEngine.UI.Image[] markImages = searchItem.MarkImages;
                            for (int i = 0; i < markImages.Length; i++)
                            {
                                SearchItemList[i].MarkSprite = markImages[i].sprite;
                            }
                            break;
                        }
                    }
                    break;
                }

                case global::Dpr.UI.BoxWindow.SearchType.Team:
                {
                    global::Dpr.Message.MessageMsgFile boxNameFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::Dpr.UI.BoxWindow.BoxNameFileName);
                    for (int team = 0; team < global::Dpr.Box.BoxWork.TEAM_MAX; team++)
                    {
                        string teamName = global::Dpr.Box.BoxWork.GetTeamName(team);
                        if (string.IsNullOrEmpty(teamName))
                        {
                            global::Dpr.Message.MessageWordSetHelper.SetGlossaryWordFromMsgFile(0, boxNameFile, global::Dpr.UI.BoxParty.GetTeamNameID(team));
                        }
                        else
                        {
                            global::Dpr.Message.MessageWordSetHelper.SetStringWord(0, teamName);
                        }
                        AddSearchList(defaultMsgFile, global::Dpr.UI.BoxWindow.SearchMsgData[CurrentIndex].Item3, null);
                    }
                    break;
                }

                default:
                    // None / MAX / out of range: nothing.
                    break;
            }
        }
    }
}
