// MANUAL (edit layer, OURS - National Dex): CoreParam.ChangeFormNo. The game's form change lost its per-species move
// rules (the later games' ones); the National Dex ones run here, before the new form is set, as the source games do.
namespace Pml.PokePara {
internal static class patch_CoreParam_m223
{
	public static void Moves__m223(global::Pml.PokePara.CoreParam self, ushort nextFormno, global::Pml.PokePara.CoreParam.FormChangeResult pResult)
	{
		if (self.GetFormNo() != nextFormno) global::NatDex.Fusion.FormMoves(self, nextFormno);
	}
}
}
