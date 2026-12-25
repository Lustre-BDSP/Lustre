// MANUAL (edit layer, ours - the randomizer's "static encounters" option (off: Static gives the species back)):
// EvDataManager.EvCmdWildBattleSet - the scripted wild battle meets the randomized species. The EventWildBattle call is wrapped
// (the species is its first argument).
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m094
{
	public static void WildBattleSet__m094(global::FieldManager __recv, global::Pml.MonsNo monsNo, int level, bool a2, bool a3, bool a4, byte a5, bool a6, int a7, bool a8)
	{
		monsNo = (global::Pml.MonsNo)global::PcRandomizer.Static((int)monsNo, (int)global::PlayerWork.zoneID);
		__recv.EventWildBattle(monsNo, level, a2, a3, a4, a5, a6, a7, a8);
	}
}
}
