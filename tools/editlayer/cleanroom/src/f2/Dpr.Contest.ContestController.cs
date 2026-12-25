// Clean-room implementation of Dpr.Contest.ContestController.DoNextSection(), written only from
// the clean-room fast 2 spec and its interface.

namespace Dpr.Contest
{
    public partial class ContestController
    {
        /// <summary>"On enter" step of the section machine: starts whatever the current section needs.</summary>
        private void DoNextSection()
        {
            switch (currentSectionID)
            {
                case global::Dpr.Contest.SectionID.Opening:
                    if (global::Dpr.Contest.ContestWork.IsMultiMode && !network.CanPlayNetworkContest())
                    {
                        OnSessionError();
                        return;
                    }

                    openingSection.StartSection();
                    return;

                case global::Dpr.Contest.SectionID.Visual:
                    if (global::Dpr.Contest.ContestWork.IsMultiMode)
                    {
                        OnChangeSectionToVisual();
                    }

                    visualSection.StartSection();
                    contestViewSystem.Play();
                    objectManagerPtr.RegistVisualHeartUpdate();
                    objectManagerPtr.SetAllPokemonAnimSound(true);
                    objectManagerPtr.SetAudienceUpdateFlag(false);
                    return;

                case global::Dpr.Contest.SectionID.Dance:
                    objectManagerPtr.RemoveVisualHeartUpdate();
                    objectManagerPtr.SetAllPokemonAnimSound(false);
                    objectManagerPtr.SetAudienceUpdateFlag(true);
                    danceSection.StartSection();
#if !SWITCH
                    // Ours (PC port): clear the dance-end watchdog of UpdateDanceSection ("not waiting").
                    pcDanceEndWaitStart = -1f;
#endif
                    objectManagerPtr.PlayAllLightFxActive();
                    return;

                case global::Dpr.Contest.SectionID.PreLoadResult:
                    if (dataModel.IsTutorial)
                    {
                        RequestChangeSectionId(global::Dpr.Contest.SectionID.Result);
                        return;
                    }

                    global::SmartPoint.AssetAssistant.Sequencer.Start(IE_LoadResultResource()); // Coroutine not kept (shipped)
                    return;

                case global::Dpr.Contest.SectionID.WaitAsync:
                    OnChangeSectionWaitAsync();
                    return;

                case global::Dpr.Contest.SectionID.Result:
                    resultSection.StartSection(resultDataModel);
                    return;

                case global::Dpr.Contest.SectionID.Restart:
                    global::SmartPoint.AssetAssistant.Sequencer.Start(IE_RestartContest()); // Coroutine not kept (shipped)
                    return;

                default:
                    // NetworkError, End or any value outside the enum: nothing.
                    return;
            }
        }
    }
}
