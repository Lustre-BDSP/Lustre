// Clean-room implementation of the Dpr.UnderGround.UgNPCTalkModel(SheetSheet1) constructor, written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.UnderGround
{
    public partial class UgNPCTalkModel
    {
        /// <summary>Talk model of an Underground NPC; picks one non-patch talk row at random.</summary>
        public UgNPCTalkModel(global::XLSXContent.UgNpcList.SheetSheet1 Npc)
        {
            NpcData = Npc;

            // Candidate rows (order kept): IsPatch false.
            var talks = System.Array.FindAll(UgResManager.UgNpcTalk.Sheet1, row => !row.IsPatch);

            // An empty candidate list throws here (Range(0, 0) = 0 -> index out of range), as shipped.
            var chosen = talks[UnityEngine.Random.Range(0, talks.Length)];

            talkMessageLabel = Npc.Sex == global::Pml.Sex.MALE ? chosen.MaleTalkLabel : chosen.FemaleTalkLabel;
        }
    }
}
