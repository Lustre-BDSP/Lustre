// MANUAL (edit layer, OURS - raised PC furniture): IL2CPP inlined FieldObjectEntityAdd into the three object loaders.
// Their added-object paths write EventParams.FieldObjectIndex directly, so the original method's PcFurniture.Placed hook never
// runs there. Keep that same after-store position. The entity comes from the preceding List<FieldObjectEntity>.Add argument;
// graft proves that use dominates the store and that the local has not changed. Existing-object paths never write the index and
// remain untouched, exactly like the direct method's hook. No game method body is replaced.
namespace Dpr.EvScript {
internal static class patch_EvDataManager_m169
{
	public static void Placed__m169(global::Dpr.EvScript.EvDataManager self, global::FieldObjectEntity entity)
	{
		global::PcPlatform.PcFurniture.Placed(entity);
	}
    public static void KinomiPlaced__m169(global::Dpr.EvScript.EvDataManager self, global::FieldKinomiGrowEntity entity)
    {
        global::PcPlatform.PcFurniture.Placed(entity);
    }
}
}
