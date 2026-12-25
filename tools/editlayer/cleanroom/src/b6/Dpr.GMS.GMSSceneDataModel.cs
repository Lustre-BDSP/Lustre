// Clean-room implementation of Dpr.GMS.GMSSceneDataModel.IE_CreatePointHistoryData() and OnReceivePokeData(int, byte[]),
// written only from the clean-room batch 6 spec,
// the clean-room batch 6 spec and its interface.
// IE_CreatePointHistoryData is a C# iterator method; it replaces the compiler state machine <IE_CreatePointHistoryData>d__42.

namespace Dpr.GMS
{
    public partial class GMSSceneDataModel
    {
        /// <summary>Builds every map point's history models from the save, one frame pause per 60 points, then finalises.</summary>
        private System.Collections.IEnumerator IE_CreatePointHistoryData()
        {
            int completed = 0;

            // maxPointNum re-read every iteration.
            for (int i = 0; i < maxPointNum; i++)
            {
                // a.
                GMSPointDataModel pointModel = GetPointDataModelByIndex(i);

                // b.
                global::DPData.GMS_POINT_HISTORY_DATA[] historyDatas = global::PlayerWork.gmsData.pointDatas[i].historyDatas;

                // c. Save arrays read from PlayerWork per point / slot.
                for (int j = 0; j < historyDatas.Length; j++)
                {
                    global::DPData.GMS_POINT_HISTORY_EXT_DATA extData =
                        global::PlayerWork.gmsExtData[GMSWork.CalcPointExtDataIndex(i, j)];
                    PointHistoryDataModel model = CreatePointHistoryDataModelByHistoryData(historyDatas[j], extData);
                    if (model != null)
                    {
                        pointModel.AddHistoryData(model);
                    }
                }

                // d.
                completed++;
                if (completed % GMSDataConstants.CREATE_POINT_DATA_SPAN == 0)
                {
                    yield return null;
                }
            }

            // No extra yield.
            ResetData();
            msgManagerPtr.ClearTagWordParams();
            coroutineCreatePointHistoryData = null;
            bIsReady = true;
        }

