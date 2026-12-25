// Clean-room implementation of ColiseumRoomManager.SendPosDataTick() (ours), written only from
// the clean-room fast 3 spec and its interface.

public partial class ColiseumRoomManager
{
    // Ours: count of samples stored so far by this instance; never reset, only grows.
    private int pcPosTick;

    /// <summary>Takes one 30 Hz sample of the local player's position/facing; every 12th stored sample checks the batch and
    /// sends it unreliably to everyone when it changed.</summary>
    private void SendPosDataTick()
    {
        global::Dpr.NetworkUtils.PosData sample = default;
        sample.pos = new global::UnityEngine.Vector2(player.worldPosition.x, player.worldPosition.z); // quantised by PosData
        sample.rotY = (short)player.transform.eulerAngles.y;

        if (posDataIndex >= POSITION_DATA_MAX_SIZE)
        {
            // Batch full without a check: drop this sample, pcPosTick does not advance.
            posDataIndex = 0;
            return;
        }

        posDataArray[posDataIndex] = sample;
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
        for (int i = 0; i < POSITION_DATA_MAX_SIZE; i++)
        {
            global::Dpr.NetworkUtils.PosData slot = posDataArray[i];
            global::UnityEngine.Vector2 slotPos = slot.pos;
            if (slotPos != global::UnityEngine.Vector2.zero) // a slot at (0, 0) is treated as empty (shipped)
            {
                if (!global::Dpr.SubContents.Utils.IsInDistance(slotPos, currentPos, 0.1f) || slot.rotY != currentRotY)
                {
                    changed = true;
                    break;
                }
            }
        }

        if (!changed)
        {
            global::UnityEngine.Vector2 prevPos = posDataPrev.pos;
            if (prevPos != global::UnityEngine.Vector2.zero)
            {
                if (!global::Dpr.SubContents.Utils.IsInDistance(prevPos, currentPos, 0.1f) || posDataPrev.rotY != currentRotY)
                {
                    changed = true;
                }
            }
        }

        if (changed)
        {
            // Shipped: the room's single message object gets the live slot array (not a copy).
            netPosData.data.posDatasList = posDataArray;
            netPosData.SendUnReliableDataToAll();
        }

        posDataPrev = posDataArray[POSITION_DATA_MAX_SIZE - 1];
        posDataIndex = 0;
    }
}
