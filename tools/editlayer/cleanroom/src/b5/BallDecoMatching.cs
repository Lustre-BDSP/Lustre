public partial class BallDecoMatching
{
    // Takes in the partner's ball capsule and copies its design for this player.
    private void ReceiveBallDecoData(global::Dpr.NetworkUtils.NetDataAttachSealNetData data)
    {
        // The flow outside waits for this, whatever becomes of the design.
        _isReceivedBallDeco = true;

        if (!_isSendBallDeco)
        {
            // Too early: sending our own capsule hands this packet in again.
            _receiveData = data;
            return;
        }

        _successCopy = TryReadCapsule(data.data, out var capsule) && TryCopyToEmptyCapsule(capsule);
    }

    // False when the packet is damaged.
    private static bool TryReadCapsule(global::Dpr.NetworkUtils.BallDecoData packet, out global::Dpr.BallDeco.CapsuleData capsule)
    {
        const int SealIdCount = 200;

        capsule = default;
        capsule.Clear();

        if (packet.affixSealCount > capsule.AffixSealDatas.Length)
        {
            return false;
        }

        capsule.Is3DEditMode = packet.Is3DEditMode == 1;
        capsule.IsAppliedTemplate = packet.IsAppliedTemplate == 1;
        capsule.AffixSealCount = packet.affixSealCount;

        // Entries past the count are left empty; they may hold anything.
        for (int i = 0; i < packet.affixSealCount; i++)
        {
            var seal = packet.sealData.sealDataArray[i];
            if (seal.sealID >= SealIdCount)
            {
                return false;
            }

            capsule.AffixSealDatas[i] = new global::Dpr.BallDeco.AffixSealData
            {
                SealId = seal.sealID,
                PositionX = seal.sealPosX,
                PositionY = seal.sealPosY,
                PositionZ = seal.sealPosZ,
            };
        }

        return true;
    }

    // True when the whole design could be copied with the seals the player owns.
    private static bool TryCopyToEmptyCapsule(global::Dpr.BallDeco.CapsuleData capsule)
    {
        int emptyIndex = global::System.Array.FindIndex(
            global::PlayerWork.GetBallDecoData().CapsuleDatas,
            own => own.AffixSealCount == 0);

        return emptyIndex >= 0
            && global::Dpr.BallDeco.BallDecoWork.GetCanCopySealCount(capsule) > 0
            && global::Dpr.BallDeco.BallDecoWork.CopyTradeCapsuleData(capsule, emptyIndex);
    }

    // Sends the first capsule that has seals on it. Without one an empty capsule goes out: the partner then copies nothing,
    // and neither player is left waiting.
    private void SendBallDecoData()
    {
        const int SealSlots = 20;

        global::Dpr.BallDeco.CapsuleData own = default;
        foreach (var capsule in global::PlayerWork.GetBallDecoData().CapsuleDatas)
        {
            if (capsule.AffixSealCount == 0) continue;
            own = capsule;
            break;
        }

        var sent = new global::Dpr.NetworkUtils.SealParam[SealSlots];
        int seals = own.AffixSealDatas == null ? 0 : global::System.Math.Min(own.AffixSealDatas.Length, SealSlots);
        for (int i = 0; i < seals; i++)
        {
            var seal = own.AffixSealDatas[i];
            sent[i] = new global::Dpr.NetworkUtils.SealParam
            {
                sealID = unchecked((byte)seal.SealId),
                sealPosX = seal.PositionX,
                sealPosY = seal.PositionY,
                sealPosZ = seal.PositionZ,
            };
        }

        var packet = new global::Dpr.NetworkUtils.NetDataAttachSealNetData();
        packet.data.affixSealCount = own.AffixSealCount;
        packet.data.sealData.sealDataArray = sent;
        packet.data.Is3DEditMode = (byte)(own.Is3DEditMode ? 1 : 0);
        packet.data.IsAppliedTemplate = (byte)(own.IsAppliedTemplate ? 1 : 0);

        _isSendBallDeco = true;
        packet.SendReliableData(_otherStationIndex);

        // The partner's capsule may have come before ours went out.
        var early = _receiveData;
        if (!_isReceivedBallDeco || early == null) return;
        ReceiveBallDecoData(early);
        _receiveData = null;
    }
}
