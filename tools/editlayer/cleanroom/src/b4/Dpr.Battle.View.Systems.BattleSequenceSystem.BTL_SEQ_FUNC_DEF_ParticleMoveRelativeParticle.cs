// Clean-room implementation of Dpr.Battle.View.Systems.BattleSequenceSystem.BTL_SEQ_FUNC_DEF_ParticleMoveRelativeParticle,
// written only from the clean-room batch 4 spec
// and its interface.
// A lambda replaces the shipped <>c__DisplayClass346_0 (captures the particle).

namespace Dpr.Battle.View.Systems
{
    public partial class BattleSequenceSystem
    {
        /// <summary>Moves one group's particles to a position relative to another group's particles (instant or eased).</summary>
        private void BTL_SEQ_FUNC_DEF_ParticleMoveRelativeParticle(global::Dpr.SequenceEditor.SequenceFile pSeqFile,
            global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.ParticleMoveRelativeParticle macro))
            {
                return;
            }

            int frame = CALC_FRAME(param);

            // Group lookup first, then target.
            if (!_uPtrParticleVectorHash.TryGetVector(param.GroupNo, out System.Collections.Generic.HashSet<global::Dpr.Battle.View.Objects.BtlvEffectInstance> particles))
            {
                return;
            }

            if (!_uPtrParticleVectorHash.TryGetVector(macro.trg, out System.Collections.Generic.HashSet<global::Dpr.Battle.View.Objects.BtlvEffectInstance> targets))
            {
                return;
            }

            foreach (global::Dpr.Battle.View.Objects.BtlvEffectInstance particle in particles)
            {
                foreach (global::Dpr.Battle.View.Objects.BtlvEffectInstance target in targets)
                {
                    // Editor centimetres to metres, X mirrored.
                    UnityEngine.Vector3 offset = new UnityEngine.Vector3(macro.pos.x * -0.01f, macro.pos.y * 0.01f, macro.pos.z * 0.01f);
                    if (macro.isRotPos)
                    {
                        float degree = -target.GetRotationVec().y;
                        Mathe.Btlv.RotDegXZ(ref offset, in degree);
                    }

                    UnityEngine.Vector3 goal = target.GetTranslationVec() + offset;

                    if (frame != 0)
                    {
                        // Start value = the particle position now; several targets register several tasks.
                        global::Dpr.Battle.View.Objects.BtlvEffectInstance movedParticle = particle;
                        global::Dpr.Battle.View.TaskVectorControl task = new global::Dpr.Battle.View.TaskVectorControl(
                            particle.GetTranslationVec(), goal, global::Dpr.Battle.View.Extensions.GetEase((EaseFunc)macro.move), frame,
                            value => movedParticle.SetTranslationVec(value));
                        Task registered = task.SetStartTime(param.StartTime).SetEndTime(param.EndTime).SetAdvanceMode(Task.AdvanceMode.Time);
                        pViewSystem.GetTaskManager().RegisterTask(registered, true);
                    }
                    else
                    {
                        // Instant: the last target wins.
                        particle.SetTranslationVec(goal);
                    }
                }
            }
        }
    }
}
