// Clean-room implementation of three Dpr.Contest.ContestController members (ApplyReceivedPlayerResultScore,
// OnChangeSectionWaitAsync, OnRecievePacket), written only from the clean-room batch 5 spec and
// its interface.

namespace Dpr.Contest
{
    public partial class ContestController
    {
        /// <summary>Copies the result scores received over the network into the matching player entities' data models.</summary>
        private void ApplyReceivedPlayerResultScore()
        {
            for (int i = 0; i < global::Dpr.Contest.ContestDataConstants.MAX_PARTICIPANT_NUM; i++)
            {
                if (!receivedScores[i].isReceive)
                {
                    continue;
                }

                // Entity array touched only for received slots (QUESTIONS 3).
                global::Dpr.Contest.ContestPlayerEntity entity = objectManagerPtr.GetPlayerEntities()[i];
                global::Dpr.Contest.AContestPlayerData playerData = entity.PlayerData;

                // Plain field copies; isReceive is not cleared.
                playerData.visualDataModel.heartNum = receivedScores[i].visualScore;
                playerData.danceDataModel.danceScore = receivedScores[i].danceScore;
                playerData.danceDataModel.skillScore = receivedScores[i].wazaScore;
            }
        }

        /// <summary>On-enter handler of SectionID.WaitAsync: broadcasts own (and, on the host, NPC) result scores and raises main flags.</summary>
        private void OnChangeSectionWaitAsync()
        {
            global::Dpr.Contest.ContestPlayerEntity[] entities = objectManagerPtr.GetPlayerEntities();

            for (int i = 0; i < entities.Length; i++)
            {
                global::Dpr.Contest.ContestPlayerEntity entity = entities[i];
                global::Dpr.Contest.PlayerType playerType = entity.PlayerType;

                if (playerType == global::Dpr.Contest.PlayerType.User)
                {
                    SendResultScore(entity);
                }
                else if (playerType == global::Dpr.Contest.PlayerType.NPC)
                {
                    if (network.IsHost())
                    {
                        // The loop index is the station index here.
                        network.SetMainFlag(i, true);
                        SendResultScore(entity);
                    }
                }
            }

            // Always.
            network.SetMainFlag(network.MyStationIndex, true);

            // Step S: the player data's own index, not the loop index.
            void SendResultScore(global::Dpr.Contest.ContestPlayerEntity target)
            {
                global::Dpr.Contest.AContestPlayerData playerData = target.PlayerData;
                network.SendResultScoreToAll(
                    playerData.index,
                    playerData.visualDataModel.heartNum,
                    playerData.danceDataModel.danceScore,
                    playerData.danceDataModel.skillScore);
            }
        }

        /// <summary>
        /// Handles a packet of another player: the start of the contest, the other dancers' moves, the final scores.
        /// Packets of other kinds are left unread.
        /// </summary>
        private void OnRecievePacket(byte dataID, global::INL1.PacketReader pr)
        {
            switch (dataID)
            {
                case global::Dpr.NetworkUtils.NetworkConstants.WAIT_STATION_FRAME:
                    LimitStartCountdown(network.ReceiveWaitFrameData(pr));
                    break;

                case (byte)global::Dpr.Contest.SendDataType.Notice:
                    OnReceiveNotice(network.ReceiveNoticeData(pr));
                    break;

                case (byte)global::Dpr.Contest.SendDataType.LaunchSkill:
                case (byte)global::Dpr.Contest.SendDataType.Score:
                    FollowOtherDancer((global::Dpr.Contest.SendDataType)dataID, pr);
                    break;

                case (byte)global::Dpr.Contest.SendDataType.ResultScore:
                    StoreResultScoreOfPlayer(network.ReceiveResultScoreData(pr).data);
                    break;
            }
        }

        /// <summary>
        /// Sets when the start countdown ends and lets the coroutine that waits for this go on. A countdown that is
        /// running keeps the time it has counted.
        /// </summary>
        private void LimitStartCountdown(float limitTime)
        {
            waitTimer ??= new global::Dpr.MsgWindow.WaitTimer();
            waitTimer.SetLimitTime(limitTime);
            bIsRecieveWaitTime = true;
        }

        /// <summary>
        /// Passes on what another dancer did. Outside the dance it is too early or too late for that, but the contents
        /// are read all the same: other listeners get the same reader.
        /// </summary>
        private void FollowOtherDancer(global::Dpr.Contest.SendDataType kind, global::INL1.PacketReader pr)
        {
            bool isDancing = currentSectionID == global::Dpr.Contest.SectionID.Dance;

            if (kind == global::Dpr.Contest.SendDataType.LaunchSkill)
            {
                global::Dpr.Contest.LaunchSkillNetData launchSkill = network.ReceiveLaunchSkillData(pr);
                if (isDancing)
                    danceSection.ReceiveLaunchSkill(launchSkill);
            }
            else
            {
                global::Dpr.Contest.ScoreNetData score = network.ReceiveScoreData(pr);
                if (isDancing)
                    danceSection.ReceiveScore(score);
            }
        }

        /// <summary>
        /// Notes a player's final scores and that this player is done. The index comes from another machine, so one
        /// that fits no entry is ignored.
        /// </summary>
        private void StoreResultScoreOfPlayer(global::Dpr.Contest.ResultScore result)
        {
            int playerIndex = result.playerIndex;
            if (receivedScores == null || playerIndex >= receivedScores.Length)
                return;

            receivedScores[playerIndex] = new global::Dpr.Contest.ReceivedPlayerResultScore
            {
                isReceive = true,
                visualScore = result.visualScore,
                danceScore = result.danceScore,
                wazaScore = result.wazaScore,
            };
            network.SetMainFlag(playerIndex, true);
        }
    }
}
