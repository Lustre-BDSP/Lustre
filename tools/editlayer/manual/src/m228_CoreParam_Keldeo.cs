// MANUAL (edit layer, OURS - National Dex): CoreParam.SetWaza and RemoveWaza. Keldeo's form follows the move Secret Sword
// (NatDex.FormChanges): learned from any source, forgotten or replaced, the form is right at once.
namespace Pml.PokePara {
internal static class patch_CoreParam_m228
{
	public static void Set__m228(global::Pml.PokePara.CoreParam self, byte wazaIndex, global::Pml.WazaNo wazano) => global::NatDex.FormChanges.MovesChanged(self);
	public static void Remove__m228(global::Pml.PokePara.CoreParam self, byte wazaIndex) => global::NatDex.FormChanges.MovesChanged(self);
}
}
