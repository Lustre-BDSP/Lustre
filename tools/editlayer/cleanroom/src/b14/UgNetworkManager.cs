// Clean-room implementation of UgNetworkManager.SendSameZone(bool), written only from
// the clean-room batch 14 spec and its interface (UgNetworkManager, EntityManager,
// FieldPlayerEntity, BaseEntity, PosData, PosListData, NetPosData, ANetData, PcPlatform.PcFrameClock).
// OURS (PC_UNLOCKED_FPS): one sample per elapsed 30 Hz logic tick instead of one per rendered frame (our uDPR port).
// The per-sample step is a local function; no member is added to the class.

public partial class UgNetworkManager
{
    /// <summary>Samples the player's X/Z position and Y rotation; sends the 12-sample batch to the same zone when full or forced.</summary>
    public void SendSameZone(bool isSendForce = false)
    {
#if PC_UNLOCKED_FPS
        // OURS: keep the shipped 30 fps sampling pace at any frame rate.
        int ticks = global::PcPlatform.PcFrameClock.Ticks;
        if (ticks == 0 && !isSendForce)
        {
            return;
        }

        int count = global::System.Math.Max(ticks, 1);
        for (int i = 0; i < count; i++)
        {
            // Only the last run carries the force flag (and only when the call was forced).
            SampleOnce(isSendForce && i == count - 1);
        }
#else
        SampleOnce(isSendForce);
#endif

        // One sample (the shipped per-frame body).
        void SampleOnce(bool force)
        {
            global::FieldPlayerEntity player = global::EntityManager.activeFieldPlayer;

            global::Dpr.NetworkUtils.PosData posData = default;
            posData.pos = new global::UnityEngine.Vector2(player.worldPosition.x, player.worldPosition.z);
            posData.rotY = (short)(int)player.transform.eulerAngles.y; // fraction dropped toward zero (shipped)

            posDataList[posDataIndex] = posData;
            posDataIndex++;

            // Forced: pad the rest of the batch (entries counter..11) with this sample; the counter stays.
            if (force && posDataIndex <= 11)
            {
                for (int i = posDataIndex; i <= 11; i++)
                {
                    posDataList[i] = posData;
                }
            }

            if (posDataIndex >= 12 || force)
            {
                netPosData.data.posDatasList = posDataList; // the host's array itself, not a copy (shipped)
                SendToSameZonePlayers<global::Dpr.NetworkUtils.PosListData>(netPosData, false);
                posDataIndex = 0;
            }
        }
    }
}
