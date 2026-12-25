// MANUAL (edit layer, ours - Dechibified walk + settings.ini player_scale / npc_scale, both off by default):
// FieldCharacterEntity.OnLateUpdate - after the hand scales, PcNpcWalk.LateUpdate (a borrowed walk for models with only a run)
// and PcCharScale.Apply run on the current variation's root. The hook runs right before the base OnLateUpdate call and reads the
// variation from _variations and _currentVariation, which nothing changes in between.
internal static class patch_FieldCharacterEntity_m046
{
	public static void OnLateUpdate__m046(global::FieldCharacterEntity self, float deltaTime)
	{
		var variation = self._variations[self._currentVariation];
		PcPlatform.PcNpcWalk.LateUpdate(self, variation.root);
		PcPlatform.PcCharScale.Apply(self, variation.root);
	}
}
