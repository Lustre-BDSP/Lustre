// MANUAL (edit layer, uDPR - render scale (PcRenderScale.Factor: 1 at the shipped 720p render size)):
// ZukanDescriptionPanel.SetModelView - its local coroutine OnUpdate gives the model view's RawImage its native size from a render
// texture made at the render scale; ours divides the size back to UI units right after SetNativeSize. That call, on the local
// function's state machine, is wrapped.
// CARRIES: Dpr.UI.ZukanDescriptionPanel::SetModelView(PokemonParam,Boolean)
namespace Dpr.UI {
internal static class patch_ZukanDescriptionPanel_m078
{
	public static void SetModelView__m078(global::UnityEngine.UI.RawImage __recv)
	{
		__recv.SetNativeSize();
		__recv.rectTransform.sizeDelta /= PcPlatform.PcRenderScale.Factor;
	}
}
}
