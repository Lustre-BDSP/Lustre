// MANUAL (edit layer, ours - a fix of a shipped gap): UgFieldManager.Update - a friend who leaves has its dig points destroyed
// (DeleteTargetTonarihori), but Object.Destroy takes effect at the end of the frame, so the points stayed in DigPoints and every
// later Update threw on the destroyed cube before it reached SceneEndCheck (the "communication was interrupted" dialog waited on
// it). An entry hook drops the destroyed points first.
namespace Dpr.UnderGround {
internal static class patch_UgFieldManager_m088
{
	public static void Update__m088(global::Dpr.UnderGround.UgFieldManager self)
	{
		if (global::Dpr.UnderGround.UgFieldManager.DigPoints != null) global::Dpr.UnderGround.UgFieldManager.DigPoints.RemoveAll(x => x == null || x.cube == null);
	}
}
}
