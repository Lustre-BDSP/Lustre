// Clean-room implementation of Dpr.Contest.DanceSection.UpdatePlayer(float), written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.Contest
{
    public partial class DanceSection
    {
        /// <summary>
        /// One frame of the dance for all dancers. Each one finishes its action before the next is updated: a contest
        /// move locks the others from this frame on.
        /// </summary>
        private void UpdatePlayer(float elapsedTime)
        {
            foreach (global::Dpr.Contest.ADancePlayer dancer in dancePlayerArray)
            {
                dancer.OnUpdate(elapsedTime);

                if (dancer.CurrentActionID != global::Dpr.Contest.ADancePlayer.ActionID.None)
                    PerformDancerAction(dancer);

                // After the action, so that the score sent contains it.
                if (dancer.CheckSendScore())
                    SendScoreData(dancer);
            }
        }

        /// <summary>
        /// Hands the dancer's action to the method for its kind. The class decides, because a player who left counts
        /// as a computer dancer but is still handled as a network player.
        /// </summary>
        private void PerformDancerAction(global::Dpr.Contest.ADancePlayer dancer)
        {
            switch (dancer)
            {
                case global::Dpr.Contest.DanceUser user:
                    UserAction(user);
                    break;

                // Before DanceNPC, its base class.
                case global::Dpr.Contest.DanceOtherUser otherUser:
                    OtherPlayerAction(otherUser);
                    break;

                case global::Dpr.Contest.DanceNPC npc:
                    NPCAction(npc);
                    break;
            }
        }
    }
}
