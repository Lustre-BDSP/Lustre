// MANUAL (edit layer, ours - uDPRE 0.5.15 species limit): MainModule.setupCommon_ClientPublicInformation - an egg is published as
// MonsLimit.TamagoNo instead of the game's egg number (494, which is a real species once the National Dex is on, so the value
// alone cannot tell an egg). A wrap of the loop's one PublishPokemon call, with the caller's self and parameters: it asks the
// same party member again whether it is an egg (getters without side effects). Without the species limit TamagoNo is 494 and the
// call is the original's.
namespace Dpr.Battle.Logic {
internal static class patch_MainModule_m146
{
	public static void Publish__m146(global::Dpr.Battle.Logic.ClientPublicInformation info, byte memberIndex, byte battlePokeId,
		global::Pml.MonsNo monsno, ushort formno, global::Pml.Sex sex, byte level, bool haveItem,
		global::Dpr.Battle.Logic.MainModule self, global::Dpr.Battle.Logic.ClientPublicInformation publicInfo, byte clientId,
		in global::Dpr.Battle.Logic.MiseaiData miseaiData)
	{
		var pp = miseaiData.iPtrPartyFullMember.GetMemberPointerConst(memberIndex);
		if (pp.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG)) monsno = global::Pml.MonsLimit.TamagoNo;
		info.PublishPokemon(memberIndex, battlePokeId, monsno, formno, sex, level, haveItem);
	}
}
}
