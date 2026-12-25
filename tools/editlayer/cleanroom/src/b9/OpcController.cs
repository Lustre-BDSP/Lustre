// Clean-room implementation of OpcController.SetNetData(INetData), written only from
// the clean-room batch 9 spec and its interface.
// Unchanged on PC (the PC frame-rate handling is in the queue consumer MyUpdate, not here).

public abstract partial class OpcController
{
    /// <summary>Remembers the sending station; a position batch replaces the pending position / rotation queues.</summary>
    public virtual void SetNetData(global::Dpr.NetworkUtils.INetData netData)
    {
        stationIndex = netData.FromStationIndex;

        if (netData.GetDataID == global::Dpr.NetworkUtils.NetPosData.DataID)
        {
            global::Dpr.NetworkUtils.NetPosData posData = (global::Dpr.NetworkUtils.NetPosData)netData;
            global::Dpr.NetworkUtils.PosData[] posDatasList = posData.data.posDatasList;

            ClearPos(); // a null list throws below, after the queues were cleared (shipped)
            for (int i = 0; i < posDatasList.Length; i++)
            {
                AddNextPosition(posDatasList[i].pos, (float)posDatasList[i].rotY);
            }
        }
    }
}
