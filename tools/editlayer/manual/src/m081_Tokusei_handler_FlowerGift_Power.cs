// MANUAL (edit layer, ours - Flower Gift's boost): Tokusei.handler_FlowerGift_Power - FlowerGiftBoosts (our added member) decides
// which kind of damage is boosted: the shipped physical-only rule unless the battle option changes it. A condition hook on the
// branch before the boost reads the event's damage type again and asks it.
using static global::Dpr.Battle.Logic.Handler.Tokusei;
namespace Dpr.Battle.Logic.Handler {
internal static partial class patch_Tokusei
{
	public static bool FlowerGiftPower__m081(ref global::Dpr.Battle.Logic.EventFactor.EventHandlerArgs args, byte pokeID, bool __cond)
	{
		return FlowerGiftBoosts(global::Dpr.Battle.Logic.Common.GetEventVar_DAMAGE_TYPE(ref args));
	}
}
}
