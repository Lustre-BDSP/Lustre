// MANUAL (edit layer, ours): EvDataManager.EvCmdHoneyTreeBattleSet
// - uDPRE Luminescent pack, option LumiMode: the level by zone (Lumi.Encounters.HoneyWork_GetLevel) instead of the random one
//   between the same bounds: the Range call is wrapped;
// - the wild randomizer (off: no change): the species, its level, then the fully evolved form for that level. The EventWildBattle
//   call is wrapped (species and level are its arguments and are not used after it).
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m097
{
	public static int HoneyTree__m097_level(int min, int max)
	{
		return global::Lumi.LumiMode.On ? global::Lumi.Encounters.HoneyWork_GetLevel(min, max) : global::UnityEngine.Random.Range(min, max);
	}
	public static void HoneyTree__m097_battle(global::FieldManager __recv, global::Pml.MonsNo monsNo, int level, bool a2, bool a3, bool a4, byte a5, bool a6, int a7, bool a8)
	{
		monsNo = (global::Pml.MonsNo)global::PcRandomizer.Wild((int)monsNo, (int)global::PlayerWork.zoneID);
		level = global::PcRandomizer.WildLevel(level);
		monsNo = (global::Pml.MonsNo)global::PcRandomizer.FullyEvolved((int)monsNo, level);
		__recv.EventWildBattle(monsNo, level, a2, a3, a4, a5, a6, a7, a8);
	}
}
}
