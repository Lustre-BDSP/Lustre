// Clean-room implementation (pilot 3, batch 4) - written from pilot3/interface + pilot3/specs only.
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public partial class AnimationPlayer
{
    // Spec: AnimationPlayer.AdvanaceTime
    public void AdvanaceTime(float deltaTime)
    {
        // No animator: nothing at all.
        if (_animator == null)
            return;

        // Ours: the host's loop-end variant switch.
        Pc_VariantAtLoopEnd();

        // Cross-fade between the two mixer inputs.
        if (_increase != 0f)
        {
            _weight += _increase * deltaTime;
            int otherPort = _activePort ^ 1;
            if (_weight < 1f)
            {
                _mixer.SetInputWeight(_activePort, _weight);
                _mixer.SetInputWeight(otherPort, 1f - _weight);
            }
            else
            {
                _mixer.SetInputWeight(_activePort, 1f);
                _mixer.SetInputWeight(otherPort, 0f);
                _mixer.DisconnectInput(otherPort);
                _increase = 0f;
            }
        }

        // Forced loop: step back by exactly one clip length once the end is reached.
        if (forceLoop)
        {
            AnimationClipPlayable playable = currentPlayable;
            if (playable.IsValid())
            {
                float length = playable.GetAnimationClip().length;
                double time = playable.GetTime();
                if (time >= length)
                    playable.SetTime(time - length);
            }
        }
    }
}
