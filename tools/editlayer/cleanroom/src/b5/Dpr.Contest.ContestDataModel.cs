// Clean-room implementation of Dpr.Contest.ContestDataModel.SetWazaEffectData(CaptureData), written only from
// the clean-room batch 5 spec and its interface.

namespace Dpr.Contest
{
    public partial class ContestDataModel
    {
        /// <summary>Records every live move particle (group, play time, world pose) into the photo's wazaEffectDatas, densely from 0.</summary>
        private void SetWazaEffectData(global::Dpr.Contest.CaptureData targetData)
        {
            global::Dpr.Battle.View.Systems.BattleSequenceSystem sequenceSystem = targetData.viewSystemPtr.GetSequenceSystem();

            System.Collections.Generic.List<global::Dpr.SequenceEditor.CommandParam> commands =
                sequenceSystem.FindCommands(global::Dpr.SequenceEditor.CommandNo.ParticleCreate);
            if (commands == null)
            {
                return;
            }

            int next = 0;

            foreach (global::Dpr.SequenceEditor.CommandParam command in commands)
            {
                // Already ran and ended before the captured frame.
                if (command.IsAlreadyCalled && command.EndFrame < targetData.seqFrame)
                {
                    continue;
                }

                if (!sequenceSystem.GetParticleHashTable().TryGetVector(
                        command.GroupNo,
                        out System.Collections.Generic.HashSet<global::Dpr.Battle.View.Objects.BtlvEffectInstance> particles))
                {
                    continue;
                }

                int k = 0;
                foreach (global::Dpr.Battle.View.Objects.BtlvEffectInstance particle in particles)
                {
                    // Array full: stop this set (later sets stop immediately too).
                    if (next + k >= targetData.wazaEffectDatas.Length)
                    {
                        break;
                    }

                    // Read before the slot is allocated.
                    UnityEngine.ParticleSystem particleSystem = particle.Effect.particleSystem;

                    // Existing slot objects are reused.
                    if (targetData.wazaEffectDatas[next + k] == null)
                    {
                        targetData.wazaEffectDatas[next + k] = new global::Dpr.Contest.WazaEffectData();
                    }

                    global::Dpr.Contest.WazaEffectData slot = targetData.wazaEffectDatas[next + k];
                    slot.groupNo = command.GroupNo;
                    slot.particlePlayTime = particleSystem.time;
                    slot.particlePosition = particleSystem.transform.position + targetData.offsetPos;
                    slot.particleEulerAngle = particleSystem.transform.eulerAngles;
                    slot.particleScale = particleSystem.transform.localScale;

                    k++;
                }

                next += k;
            }
        }
    }
}
