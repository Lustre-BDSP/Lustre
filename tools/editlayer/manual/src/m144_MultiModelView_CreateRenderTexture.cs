// MANUAL (edit layer, ours - PcRenderScale + uDPRE 0.5.0's camera-scale fix): MultiModelView.CreateRenderTexture (the multi-model
// UI view, e.g. Union Room receptionist).
// 1. The render texture gets the size at screen pixel density (PcRenderScale.Px): a wrap of its constructor, the method's only
//    one. rtSize stays the 1280x720 UI size the uvRects are computed from.
// 2. PcUiCameraScale.Follow gets the camera right before the texture is assigned to it: a before_call on that setter.
namespace Dpr.UI {
internal static class patch_MultiModelView_m144
{
	public static global::UnityEngine.RenderTexture Texture__m144(int width, int height, int depth, global::UnityEngine.RenderTextureFormat format)
	{
		float k = global::PcPlatform.PcRenderScale.Factor;
		return new global::UnityEngine.RenderTexture(global::PcPlatform.PcRenderScale.Px(width, k), global::PcPlatform.PcRenderScale.Px(height, k), depth, format);
	}
	public static void Follow__m144(global::Dpr.UI.MultiModelView self)
	{
		global::PcPlatform.PcUiCameraScale.Follow(self.rtCamera);
	}
}
}
