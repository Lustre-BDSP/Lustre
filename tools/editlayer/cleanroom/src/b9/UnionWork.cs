// Clean-room implementation of UnionWork.GetNetRecodeData(TvWork.RecordData) and UnionWork.GetTvRecodeData(NetDataRecodeData),
// written only from the clean-room batch 9 spec, the clean-room batch 9 spec and
// its interface.

public static partial class UnionWork
{
    /// <summary>Flattens the TV record topics into the network struct; absent sub-records leave their inner struct default.</summary>
    public static global::UnionWork.TvRecodeData GetNetRecodeData(global::TvWork.RecordData recordData)
    {
        global::UnionWork.TvRecodeData result = default;

        // Shipped: isEmpty is never written (stays false whether or not the sub-record was present).
        if (recordData.Personality != null)
        {
            global::UnionWork.TvRecodePersonalityData personality = default;
            personality.BranchData = recordData.Personality.BranchData;
            personality.PlayerName = recordData.Personality.PlayerName;
            result.tvRecodePersonalityData = personality;
        }

        if (recordData.BallDecoration != null)
        {
            global::UnionWork.TvRecodeBallDecorationData ballDecoration = default;
            ballDecoration.BranchData = recordData.BallDecoration.BranchData;
            ballDecoration.Trainer = recordData.BallDecoration.Trainer;
            result.tvRecodeBallDecorationData = ballDecoration;
        }

        if (recordData.Kasekihori != null)
        {
            global::UnionWork.TvRecodeKasekihoriData kasekihori = default;
            kasekihori.BranchData = recordData.Kasekihori.BranchData;
            kasekihori.ItemNo = recordData.Kasekihori.ItemNo;
            kasekihori.PlayerName = recordData.Kasekihori.PlayerName;
            result.tvRecodeKasekihoriData = kasekihori;
        }

        if (recordData.Statue != null)
        {
            global::UnionWork.TvRecodeStatueData statue = default;
            statue.BranchData = recordData.Statue.BranchData;
            statue.StatueCount = recordData.Statue.StatueCount;
            statue.PlayerName = recordData.Statue.PlayerName;
            result.tvRecodeStatueData = statue;
        }

        if (recordData.Fashion != null)
        {
            global::UnionWork.TvRecodeFashionData fashion = default;
            fashion.BranchData = recordData.Fashion.BranchData;
            fashion.Style = recordData.Fashion.Style;
            fashion.PlaceNo = recordData.Fashion.PlaceNo;
            fashion.PlayerName = recordData.Fashion.PlayerName;
            result.tvRecodeFashionData = fashion;
        }

        return result;
    }

    /// <summary>Rebuilds the partner's TV record topics from a received packet's flat values (topic present when its byte equals 1).</summary>
    public static global::TvWork.RecordData GetTvRecodeData(global::Dpr.NetworkUtils.NetDataRecodeData netDataRecode)
    {
        global::TvWork.RecordData result = new global::TvWork.RecordData();

        // All five presence bytes first; presence is "== 1", not "non-zero" (shipped). The packet's tvRecode field is not used.
        byte personalityFlag = netDataRecode.data.PersonalityIsNotEmpty;
        byte ballDecorationFlag = netDataRecode.data.BallDecorationIsNotEmpty;
        byte kasekihoriFlag = netDataRecode.data.KasekihoriIsNotEmpty;
        byte statueFlag = netDataRecode.data.StatueIsNotEmpty;
        byte fashionFlag = netDataRecode.data.FashionIsNotEmpty;

        if (personalityFlag == 1)
        {
            global::TvWork.RecordData.PersonalityData personality = new global::TvWork.RecordData.PersonalityData();
            result.Personality = personality;
            personality.BranchData = netDataRecode.data.PersonalityBranchData;
            personality.PlayerName = netDataRecode.data.PersonalityPlayerName;
        }

        if (ballDecorationFlag == 1)
        {
            global::TvWork.RecordData.BallDecorationData ballDecoration = new global::TvWork.RecordData.BallDecorationData();
            result.BallDecoration = ballDecoration;
            ballDecoration.BranchData = netDataRecode.data.BallDecorationBranchData;
            ballDecoration.Trainer = netDataRecode.data.Trainer;
        }

        if (kasekihoriFlag == 1)
        {
            global::TvWork.RecordData.KasekihoriData kasekihori = new global::TvWork.RecordData.KasekihoriData();
            result.Kasekihori = kasekihori;
            kasekihori.BranchData = netDataRecode.data.KasekihoriBranchData;
            kasekihori.ItemNo = netDataRecode.data.ItemNo;
            kasekihori.PlayerName = netDataRecode.data.KasekihoriPlayerName;
        }

        if (statueFlag == 1)
        {
            global::TvWork.RecordData.StatueData statue = new global::TvWork.RecordData.StatueData();
            result.Statue = statue;
            statue.BranchData = netDataRecode.data.StatueBranchData;
            statue.StatueCount = netDataRecode.data.StatueCount;
            statue.PlayerName = netDataRecode.data.StatuePlayerName;
        }

        if (fashionFlag == 1)
        {
            global::TvWork.RecordData.FashionData fashion = new global::TvWork.RecordData.FashionData();
            result.Fashion = fashion;
            fashion.BranchData = netDataRecode.data.FashionBranchData;
            fashion.Style = netDataRecode.data.Style;
            fashion.PlaceNo = netDataRecode.data.PlaceNo;
            fashion.PlayerName = netDataRecode.data.FashionPlayerName;
        }

        return result;
    }
}
