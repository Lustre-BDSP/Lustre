// MANUAL (edit layer, ours - uDPRE features, both off by default): FieldEncount.FieldEncount_Check.
// 1. Luminescent pack: with LumiMode on, Lumi.Encounters.FieldEncount_Check_EncounterSlots answers instead (an entry skip).
// 2. settings.ini roaming=2 (uDPRE 0.5.15): wild Pokemon are visible in the field, so there are no random encounters. The hook
//    returns "no encounter" after the game's check for a roaming Pokemon and right before its test for the Safari flag, the
//    method's only GetSytemFlag call. Swaying grass (Poke Radar) reaches that place too and must stay. Its result is a local
//    passed by ref, which a hook cannot get, so a wrap of the one SwayGrass_CheckSpEncount call records whether it found an
//    encounter, and the before_call_skip at the Safari test returns only when it did not. The statement skipped with it only
//    fills a local. Main thread only (field update); the recorded value is always written before it is read within one call.
namespace Dpr.Field {
internal static class patch_FieldEncount_m120
{
	static bool swayEnc;

	public static bool Lumi__m120(global::FieldObjectEntity entity, bool inGridmove, out global::Dpr.Field.EncountResult __result)
	{
		if (!global::Lumi.LumiMode.On) { __result = null; return false; }
		__result = global::Lumi.Encounters.FieldEncount_Check_EncounterSlots(entity, inGridmove);
		return true;
	}
	public static bool Sway__m120(ref global::Dpr.Field.FieldEncount.SWAY_ENC_INFO info, ref global::UnityEngine.Vector3 pos, float size)
	{
		bool hit = global::Dpr.Field.SwayGrass.SwayGrass_CheckSpEncount(ref info, ref pos, size);
		swayEnc = hit || info.Enc;
		return hit;
	}
	public static bool Roaming__m120(global::FieldObjectEntity entity, bool inGridmove, out global::Dpr.Field.EncountResult __result)
	{
		__result = null;
		return global::PcPlatform.PcRoaming.NoRandomEncounters && !swayEnc;
	}
}
}
