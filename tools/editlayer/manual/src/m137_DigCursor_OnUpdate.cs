// MANUAL (edit layer, uDPR - unlocked frame rate): DigCursor.OnUpdate - the dig cursor moves its speed per 30 Hz step, so each
// axis of the move is multiplied by PcFrameClock.Ticks. A wrap of the one Vector2.Set (the receiver is the local's address: ref);
// at one tick per frame the values pass unchanged.
namespace Dpr.DigFossil {
internal static class patch_DigCursor_m137
{
	public static void Set__m137(ref global::UnityEngine.Vector2 move, float x, float y)
	{
		int ticks = global::PcPlatform.PcFrameClock.Ticks;
		move.Set(x * ticks, y * ticks);
	}
}
}
