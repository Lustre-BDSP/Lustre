// MANUAL (edit layer, ours - the EV / IV option "eviv", every game (off: the judge texts as shipped, in Luminescent its IV numbers)):
// BoxStatusPanel.SetUp, judge mode - after the game sets a judge row's text the row shows "IV / EV" ("HT / EV" once hyper
// trained) instead. IL2CPP unrolled the loop over the six rows: SetupMessage #2 to #7 of the body's 8 along the flow are the rows
// in order. One after_call hook per copy.
namespace Dpr.UI {
internal static class patch_BoxStatusPanel_m109
{
	static void Row(global::Dpr.UI.BoxStatusPanel self, global::Pml.PokePara.PokemonParam pokemonParam, int i)
	{
		if (!global::PcPlatform.PcGameOptions.On("eviv")) return;
		var t = self._statusValues[(int)global::Dpr.UI.BoxStatusPanel.StatusType.JudgeHP + i];
		var power = (global::Pml.PokePara.PowerID)i;
		t.useMessage = false;
		t.text = (pokemonParam.IsTrainingDone(power) ? "HT" : pokemonParam.GetTalentPower(power).ToString()) + " / " + pokemonParam.GetEffortPower(power);
	}
	public static void Row0__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 0); }
	public static void Row1__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 1); }
	public static void Row2__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 2); }
	public static void Row3__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 3); }
	public static void Row4__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 4); }
	public static void Row5__m109(global::Dpr.UI.BoxStatusPanel self, global::Dpr.UI.BoxWindow.StatusType mode, global::Pml.PokePara.PokemonParam pokemonParam) { Row(self, pokemonParam, 5); }
}
}
