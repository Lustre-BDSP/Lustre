// MANUAL (edit layer, uDPR - wide screens): UIModelViewController.SetupModelViewCamera - the camera's aspect follows the whole
// width of the view, past the 16:9 band as well (PcViewWidth). On a 16:9 screen both widths are the same.
namespace Dpr.UI {
internal static class patch_UIModelViewController_m240
{
	public static void Aspect__m240(global::UnityEngine.Camera camera, float narrow, global::Dpr.UI.UIModelViewController self)
	{
		camera.aspect = self.PcViewWidth / self._modelViewSize.y;
	}
}
}
