// MANUAL (edit layer, ours - wide screens: the Underground mini map's frame / light-stone gauge stay in their screen corner
// (PcCorner with the anchors our added PcPlace members recorded; at 16:9 the same positions)): UgMiniMapComponent.ToSmaller - the
// DOAnchorPos targets of the frame (Waku) and the gauge go through PcCorner. The second and third of the body's three DOAnchorPos
// calls along the flow are wrapped; the target point arrives as their argument.
internal partial class patch_UgMiniMapComponent : global::UgMiniMapComponent
{
	public static global::DG.Tweening.Core.TweenerCore<global::UnityEngine.Vector2, global::UnityEngine.Vector2, global::DG.Tweening.Plugins.Options.VectorOptions> ToSmaller__m091_waku(global::UnityEngine.RectTransform target, global::UnityEngine.Vector2 endValue, float duration, bool snapping)
	{
		return global::DG.Tweening.DOTweenModuleUI.DOAnchorPos(target, PcCorner(pcWakuAnchor, endValue), duration, snapping);
	}
	public static global::DG.Tweening.Core.TweenerCore<global::UnityEngine.Vector2, global::UnityEngine.Vector2, global::DG.Tweening.Plugins.Options.VectorOptions> ToSmaller__m091_gauge(global::UnityEngine.RectTransform target, global::UnityEngine.Vector2 endValue, float duration, bool snapping)
	{
		return global::DG.Tweening.DOTweenModuleUI.DOAnchorPos(target, PcCorner(pcGaugeAnchor, endValue), duration, snapping);
	}
}
