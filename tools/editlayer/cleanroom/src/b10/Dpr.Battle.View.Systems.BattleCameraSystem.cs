// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Battle.View.Systems.BattleCameraSystem.RunWaitCameraForSequence (iterator), written only from
// the clean-room batch 10 spec and
// its interface.
// Ours (PC_UNLOCKED_FPS): the start delay counts 30 Hz logic ticks (PcPlatform.PcFrameClock.Ticks) instead of rendered frames.

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleCameraSystem
    {
        /// <summary>Plays one wait camera (optional start delay, lottery, load, pre-load, play to end), then starts the looping wait camera.</summary>
        private global::System.Collections.IEnumerator RunWaitCameraForSequence(bool isLoop)
        {
            // Fetched once on the first step and kept for the whole run.
            global::Dpr.Battle.View.Systems.BattleSequenceSystem sequenceSystem = _viewSystem.GetSequenceSystem();
            _waitCameraTargetPoke = global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_ERROR;
            _waitCameraTargetTrainer = global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_ERROR;

            if (!isLoop)
            {
                // Start delay: the counter is not reset here; the constant is read before each step.
                while (_waitCameraCnt < global::Dpr.Battle.View.Extensions.GetBattleConstantInt(
                           global::Dpr.Battle.Logic.BattleDataTableManager.Instance.BattleDataTable,
                           global::Dpr.Battle.View.BattleConstantKey.PLAY_WAIT_CAMERA_DELAY_FRAME))
                {
#if PC_UNLOCKED_FPS
                    // Ours: advance by the 30 Hz logic ticks of this rendered frame (0, 1 or more).
                    _waitCameraCnt += global::PcPlatform.PcFrameClock.Ticks;
#else
                    _waitCameraCnt++;
#endif
                    yield return null;
                }

                if (_isEnableWaitamera)
                {
                    WaitCameraState = global::Dpr.SequenceEditor.SequenceCameraSystem.WaitCameraStateType.Load;
                }
            }

            if (!_isStatedWaitCamera)
            {
                yield break;
            }

            global::XLSXContent.BattleWaitCameraData.SheetWaitCameraData waitCameraData = LotteryWaitCamera();
            if (waitCameraData == null)
            {
                _lotteryCnt = 0;
                yield break;
            }

            // Shipped quirk: a null sequence system ends the coroutine only after the delay and the lottery.
            if (sequenceSystem == null)
            {
                yield break;
            }

            sequenceSystem.LoadSequence(global::PcPlatform.PcGameText.Lit(14955) + waitCameraData.FileName, true);

            if (!_isStatedWaitCamera || sequenceSystem == null)
            {
                yield break;
            }

            while (!sequenceSystem.IsLoadedSequenceFile)
            {
                yield return global::Dpr.Battle.FrameCountTypeExtensions.GetYieldInstruction(global::Dpr.Battle.FrameCountType.Update);
            }

            if (!_isStatedWaitCamera || sequenceSystem == null)
            {
                yield break;
            }

            sequenceSystem.SetPause(true);
            sequenceSystem.StartPreLoad();

            // Shipped quirk: _isStatedWaitCamera is not re-checked from here on.
            while (!sequenceSystem.IsPreLoaded)
            {
                yield return global::Dpr.Battle.FrameCountTypeExtensions.GetYieldInstruction(global::Dpr.Battle.FrameCountType.Update);
            }

            WaitCameraState = global::Dpr.SequenceEditor.SequenceCameraSystem.WaitCameraStateType.Update;
            yield return global::Dpr.Battle.FrameCountTypeExtensions.GetYieldInstruction(global::Dpr.Battle.FrameCountType.EndOfFrame);

            sequenceSystem.SetPause(false);

            while (!sequenceSystem.IsFinishSequence || IsPlayingCameraAnimation)
            {
                yield return global::Dpr.Battle.FrameCountTypeExtensions.GetYieldInstruction(global::Dpr.Battle.FrameCountType.Update);
            }

            sequenceSystem.SetPause(true);
            _lotteryCnt = 0;
            StartLoopWaitCamera();
        }
    }
}
