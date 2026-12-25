// Clean-room implementation (pilot 2, batch 3). Written from specs/Dpr.UI.WazaManageSubWazaPanel.Setup.spec.md and
// interface/Dpr.UI.WazaManageSubWazaPanel.interface.md only.
using Dpr.Message;
using Pml;

namespace Dpr.UI
{
    public partial class WazaManageSubWazaPanel
    {
        public void Setup(WazaNo wazaNo)
        {
            if (wazaNo == WazaNo.NULL)
            {
                gameObject.SetActive(false);
                return;
            }

            nameText.SetFormattedText(() => MessageWordSetHelper.SetWazaNameWord(0, wazaNo), null, null);

            // Ours: Luminescent's type rule in Luminescent mode.
            int typeNo;
            if (global::Lumi.LumiMode.On)
                typeNo = global::Lumi.Moves.WazaManageSubWazaPanel_GetType((int)wazaNo);
            else
                typeNo = global::Pml.WazaData.WazaDataSystem.GetType(wazaNo);

            // Ours: the sprite comes through our atlas helper (the game asked the atlas directly).
            conditionImage.sprite = global::PcPlatform.PcAtlas.GetSprite(spriteAtlas, string.Format(TypeSpriteNameFormat, typeNo));

            gameObject.SetActive(true);
        }
    }
}