        /// <summary>Trade partner's Pokemon arrived: build, sanitise, own, store in the sent slot, Pokedex, trade evolution, result record.</summary>
        public void OnReceivePokeData(int pointNo, byte[] coreData)
        {
            tradeDemoParam = new global::Dpr.Demo.Demo_Trade();
            tradeDemoParam.isDisableMainCamera = false;

            tradeResultData.receiveData.pointIndex = pointNo;

            global::Pml.PokePara.PokemonParam received = new global::Pml.PokePara.PokemonParam();
            received.Deserialize_Core(coreData);

            uint lang = received.GetLangId();

            received.SetNickName(global::Dpr.SubContents.Utils.CheckNGPokeName(received));

            // The returned string is stored.
            string parentName = received.GetParentName();
            string checkedParentName = global::Dpr.SubContents.Utils.CheckNGTrainerName(ref parentName,
                (global::Dpr.Message.MessageEnumData.MsgLangId)lang);
            received.SetParentName(checkedParentName);

            // The past-parents name inside the Pokemon is not rewritten.
            string pastParentsName = received.GetPastParentsName();
            if (string.IsNullOrEmpty(pastParentsName))
            {
                tradeResultData.parentName = received.GetParentName();
            }
            else
            {
                lang = received.GetPastParentsLangID();
                tradeResultData.parentName = global::Dpr.SubContents.Utils.CheckNGTrainerName(ref pastParentsName,
                    (global::Dpr.Message.MessageEnumData.MsgLangId)lang);
            }
            tradeResultData.parentLangId = (global::Dpr.Message.MessageEnumData.MsgLangId)lang;

            global::Pml.PokePara.OwnerInfo ownerInfo = new global::Pml.PokePara.OwnerInfo(in global::PlayerWork.playerStatus);
            received.UpdateOwnerInfo(ownerInfo);

            uint cassette = received.GetCassetteVersion();
            if ((cassette == global::CassetVersion.DPR_B || cassette == global::CassetVersion.DPR_S)
                && received.GetMemories(global::Pml.PokePara.Memories.EGG_TAKEN_PLACE) == 0)
            {
                received.SetMemories(global::Pml.PokePara.Memories.EGG_TAKEN_PLACE, 0xFFFF);
            }

            // Snapshot as received (before any evolution).
            global::Pml.PokePara.PokemonParam snapshot = new global::Pml.PokePara.PokemonParam();
            snapshot.CopyFrom(received);

            // Before registering.
            tradeDemoParam.IsGetMonsNo = global::ZukanWork.IsGet((uint)received.GetMonsNo());
            global::ZukanWork.SetPoke(received, global::DPData.GET_STATUS.GET);

            // Party fetched once; trayIndex read once.
            global::Pml.PokeParty party = global::PlayerWork.playerParty;
            int trayIndex = tradeResultData.sendData.trayIndex;
            if (trayIndex >= 0)
            {
                global::Dpr.Box.BoxPokemonWork.UpdatePokemon(received, trayIndex, tradeResultData.sendData.indexInTray);
                global::Dpr.BallDeco.BallDecoWork.RemoveAttachCapsule(tradeResultData.sendData.trayIndex,
                    tradeResultData.sendData.indexInTray);
            }
            else
            {
                // AddMember's result ignored (full party: the reorder still runs on the unchanged count).
                party.AddMember(received);
                int last = (int)party.GetMemberCount() - 1;
                if (tradeResultData.sendData.indexInTray != last && last > tradeResultData.sendData.indexInTray)
                {
                    // Party re-fetched and indexInTray re-read every step.
                    for (int k = last; k > tradeResultData.sendData.indexInTray; k--)
                    {
                        global::PlayerWork.playerParty.ExchangePosition((byte)k, (byte)(k - 1));
                    }
                }
                global::Dpr.BallDeco.BallDecoWork.RemoveAttachCapsule(-1, tradeResultData.sendData.indexInTray);
            }

            evolvedTargetPokeParam.pokeParam = null;
            evolvedTargetPokeParam.isTeam = false;
            evolvedTargetPokeParam.teamIndex = -1;
            evolvedTargetPokeParam.teamPos = -1;

            // The received Pokemon is its own pair Pokemon (shipped).
            global::Pml.MonsNo nextMonsNo = global::Pml.MonsNo.NULL;
            uint routeIndex = 0;
            if (received.CanEvolveByTrade(received, ref nextMonsNo, ref routeIndex))
            {
                // a.
                global::Pml.PokePara.PokemonParam target = trayIndex < 0
                    ? party.GetMemberPointer((uint)tradeResultData.sendData.indexInTray)
                    : global::Dpr.Box.BoxPokemonWork.GetPokemon(trayIndex, tradeResultData.sendData.indexInTray);

                // b.
                target.Evolve(nextMonsNo, routeIndex);

                // c. Before registering.
                tradeDemoParam.IsGetEvolvedMonsNo = global::ZukanWork.IsGet((uint)nextMonsNo);

                // d.
                evolvedTargetPokeParam.pokeParam = target;
                evolvedTargetPokeParam.isTeam = trayIndex < 0;
                evolvedTargetPokeParam.teamIndex = tradeResultData.sendData.trayIndex;
                evolvedTargetPokeParam.teamPos = tradeResultData.sendData.indexInTray;
                tradeDemoParam.FriendPokeParam = evolvedTargetPokeParam;

                // e.
                if (trayIndex >= 0)
                {
                    global::Dpr.Box.BoxPokemonWork.UpdatePokemon(target, trayIndex, tradeResultData.sendData.indexInTray);
                }

                // f.
                global::ZukanWork.SetPoke(target, global::DPData.GET_STATUS.GET);
            }

            System.DateTime now = global::GameManager.nowTime;
            tradeResultData.year = now.Year;
            tradeResultData.month = (byte)now.Month;
            tradeResultData.day = (byte)now.Day;
            tradeResultData.receiveData.pokeParam = snapshot;
            tradeResultData.receiveData.coreData = snapshot.GetCoreData();
        }
    }
}
