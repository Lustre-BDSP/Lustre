// MANUAL (edit layer, ours - uDPRE 0.5.15 species limit (MonsLimit: the shipped egg numbers unless the National Dex mod raises
// the limit)): TimeLineBinder.Bind - the sound binding lambda (the first of Bind's three) gives a voice track the catalog's
// species unless it is one of the two egg numbers, which follow MonsLimit (TamagoNo / DameTamagoNo) instead of the game's
// constants. The condition is anchored on the lambda's first store of TimeLineAudio.monsNo along the flow (the other is the debug
// voice's). The hook names the lambda method itself (<Bind>b__30_2), because the @lambda#k/n form picks another of the three.
// CARRIES: Dpr.SubContents.TimeLineBinder::Bind()
namespace Dpr.SubContents {
internal static class patch_TimeLineBinder_m099
{
	public static bool Bind__m099(global::Dpr.SubContents.TimeLineBinder self, global::Dpr.SubContents.BindModelSound x, bool __cond)
	{
		var m = x.catalog.MonsNo;
		return m != global::Pml.MonsLimit.TamagoNo && m != global::Pml.MonsLimit.DameTamagoNo;
	}
}
}
