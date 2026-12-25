// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the coroutine Dpr.UI.GiftListWindow.ReceiveGift(int), written only from
// the clean-room batch 3 spec and its interface.
// A C# iterator: the compiler generates its own state machine (replaces the original <ReceiveGift>d__28, whose MoveNext the
// player must not keep). Every wait is "yield return null".

namespace Dpr.UI
{
    public partial class GiftListWindow
    {
        /// <summary>Receives the Mystery Gift of list entry selectIndex: checks, gives, records, saves, plays the demo.</summary>
        private System.Collections.IEnumerator ReceiveGift(int selectIndex)
        {
            // Eligibility.
            global::Dpr.UI.GiftListItemInfo entry = giftListItemInfoList[selectIndex];
            global::DPData.MysteryGift.CanReceiveResult canReceive = entry.CanReceive();
            if (canReceive == global::DPData.MysteryGift.CanReceiveResult.NG)
            {
                ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17500));
                yield break;
            }

            if (canReceive == global::DPData.MysteryGift.CanReceiveResult.NG_Today)
            {
                ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17501));
                yield break;
            }

            if (canReceive == global::DPData.MysteryGift.CanReceiveResult.NG_TodayFull)
            {
                ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17502));
                yield break;
            }

            // Struct copy; later writes go to this copy.
            global::DPData.MysteryGiftData giftData = entry.GiftData;
            global::DPData.MysteryGift.DataType dataType = (global::DPData.MysteryGift.DataType)giftData.commonData.dataType;

            // Room check.
            if (dataType == global::DPData.MysteryGift.DataType.Monster
                && global::PlayerWork.playerParty.IsFull()
                && global::Dpr.Box.BoxPokemonWork.GetSpaceCountAll() == 0)
            {
                ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17503));
                yield break;
            }

            // Message window.
            _input.inputEnabled = false;
            global::Dpr.MsgWindow.MsgWindowParam msgParam = new global::Dpr.MsgWindow.MsgWindowParam();
            msgParam.useMsgFile = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::PcPlatform.PcGameText.Lit(13691));
            msgParam.labelName = global::PcPlatform.PcGameText.Lit(17504);
            msgParam.inputCloseEnabled = false;
            msgParam.wndAnchorPos = MsgWindowAnchorPos;
            OpenMessageWindow(msgParam);
            yield return null;

            // Serial-code gifts only.
            if (isSerialUsed)
            {
                bool serialDone = false;
                bool serialSucceeded = false;
                networkController.UpdateSerialCodeUsed(succeeded =>
                {
                    serialSucceeded = succeeded;
                    serialDone = true;
                });

                while (!serialDone)
                {
                    yield return null;
                }

                if (!serialSucceeded)
                {
                    Show();
                    _input.inputEnabled = true;
                    yield break;
                }
            }

            // Give the content.
            global::Dpr.Demo.Demo_MysteryGift demo = new global::Dpr.Demo.Demo_MysteryGift();
            uint reportItemNo = 0;
            uint reportItemCount = 0;
            uint reportWearNo = 0;
            uint reportUgItemNo = 0;
            uint reportMoney = 0;
            string messageLabel = null;
            bool given = false;

            switch (dataType)
            {
                case global::DPData.MysteryGift.DataType.Monster:
                {
                    global::Pml.PokePara.PokemonParam pp = global::MysteryGiftWork.CreatePokemonParam(giftData.pokemonData);
                    bool isEgg = pp.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG);

                    // No catalog entry: handled like an invalid type (given stays false).
                    if (global::GameData.DataManager.GetPokemonCatalog(pp.GetMonsNo(), pp.GetFormNo(), pp.GetSex(), pp.IsRare(), isEgg) == null)
                    {
                        break;
                    }

                    // Memo.
                    uint place = (uint)pp.GetMemories(global::Pml.PokePara.Memories.FIRST_CONTACT_PLACE);
                    if (isEgg)
                    {
                        global::poketool.poke_memo.poketool_poke_memo.SetFromEggTaken(pp, global::PlayerWork.playerStatus, place);
                    }
                    else
                    {
                        System.DateTime now = global::GameManager.nowTime;
                        global::poketool.poke_memo.poketool_poke_memo.SetFromDistribution(pp, place, (uint)(now.Year % 100), (uint)now.Month, (uint)now.Day);
                    }

                    // Read BEFORE registering.
                    demo.isGetMons = global::ZukanWork.IsGet((uint)pp.GetMonsNo());
                    if (!isEgg)
                    {
                        global::ZukanWork.SetPoke(pp, global::DPData.GET_STATUS.GET);
                        FieldPoketch.AddPokemonHistory(pp);
                    }

                    // Ours (Nuzlocke option; OnObtain returns null at once when off -> original behaviour).
                    string refusal = global::Nuzlocke.NzField.OnObtain(pp, global::Nuzlocke.ObtainKind.MysteryGift);
                    int tray = 0;
                    int pos;
                    if (refusal != null && global::Dpr.Box.BoxPokemonWork.PutPokemonEmptyTrayAll(pp, ref tray, out pos))
                    {
                        messageLabel = global::PcPlatform.PcGameText.Lit(17506);
                    }
                    else if (global::PlayerWork.playerParty.IsFull())
                    {
                        // First empty slot over all trays.
                        tray = 0;
                        global::Dpr.Box.BoxPokemonWork.PutPokemonEmptyTrayAll(pp, ref tray, out pos);
                        messageLabel = global::PcPlatform.PcGameText.Lit(17506);
                    }
                    else
                    {
                        global::PlayerWork.playerParty.AddMember(pp);
                        messageLabel = global::PcPlatform.PcGameText.Lit(17507);
                    }

                    demo.gift_Pokemon = pp;
                    given = true;
                    break;
                }

                case global::DPData.MysteryGift.DataType.Items:
                {
                    var itemInfos = giftData.itemData.itemInfos;
                    foreach (var itemInfo in itemInfos)
                    {
                        if (itemInfo.itemNo == 0)
                        {
                            continue;
                        }

                        global::ItemWork.AddItem((int)itemInfo.itemNo, (int)itemInfo.num);
                        reportItemCount++;
                        global::MysteryGiftWork.ReceiveItemGift(itemInfo.itemNo);
                    }

                    // The FIRST entry's number, even if 0.
                    reportItemNo = itemInfos[0].itemNo;
                    given = true;
                    break;
                }

                case global::DPData.MysteryGift.DataType.DressUp:
                {
                    // playerSex true = male.
                    uint[] dressIds = global::PlayerWork.playerSex ? giftData.dressUpData.maleDressIds : giftData.dressUpData.femaleDressIds;
                    foreach (uint dressId in dressIds)
                    {
                        global::MysteryGiftWork.ReceiveDressUpItemGift(dressId);
                    }

                    reportWearNo = dressIds[0];
                    given = true;
                    break;
                }

                case global::DPData.MysteryGift.DataType.Money:
                {
                    global::MoneyWork.Add((int)giftData.moneyData);
                    reportMoney = giftData.moneyData;
                    given = true;
                    break;
                }

                case global::DPData.MysteryGift.DataType.UnderGroundItem:
                {
                    var ugItemInfos = giftData.underGroundItemData.itemInfos;
                    foreach (var ugItemInfo in ugItemInfos)
                    {
                        if (ugItemInfo.itemNo == 0)
                        {
                            continue;
                        }

                        // Not counted.
                        global::UgItemWork.AddUgItem((int)ugItemInfo.itemNo, (int)ugItemInfo.num);
                    }

                    reportUgItemNo = ugItemInfos[0].itemNo;
                    given = true;
                    break;
                }
            }

            // Invalid / BattlePoint / any other type, and the Monster-without-catalog case.
            if (!given)
            {
                _input.inputEnabled = true;
                CloseMessageWindow();
                RefreshScrollView();
                ShowErrorWindow(global::PcPlatform.PcGameText.Lit(17505));
                yield break;
            }

            // Record (struct copies).
            global::DPData.MysteryGift.RecvData recv = entry.RecvData;
            global::MysteryGiftWork.GetGameServerTime(out giftData.commonData.timestamp);
            recv.timestamp = giftData.commonData.timestamp;
            global::MysteryGiftWork.SetReceiveFlag(giftData);
            global::MysteryGiftWork.AddRecvData(recv);

            // Play report.
            if (isSerialUsed)
            {
                global::PlayReportManager.SaveReportLog_FushigiSerial(recv.deliveryId, (uint)recv.monsData.no, (uint)recv.monsData.form,
                    reportItemNo, reportItemCount, reportWearNo, reportUgItemNo, 0, reportMoney, 0);
            }
            else
            {
                global::PlayReportManager.SaveReportLog_FushigiNet(recv.deliveryId, (uint)recv.monsData.no, (uint)recv.monsData.form,
                    reportItemNo, reportItemCount, reportWearNo, reportUgItemNo, 0, reportMoney, 0);
            }

            // Save.
            global::PlayerWork.SaveAsync(true, true);
            while (global::PlayerWork.IsSaveSystemBusy())
            {
                yield return null;
            }

            CloseMessageWindow();
            Hide();
            global::SmartPoint.Components.Fader.FadeOut();
            while (global::SmartPoint.Components.Fader.fadeOutProgress < 1f)
            {
                yield return null;
            }

            // Demo.
            bool demoEnded = false;
            demo.OnEndDemo = () => { demoEnded = true; };
            FieldCanvas.PlayDemoOrStock(demo);
            while (!demoEnded)
            {
                yield return null;
            }

            // Completion window.
            global::Audio.AudioManager.Instance.PostEvent(global::AK.EVENTS.B_OTH007);
            completeWindow.Setup(recv);
            completeWindow.onClosed = closedWindow =>
            {
                _input.inputEnabled = true;
                RefreshScrollView();
                if (IsNoItem)
                {
                    // No null test, as shipped.
                    onClosed(null);
                }
                else
                {
                    Show();
                }
            };
            completeWindow.SetInputEnable(false);
            completeWindow.Show();
            isShowComplete = true;
            global::SmartPoint.Components.Fader.FadeIn();
            while (global::SmartPoint.Components.Fader.fadeInProgress < 1f)
            {
                yield return null;
            }

            yield return null;

            if (!string.IsNullOrEmpty(messageLabel))
            {
                completeWindow.ShowMessage(messageLabel);
            }

            completeWindow.SetInputEnable(true);
        }
    }
}
