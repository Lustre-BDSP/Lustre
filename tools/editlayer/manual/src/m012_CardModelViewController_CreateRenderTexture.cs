// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 5f0da90830ced179a177fa25057fb60cb25f01ef10c38f76cda75876dec898ef
// MANUAL (edit layer, OURS PcRenderScale): Dpr.UI.CardModelViewController::CreateRenderTexture(RawImage) - the
// trainer card (bgCamera's Constant Pixel Size canvas + the player model) at screen pixel density: texture size = the raw image's size
// in UI units x PcRenderScale.Factor, the background camera's canvases scaled to match (as m011). Wraps the RenderTexture constructor.
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_CardModelViewController : global::Dpr.UI.CardModelViewController
{
	public static RenderTexture CreateRenderTexture__m012(int __a0, int __a1, int __a2, RenderTextureFormat __a3, global::Dpr.UI.CardModelViewController self, global::UnityEngine.UI.RawImage rawImage)
	{
		var uiSize = rawImage.rectTransform.rect.size;      // the image in UI units
		float k = global::PcPlatform.PcRenderScale.Factor;
		var texture = new RenderTexture(global::PcPlatform.PcRenderScale.Px(uiSize.x, k), global::PcPlatform.PcRenderScale.Px(uiSize.y, k), __a2, __a3);
		global::PcPlatform.PcRenderScale.ScaleCanvases(self.bgCamera, k);
		// both cameras draw into this texture, the model camera last and without a clear (the badge case and the player over the background). URP clears
		// for every base camera - the background went with it: the model camera becomes an overlay camera on the background camera's
		// stack, as in the Pokemon model view (UIModelViewController.SetupModelViewCamerasUrp)
		if (global::PcPlatform.PcUrpCameras.Active)
			global::PcPlatform.PcUrpCameras.Stack(self.bgCamera, self.modelCamera);
		return texture;
	}
}
}
