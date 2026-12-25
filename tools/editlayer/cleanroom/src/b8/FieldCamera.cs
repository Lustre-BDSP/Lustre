// Clean-room implementation of FieldCamera.SetTempNormalCamera (seven-parameter overload), written only from
// the clean-room batch 8 spec and its interface.

public partial class FieldCamera
{
    /// <summary>Records the transition start / end values; when forced, jumps to the end values at once.</summary>
    public void SetTempNormalCamera(float pitch, float fov, float targetRange, float defocusStart, float defocusEnd,
        bool isForse = true, float wait = 0f)
    {
        _start_pitch = _pitch;
        _start_fov = _fov;
        _start_targetRange = _targetRange;
        _start_defocusStart = _defocusStart;
        _start_defocusEnd = _defocusEnd;

        _end_pitch = pitch;
        _end_fov = fov;
        _end_targetRange = targetRange;
        _end_defocusStart = defocusStart;
        _end_defocusEnd = defocusEnd;

        _pitch_time = 0f;
        _pitch_work_wait = wait;

        if (isForse)
        {
            _pitch = pitch;
            _fov = fov;
            _targetRange = targetRange;
            _defocusStart = defocusStart;
            _defocusEnd = defocusEnd;
            _pitch_time = 1f;
            _pitch_work_wait = 0f;
        }
    }
}
