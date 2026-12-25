// MANUAL (edit layer, ours - uDPRE species limit / National Dex mod): ZukanWork.GetFormFlags - for a species without one of the
// 13 shipped form tables the game answers null; ours asks ZukanFormEx.Flags (null again for species it does not track). Exit
// hook: a null result becomes that answer. The shipped tables are the save's own arrays and never null once a save exists.
internal static class patch_ZukanWork_m064
{
	public static bool[] GetFormFlags__m064(uint monsno, global::Pml.Sex sex, bool color, bool[] value)
	{
		return value ?? global::ZukanFormEx.Flags(monsno, color);
	}
}
