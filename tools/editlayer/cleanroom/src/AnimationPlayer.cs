// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2). Written from specs/AnimationPlayer.Play.spec.md and
// interface/AnimationPlayer.interface.md only.
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public partial class AnimationPlayer
{
    public void Play(int index, float duration = 0f, float startTime = 0f)
    {
        // Guards.
        if (!_mixer.IsValid())
            return;
        if (_playables == null || _playables.Length == 0)
            return;
        if (forcePlay)
            return;
        if (_clips[index] == null)
            return;

        // Variant group (ours): the state keeps whichever member of its group already plays.
        AnimationClipPlayable current = currentPlayable;
        bool currentValid = current.IsValid();
        AnimationClip playingClip = currentValid ? current.GetAnimationClip() : null;
        if (Pc_InGroup(index, playingClip))
        {
            if (!_graph.IsPlaying())
                _graph.Play();
            return;
        }

        int slot = Pc_Pick(index);
        if (slot != index && PcLogSwitches)
        {
            AnimationClip asked = _clips[index];
            AnimationClip chosen = _clips[slot];
            Debug.Log("[AnimationPlayer] state " + index + " (" + (asked != null ? asked.name : global::PcPlatform.PcGameText.Lit(5973)) + ") plays variant slot "
                      + slot + " (" + (chosen != null ? chosen.name : global::PcPlatform.PcGameText.Lit(5973)) + ")");
        }

        AnimationClip chosenClip = _clips[slot];

        // Already playing the chosen clip.
        if (currentValid && current.GetAnimationClip() == chosenClip)
        {
            if (!_graph.IsPlaying())
                _graph.Play();
            return;
        }

        // Start the chosen slot.
        if (!_graph.IsPlaying())
            _graph.Play();
        currentIndex = index;
        _pcPlaying = slot;
        global::PcPlatform.PcFurniture.Clip(_animator, chosenClip);

        if (duration == 0f)
        {
            // Cut.
            _mixer.DisconnectInput(0);
            _mixer.DisconnectInput(1);
            _playables[slot].SetTime(startTime);
            _mixer.ConnectInput(_activePort, _playables[slot], 0, 1f);
            int otherPort = _activePort == 0 ? 1 : 0;
            _mixer.SetInputWeight(otherPort, 0f);
            _mixer.SetInputWeight(_activePort, 1f);
            _increase = 0f;
            return;
        }

        // Cross-fade.
        int previousPort = _activePort;
        _activePort = _activePort == 0 ? 1 : 0;

        Playable onPort = _mixer.GetInput(_activePort);
        if (onPort.IsValid())
        {
            float portWeight = _mixer.GetInputWeight(_activePort);
            if (portWeight <= 0.95f)
            {
                AnimationClipPlayable onPortClip = (AnimationClipPlayable)onPort;
                if (onPortClip.IsValid() && onPortClip.GetAnimationClip() == chosenClip)
                {
                    // Reverse the running fade.
                    _increase = 1f / duration;
                    _weight = 1f - portWeight;
                    return;
                }
            }
            _mixer.DisconnectInput(_activePort);
        }

        _playables[slot].SetTime(startTime);
        _mixer.ConnectInput(_activePort, _playables[slot], 0, 0f);
        _mixer.SetInputWeight(previousPort, 1f);
        _increase = 1f / duration;
        _weight = 0f;
    }

    // Batch 2: specs/AnimationPlayer.RePlay.spec.md
    // Round 2: the frame rate is that of the clip the slot's playable holds (not the clip-list entry).
    public void RePlay(float startFrame = 0f)
    {
        if (!_graph.IsPlaying())
            return;

        // Ours: the slot actually playing when it is a valid playable index, else the state asked for.
        int slot = (_playables != null && _pcPlaying >= 0 && _pcPlaying < _playables.Length) ? _pcPlaying : currentIndex;
        AnimationClipPlayable playable = _playables[slot];
        playable.SetTime(startFrame / playable.GetAnimationClip().frameRate);
    }
}
