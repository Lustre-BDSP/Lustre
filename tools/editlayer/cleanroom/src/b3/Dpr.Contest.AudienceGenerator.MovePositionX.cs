// Clean-room implementation of Dpr.Contest.AudienceGenerator.MovePositionX(float, Camera), written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.Contest
{
    public partial class AudienceGenerator
    {
        /// <summary>Shifts the whole contest audience sideways by moveX.</summary>
        public void MovePositionX(float moveX, UnityEngine.Camera camera)
        {
            if (audienceArray == null || !bPlaying)
            {
                return;
            }

            // By value, like a foreach over the struct array: what MovePosX stores into the struct itself is not kept in
            // the array; the instance data it reaches through references does change.
            foreach (global::Dpr.Contest.AudienceGenerator.AudienceObj entry in audienceArray)
            {
                global::Dpr.Contest.AudienceGenerator.AudienceObj copy = entry;
                copy.MovePosX(moveX, camera);
            }
        }
    }
}
