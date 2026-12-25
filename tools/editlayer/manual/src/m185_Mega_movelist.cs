// MANUAL (edit layer, ours - the Mega Evolution toggle in the battle move list, Luminescent mode; the logic is Mega.MegaUi; with
// the option off it shows nothing and writes the game's own value, without the Mega request):
// - BattleViewSystem.CMD_UI_SelectWaza_Start (entry): which battle the list belongs to.
// - BUIWazaList.Initialize (exit): offer the toggle when the Pokémon can Mega Evolve now.
// - BUIWazaList.OnUpdate (entry): R or a click arms / disarms it.
// - BattleViewSystem.CMD_UI_SelectWaza_Wait (exit, virtual): when the list is done, the request bit of the chosen move, before
//   BTL_CLIENT copies the action. (Not BUIWazaList.OnSubmitWazaButton: a hook there never ran in Luminescent mode.)
// - BUIWazaList.OnHide (exit): the toggle goes with the list.
namespace Dpr.Battle.View.UI {
internal static class patch_BUIWazaList_m185
{
	public static void SelectWazaStart__m185(global::Dpr.Battle.View.Systems.BattleViewSystem self, global::Dpr.Battle.Logic.BTL_POKEPARAM bpp, byte pokeIndex, global::Dpr.Battle.Logic.BTL_ACTION_PARAM_OBJ dest)
	{
		global::Mega.MegaUi.OnSelectStart(self.m_pMainModule);
	}
	public static void Initialize__m185(global::Dpr.Battle.View.UI.BUIWazaList self, global::Dpr.Battle.Logic.BTL_POKEPARAM bpp, byte pokeIndex, global::Dpr.Battle.Logic.BTL_ACTION_PARAM_OBJ dest)
	{
		global::Mega.MegaUi.OnInitialize(self, bpp, pokeIndex);
	}
	public static void OnUpdate__m185(global::Dpr.Battle.View.UI.BUIWazaList self, float deltaTime)
	{
		global::Mega.MegaUi.OnUpdate(self);
	}
	public static bool SelectWazaWait__m185(global::Dpr.Battle.View.Systems.BattleViewSystem self, bool value)
	{
		if (value)
			global::Mega.MegaUi.OnListDone();
		return value;
	}
	public static void OnHide__m185(global::Dpr.Battle.View.UI.BUIWazaList self)
	{
		global::Mega.MegaUi.OnHide(self);
	}
}
}
