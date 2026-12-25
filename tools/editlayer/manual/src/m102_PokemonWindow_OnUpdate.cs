// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode or the vanilla "partymenu" toggle): PokemonWindow.OnUpdate -
// the B test goes through Lumi.PartyUI.IsPushButton_Patch (a name rater rename acts as B) with the toggle on. The B read, the
// second of the body's four IsPushButton calls along the flow (R, B, X, Y), is wrapped; the game's conditions before it stay.
namespace Dpr.UI {
internal static class patch_PokemonWindow_m102
{
	public static bool OnUpdate__m102(global::Dpr.UI.UIWindow __recv, int button, bool isForce)
	{
		return global::Lumi.Toggles.Hook("partymenu") ? global::Lumi.PartyUI.IsPushButton_Patch(__recv, button, isForce) : __recv.IsPushButton(button, isForce);
	}
}
}
