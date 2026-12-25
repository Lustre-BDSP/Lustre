// Clean-room implementation (pilot 2, batch 3). Written from specs/Dpr.GMS.GMSResourceContainer.Initialize.spec.md and
// interface/Dpr.GMS.GMSResourceContainer.interface.md only.
namespace Dpr.GMS
{
    public partial class GMSResourceContainer
    {
        public void Initialize()
        {
            uiManagerPtr = global::Dpr.UI.UIManager.Instance;
            sexSprArray = new UnityEngine.Sprite[2];

            // Ours: one entry per species in use (the game: 493).
            monsIconDataArray = new MonsIconData[global::Pml.MonsLimit.End];
            for (int i = 0; i < monsIconDataArray.Length; i++)
            {
                MonsIconData iconData = new MonsIconData();
                iconData.Initialize();
                monsIconDataArray[i] = iconData;
            }
        }
    }
}
