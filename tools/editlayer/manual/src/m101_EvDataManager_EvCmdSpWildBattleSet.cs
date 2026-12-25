// MANUAL (edit layer, ours - the randomizer's "static encounters" option (off: Static gives the species back)):
// EvDataManager.EvCmdSpWildBattleSet - the special wild battle (legendaries) meets the randomized species, with form 0 when the
// species changed. Species and form are the EventWildBattle call's own arguments: the call is wrapped.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m101
{
	public static void SpWildBattleSet__m101(global::FieldManager __recv, global::Pml.MonsNo monsNo, int level, bool a2, bool a3, bool a4, byte a5, bool isCantUseBall, int formNo, bool tokusei3rd)
	{
		int battleMons = global::PcRandomizer.Static((int)monsNo, (int)global::PlayerWork.zoneID);
		__recv.EventWildBattle((global::Pml.MonsNo)battleMons, level, a2, a3, a4, a5, isCantUseBall, battleMons != (int)monsNo ? 0 : formNo, tokusei3rd);
	}
}
}
