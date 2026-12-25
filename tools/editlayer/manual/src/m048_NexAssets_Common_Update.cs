// MANUAL (edit layer, ours - platform glue): NexAssets.Common.Update returns at once unless the console's own name is in the
// system's name. That is never so on a PC, so every NEX result stopped here: the failed init of an offline console (PcNex), and
// the Mystery Gift's "Connecting..." waited forever (uDPRE issue #3). The hook makes that test, the method's one Contains call,
// answer yes.
namespace NexAssets {
internal static class patch_Common_m048
{
	public static bool Update__m048(string __recv, string value)
	{
		return true;
	}
}
}
