// Clean-room implementation of the coroutine Dpr.DigFossil.DigFossilController.GameInitialize(), written only from
// the clean-room batch 6 spec and
// its interface.
// A C# iterator method; replaces the compiler state machine <GameInitialize>d__68 and the stone-box filter lambda
// <>c.<GameInitialize>b__68_0 (an ordinary capture-free lambda here).

using System.Collections.Generic;
using System.Linq;

namespace Dpr.DigFossil
{
    public partial class DigFossilController
    {
        /// <summary>Prepares one round of fossil digging; yields once, to the stone-box result initialisation.</summary>
        private System.Collections.IEnumerator GameInitialize()
        {
            environmentController.SetLight(inGameEnvironmentSettings, global::PeriodOfDay.Daytime, 0f, 0f);

            fade.Close();

            SetUIAndCamera(DigCameraManager.CameraSet.Game);

            // Unity null rule.
            ugNetworkManager = global::UgNetworkManager.Instance;
            if (ugNetworkManager != null)
            {
                ugNetworkManager.OnReceiveDigFossilNetData = OnReceiveDigFossileNetData;
            }

            // Config value 0 = shake on.
            cameraShaker.IsEnable = global::PlayerWork.config.GetValue(global::ConfigID.CameraShakeOfFossil) == 0;

            board.Initialize();
            digParam.DropUpCorrection = tonariModeDropUpCorrection;

            // Where + ToList, board order.
            List<DigDepositViewManager.PlacementInfo> stoneBoxes =
                board.DepositPlacementInfos.Where(x => x.deposit.IsStoneBox).ToList();
            stoneBoxData = stoneBoxes.Count > 0 ? stoneBoxes[0] : null;

            // Checked cast (null stays null; another deposit type -> InvalidCastException).
            DigMasterDataManager.StoneBoxData boxData =
                stoneBoxData == null ? null : (DigMasterDataManager.StoneBoxData)stoneBoxData.deposit;
            DigStoneBoxResult.Context context = new DigStoneBoxResult.Context(
                boxData, stoneBoxPos, masterDataManager, message, fade, audioManager, statueCameraSelector, board, digParam,
                statueModelLoader, effectManager);
            context.directionParam = new DigStoneBoxResult.DirectionParam(
                boxOpenMotionSpeed, boxOpenEffectDelay, toBoxResultBlackIn, toAppearStatueWhiteOut, toAppearStatueWhiteIn);
            context.debugParam = new DigStoneBoxResult.DebugParam(debugLotStatueId);

            yield return stoneBoxResult.Initialize(context);

            itemResult.Initialize(message);

            // Unity null rule, re-evaluated now.
            if (ugNetworkManager != null)
            {
                digParam.NumOfOtherParticipants = ugNetworkManager.DigTonariMemberCount;
            }

            buildupViewManager.Initialize(board.BuildupMap);

            digDepositViewManager.Initialize(board.DepositPlacementInfos);

            digGauge = DIG_GAUGE_START;
            digGaugeMax = DIG_GAUGE_START;
            gauge.Initialize(digGaugeMax);

            // Plain reference check (EffectInstance is not a UnityEngine.Object).
            if (directionEffectInstance != null)
            {
                directionEffectInstance.Stop(0f, false);
            }
            directionEffectInstance = null;

            cursor.Initialize();
            toolSwitch.Initialize(cursor);
            fallBoradDirection.Initialize();

            // Struct copy, increment, write back.
            global::PLAYREPORT_DATA report = global::PlayerWork.playReportData;
            report.fossildigging += 1;
            global::PlayerWork.playReportData = report;

        }
    }
}
