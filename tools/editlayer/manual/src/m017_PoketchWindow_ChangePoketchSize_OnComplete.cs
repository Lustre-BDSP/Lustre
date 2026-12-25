// MANUAL (edit layer, ours): Dpr.UI.PoketchWindow.ChangePoketchSize - when the size change is complete, a lambda sets the
// cursor's clamp box around the app background from half the app's size. AppWidth / AppHeight are UI units and the box is in
// world pixels: above 720p a UI unit is PcUnit world pixels, so the Switch body clamps the Poketch cursor to a box that is too
// small. Ours: each of the four bounds, stored once, takes the half size x PcUnit (the same at 720p).
namespace Dpr.UI {
internal partial class patch_PoketchWindow : global::Dpr.UI.PoketchWindow
{
	static float HalfW__m017(global::Dpr.UI.PoketchWindow w) { return w.AppWidth / 2 * w.PcUnit; }
	static float HalfH__m017(global::Dpr.UI.PoketchWindow w) { return w.AppHeight / 2 * w.PcUnit; }
	public static float ChangePoketchSize__m017_MinX(global::Dpr.UI.PoketchWindow self, float __value)
	{
		return self._appBG.transform.position.x - HalfW__m017(self);
	}
	public static float ChangePoketchSize__m017_MaxX(global::Dpr.UI.PoketchWindow self, float __value)
	{
		return self._appBG.transform.position.x + HalfW__m017(self);
	}
	public static float ChangePoketchSize__m017_MinY(global::Dpr.UI.PoketchWindow self, float __value)
	{
		return self._appBG.transform.position.y + HalfH__m017(self);
	}
	public static float ChangePoketchSize__m017_MaxY(global::Dpr.UI.PoketchWindow self, float __value)
	{
		return self._appBG.transform.position.y - HalfH__m017(self);
	}
}
}
