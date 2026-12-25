// MANUAL (edit layer, ours - Luminescent mode): FieldEncount.WildEncSingle writes the area's Poke Radar species over four of the
// encounter slots when the shaking patch uses table 1. Lumi.Encounters has already put its own species there, so with the mode on
// the method runs with table 0 instead (the table number is used for nothing else).
namespace Dpr.Field {
internal static class patch_FieldEncount_m237
{
	public static bool LumiSlots__m237(global::Pml.PokePara.PokemonParam poke_param, ref global::Dpr.Field.EncountResult param,
		global::XLSXContent.FieldEncountTable.Sheettable data, global::MonsLv[] enc_data, global::Dpr.Field.FieldEncount.ENC_FLD_SPA inFldSpa,
		global::Dpr.Field.FieldEncount.SWAY_ENC_INFO inSwayEncInfo, ref bool result)
	{
		if (inSwayEncInfo.Table != 1 || !global::Lumi.LumiMode.On) return false;
		inSwayEncInfo.Table = 0;
		result = global::Dpr.Field.FieldEncount.WildEncSingle(poke_param, ref param, data, enc_data, inFldSpa, inSwayEncInfo);
		return true;
	}
}
}
