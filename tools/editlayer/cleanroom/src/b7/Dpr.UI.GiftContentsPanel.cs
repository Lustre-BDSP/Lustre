// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.UI.GiftContentsPanel.SetContentsText(RecvData), written only from
// the clean-room batch 7 spec and its interface.

namespace Dpr.UI
{
    public partial class GiftContentsPanel
    {
        /// <summary>Sets the word tags of the "what you received" sentence and formats it into contentsText.</summary>
        private void SetContentsText(global::DPData.MysteryGift.RecvData data)
        {
            string label;

            switch ((global::DPData.MysteryGift.DataType)data.dataType)
            {
                case global::DPData.MysteryGift.DataType.Monster:
                    if (data.monsData.isEgg == 0)
                    {
                        global::Dpr.Message.MessageWordSetHelper.SetMonsNameWord(5, (int)data.monsData.no);
                        label = global::PcPlatform.PcGameText.Lit(13692);
                    }
                    else if (data.monsData.no == (int)global::Pml.MonsNo.MANAFI)
                    {
                        label = global::PcPlatform.PcGameText.Lit(13693);
                    }
                    else
                    {
                        label = global::PcPlatform.PcGameText.Lit(13694);
                    }
                    break;

                case global::DPData.MysteryGift.DataType.Items:
                {
                    // Tags by slot POSITION (5 + 2p / 6 + 2p); "num is 1" from the last non-empty slot.
                    int count = 0;
                    bool isSingle = false;
                    for (int p = 0; p < data.itemDatas.Length; p++)
                    {
                        global::DPData.MysteryGift.ItemInfo item = data.itemDatas[p];
                        if (item.itemNo == 0)
                        {
                            continue;
                        }
                        count++;
                        global::Dpr.Message.MessageWordSetHelper.SetItemWord(5 + 2 * p, (int)item.itemNo, (int)item.num);
                        global::Dpr.Message.MessageWordSetHelper.SetDigitWord(6 + 2 * p, (int)item.num);
                        isSingle = item.num == 1;
                    }

                    if (count == 1)
                    {
                        label = isSingle ? ItemLabelNames[0] : ItemLabelNames[1];
                    }
                    else if (count >= 2 && count < ItemLabelNames.Length)
                    {
                        label = ItemLabelNames[count];
                    }
                    else
                    {
                        return;
                    }
                    break;
                }

                case global::DPData.MysteryGift.DataType.DressUp:
                {
                    int count = 0;
                    for (int p = 0; p < data.dressIds.Length; p++)
                    {
                        uint dressId = data.dressIds[p];
                        if (dressId == 0)
                        {
                            continue;
                        }
                        global::XLSXContent.CharacterDressData.SheetData dress = global::GameData.DataManager.GetCharacterDressData((int)dressId);
                        if (dress == null)
                        {
                            continue; // not counted
                        }
                        count++;
                        global::Dpr.Message.MessageWordSetHelper.SetDressupItemNameWord(5 + p, dress.MSLabel);
                    }

                    // Shipped quirk: upper bound from ItemLabelNames.
                    if (count < 1 || count >= ItemLabelNames.Length)
                    {
                        return;
                    }
                    label = DressUpLabelNames[count];
                    break;
                }

                case global::DPData.MysteryGift.DataType.Money:
                    global::Dpr.Message.MessageWordSetHelper.SetDigitWord(5, (int)data.moneyData);
                    label = global::PcPlatform.PcGameText.Lit(13695);
                    break;

                case global::DPData.MysteryGift.DataType.UnderGroundItem:
                {
                    int count = 0;
                    bool isSingle = false;
                    for (int p = 0; p < data.itemDatas.Length; p++)
                    {
                        global::DPData.MysteryGift.ItemInfo item = data.itemDatas[p];
                        if (item.itemNo == 0)
                        {
                            continue;
                        }
                        count++;
                        global::Dpr.Message.MessageWordSetHelper.SetUgItemNameWord(5 + 2 * p, (int)item.itemNo, (int)item.num);
                        global::Dpr.Message.MessageWordSetHelper.SetDigitWord(6 + 2 * p, (int)item.num);
                        isSingle = item.num == 1;
                    }

                    if (count == 1)
                    {
                        label = isSingle ? UnderGroundItemLabelNames[0] : UnderGroundItemLabelNames[1];
                    }
                    else if (count >= 2 && count < ItemLabelNames.Length) // shipped quirk: ItemLabelNames length
                    {
                        label = UnderGroundItemLabelNames[count];
                    }
                    else
                    {
                        return;
                    }
                    break;
                }

                default:
                    // Invalid, BattlePoint, > 6: nothing at all.
                    return;
            }

            contentsText.SetFormattedText(() => { }, MessageFileName, label);
        }
    }
}
