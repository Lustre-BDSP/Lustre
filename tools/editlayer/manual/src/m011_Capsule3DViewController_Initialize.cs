// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 b3a06df2474bf4466db1494dcd13cd2ee2e204eb1b3a83f14c9ea27eb7c98304
// MANUAL (edit layer, OURS PcRenderScale): Dpr.UI.Capsule3DViewController::Initialize(RawImage) - the capsule
// view's render texture at screen pixel density: the raw image's size in UI units x PcRenderScale.Factor (the Switch size at 720p),
// and the background camera's canvases scaled by the same factor, so the seal cursor's raycasts (screen-space cursor ->
// modelCamera.ScreenPointToRay) and GetScreenPosition keep the shipped texture-pixel = screen-pixel relation. The hook takes the place
// of the RenderTexture constructor (depth and format as the generated call passes them).
using UnityEngine;
namespace Dpr.UI {
internal partial class patch_Capsule3DViewController : global::Dpr.UI.Capsule3DViewController
{
	public static RenderTexture Initialize__m011(int __a0, int __a1, int __a2, RenderTextureFormat __a3, global::Dpr.UI.Capsule3DViewController self, global::UnityEngine.UI.RawImage rawImage)
	{
		var uiSize = rawImage.rectTransform.rect.size;      // the image in UI units
		float k = global::PcPlatform.PcRenderScale.Factor;
		var texture = new RenderTexture(global::PcPlatform.PcRenderScale.Px(uiSize.x, k), global::PcPlatform.PcRenderScale.Px(uiSize.y, k), __a2, __a3);
		global::PcPlatform.PcRenderScale.ScaleCanvases(self.bgCamera, k);
		// both cameras draw into this texture, the model camera last and without a clear (the capsule over the background). URP clears
		// for every base camera - the background went with it: the model camera becomes an overlay camera on the background camera's
		// stack, as in the Pokemon model view (UIModelViewController.SetupModelViewCamerasUrp)
		if (global::PcPlatform.PcUrpCameras.Active)
			global::PcPlatform.PcUrpCameras.Stack(self.bgCamera, self.modelCamera);
		return texture;
	}
}
}
