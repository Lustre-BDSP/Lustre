// Clean-room implementation (pilot 2, batch 3). Written from specs/UnionRoomManager.RecivePokeData.spec.md,
// specs/UnionRoomManager.SendPosData.spec.md (batch 4) and
// interface/UnionRoomManager.interface.md only.
public partial class UnionRoomManager
{
    private void RecivePokeData(Dpr.NetworkUtils.NetTradePokeData netTradePokeData)
    {
        UnionTradeManager.TradeFlowState state = tradeManager.currentState;
        byte[] core = netTradePokeData.data.pokeData;

        // Ours: validate the Pokemon before it can become this player's; a refused one ends the trade for both, and so does one this
        // game does not have (both players read why).
        string why;
        global::Udpr.Multiplayer.MpLack lack;
        global::Pml.PokePara.PokemonParam pokemon;
        bool sound = global::Udpr.Multiplayer.MpPeerData.Traded(core, out why, out lack, out pokemon);
        if (sound && lack != global::Udpr.Multiplayer.MpLack.None)
        {
            global::Udpr.Multiplayer.MpTeamCheck.LackingTrade(lack);
            return;
        }
        if (!sound)
        {
            global::Udpr.Multiplayer.MpPeerData.Refuse("trade Pokemon", why);
            return;
        }

        switch (state)
        {
            case UnionTradeManager.TradeFlowState.SELECT_WINDOW:
            case UnionTradeManager.TradeFlowState.PLAY_DEMO:
                tradeManager.RecivePokeData(pokemon);
                break;
            case UnionTradeManager.TradeFlowState.SECURIY_TRADE:
                tradeManager.SetSecurityTradeParam();
                break;
            default:
                break;
        }
    }

    // Batch 4: specs/UnionRoomManager.SendPosData.spec.md
    private void SendPosData()
    {
        if (!UnionWork.CheckNetworkState() || !global::Dpr.NetworkUtils.NetworkManager.Instance.IsJoinOtherPlayer())
        {
            posDataIndex = 0;
            for (int i = 0; i < posDataList.Length; i++)
                posDataList[i] = new global::Dpr.NetworkUtils.PosData();
            return;
        }

        // Ours: one sample per elapsed shipped 30 Hz tick, not per rendered frame.
        int ticks = global::PcPlatform.PcFrameClock.Ticks;
        for (int t = 0; t < ticks; t++)
            SendPosDataTick();
    }
}
