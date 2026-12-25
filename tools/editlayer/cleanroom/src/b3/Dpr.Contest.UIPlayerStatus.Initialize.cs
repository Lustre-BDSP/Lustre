// Clean-room implementation of Dpr.Contest.UIPlayerStatus.Initialize(float), written only from
// the clean-room batch 3 spec and its interface.

namespace Dpr.Contest
{
    public partial class UIPlayerStatus
    {
        /// <summary>Sets up the contest player-status UI.</summary>
        public void Initialize(float waitWazaStartTime)
        {
            waitWazaStartFx = new UnityEngine.WaitForSeconds(waitWazaStartTime);
            skillBgFxArray = new global::Effect.EffectInstance[4];

            // Length read once, before the loop.
            int count = statusIconObjArray.Length;
            statusIconArray = new global::Dpr.Contest.PlayerStatusIcon[count];
            for (int i = 0; i < count; i++)
            {
                global::Dpr.Contest.PlayerStatusIcon icon = statusIconObjArray[i].GetComponent<global::Dpr.Contest.PlayerStatusIcon>();
                statusIconArray[i] = icon;

                // A missing component throws here, as shipped.
                icon.Initialize(i);
            }

            SetTentionSprTable();
        }
    }
}
