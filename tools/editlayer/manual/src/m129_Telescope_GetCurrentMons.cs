// MANUAL (edit layer, ours - the randomizer, off by default): Telescope.GetCurrentMons (Great Marsh binoculars) - the species
// seen goes through PcRandomizer.Wild for the zone. A wrap of the one GetSafariScopeMonster call: its argument is that zone, and
// its result goes straight to the out parameter. With the randomizer off Wild gives the species back.
internal static class patch_Telescope_m129
{
	public static global::Pml.MonsNo Scope__m129(global::ZoneID zone)
	{
		global::Pml.MonsNo monsNo = global::Dpr.Field.FieldEncount.GetSafariScopeMonster(zone);
		return (global::Pml.MonsNo)global::PcRandomizer.Wild((int)monsNo & 0xFFFF, (int)zone);
	}
}
