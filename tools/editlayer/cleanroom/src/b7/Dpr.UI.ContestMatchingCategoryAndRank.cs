// Clean-room implementation of Dpr.UI.ContestMatchingCategoryAndRank.OnReceivePlayerSkillData(SkillPointNetData), written only
// from the clean-room batch 7 spec and
// its interface.

namespace Dpr.UI
{
    public partial class ContestMatchingCategoryAndRank
    {
        /// <summary>Received skill id -> point value of the config row, stored per station; station's main flag set.</summary>
        public void OnReceivePlayerSkillData(global::Dpr.Contest.SkillPointNetData skillData)
        {
            if (!CanReceivePlayerSkill(skillData.FromStationIndex))
            {
                return;
            }

            // skillPoint holds the skill id (PlayerSkill 0..2); the table is read before the store.
            int skillPoint = contConfigDataPtr.MatchingSkill[skillData.data.skillPoint].skillPoint;
            receiveSkillPointArray[skillData.FromStationIndex] = skillPoint;
            networkPtr.SetMainFlag(skillData.FromStationIndex, true);
        }
    }
}
