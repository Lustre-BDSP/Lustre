using System;
using UnityEngine.Events;

public partial class FieldManager
{
    public void RidBicycle(Action onfinish)
    {
        if (!PlayerWork.IsFormBicycle())
        {
            StopSwayGrass_NextArea();
            EntityManager.activeFieldPlayer.SetRideBicycle(onfinish);
            global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_FI009, (UnityAction<global::Audio.AudioInstance>)null);

            string bikeMusic = global::PcPlatform.PcGameOptions.Get("bikemusic");
            if (bikeMusic != "0")
            {
                global::Audio.AudioManager.Instance.PostEvent(global::AK.EVENTS.FADEIN_ON);
                SetBgmEvent(global::AK.EVENTS.BICYCLE);
            }
        }
        else
        {
            EntityManager.activeFieldPlayer.SetNormalForm(onfinish);
            global::Audio.AudioManager.Instance.PostEvent(global::AK.EVENTS.FADEIN_OFF);
            SetBgmEvent(GetMapBgmState());
        }

        CallEffect(EffectFieldID.EF_F_CYCLE_RIDE, EntityManager.activeFieldPlayer.transform,
            (Action<global::Effect.EffectInstance>)null, (UnityAction<global::Effect.EffectInstance>)null);
    }
}
