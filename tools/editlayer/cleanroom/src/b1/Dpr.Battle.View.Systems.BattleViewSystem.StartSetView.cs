// Clean-room implementation of Dpr.Battle.View.Systems.BattleViewSystem.StartSetView(), written only from
// the clean-room batch 1 spec,
// its interface and its interface.

namespace Dpr.Battle.View.Systems
{
    public sealed partial class BattleViewSystem
    {
        /// <summary>
        /// Schedules the battle's screen fade-in after the START_DELAY_FADE_CNT delay (30 Hz frames; ours: PcFrameClock.LogicRate).
        /// </summary>
        private void StartSetView()
        {
            int delayFrames = global::Dpr.Battle.View.Extensions.GetBattleConstantInt(
                m_battleDataTable, global::Dpr.Battle.View.BattleConstantKey.START_DELAY_FADE_CNT);

            // Reciprocal first, then the product.
            float secondsPerFrame = 1f / (float)global::PcPlatform.PcFrameClock.LogicRate;
            float delay = secondsPerFrame * (float)delayFrames;

            // Delayed call ignoring the time scale; the callback captures nothing (a static lambda, cached by the compiler).
            global::DG.Tweening.Tween tween = global::DG.Tweening.DOVirtual.DelayedCall(
                delay,
                new global::DG.Tweening.TweenCallback(static () =>
                {
                    global::SmartPoint.Components.Fader.fadeMode = global::SmartPoint.Components.Fader.FadeMode.Color;
                    global::SmartPoint.Components.Fader.valid = true;
                    global::SmartPoint.Components.Fader.FadeIn();
                }),
                true);

            // The update-type-only overload (Late); the result is discarded.
            global::DG.Tweening.TweenSettingsExtensions.SetUpdate<global::DG.Tweening.Tween>(
                tween, global::DG.Tweening.UpdateType.Late);
        }
    }
}
