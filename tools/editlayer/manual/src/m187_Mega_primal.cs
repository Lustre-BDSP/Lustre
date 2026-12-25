// MANUAL (edit layer, OURS - Primal Reversion in Luminescent mode; the logic is Mega.MegaBattle, these hooks only hand
// it the game's values):
// - Item.handler_Aiironotama_Shinka / handler_Beniironotama_Shinka (exit): the Blue / Red Orb's MEMBER_IN_EVO handlers, which do
//   nothing in the game, revert Kyogre / Groudon after the MEMBER_IN pass, as Ultra Sun does (MegaBattle.OnOrbSwitchIn).
// - Tokusei.handler_Amefurasi / handler_Hideri (entry_skip): Drizzle / Drought start no weather for a form-0 Kyogre / Groudon
//   holding its orb, as in Ultra Sun (MegaBattle.SkipOrbWeather). Nothing changes with the option off.
// - BattleWeatherSystem.Request(BtlWeather, onChanged) (entry_skip): heavy rain / extreme sun / strong winds have no view weather
//   of their own (the game casts the battle's weather to the view's six: extreme sun and strong winds ran past its table); the
//   local weather layer handles all three after clearing the normal field effect (MegaBattle.WeatherRequest).
//   (Not on BtlWeatherToBtlvWeather or Extensions.GetWheatherEffect: those are inlined into their callers, and hooking an
//   inlined method changes the generated code the generator profiles' hashes check.)
namespace Dpr.Battle.Logic.Handler {
internal static class patch_Item_m187
{
	public static void BlueOrb__m187(ref global::Dpr.Battle.Logic.EventFactor.EventHandlerArgs args, byte pokeID)
	{
		global::Mega.MegaBattle.OnOrbSwitchIn(args, pokeID);
	}
	public static void RedOrb__m187(ref global::Dpr.Battle.Logic.EventFactor.EventHandlerArgs args, byte pokeID)
	{
		global::Mega.MegaBattle.OnOrbSwitchIn(args, pokeID);
	}
}
internal static class patch_Tokusei_m187
{
	public static bool Drizzle__m187(ref global::Dpr.Battle.Logic.EventFactor.EventHandlerArgs args, byte pokeID)
	{
		return global::Mega.MegaBattle.SkipOrbWeather(args, pokeID);
	}
	public static bool Drought__m187(ref global::Dpr.Battle.Logic.EventFactor.EventHandlerArgs args, byte pokeID)
	{
		return global::Mega.MegaBattle.SkipOrbWeather(args, pokeID);
	}
}
}
namespace Dpr.Battle.View.Systems {
internal static class patch_BattleWeatherSystem_m187
{
	public static bool Request__m187(global::Dpr.Battle.View.Systems.BattleWeatherSystem self, global::Dpr.Battle.Logic.BtlWeather weather, global::System.Action<global::Dpr.Battle.View.Systems.BtlvWeather, global::Dpr.Battle.View.Systems.BtlvWeather> onChanged)
	{
		return global::Mega.MegaBattle.WeatherRequest(self, weather, onChanged);
	}
}
}
