// Clean-room implementation of Dpr.UI.TargetSelectCursor.SetCursorFrame(BtlvPos, WazaTarget), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.UI
{
    public partial class TargetSelectCursor
    {
        /// <summary>Chooses which corner pieces of each position's frame show, so multi-target frames read as one selection.</summary>
        public void SetCursorFrame(global::Dpr.Battle.Logic.BtlvPos attackerPos, global::Pml.WazaData.WazaTarget targetType)
        {
            _showFrames.Clear();
            _hideFrames.Clear();

            // Only the multi-target kinds walk the frames.
            bool isMultiTarget;
            switch (targetType)
            {
                case global::Pml.WazaData.WazaTarget.TARGET_OTHER_ALL:
                case global::Pml.WazaData.WazaTarget.TARGET_ENEMY_ALL:
                case global::Pml.WazaData.WazaTarget.TARGET_SIDE_ENEMY:
                case global::Pml.WazaData.WazaTarget.TARGET_FRIEND_ALL:
                case global::Pml.WazaData.WazaTarget.TARGET_SIDE_FRIEND:
                case global::Pml.WazaData.WazaTarget.TARGET_ALL:
                case global::Pml.WazaData.WazaTarget.TARGET_FIELD:
                    isMultiTarget = true;
                    break;
                default:
                    isMultiTarget = false;
                    break;
            }

            if (isMultiTarget)
            {
                for (int i = 0; i < _TargetFrames.Length; i++)
                {
                    // Index = view position 0 NEAR_1, 1 FAR_1, 2 NEAR_2, 3 FAR_2; above 3 adds nothing.
                    if (i > 3)
                    {
                        continue;
                    }

                    // true = shown (S), false = hidden (H); corners UL, UR, DL, DR (the spec's table).
                    bool upLeft = false, upRight = false, downLeft = false, downRight = false;
                    switch (targetType)
                    {
                        case global::Pml.WazaData.WazaTarget.TARGET_OTHER_ALL:
                            if (i == 0)
                            {
                                downLeft = downRight = attackerPos != global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_NEAR_1;
                            }
                            else if (i == 1)
                            {
                                upRight = true;
                                downRight = attackerPos == global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_NEAR_2;
                            }
                            else if (i == 2)
                            {
                                downLeft = downRight = attackerPos != global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_NEAR_2;
                            }
                            else
                            {
                                upLeft = true;
                                downLeft = attackerPos == global::Dpr.Battle.Logic.BtlvPos.BTL_VPOS_NEAR_1;
                            }
                            break;

                        case global::Pml.WazaData.WazaTarget.TARGET_ENEMY_ALL:
                        case global::Pml.WazaData.WazaTarget.TARGET_SIDE_ENEMY:
                            if (i == 1)
                            {
                                upRight = downRight = true;
                            }
                            else if (i == 3)
                            {
                                upLeft = downLeft = true;
                            }
                            break;

                        case global::Pml.WazaData.WazaTarget.TARGET_FRIEND_ALL:
                        case global::Pml.WazaData.WazaTarget.TARGET_SIDE_FRIEND:
                            if (i == 0)
                            {
                                upLeft = downLeft = true;
                            }
                            else if (i == 2)
                            {
                                upRight = downRight = true;
                            }
                            break;

                        default: // TARGET_ALL, TARGET_FIELD
                            if (i == 0)
                            {
                                downLeft = true;
                            }
                            else if (i == 1)
                            {
                                upRight = true;
                            }
                            else if (i == 2)
                            {
                                downRight = true;
                            }
                            else
                            {
                                upLeft = true;
                            }
                            break;
                    }

                    global::Dpr.UI.FrameList frame = _TargetFrames[i];
                    (upLeft ? _showFrames : _hideFrames).Add(frame.FrameUpLeft);
                    (upRight ? _showFrames : _hideFrames).Add(frame.FrameUpRight);
                    (downLeft ? _showFrames : _hideFrames).Add(frame.FrameDownLeft);
                    (downRight ? _showFrames : _hideFrames).Add(frame.FrameDownRight);
                }
            }

            // Always, also with empty lists.
            SetFrameParts(_showFrames, true);
            SetFrameParts(_hideFrames, false);
        }
    }
}
