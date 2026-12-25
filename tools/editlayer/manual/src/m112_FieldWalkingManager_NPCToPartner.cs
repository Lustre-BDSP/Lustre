// MANUAL (edit layer, ours - PC quit path): FieldWalkingManager.NPCToPartner. At quit the partner's own OnDestroy calls this
// after it cleared its model, and FieldManager is gone by then: without the hooks the method throws.
// 1. The game only checks that there is a controller before it uses the controller's model. A condition hook on that check also
//    asks for the model; with a controller but no model it does the one step that is left, clearing the controller, and skips the
//    rest.
// 2. The method ends by removing TurearukiWarp from FieldManager's scene-init event. A before_call_skip returns there when
//    FieldManager is gone. (A wrap cannot make that call: in the publicized reference the event and its backing field have one
//    name.)
namespace Dpr.Field.Walking {
internal static class patch_FieldWalkingManager_m112
{
	public static bool Controller__m112(global::Dpr.Field.Walking.FieldWalkingManager self, bool __cond)
	{
		if (!__cond) return false;
		if (self.Controller.model != null) return true;
		self.Controller = null;
		return false;
	}
	public static bool Remove__m112(global::Dpr.Field.Walking.FieldWalkingManager self)
	{
		return global::FieldManager.Instance == null;
	}
}
}
