// MANUAL (edit layer, ours - screens wider than 16:9): the Trainer Card leaves the screen when the Badge Case opens (PcPlatform.PcWideCard).
using UnityEngine;
namespace Dpr.UI {
internal static class patch_UICard_m272
{
	public static void OnCreate__m272(global::Dpr.UI.UICard self)
	{
		if (self.cardWindowObject != null && self.badgeCaseIconObject != null)
			global::PcPlatform.PcWideCard.On(self, self.cardWindowObject.transform as RectTransform, self.badgeCaseIconObject.transform as RectTransform);
	}
}
}
