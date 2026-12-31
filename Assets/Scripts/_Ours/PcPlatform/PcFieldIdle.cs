// When a box of ours may open in the field (FieldManager.postLateUpdate, hook 0357: Nuzlocke's messages, multiplayer's talk, the rifts).
// The game starts what follows a script (the rest of a script after its battle, a scene change's label, an event of the place) in its next update.
// A box opened in the very frame a script ended came before that: the script behind it gave the controls back, the player spoke to somebody
// behind the box, and that talk stood still for ever (a lost battle in a Nuzlocke run, then Mom). So the field is idle once it has stayed so.
using UnityEngine;

namespace PcPlatform
{
    public static class PcFieldIdle
    {
        static int since = -1;

        /// <summary>Asked every frame, with what the field looks like now.</summary>
        public static bool Settled(bool idle)
        {
            if (!idle) since = -1;
            else if (since < 0 || since > Time.frameCount) since = Time.frameCount;
            return idle && Time.frameCount > since + 1;
        }
    }
}
