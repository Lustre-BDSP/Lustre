// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the constructor Dpr.SecretBase.StatuePoseController(), written only from
// the clean-room batch 7 spec and its interface.
// The field MotionPrefixLength is declared in the host part, so its initial value (the prefix's length) is set as the first
// statement of this constructor, which looks the same from outside.

namespace Dpr.SecretBase
{
    public partial class StatuePoseController
    {
        /// <summary>MotionPrefixLength = length of the motion-name prefix (13 characters); nothing else.</summary>
        public StatuePoseController()
        {
            MotionPrefixLength = global::PcPlatform.PcGameText.Lit(16656).Length;
        }
    }
}
