// MANUAL (edit layer, OURS - National Dex): a service that would change a Pokemon the installed import lacks (NatDex.Missing) says why it does
// not, and ends as if the player had chosen nothing: no item and no fee are taken. The move reminder, the move deleter and the tutors open
// their page in one method, Hyper Training in another. (Poffins: cleanroom UIPofinCase; the Bag: m126.)
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m261
{
	// (called every frame until it answers true, as the page is)
	public static bool Moves__m261(global::Dpr.EvScript.EvDataManager self, global::Dpr.UI.UIWazaManage.BootType bootType, global::Pml.PokePara.PokemonParam pokemonParam,
		global::System.Action<global::Pml.WazaNo, global::Pml.WazaNo> resultCallback, global::Pml.WazaNo oshieWazaNo, out bool __result)
	{
		__result = false;
		if (!global::NatDex.Missing.Keeps(pokemonParam)) return false;
		if (self._pokelistSequence == 0)
		{
			self._pokelistSequence++;
			global::NatDex.Missing.RefusesService(pokemonParam, () =>
			{
				resultCallback(global::Pml.WazaNo.NULL, global::Pml.WazaNo.NULL);
				self._pokelistSequence = -1;
			});
		}
		__result = self._pokelistSequence < 0;
		return true;
	}
	public static bool Training__m261(global::Dpr.EvScript.EvDataManager self, out bool __result)
	{
		__result = true;
		var pokemon = self.GetPokemonParam(self.GetArgInt(self._evArg[2]), self.GetArgInt(self._evArg[1]));
		if (!global::NatDex.Missing.RefusesService(pokemon, () => self._isOpenTraining = false)) return false;
		self._isTraining = false;
		self._isOpenTraining = true;
		return true;
	}
}
}
