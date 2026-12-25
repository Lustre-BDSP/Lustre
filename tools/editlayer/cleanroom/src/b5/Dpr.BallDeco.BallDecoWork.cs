// Clean-room implementation of four Dpr.BallDeco.BallDecoWork members (CopyTradeCapsuleData, GetCanCopySealCount(int),
// RemoveAffixSealData, SwapCapsuleData), written only from the clean-room batch 5 spec and
// its interface.

namespace Dpr.BallDeco
{
    public static partial class BallDecoWork
    {
        /// <summary>Copies a received capsule design into capsule <paramref name="toCapsuleId"/> using only seals in stock.</summary>
        public static bool CopyTradeCapsuleData(CapsuleData capsuleData, int toCapsuleId)
        {
            // Same array object for the whole call.
            CapsuleData[] capsules = global::PlayerWork.GetBallDecoData().CapsuleDatas;

            // Refusals (nothing changed).
            if (capsules[toCapsuleId].IsAppliedTemplate)
            {
                return false;
            }

            if (GetAffixSealCount(toCapsuleId) > 0)
            {
                return false;
            }

            // In-place reset, same effect as CapsuleData.Clear() (attached Pokemon not preserved).
            capsules[toCapsuleId].AttachPokemonId = 0u;
            capsules[toCapsuleId].AttachPersonalRnd = 0u;
            capsules[toCapsuleId].Is3DEditMode = false;
            capsules[toCapsuleId].IsAppliedTemplate = false;
            capsules[toCapsuleId].AffixSealCount = 0;
            capsules[toCapsuleId].AffixSealDatas = new AffixSealData[AffixSealMaxCount];

            Set3DEditMode(toCapsuleId, capsuleData.Is3DEditMode);
            SetAppliedTemplate(toCapsuleId, capsuleData.IsAppliedTemplate);

            // Seal copy; the stock is read fresh per entry, so earlier subtractions count.
            bool copied = false;
            bool shortage = false;
            if (capsuleData.AffixSealCount != 0)
            {
                for (int i = 0; i < capsuleData.AffixSealCount; i++)
                {
                    AffixSealData entry = capsuleData.AffixSealDatas[i];
                    if (global::PlayerWork.GetSealData(entry.SealId).Count >= 1)
                    {
                        AddAffixSealData(toCapsuleId, entry.SealId, entry.GetPosition());
                        SubSealCount(entry.SealId, 1, true);
                        copied = true;
                    }
                    else
                    {
                        shortage = true;
                    }
                }
            }

            return copied && !shortage;
        }

        /// <summary>Copyable seal count of saved capsule <paramref name="capsuleId"/> (delegates to the struct overload).</summary>
        public static int GetCanCopySealCount(int capsuleId)
        {
            CapsuleData capsule = global::PlayerWork.GetBallDecoData().CapsuleDatas[capsuleId];
            return GetCanCopySealCount(capsule);
        }

        /// <summary>Removes the affixed seal at <paramref name="affixSealId"/>, keeping the remaining seals packed at the front.</summary>
        public static void RemoveAffixSealData(int capsuleId, int affixSealId)
        {
            CapsuleData[] capsules = global::PlayerWork.GetBallDecoData().CapsuleDatas;
            int count = capsules[capsuleId].AffixSealCount;

            // Shift down (no validation of affixSealId - shipped, kept).
            for (int i = affixSealId; i + 1 < count; i++)
            {
                capsules[capsuleId].AffixSealDatas[i] = capsules[capsuleId].AffixSealDatas[i + 1];
            }

            // Last used entry cleared (count 0 -> index -1 throws before the count changes).
            capsules[capsuleId].AffixSealDatas[count - 1] = default(AffixSealData);

            capsules[capsuleId].AffixSealCount--;
        }

        /// <summary>Exchanges two saved capsules together with their tray and position entries.</summary>
        public static void SwapCapsuleData(int capsuleId1, int capsuleId2)
        {
            // Whole structs (the seal array references move with them).
            CapsuleData[] capsules = global::PlayerWork.GetBallDecoData().CapsuleDatas;
            CapsuleData temp = capsules[capsuleId1];
            capsules[capsuleId1] = capsules[capsuleId2];
            capsules[capsuleId2] = temp;

            // Extra data by ref, so the saved arrays themselves change.
            ref SaveBallDecoExtraData extra = ref global::PlayerWork.GetBallDecoExtraData();

            int tray = extra.AttachCapsuleTrays[capsuleId1];
            extra.AttachCapsuleTrays[capsuleId1] = extra.AttachCapsuleTrays[capsuleId2];
            extra.AttachCapsuleTrays[capsuleId2] = tray;

            int position = extra.AttachCapsulePositions[capsuleId1];
            extra.AttachCapsulePositions[capsuleId1] = extra.AttachCapsulePositions[capsuleId2];
            extra.AttachCapsulePositions[capsuleId2] = position;
        }
    }
}
