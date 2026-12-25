namespace Dpr.Contest
{
    public partial class ContestController
    {
        private void UpdateDanceSection(float deltaTime, float elapsedTime)
        {
            if (danceSection.UpdateSection(deltaTime, elapsedTime))
            {
                if (contestViewSystem.IsEnd && !ContestSoundPlayer.player.PlayingMusic)
                {
                    danceSection.FinishSection();
                }
                else if (contestViewSystem.IsEnd)
                {
                    // Ours: watchdog for a "music ended" signal that never comes.
                    if (pcDanceEndWaitStart < 0f)
                    {
                        pcDanceEndWaitStart = UnityEngine.Time.unscaledTime;
                        UnityEngine.Debug.Log("[Contest] the dance sequence ended, waiting for the music's end");
                    }
                    else if (UnityEngine.Time.unscaledTime - pcDanceEndWaitStart > 20f)
                    {
                        UnityEngine.Debug.LogWarning("[Contest] the music's end never came - the dance finishes now");
                        pcDanceEndWaitStart = -1f;
                        danceSection.FinishSection();
                    }
                }
            }
            else if (!danceSection.IsActive)
            {
                RequestChangeSectionId(ContestWork.IsMultiMode ? SectionID.WaitAsync : SectionID.PreLoadResult);
            }
        }
    }
}
