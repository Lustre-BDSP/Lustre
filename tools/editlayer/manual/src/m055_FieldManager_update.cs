// MANUAL (edit layer, ours - uDPRE Luminescent pack, option LumiMode): FieldManager.update - the fishing encounter's lambda (the
// method's one lambda) takes the slot's form from Lumi.Encounters.GetFormNo0 with Luminescent mode on, else from GetFormNo as
// shipped. The lambda's one GetFormNo call is wrapped (its receiver is the captured FieldManager).
internal partial class patch_FieldManager : global::FieldManager
{
	public static ushort Update__m055(global::FieldManager __recv, global::Pml.MonsNo monsNo, int karanaForm, int annoForm)
	{
		return global::Lumi.LumiMode.On ? global::Lumi.Encounters.GetFormNo0(__recv, monsNo, karanaForm, annoForm) : __recv.GetFormNo(monsNo, karanaForm, annoForm);
	}
}
