// MANUAL (edit layer, uDPR - unlocked frame rate, frame clock): WalkingCollisionModelBase.UpdateCollisionCount counts logic
// frames. IL2CPP inlined the setter of CollidedCount, so the hook is on the store: while the collision lasts it stores the old
// count (still in the field) plus PcFrameClock.Ticks, else the 0 as it comes. Locked (Ticks 1) it is the original.
namespace Dpr.Field.Walking {
internal static class patch_WalkingCollisionModelBase_m083
{
	public static int UpdateCollisionCount__m083(global::Dpr.Field.Walking.WalkingCollisionModelBase self, int __value)
	{
		return self.isCollidedAdd ? self.walkData.CollidedCount + PcPlatform.PcFrameClock.Ticks : __value;
	}
}
}
