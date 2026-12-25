namespace Dpr.Contest
{
    public partial class ContestViewSystem
    {
        // Script command: brings an object to a named place plus an offset, at once or over some frames.
        // isFlip has no meaning in contests.
        public void SeqComFunc_MoveSpecialPos(global::Dpr.Battle.View.ITranslationObject iPtrObj, int frame, global::Dpr.SequenceEditor.SEQ_DEF_SPPOS trgType, global::UnityEngine.Vector3 ofs, bool isRotate, bool isFlip)
        {
            if (iPtrObj == null)
            {
                return;
            }

            // A place the contest does not know leaves these at zero.
            var place = global::UnityEngine.Vector3.zero;
            var angles = global::UnityEngine.Vector3.zero;
            SeqComFunc_GetSpecialPos(trgType, ref place, ref angles);

            if (isRotate)
            {
                // RotDegXZ turns the other way round than the place's angle does.
                global::Dpr.Battle.View.Mathe.Btlv.RotDegXZ(ref ofs, -angles.y);
                iPtrObj.SetRotationVec(angles);
            }

            var target = place + ofs;

            if (frame == 0)
            {
                iPtrObj.SetTranslationVec(target);
                return;
            }

            var move = new global::Dpr.Battle.View.TaskVectorControl(
                iPtrObj.GetTranslationVec(),
                target,
                global::DG.Tweening.Ease.Unset,
                frame,
                iPtrObj.SetTranslationVec);
            m_iPtrTaskManager.RegisterTask(move, true);
        }
    }
}
