namespace Dpr.Contest
{
    public partial class ResultTotalScores
    {
        // Names the best performers one after the other, each for a while, then leaves the screen.
        private void UpdateAnounceWinner(float deltaTime)
        {
            if (!waitTimer.IsFinishWait(deltaTime))
            {
                return;
            }

            // Participants who are no best performers are passed over without a wait of their own.
            bool isNamed = false;
            while (!isNamed && announcedPlayerIndex < playerDataArray.Length)
            {
                var player = playerDataArray[announcedPlayerIndex];
                announcedPlayerIndex++;
                if (player.isBestPlayer)
                {
                    ShowBestPerformerMessage(player);
                    isNamed = true;
                }
            }

            if (announcedPlayerIndex < playerDataArray.Length)
            {
                waitTimer.ResetTimer();
            }
            else
            {
                TransitionWaitState(global::Dpr.Contest.ResultTotalScores.StateID.Leave, settingsData.waitTimeData.waitTransitionPersonalScore);
            }
        }

        private void ShowBestPerformerMessage(global::Dpr.Contest.ResultPlayerDataModel player)
        {
            // The message is formatted when it opens, so the words have to be complete before that.
            global::Dpr.Message.MessageManager.Instance.ClearTagWordParams();
            global::Dpr.Message.MessageWordSetHelper.SetPlayerNickNameWord(0, new global::Dpr.Message.PlayerNameData
            {
                nickName = player.userNickName,
                genderid = (int)player.playerSex,
                lanugageId = player.playerLangID,
            });
            global::Dpr.Message.MessageWordSetHelper.SetPokemonNickNameWord(1, new global::Dpr.Message.MonsNameData
            {
                nickName = player.partnerNickName,
                genderid = (int)player.monsSex,
                languageId = player.monsLangID,
                isEgg = false,
            });
            resultMsg.ShowMessage(global::PcPlatform.PcGameText.Lit(15911));
        }
    }
}
