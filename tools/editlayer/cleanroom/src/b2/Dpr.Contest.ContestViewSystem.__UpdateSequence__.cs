// Clean-room implementation of Dpr.Contest.ContestViewSystem.__UpdateSequence__(), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.Contest
{
    public partial class ContestViewSystem
    {
        /// <summary>One step of the contest sequence player: load, run, then clean up what the sequence created.</summary>
        private void __UpdateSequence__()
        {
            // Read once at entry, used in every state.
            global::Dpr.Battle.View.Systems.BattleSequenceSystem seq = m_iPtrSequenceSystem;

            switch (m_sequenceSeq)
            {
                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.START_LOAD:
                    if (seq.IsLoadedSequenceFile)
                    {
                        m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.WAIT_PRELOAD;
                    }
                    break;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.WAIT_PRELOAD:
                    if (seq.IsPreLoaded)
                    {
                        seq.SetPause(true);
                        m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.WAIT_LOAD;
                    }
                    break;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.WAIT_LOAD:
                    seq.SetPause(false);
                    m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.UPDATE_SEQUENCE;
                    break;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.UPDATE_SEQUENCE:
                    // Suspended is tested first, IsFinishSequence only when not suspended.
                    if (__IsSuspendSequenceSystem__ || !seq.IsFinishSequence)
                    {
                        break;
                    }
                    seq.SetPause(true);
                    m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.FINISH;
                    break;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.FINISH:
                    if (m_seqKeepResource)
                    {
                        // Objects/effects kept for the next sequence.
                        m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.NONE;
                        m_seqKeepResource = false;
                        break;
                    }

                    seq.DeleteAllVector();

                    foreach (System.Collections.Generic.KeyValuePair<int, System.Collections.Generic.HashSet<global::Dpr.ObjectEntity>> pair in hashTabel)
                    {
                        foreach (global::Dpr.ObjectEntity entity in pair.Value)
                        {
                            // Unity-alive test.
                            if (entity != null)
                            {
                                UnityEngine.Object.Destroy(entity.gameObject);
                            }
                        }
                    }
                    hashTabel.Clear();

                    foreach (System.Collections.Generic.KeyValuePair<int, System.Collections.Generic.HashSet<global::Dpr.Battle.View.Objects.BtlvEffectInstance>> pair in m_uPtrParticleVectorHash)
                    {
                        foreach (global::Dpr.Battle.View.Objects.BtlvEffectInstance effect in pair.Value)
                        {
                            // Plain non-null (reference) test.
                            if (effect is not null)
                            {
                                effect.Kill(true);
                            }
                        }
                    }
                    m_uPtrParticleVectorHash.Clear();

                    m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.SOUND_WAIT;
                    break;

                case global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.SOUND_WAIT:
                    m_sequenceSeq = global::Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.NONE;
                    break;

                default:
                    // NONE, WAIT_WAZA_MSG and every other state: nothing.
                    break;
            }
        }
    }
}
