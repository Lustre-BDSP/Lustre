// MANUAL (edit layer, ours - the wild randomizer (option, off by default: PcRandomizer.Wild gives the species back)):
// TvWork.MakeTairyouhasseiTopic - the TV's swarm topic names the species the randomizer puts in the swarm. The TairyouHassei call
// is wrapped; zone and species arrive as its arguments.
internal static class patch_TvWork_m052
{
	public static void MakeTairyouhasseiTopic__m052(int zoneID, global::Pml.MonsNo monsNo)
	{
		monsNo = (global::Pml.MonsNo)global::PcRandomizer.Wild((int)monsNo & 0xFFFF, zoneID);
		global::TvWork.TairyouHassei(zoneID, monsNo);
	}
}
