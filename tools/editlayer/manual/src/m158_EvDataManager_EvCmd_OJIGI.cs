// CARRIES: Dpr.EvScript.EvDataManager::EvCmd_OJIGI()
// MANUAL (edit layer, ours - multiplayer (MpHeal: nothing without a session)): EvDataManager.EvCmd_OJIGI - after the bow
// animation's end callback is set, a Pokemon Center nurse's bow (an entity whose GameObject name ends in PCWOMAN1, with a Pokemon
// Center loaded) is told to the others in the center (MpHeal.Tell). The SetAnimeEndCallBack call is wrapped: the original call
// first, then ours.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m158
{
	public static void OjigiBow__m158(global::FieldCharacterEntity __recv, global::System.Func<global::AnimationPlayer, bool> callback)
	{
		__recv.SetAnimeEndCallBack(callback);
		if (global::EntityManager.fieldPokemonCenter.Length != 0
			&& __recv.gameObject.name.EndsWith("PCWOMAN1", global::System.StringComparison.OrdinalIgnoreCase))
			global::Udpr.Multiplayer.MpHeal.Tell(global::Udpr.Multiplayer.MpHeal.What.Bow);
	}
}
}
