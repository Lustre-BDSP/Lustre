namespace Dpr.Contest
{
    public static partial class ContestWork
    {
        /// <summary>Keeps the photo of a contest move in the save, replacing the category's old one.</summary>
        public static void SaveContestPhotoData(
            global::Dpr.Contest.CategoryID categoryID,
            global::Dpr.Contest.RankID rankID,
            global::Dpr.Contest.CaptureData captureData)
        {
            var photo = global::PlayerWork.GetPhotoDataByCategoryID(categoryID);
            photo.hasData = true;

            // The save has a byte for several numbers that are wider in the capture.
            unchecked
            {
                // Which Pokemon
                photo.monsNo = captureData.monsNo;
                photo.formNo = (byte)captureData.formNo;
                photo.sex = (byte)captureData.sex;
                photo.rare = captureData.rare;

                // The show it took part in
                photo.wazaNo = captureData.wazaNo;
                photo.userRank = (byte)captureData.userRank;
                photo.rankID = (byte)rankID;
                photo.seqType = (byte)captureData.viewSystemPtr.SystemType;

                // The moment of the show
                photo.seqFrame = captureData.seqFrame;
                photo.motionIndex = (byte)captureData.motionIndex;
                photo.motionPlayTime = captureData.motionPlayTime;
                photo.monitorIndex = (byte)captureData.monitorIndex;
                photo.monitorPlayTime = captureData.monitorPlayTime;
            }

            // Camera
            Spread(captureData.camPosition, out photo.camPositionX, out photo.camPositionY, out photo.camPositionZ);
            Spread(captureData.camEulerAngle, out photo.camRotX, out photo.camRotY, out photo.camRotZ);

            // Depth of field
            photo.dofDistance = captureData.dofDistance;
            photo.dofFocalLength = captureData.dofFocalLength;
            photo.dofFarDepth = captureData.dofFarDepth;
            photo.dofTargetPosX = captureData.dofTargetPosX;
            photo.dofTargetPosY = captureData.dofTargetPosY;
            photo.dofTargetPosZ = captureData.dofTargetPosZ;

            // Where the Pokemon stands
            Spread(captureData.pokePosition, out photo.pokePositionX, out photo.pokePositionY, out photo.pokePositionZ);
            Spread(captureData.pokeEulerAngle, out photo.pokeRotX, out photo.pokeRotY, out photo.pokeRotZ);
            Spread(captureData.pokeScale, out photo.pokeScaleX, out photo.pokeScaleY, out photo.pokeScaleZ);

            // Move effects: every slot is written, so that nothing of the old photo stays.
            var effects = captureData.wazaEffectDatas;
            for (int slot = 0; slot < photo.fxDatas.Length; slot++)
            {
                StorePhotoEffect(ref photo.fxDatas[slot], slot < effects.Length ? effects[slot] : null);
            }

            global::PlayerWork.SetPhotoDataByCategoryID(categoryID, photo);

            SetMonsLanguageID(categoryID, captureData.languageId);
            SetPhotoMonsName(categoryID, captureData.monsNickName);
        }

        /// <summary>Describes a move effect in a slot of the photo, or empties the slot when there is none.</summary>
        private static void StorePhotoEffect(
            ref global::DPData.CON_PHOTO_FX_DATA slot,
            global::Dpr.Contest.WazaEffectData effect)
        {
            if (effect == null)
            {
                ResetPhotoFxData(ref slot);
                return;
            }

            slot.groupNo = effect.groupNo;
            slot.particlePlayTime = effect.particlePlayTime;
            Spread(effect.particlePosition, out slot.fxPositionX, out slot.fxPositionY, out slot.fxPositionZ);
            Spread(effect.particleEulerAngle, out slot.fxRotX, out slot.fxRotY, out slot.fxRotZ);
            Spread(effect.particleScale, out slot.fxScaleX, out slot.fxScaleY, out slot.fxScaleZ);
        }

        /// <summary>The save keeps vectors as three separate numbers.</summary>
        private static void Spread(global::UnityEngine.Vector3 vector, out float x, out float y, out float z)
        {
            x = vector.x;
            y = vector.y;
            z = vector.z;
        }
    }
}
