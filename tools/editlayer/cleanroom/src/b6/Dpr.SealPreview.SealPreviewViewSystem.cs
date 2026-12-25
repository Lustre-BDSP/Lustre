// Clean-room implementation of Dpr.SealPreview.SealPreviewViewSystem.ResetPokemon, SeqComFunc_MoveRelativePoke and
// __UpdateSuspendSequenceSystem__, written only from
// the clean-room batch 6 spec,
// the clean-room batch 6 spec,
// the clean-room batch 6 spec and
// its interface.
// The update-callback lambdas (compiler closures <>c__DisplayClass*) are ordinary lambdas here.
// Ours: under PC_UNLOCKED_FPS the frame rate R is the fixed 30 Hz logic rate and the key-offset nudge scales with __PcTicks__.

namespace Dpr.SealPreview
{
    public sealed partial class SealPreviewViewSystem
    {
        /// <summary>Puts the Pokemon at vPos back to its default placement, at once (frame 0) or animated over frame frames.</summary>
        public void ResetPokemon(global::Dpr.Battle.Logic.BtlvPos vPos, int frame, global::Dpr.SequenceEditor.SEQ_DEF_MOVETYPE moveType,
            global::Dpr.SequenceEditor.SEQ_DEF_DEFAULT_PLACEMENT placement = (global::Dpr.SequenceEditor.SEQ_DEF_DEFAULT_PLACEMENT)0)
        {
            // Unity null rule.
            global::Dpr.Battle.View.Objects.BOPokemon model = pokemons[(int)vPos];
            if (model == null)
            {
                return;
            }

            UnityEngine.Vector3 pos = UnityEngine.Vector3.zero;
            int deg = 0;
            GetDefaultPokePos(vPos, ref pos, ref deg, placement);
            UnityEngine.Vector3 rot = new UnityEngine.Vector3(0f, (float)deg, 0f);
            UnityEngine.Vector3 scale = UnityEngine.Vector3.one;

            if (frame == 0)
            {
                model.SetTranslationVec(pos);
                model.SetRotationVec(rot);
                model.SetScaleVec(UnityEngine.Vector3.one);
                model.NodeScaleTranslation = UnityEngine.Vector3.zero;
                model.NodeRotateTranslation = UnityEngine.Vector3.zero;
                return;
            }

            // Five tasks; "from" read at creation, ease evaluated per task, Vector3 <-> Vector4 (w dropped in the callbacks).
            global::Dpr.Battle.View.TaskVector4Control translationTask = new global::Dpr.Battle.View.TaskVector4Control(
                model.GetTranslationVec(), pos,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)(int)moveType), frame,
                v => model.SetTranslationVec((UnityEngine.Vector3)v));
            global::Dpr.Battle.View.TaskVector4Control rotationTask = new global::Dpr.Battle.View.TaskVector4Control(
                model.GetRotationVec(), rot,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)(int)moveType), frame,
                v => model.SetRotationVec((UnityEngine.Vector3)v));
            global::Dpr.Battle.View.TaskVector4Control scaleTask = new global::Dpr.Battle.View.TaskVector4Control(
                model.GetScaleVec(), scale,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)(int)moveType), frame,
                v => model.SetScaleVec((UnityEngine.Vector3)v));
            global::Dpr.Battle.View.TaskVector4Control nodeScaleTask = new global::Dpr.Battle.View.TaskVector4Control(
                model.GetNodeScaleTranslation(), UnityEngine.Vector4.zero,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)(int)moveType), frame,
                v => model.SetNodeScaleTranslation((UnityEngine.Vector3)v));
            global::Dpr.Battle.View.TaskVector4Control nodeRotateTask = new global::Dpr.Battle.View.TaskVector4Control(
                model.GetNodeRotateTranslation(), UnityEngine.Vector4.zero,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)(int)moveType), frame,
                v => model.SetNodeRotateTranslation((UnityEngine.Vector3)v));

            float startTime = m_iPtrSequenceSystem.CurrentTime;
#if PC_UNLOCKED_FPS
            // Ours: the render rate is unlocked on PC, so use the fixed 30 Hz logic rate.
            int rate = global::PcPlatform.PcFrameClock.LogicRate;
#else
            int rate = UnityEngine.Application.targetFrameRate;
