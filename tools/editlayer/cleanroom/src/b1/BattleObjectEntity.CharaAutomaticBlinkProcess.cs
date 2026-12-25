// Clean-room implementation of BattleObjectEntity.CharaAutomaticBlinkProcess.DecideNextBlinkPhase() and OnUpdateBlink(float),
// written only from the clean-room batch 1 spec,OnUpdateBlink}.spec.md,
// its interface and its interface.
// Global namespace (nested in BattleObjectEntity). The outer part states no modifiers; the host's own declaration supplies them.

partial class BattleObjectEntity
{
    public partial class CharaAutomaticBlinkProcess
    {
        /// <summary>
        /// While no blink runs: decides whether a blink starts now (ONCE / TWICE) or not (NONE).
        /// Ours: the random roll happens once per elapsed 30 Hz tick (PcFrameClock), not once per rendered frame.
        /// </summary>
        private BlinkPhase DecideNextBlinkPhase()
        {
            float t = _blinkIntervalTime;

            // T >= max -> a blink is due without a roll.
            if (!(t >= (float)blinkIntervalTimeMax))
            {
                // Too early. Written as "not >= min" so a NaN interval also counts as below the minimum
                // (NONE, no draw).
                if (!(t >= (float)blinkIntervalTimeMin))
                {
                    return BlinkPhase.NONE;
                }

                // Ours: no 30 Hz tick elapsed during this rendered frame -> no roll, no draw.
                if (global::PcPlatform.PcFrameClock.Ticks == 0)
                {
                    return BlinkPhase.NONE;
                }

                // One roll per logic frame (integer product, LogicRate first).
                if (global::RandomGroupWork.RandomRange(0,
                        global::PcPlatform.PcFrameClock.LogicRate * (blinkIntervalTimeMax - blinkIntervalTimeMin)) != 0)
                {
                    return BlinkPhase.NONE;
                }
            }

            // Kind of blink.
            if (_prevExecuteBlinkPhase != BlinkPhase.ONCE)
            {
                return BlinkPhase.ONCE;
            }

            return global::RandomGroupWork.RandomRange(0, 100) <= blinkTwiceRate + 1 ? BlinkPhase.TWICE : BlinkPhase.ONCE;
        }

        /// <summary>
        /// Per-frame state machine of the automatic blink (wait, single blink, double blink).
        /// </summary>
        private void OnUpdateBlink(float deltaTime)
        {
            switch (_blinkPhase)
            {
                case BlinkPhase.NONE:
                {
                    BlinkPhase phase = DecideNextBlinkPhase();
                    if (phase == BlinkPhase.NONE)
                    {
                        _blinkIntervalTime += deltaTime;
                    }
                    else
                    {
                        StartBlink();
                        ChangeBlinkPhase(phase);
                    }

                    break;
                }

                case BlinkPhase.ONCE:
                    if (!UpdateBlink(deltaTime))
                    {
                        DoSettingOnEndBlink();
                    }

                    break;

                case BlinkPhase.TWICE:
                    switch (_blinkStep)
                    {
                        case 0:
                            if (!UpdateBlink(deltaTime))
                            {
                                StartBlink();
                                _blinkingTime = 0f;
                                _blinkStep++;
                            }

                            break;

                        case 1:
                            if (!UpdateBlink(deltaTime))
                            {
                                DoSettingOnEndBlink();
                            }

                            break;
                    }

                    break;
            }

            // Every path: copy the requested parameter.
            _prevParameter = _requestParameter;
        }
    }
}
