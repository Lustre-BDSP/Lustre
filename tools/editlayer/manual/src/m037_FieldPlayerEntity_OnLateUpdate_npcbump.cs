// MANUAL (edit layer, ours, the "npcbump" option): FieldPlayerEntity.OnLateUpdate's local function ExtrudeFrom, which pushes the
// player out of a person it walks into. With the option on, walking into a person while steering plays the wall's bump
// (HitSeRequest) and records the test probe. IL2CPP inlined the local function into OnLateUpdate; the hook sits after the
// push-out and before the map-collision test that follows it, the first of the method's two CheckMapCollision_AfterCharacterHit
// calls (#0/2, counted along the flow).
internal partial class patch_FieldPlayerEntity : global::FieldPlayerEntity
{
	public void OnLateUpdate__m037_npcbump(float deltaTime)
	{
		if (IsStickInput() && PcPlatform.PcGameOptions.On("npcbump"))
		{
			HitSeRequest();
			PcPlatform.PcTest.Probe("npc_bump");
		}
	}
}
