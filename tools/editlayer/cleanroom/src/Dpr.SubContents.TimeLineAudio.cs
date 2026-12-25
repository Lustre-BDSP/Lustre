// Clean-room implementation (pilot 2). Written from specs/Dpr.SubContents.TimeLineAudio.OnEnable.spec.md and
// interface/Dpr.SubContents.TimeLineAudio.interface.md only.
using Pml;

namespace Dpr.SubContents
{
    public partial class TimeLineAudio
    {
        private void OnEnable()
        {
            // Stop a sound still held from before (the reference is cleared by its own finish callback).
            if (audioInstance != null)
                audioInstance.Stop();

            if (SoundID != 0)
            {
                if (soundType == BindModelSound.SoundType.BGM)
                    global::Audio.AudioManager.Instance.SetBgmEvent(SoundID, false);
                else
                    global::Audio.AudioManager.Instance.PlaySe(SoundID, null);
                return;
            }

            // Ours: egg numbers follow the loaded species count.
            if (monsNo == global::Pml.MonsLimit.TamagoNo || monsNo == global::Pml.MonsLimit.DameTamagoNo || monsNo == MonsNo.NULL)
                return;

            if (OnStopTimeLine != null)
                OnStopTimeLine.Invoke();

            audioInstance = Utils.PlayVoice(monsNo, formNo, voiceNo, finished =>
            {
                if (audioInstance == finished)
                    audioInstance = null;
                if (OnResumeTimeLine != null)
                    OnResumeTimeLine.Invoke();
            });
        }
    }
}
