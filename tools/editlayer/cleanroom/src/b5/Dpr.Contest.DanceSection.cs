// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Contest.DanceSection.ReceiveScore / ReceiveLaunchSkill, written only from
// the clean-room batch 5 spec, the clean-room batch 5 spec
// and its interface.

namespace Dpr.Contest
{
    public partial class DanceSection
    {
        /// <summary>Applies a remote dancer's absolute score: live-score increment, hearts, tension sync.</summary>
        public void ReceiveScore(global::Dpr.Contest.ScoreNetData scoreData)
        {
            byte playerIndex = scoreData.data.playerIndex;
            byte score = scoreData.data.score;
            byte tension = scoreData.data.tension;

            global::Dpr.Contest.PlayerDanceDataModel danceData = dataModel.GetPlayerDanceDataByIndex(playerIndex);

            int addScore = score - danceData.totalDanceScore;
            if (addScore < 0)
            {
                global::Dpr.Contest.ContestUtils.EmitLog(string.Format(global::PcPlatform.PcGameText.Lit(6049), playerIndex));
                addScore = 0;
            }

            // Also when 0.
            danceData.AddLiveScore(addScore);

            if (danceData.StackLiveScore > 0)
            {
                EmitHeart(playerIndex, dancePlayerArray[playerIndex].PlayerType);
            }

            // TensionID counts down towards excitement (VeryHigh = 0).
            global::Dpr.Contest.TensionID previous = danceData.tension;
            danceData.ForceSetTension(tension);
            if (danceData.tension != previous)
            {
                bool isUp = (int)danceData.tension < (int)previous;
                uiPlayerStatus.SetTensionID(playerIndex, danceData.tension, isUp);
            }
        }

        /// <summary>Launches a remote dancer's skill locally, shortened by the packet's lateness.</summary>
        public void ReceiveLaunchSkill(global::Dpr.Contest.LaunchSkillNetData launchSkillData)
        {
            float startElapsedTime = launchSkillData.data.startElapsedTime;
            float duration = launchSkillData.data.duration;
            byte playerIndex = launchSkillData.data.playerIndex;

            global::Dpr.Contest.ADancePlayer player = dancePlayerArray[playerIndex];

            // Not clamped.
            float remaining = duration - (elapsedTime - startElapsedTime);

            player.SetSkillAnimDuration(remaining);

            player.ForceLaunchSkill(startElapsedTime);

            // elapsedTime is read again here.
            global::Dpr.Contest.ContestUtils.EmitLog(string.Format(
                global::PcPlatform.PcGameText.Lit(6048), startElapsedTime, remaining + elapsedTime));
        }
    }
}