#endif
            float frameStep = (float)(1f / (float)rate);
            float endTime = (float)(startTime + (float)(frameStep * (float)frame));

            translationTask.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);
            rotationTask.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);
            scaleTask.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);
            nodeScaleTask.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);
            nodeRotateTask.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);

            m_iPtrTaskManager.RegisterTask(translationTask, true);
            m_iPtrTaskManager.RegisterTask(rotationTask, true);
            m_iPtrTaskManager.RegisterTask(scaleTask, true);
            m_iPtrTaskManager.RegisterTask(nodeScaleTask, true);
            m_iPtrTaskManager.RegisterTask(nodeRotateTask, true);
        }

        /// <summary>Moves iPtrObj to a position relative to a Pokemon model (partial rate, selected components), at once or animated.</summary>
        public void SeqComFunc_MoveRelativePoke(global::Dpr.Battle.View.ITranslationObject iPtrObj, int frame,
            global::Dpr.Battle.View.RELARIVE_POKE_OPTION opt, bool isTrainer = false)
        {
            // Unity null rule, then IsEnable.
            global::Dpr.Battle.View.Objects.BOPokemon model = pokemons[(int)opt.m_vpos];
            if (model == null || !model.IsEnable)
            {
                return;
            }

            // May change the local copy of opt.
            UnityEngine.Vector3 pos = UnityEngine.Vector3.zero;
            UnityEngine.Vector3 rot = UnityEngine.Vector3.zero;
            UnityEngine.Vector3 scale = UnityEngine.Vector3.one;
            SeqComFunc_GetPokeRelativePos(ref opt, ref pos, ref rot, ref scale, isTrainer);

            // Two GetTranslationVec calls.
            if (opt.m_rate != 100)
            {
                UnityEngine.Vector3 diff = pos - iPtrObj.GetTranslationVec();
                diff = diff * (float)((float)opt.m_rate * 0.01f);
                pos = iPtrObj.GetTranslationVec() + diff;
            }

            if (opt.m_autoRotateModel)
            {
                iPtrObj.SetRotationVec(rot);
            }

            if (opt.m_adjustScale && !isTrainer)
            {
                iPtrObj.SetScaleOffset(scale);
            }

            UnityEngine.Vector3 newPosition = iPtrObj.GetTranslationVec();
            global::Dpr.Battle.View.Systems.BattleSequenceSystem.SetVectorSelectElem(ref newPosition, ref pos, opt.m_targetElem);

            if (frame == 0)
            {
                iPtrObj.SetTranslationVec(newPosition);
                return;
            }

            global::Dpr.Battle.View.TaskVectorControl task = new global::Dpr.Battle.View.TaskVectorControl(
                iPtrObj.GetTranslationVec(), newPosition,
                global::Dpr.Battle.View.Extensions.GetEase((global::Dpr.Battle.View.EaseFunc)opt.m_moveType), frame,
                v => iPtrObj.SetTranslationVec(v));

            float startTime = m_iPtrSequenceSystem.CurrentTime;
#if PC_UNLOCKED_FPS
            // Ours: the render rate is unlocked on PC, so use the fixed 30 Hz logic rate.
            int rate = global::PcPlatform.PcFrameClock.LogicRate;
#else
            int rate = UnityEngine.Application.targetFrameRate;
#endif
            float frameStep = (float)(1f / (float)rate);
            float endTime = (float)(startTime + (float)(frameStep * (float)frame));

            task.SetStartTime(startTime).SetEndTime(endTime).SetAdvanceMode(global::Dpr.Battle.View.Task.AdvanceMode.Time);
            m_iPtrTaskManager.RegisterTask(task, true);
        }

        /// <summary>Per update while a sequence runs: wait poll, clock mirror, one-shot attack motion at the key time, key nudge.</summary>
        private void __UpdateSuspendSequenceSystem__()
        {
            // No sequence system: no effect.
            if (m_iPtrSequenceSystem == null)
            {
                return;
            }

            // Wait callback polled once; cleared on completion.
            if (m_pComWaitFunc != null)
            {
                if (m_pComWaitFunc())
                {
                    m_pComWaitFunc = null;
                }
            }

            // Clock mirror, every call.
            m_wazaParam.m_frame = m_iPtrSequenceSystem.CurrentFrame;
            m_wazaParam.m_elaspedTime = m_iPtrSequenceSystem.CurrentTime;
            if (m_iPtrSequenceSystem.IsPause)
            {
                return;
            }

            // Attack-motion key time = reciprocal of R (float) times the offset, single precision.
#if PC_UNLOCKED_FPS
            // Ours: fixed 30 Hz logic rate.
            int rate = global::PcPlatform.PcFrameClock.LogicRate;
#else
            int rate = UnityEngine.Application.targetFrameRate;
#endif
            float frameStep = (float)(1f / (float)rate);
            float keyTime = (float)(frameStep * (float)m_wazaParam.m_keyDiffFrame);

            // NaN compares as not reached.
            if (m_wazaParam.m_elaspedTime >= keyTime && !m_wazaParam.m_isPlayMotion)
            {
                // Marked first (stays true if a later part fails).
                m_wazaParam.m_isPlayMotion = true;

                global::Dpr.Battle.Logic.BtlvPos target = m_comTargetPoke[0];
                if (target != global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_ERROR)
                {
                    global::Dpr.Battle.View.Objects.BOPokemon poke = pokemons[(int)target];
                    if (poke != null)
                    {
                        poke.ChangeAnimStatePoke(m_wazaParam.m_attackMotion, 0.15f, 0f);
                    }
                }
                return;
            }

            // Key adjustment.
            if (m_wazaParam.m_enableKeyAdjust)
            {
                if (m_wazaParam.m_keyDiffFrame >= 0)
                {
                    m_wazaParam.m_enableKeyAdjust = false;
                }
                else
                {
#if PC_UNLOCKED_FPS
                    // Ours: 2 per elapsed 30 Hz tick.
                    m_wazaParam.m_keyDiffFrame += 2 * __PcTicks__;
#else
                    m_wazaParam.m_keyDiffFrame += 2;
#endif
                }
            }
        }
    }
}
