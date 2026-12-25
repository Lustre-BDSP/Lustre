// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): FieldPoketch's static constructor - with Luminescent mode
// on, Cut (Kiribarai) needs the 5th badge and Surf (Naminori) the 6th, because Luminescent swaps the two gyms' order. An exit
// hook changes the two entries after the table is built.
internal static class patch_FieldPoketch_m047
{
	public static void Cctor__m047()
	{
		if (global::Lumi.LumiMode.On)
		{
			global::FieldPoketch.HidenWazaParams[global::FieldPoketch.HidenWazaType.Kiribarai] = (global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.BADGE_ID_C05, global::Pml.ItemNo.HIDENMASIN05);
			global::FieldPoketch.HidenWazaParams[global::FieldPoketch.HidenWazaType.Naminori] = (global::Dpr.EvScript.EvWork.SYSFLAG_INDEX.BADGE_ID_C06, global::Pml.ItemNo.HIDENMASIN03);
		}
	}
}
