namespace Dpr.Field.Walking
{
    public partial class SanpoPairActionCommon
    {
        // Two Pokemon on a stroll do something together: one of them, picked by chance, plays its
        // animation, then the other one plays its own. The action ends a moment after the second is done.
        public override global::System.Collections.IEnumerator DoAction(global::Dpr.Field.Walking.AIModel m)
        {
            const int roarAnimation = 9;
            const float crossFadeSeconds = 0.2f;
            const int overlapDelayLimit = 45;
            const int restFrames = 90;

            var pair = ((global::Dpr.Field.Walking.AIFureaiModel)m).sanpoModel.PairModel;
            bool slaveBegins = global::UnityEngine.Random.Range(0, 2) == 1;

            // Both in the order of their turns.
            var performers = slaveBegins
                ? new[] { pair.slavePoke, pair.masterPoke }
                : new[] { pair.masterPoke, pair.slavePoke };
            int[] animations = slaveBegins
                ? new[] { slaveAnim, masterAnim }
                : new[] { masterAnim, slaveAnim };

            // Taken now for both: the second one may be in another state when its turn comes,
            // but its turn belongs to the state this action was started in.
            var stateSystems = new[]
            {
                performers[0].AI.GetNowState().corSys,
                performers[1].AI.GetNowState().corSys,
            };

            global::UnityEngine.Coroutine turnEnd = null;
            for (int turn = 0; turn < performers.Length; turn++)
            {
                if (turn > 0)
                {
                    if (isCanSameTime)
                        yield return WaitFrame(global::UnityEngine.Random.Range(0, overlapDelayLimit));
                    else
                        yield return turnEnd;
                }

                var performer = performers[turn];
                int animation = animations[turn];

                var turnSystem = performer.controller.view.AnimPlayForce(animation, stateSystems[turn], performer, crossFadeSeconds, 0.0f);

                // Pikachu and Eevee have recorded voices, which the animation does not bring along.
                if (animation == roarAnimation && global::Dpr.SubContents.Utils.IsPikaV(performer.monsNo))
                    global::Dpr.SubContents.Utils.PlayVoicePikaBui_Roar(performer.monsNo, performer.controller.voicePlayer);

                // Waiting on the turn's own system keeps the Pokemon from choosing another animation
                // meanwhile; the wait gives up when somebody cancels that system.
                turnEnd = turnSystem.Play(performer.WaitforAnimationFinish(() => turnSystem.isPlaying));
            }

            yield return turnEnd;
            yield return WaitFrame(restFrames);
        }
    }
}
