// MANUAL (edit layer, ours - the Luminescent pack, an option off by default): UIBag.UseApplicationItem - in Lumi mode
// Lumi.ItemsUI.AbilityPatchUsability decides whether the Ability Patch can be used. The hook is a before_call_skip at the first
// statement of the Ability Patch's usability lambda (#1 of 2 along the method's flow; #0 is the Ability Capsule's), its only
// LoadPersonalData; it gets the captured Pokemon and the lambda's own parameter. Lumi off: the original test.
namespace Dpr.UI {
internal static class patch_UIBag_m152
{
	public static bool Patch__m152(ref global::Pml.PokePara.PokemonParam pokeParam, global::Pml.PokePara.PokemonParam pp, out bool result)
	{
		result = false;
		if (!global::Lumi.LumiMode.On) return false;
		result = global::Lumi.ItemsUI.AbilityPatchUsability(pokeParam, pp);
		return true;
	}
}
}
