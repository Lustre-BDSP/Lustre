// MANUAL (edit layer, OURS - National Dex): CoreParam.ChangeFormNo. The game's form change lost its per-species move
// rules (the later games' ones); the National Dex ones run here, before the new form is set, as the source games do.
namespace Pml.PokePara {
internal static class patch_CoreParam_m223
{
	/// <summary>True: no change. A Pokemon the import lacks stays as it is, and no other takes a form it lacks (NatDex.Missing).</summary>
	public static bool Moves__m223(global::Pml.PokePara.CoreParam self, ushort nextFormno, global::Pml.PokePara.CoreParam.FormChangeResult pResult)
	{
		if (self.GetFormNo() == nextFormno) return false;
		if (global::NatDex.Missing.Keeps(self) || global::NatDex.Missing.Is((int)self.GetMonsNo(), nextFormno)) return true;
		global::NatDex.TeraTypes.FormChanging(self, nextFormno);
		global::NatDex.Fusion.FormMoves(self, nextFormno);
		return false;
	}
}
}
