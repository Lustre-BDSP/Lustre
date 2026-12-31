// MANUAL (edit layer, quit path): the Grand Underground's and Amity Square's managers tidy up in OnDestroy through the field, the
// interface and the walking Pokemon. When the player quits there, Unity has already destroyed some of those, in no fixed
// order: a NullReferenceException at the quit. Skipped while the player is quitting, as m181: nothing needs releasing when the
// process ends. Leaving either place in the game runs the methods as before.
namespace Dpr.UnderGround {
internal static class patch_UgFieldManager_m270
{
	public static bool OnDestroy__m270(global::Dpr.UnderGround.UgFieldManager self) => global::PcPlatform.PcExitGuard.Quitting;
}
}
namespace Dpr.FureaiHiroba {
internal static class patch_FureaiManager
{
	public static bool OnDestroy__m270(global::Dpr.FureaiHiroba.FureaiManager self) => global::PcPlatform.PcExitGuard.Quitting;
}
}
