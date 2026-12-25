// Clean-room implementation of PreloadCameraAnimationTrainer and CNT_SEQ_FUNC_DEF_CameraMoveRelativeStage, written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.Battle.View.Systems
{
    public partial class BattleSequenceSystem
    {
        /// <summary>Preload: registers a trainer camera-animation file in the camera-file cache.</summary>
        private void PreloadCameraAnimationTrainer(global::Dpr.SequenceEditor.SequenceFile pSeqFile,
            global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            // Includes the subclass SubCameraAnimationTrainer.
            if (param.Macro is global::Dpr.SequenceEditor.CameraAnimationTrainer trainerMacro)
            {
                // sequences 2 .. 6, the trainer's ball-throw cameras, are skipped.
                if ((int)trainerMacro.camType >= 2 && (int)trainerMacro.camType <= 6)
                {
                    return;
                }

                if (BattleViewAssetManager.HasCameraFilePlayable(trainerMacro.camFile))
                {
                    return;
                }

                if (trainerMacro.CamFile == null)
                {
                    return;
                }

                BattleViewAssetManager.AddCameraFilePlayable(trainerMacro.camFile, trainerMacro.CamFile);
                return;
            }

            // Separate Macro type: same, without the camera-type filter.
            if (param.Macro is global::Dpr.SequenceEditor.DprCameraAnimationTrainer dprMacro)
            {
                if (BattleViewAssetManager.HasCameraFilePlayable(dprMacro.camFile))
                {
                    return;
                }

                if (dprMacro.CamFile == null)
                {
                    return;
                }

                BattleViewAssetManager.AddCameraFilePlayable(dprMacro.camFile, dprMacro.CamFile);
            }
        }

        /// <summary>Contest command: moves the main sequence camera (cm), optionally relative to camera / stage.</summary>
        private void CNT_SEQ_FUNC_DEF_CameraMoveRelativeStage(global::Dpr.SequenceEditor.SequenceFile pSeqFile,
            global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.ContestCameraMoveRelativeStage macro))
            {
                return;
            }

            int frame = CALC_FRAME(param);
            global::Dpr.SequenceEditor.SequenceCameraObject camera = GetCameraSystem().GetBattleCamera(global::Dpr.SequenceEditor.SequenceCameraSystem.CameraStateType.Main);

            // Centimetres -> metres; optional offsets.
            UnityEngine.Vector3 target = new UnityEngine.Vector3(macro.pos.x * 0.01f, macro.pos.y * 0.01f, macro.pos.z * 0.01f);
            if (macro.relative)
            {
                target += camera.GetPosition();
            }

            if (pViewSystem is global::Dpr.Contest.ContestViewSystem contestView
                && contestView.SystemType == global::Dpr.Contest.ContestViewSystem.ViewSystemType.Waza)
            {
                target += global::Dpr.Contest.SceneObjectManager.Instance.StageModelPosition;
            }

            // Current position with the selected components replaced by target's.
            UnityEngine.Vector3 mixed = camera.GetPosition();
            SetVectorSelectElem(ref mixed, ref target, macro.enableElemPos);

            // Immediate: the UNMIXED target, as shipped.
            if (frame == 0)
            {
                camera.SetPosition(target);
                return;
            }

            // Over the command's duration.
            TaskCameraMove task = new TaskCameraMove(camera, mixed, ((EaseFunc)macro.move).GetEase(), frame);
            task.SetStartTime(param.StartTime).SetEndTime(param.EndTime).SetAdvanceMode(Task.AdvanceMode.Time);
            pViewSystem.GetTaskManagerLate().RegisterTask(task, true);
        }

        /// <summary>Battle command: hangs a group of models onto a trainer or takes them off.</summary>
        private void BTL_SEQ_FUNC_DEF_ModelAttachTrainer(global::Dpr.SequenceEditor.SequenceFile pSeqFile, global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.ModelAttachTrainer macro)
                || !TryGetTrainerAndModels(pViewSystem, macro.trg, param.GroupNo, out var trainer, out var models))
            {
                return;
            }

            foreach (global::Dpr.ObjectEntity model in models)
            {
                if (macro.isEnable)
                {
                    trainer.AttachObject(model.gameObject, macro.node,
                        isFollowPos: true, isFollowRot: true, isFollowScl: true,
                        isFollowAnimScl: macro.isAnimScl, isFollowLocalScl: macro.isLocalScl);
                }
                else
                {
                    trainer.DetachObject(model.gameObject);
                }
            }
        }

        /// <summary>Contest command: the same, with the joint chosen by the trainer's dominant hand.</summary>
        private void CNT_SEQ_FUNC_DEF_ContestModelAttachTrainer(global::Dpr.SequenceEditor.SequenceFile pSeqFile, global::Dpr.SequenceEditor.ISequenceViewSystem pViewSystem, global::Dpr.SequenceEditor.CommandParam param)
        {
            if (!(param.Macro is global::Dpr.SequenceEditor.ContestModelAttachTrainer macro)
                || !TryGetTrainerAndModels(pViewSystem, macro.trg, param.GroupNo, out var trainer, out var models))
            {
                return;
            }

            if (!macro.isEnable)
            {
                foreach (global::Dpr.ObjectEntity model in models)
                {
                    trainer.DetachObject(model);
                }

                return;
            }

            // The view system names the place: not every target value is one, and those get a stand-in trainer.
            global::Dpr.Battle.Logic.BtlvPos position = pViewSystem.SeqComFunc_GetTargetCharaVPos(macro.trg, 0);
            var trainerType = global::Dpr.Contest.SceneObjectManager.Instance.GetPlayerDataByPosID(position).playerInfo.trainerType;
            global::Dpr.Battle.View.JointName joint = GetJointName((global::Dpr.Battle.View.JointName)macro.node, trainerType);

            foreach (global::Dpr.ObjectEntity model in models)
            {
                // The joint already fits the dominant hand, so the trainer must not swap it again.
                trainer.AttachObject(model, joint,
                    ignoreDominantHand: true, enableDominantHoldBallHand: false,
                    isFollowPos: true, isFollowRot: true, isFollowScl: true,
                    isFollowAnimScl: macro.isAnimScl, isFollowLocalScl: macro.isLocalScl);
            }
        }

        // The trainer a command is about and the living models of its group. False when either is missing.
        private bool TryGetTrainerAndModels(
            global::Dpr.SequenceEditor.ISequenceViewSystem viewSystem,
            global::Dpr.SequenceEditor.SEQ_DEF_TRAINER target,
            int groupNo,
            out global::Dpr.Battle.View.Objects.BOTrainer trainer,
            out global::System.Collections.Generic.List<global::Dpr.ObjectEntity> models)
        {
            trainer = null;
            models = new global::System.Collections.Generic.List<global::Dpr.ObjectEntity>();

            if (!_uPtrModelHash.TryGetVector(groupNo, out global::System.Collections.Generic.HashSet<global::Dpr.ObjectEntity> group))
            {
                return false;
            }

            foreach (global::Dpr.ObjectEntity model in group)
            {
                if (model != null)
                {
                    models.Add(model);
                }
            }

            trainer = viewSystem.SeqComFunc_GetTargetChara(target, 0) as global::Dpr.Battle.View.Objects.BOTrainer;
            return trainer != null && models.Count > 0;
        }
    }
}
