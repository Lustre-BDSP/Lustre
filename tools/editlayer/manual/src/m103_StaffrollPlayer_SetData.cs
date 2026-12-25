// MANUAL (edit layer, uDPR - render size above 720p): StaffrollPlayer.SetData - the staff roll's centre line comes from the
// height in world pixels (PcDisplayHeightWorld, our added member) instead of _displayHeight, which is in UI units (the same only
// at 720p). The method reads _displayHeight only for that, twice; both reads are redirected, in this method only.
namespace Dpr.Movie {
internal partial class patch_StaffrollPlayer : global::Dpr.Movie.StaffrollPlayer
{
	public static float DisplayHeight__m103(global::Dpr.Movie.StaffrollPlayer owner)
	{
		return owner.PcDisplayHeightWorld;
	}
}
}
