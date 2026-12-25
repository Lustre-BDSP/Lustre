public partial class FieldObjectMoveCode
{
    // A person who stays in place and looks around in a circle, pausing before each turn.
    // The way round changes after every full circle.
    private void FieldOBJ_MoveRewar_Move(float time)
    {
        // Pausing has to be 0: other movement code sets that to restart the pause.
        const int Pausing = 0;
        const int Turning = 1;
        const float PauseSeconds = 0.8f;
        const int LastPlace = 3;

        ref var state = ref _mvParam;
        int otherWayRound = state.spin_dir == (int)global::DIR.DIR_RIGHT
            ? (int)global::DIR.DIR_LEFT
            : (int)global::DIR.DIR_RIGHT;

        // Anything but a running turn counts as a pause, so an unknown value cannot get stuck.
        if (state.seq_no != Turning)
        {
            state.wait += time;
            if (state.wait <= PauseSeconds)
            {
                return;
            }

            state.wait = 0f;
            state.seq_no = Turning;

            // The circle starts at the top, so its first side is the way round itself.
            FieldOBJ_DirDispCheckSet(state.work_id switch
            {
                1 => state.spin_dir,
                2 => (int)global::DIR.DIR_DOWN,
                LastPlace => otherWayRound,
                _ => (int)global::DIR.DIR_UP,
            });
        }

        bool isTurnDone = _mv_YawAngleTime > 1f;
        if (!isTurnDone)
        {
            return;
        }

        if (state.work_id < LastPlace)
        {
            state.work_id++;
        }
        else
        {
            state.work_id = 0;
            state.spin_dir = otherWayRound;
        }

        // This frame already belongs to the next pause.
        state.seq_no = Pausing;
        state.wait = time;
    }
}
