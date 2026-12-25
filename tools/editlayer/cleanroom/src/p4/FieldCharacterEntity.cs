using UnityEngine;

public partial class FieldCharacterEntity
{
    private void LateUpdateNeckAngle(float deltaTime)
    {
        FieldCharacterVariation variation = _variations[_currentVariation];
        _updateNeckAngle2 = variation.neck.eulerAngles;

        float frames = global::PcPlatform.PcFrameClock.FramesOf(deltaTime);
        float frameTime = frames > 0f ? deltaTime / frames : 0f;

        Vector3 delta = (NeckAngle - _updateNeckAngle) * frameTime * 5f;

        if (delta.sqrMagnitude < 0.001f)
        {
            _updateNeckAngle = NeckAngle;
        }
        else if (frames == 1f)
        {
            _updateNeckAngle = _updateNeckAngle + delta;
        }
        else
        {
            // 1 - 5/30 folded as single-precision constants (about 0.8333333f).
            const float b = 1f - 5f / global::PcPlatform.PcFrameClock.LogicRate;
            float fraction = 1f - Mathf.Pow(b, frames);
            _updateNeckAngle = _updateNeckAngle + (NeckAngle - _updateNeckAngle) * fraction;
        }

        Transform neck = variation.neck;
        neck.localEulerAngles = neck.localEulerAngles + _updateNeckAngle;
    }
}
