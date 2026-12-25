// Clean-room implementation (pilot 2, batch 2). Written from specs/UgNetworkManager.SendOtherZone.spec.md and
// interface/UgNetworkManager.interface.md only.
public partial class UgNetworkManager
{
    public void SendOtherZone()
    {
        // Ours: once per 30 elapsed game ticks (the game: every 30th rendered frame).
        pcOtherZoneTicks += global::PcPlatform.PcFrameClock.Ticks;
        if (pcOtherZoneTicks < 30)
            return;

        pcOtherZoneTicks %= 30;
        netPosZoneData.data.zoneID = PlayerWork.zoneID;
        netPosZoneData.data.pos = EntityManager.activeFieldPlayer.worldPosition;
        SendToOtherZonePlayers(netPosZoneData, false);
    }
}
