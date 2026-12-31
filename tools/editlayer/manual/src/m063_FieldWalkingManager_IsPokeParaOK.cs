// LUSTRE RESTATED (no line of uDPR's source verbatim; same behaviour) - of the harness file sha256 fe61649535113a6081881c26d64c2ac00f4f85a00a08d796041d418361299d85
// MANUAL (edit layer, ours - uDPRE 0.5.15 species limit: MonsLimit.End is MonsNo.END unless the National Dex mod raises it):
// FieldWalkingManager.IsPokeParaOK - the walking partner's species bound is MonsLimit.End instead of the game's fixed one. Exit
// hook: an egg stays refused; otherwise the answer is worked out again with the new bound.
namespace Dpr.Field.Walking {
internal static class patch_FieldWalkingManager_m063
{
	public static bool IsPokeParaOK__m063(global::Dpr.Field.Walking.FieldWalkingManager self, global::Pml.PokePara.PokemonParam pokepara, bool value)
	{
		if (pokepara.IsEgg(global::Pml.PokePara.EggCheckType.BOTH_EGG) || global::NatDex.Missing.Keeps(pokepara)) return false;
		global::Pml.MonsNo species = pokepara.GetMonsNo();
		return species > global::Pml.MonsNo.NULL && (int)species <= global::Pml.MonsLimit.End;
	}
}
}
