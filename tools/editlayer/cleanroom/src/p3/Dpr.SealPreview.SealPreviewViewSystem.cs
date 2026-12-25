// Clean-room implementation (pilot 3, batch 4) - written from pilot3/interface + pilot3/specs only.
using System.Collections;
using UnityEngine;

namespace Dpr.SealPreview
{
    public partial class SealPreviewViewSystem
    {
        // Spec: Dpr.SealPreview.SealPreviewViewSystem.SetupIntro (coroutine)
        public IEnumerator SetupIntro()
        {
            // Start the intro sequence.
            __PlaySequenceCore__(setupIntroSequenceFilePath, false);

            // Fixed step (ours: one over the logic rate).
            float fixedStep = 1f / global::PcPlatform.PcFrameClock.LogicRate;

            // Loading: drive with the real frame time until the sequence is updating.
            while (m_sequenceSeq != Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.UPDATE_SEQUENCE)
            {
                float dt = Time.deltaTime;
                OnUpdate(dt);
                OnLateUpdate(dt);
                yield return null;
            }

            // Fast-forward to the end inside this frame, frames marked as simulated.
            while (m_sequenceSeq != Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.FINISH)
            {
                _pcSimulatedFrame = true;
                OnUpdate(fixedStep);
                OnLateUpdate(fixedStep);
                _pcSimulatedFrame = false;
            }

            // Start the play sequence.
            Play(playSequenceFilePath, false);

            // Drive until a pass that began in UPDATE_SEQUENCE.
            while (true)
            {
                var before = m_sequenceSeq;
                float dt = Time.deltaTime;
                OnUpdate(dt);
                OnLateUpdate(dt);
                if (before == Dpr.Battle.View.Systems.BattleViewSystem.SequenceSeq.UPDATE_SEQUENCE)
                    break;
                yield return null;
            }

            // Pause on that first update frame.
            m_iPtrSequenceSystem.SetPause(true);
        }
    }
}
