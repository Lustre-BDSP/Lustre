// MANUAL (edit layer, OURS): in a link battle the guest works out every turn as well and compares the host's commands with
// its own (BTL_SERVER.CMDCHECK_Make); one byte of difference ends the battle as "Communication with the other Trainer was interrupted",
// with no word of the reason. This says in the log where the two part: the place, and both lists from a little before it.
using Dpr.Battle.Logic;

namespace Dpr.Battle.Logic
{
    internal static class patch_LinkCheck_m216
    {
        public static unsafe bool Parted__m216(BTL_SERVER self, rec.Timing timingCode, void* recvedCmd, uint recvedCmdSize, bool result)
        {
            if (!result) return false;
            var queue = self.m_battleDriver.GetServerCommandQueue();
            byte* mine = (byte*)queue.GetData(), theirs = (byte*)recvedCmd;
            int size = (int)queue.GetDataSize(), other = (int)recvedCmdSize, at = 0;
            while (at < size && at < other && mine[at] == theirs[at]) at++;
            string List(byte* from, int count)
            {
                var text = new System.Text.StringBuilder();
                for (int i = System.Math.Max(0, at - 24); i < count && i < at + 24; i++) text.Append(i == at ? " >" : " ").Append(from[i].ToString("x2"));
                return text.ToString();
            }
            UnityEngine.Debug.LogWarning("[MpBattle] this machine and the host work out the battle differently (" + timingCode + "): from byte " + at
                + ", host " + other + " bytes:" + List(theirs, other) + " | here " + size + " bytes:" + List(mine, size));
            return true;
        }
    }
}
