// Clean-room implementation of Dpr.SequenceEditor.SequenceCameraObject.SetRotationFreeze(bool, Vector3?), written only from
// the clean-room batch 10 spec and
// its interface.

namespace Dpr.SequenceEditor
{
    public partial class SequenceCameraObject
    {
        /// <summary>
        /// Turns the camera's rotation freeze on or off; turning it on with a rotation pins the camera to that rotation.
        /// </summary>
        public void SetRotationFreeze(bool isFreeze, global::System.Nullable<global::UnityEngine.Vector3> rot = null)
        {
            m_isFreezeRotation = isFreeze;

            // Unfreezing leaves every other field (including the force-update / update flags) as it was.
            if (!isFreeze)
            {
                return;
            }

            if (rot.HasValue)
            {
                global::UnityEngine.Vector3 rotation = rot.Value;
                m_rotation = rotation;
                m_target = CalcPseudoTarget(in m_position, in rotation);
                m_isForceUpdateRotation = true;
            }

            m_isUpdateParam = true;
        }
    }
}
