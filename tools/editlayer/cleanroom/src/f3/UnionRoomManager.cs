// Clean-room implementation of UnionRoomManager.SendPosDataTick() (ours), written only from
// the clean-room fast 3 spec and its interface.

public partial class UnionRoomManager
{
    // Ours: count of samples stored so far by this instance; never reset, only grows.
    private int pcPosTick;

    /// <summary>Takes one 30 Hz sample of the local player's position/facing; every 12th stored sample sends the batch
    /// unreliably to everyone when it is complete and changed, then empties the slots.</summary>
    private void SendPosDataTick()
    {
        global::Dpr.NetworkUtils.PosData sample = default;
        sample.pos = new global::UnityEngine.Vector2(player.worldPosition.x, player.worldPosition.z); // quantised by PosData
        sample.rotY = (short)player.transform.eulerAngles.y;

        if (posDataIndex >= POSITION_DATA_MAX_SIZE)
        {
            // Drop this sample; pcPosTick does not advance and the slots are not emptied.
            posDataIndex = 0;
            return;
        }

        posDataList[posDataIndex] = sample;
        posDataIndex++;
        pcPosTick++;
        if (pcPosTick % POSITION_DATA_MAX_SIZE != 0)
        {
            return;
        }

        // Current state, read again (raw, not quantised).
        global::UnityEngine.Vector2 currentPos = new global::UnityEngine.Vector2(player.worldPosition.x, player.worldPosition.z);
        short currentRotY = (short)player.transform.eulerAngles.y;

        bool changed = false;
        bool incomplete = false;
        for (int i = 0; i < POSITION_DATA_MAX_SIZE; i++)
        {
            global::Dpr.NetworkUtils.PosData slot = posDataList[i];
            global::UnityEngine.Vector2 slotPos = slot.pos;
            if (slotPos == global::UnityEngine.Vector2.zero)
            {
                // Shipped: an empty slot means the batch is incomplete and blocks the send.
                incomplete = true;
                break;
            }

            if (!global::Dpr.SubContents.Utils.IsInDistance(slotPos, currentPos, 0.1f) || slot.rotY != currentRotY)
            {
                changed = true; // the scan goes on: a later empty slot still cancels the send
            }
        }

        // Shipped: no comparison with the previous batch (unlike the Colosseum version).
        if (!incomplete && changed)
        {
            global::Dpr.NetworkUtils.NetPosData message = new global::Dpr.NetworkUtils.NetPosData();
            message.data.posDatasList = posDataList; // the live slot array, not a copy
            message.SendUnReliableDataToAll();
        }

        posDataIndex = 0;
        for (int i = 0; i < posDataList.Length; i++)
        {
            posDataList[i] = default(global::Dpr.NetworkUtils.PosData);
        }
    }
}
