// Clean-room implementation of InterviewWork.SetTopicRecord(InterviewWork.Type), written only from
// the clean-room batch 3 spec and its interface.

public partial class InterviewWork
{
    /// <summary>Records the data of a TV interview topic and enables its program.</summary>
    public static void SetTopicRecord(global::InterviewWork.Type type)
    {
        // TypeToProgramDict lookup (37 when the type is not in the table).
        var program = TypeToProgram(type);

        switch (type)
        {
            case global::InterviewWork.Type.YourPokemon:
            {
                global::TvWork.RecordTvStrDataSet(global::DPData.TV_DATA_ID_STR_DEF.YourPokemonPlayerName, global::PlayerWork.userName);
                uint index = global::PlayerWork.playerParty.GetMemberTopIndex(global::Pml.PokeParty.SearchType.NOT_EGG);

                // 6 = no non-egg member: skip the rest of this case (the topic is still enabled below).
                if (index != 6)
                {
                    global::Pml.PokePara.PokemonParam pp = global::PlayerWork.playerParty.GetMemberPointer(index);
                    global::TvWork.RecordTvStrDataSet(global::DPData.TV_DATA_ID_STR_DEF.YourPokemonPokemonName, pp.GetNickName());
                    global::TvWork.RecordTvIntDataSet(global::DPData.TV_DATA_ID_INT_DEF.YourPokemonMonsNo, (int)pp.GetMonsNo());
                    global::TvWork.TvBranchDataSet(program, 1);
                }

                break;
            }

            case global::InterviewWork.Type.Poketch:
            {
                global::TvWork.RecordTvStrDataSet(global::DPData.TV_DATA_ID_STR_DEF.FavoritePoketchPlayerName, global::PlayerWork.userName);

                // The open Poketch window's app, else the saved one (sbyte widened to int).
                int appIndex;
                global::Dpr.UI.PoketchWindow poketch = global::Dpr.UI.PoketchWindow.Instance;
                if (poketch != null)
                {
                    appIndex = poketch.CurrentAppIndex;
                }
                else
                {
                    appIndex = global::PlayerWork.PoketchData.app_index;
                }

                global::TvWork.RecordTvIntDataSet(global::DPData.TV_DATA_ID_INT_DEF.FavoritePoketch, appIndex);
                global::TvWork.TvBranchDataSet(program, UnityEngine.Random.Range(1, 4));
                break;
            }

            case global::InterviewWork.Type.Personality:
            case global::InterviewWork.Type.BallDecoration:
                // Nothing recorded, topic NOT enabled.
                return;

            default:
                ApplyInterviewToTopic(type);
                break;
        }

        global::TvWork.TVTpicEnable(program);
    }
}
