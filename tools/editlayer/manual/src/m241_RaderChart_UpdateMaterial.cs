// MANUAL (edit layer): RaderChart.UpdateMaterial - the generated code hands the renderer a colour it never filled in (all zero:
// the chart is invisible). The renderer gets the chart's own colour.
namespace Dpr.UI {
internal static class patch_RaderChart_m241
{
	public static void Tint__m241(global::UnityEngine.CanvasRenderer renderer, global::UnityEngine.Color empty, global::Dpr.UI.RaderChart self)
	{
		renderer.SetColor(self.color);
	}
}
}
