// Clean-room implementation (pilot 2, batch 4). Written from specs/ColiseumRoomManager.SendPosData.spec.md and
// interface/ColiseumRoomManager.interface.md only.
public partial class ColiseumRoomManager
{
    private void SendPosData()
    {
        if (!CanSendData() || IsPlayingBattle())
            return;
        if (global::Dpr.NetworkUtils.NetworkManager.SessionState != global::INL1.IlcaNetSessionState.SS_Gaming)
            return;

        // Ours: one sample per elapsed shipped 30 Hz tick, not per rendered frame.
        int ticks = global::PcPlatform.PcFrameClock.Ticks;
        for (int t = 0; t < ticks; t++)
            SendPosDataTick();
    }
}
