// MANUAL (edit layer, OURS - National Dex): a Pokemon of the save whose species or form the installed import lacks stays as it is
// (NatDex.Missing). These are all the methods of CoreParam that change what a Pokemon is: experience, effort and individual values, moves, sex,
// nature, ability, default name, friendship (an egg's steps), hatching, evolving. For such a Pokemon each returns before it does anything.
// The game writes a Pokemon's data nowhere else but for HP, status, PP, the held item, names, marks and ribbons
// (tools/editlayer/README.md, "Pokemon the import lacks"). ChangeFormNo: m223.
namespace Pml.PokePara {
internal static class patch_CoreParam_m258
{
	public static bool KeepUInt__m258(global::Pml.PokePara.CoreParam self, uint a) => global::NatDex.Missing.Keeps(self);
	public static bool KeepPower__m258(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.PowerID a, uint b) => global::NatDex.Missing.Keeps(self);
	public static bool KeepPowerId__m258(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.PowerID a) => global::NatDex.Missing.Keeps(self);
	public static bool KeepByte__m258(global::Pml.PokePara.CoreParam self, byte a) => global::NatDex.Missing.Keeps(self);
	public static bool KeepMove__m258(global::Pml.PokePara.CoreParam self, global::Pml.WazaNo a) => global::NatDex.Missing.Keeps(self);
	public static bool KeepSlot__m258(global::Pml.PokePara.CoreParam self, byte a, global::Pml.WazaNo b) => global::NatDex.Missing.Keeps(self);
	public static bool Keep__m258(global::Pml.PokePara.CoreParam self) => global::NatDex.Missing.Keeps(self);
	public static bool KeepBytes__m258(global::Pml.PokePara.CoreParam self, byte a, byte b) => global::NatDex.Missing.Keeps(self);
	public static bool KeepSex__m258(global::Pml.PokePara.CoreParam self, global::Pml.Sex a) => global::NatDex.Missing.Keeps(self);
	public static bool KeepNature__m258(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.Seikaku a) => global::NatDex.Missing.Keeps(self);
	// (any other keeps the Tera type it had)
	public static bool KeepSpecies__m258(global::Pml.PokePara.CoreParam self, global::Pml.MonsNo a, uint b)
	{
		if (global::NatDex.Missing.Keeps(self)) return true;
		global::NatDex.TeraTypes.Evolving(self, (int)a, b);
		return false;
	}
	// (nor does a Pokemon become a species the import lacks)
	public static bool Species__m258(global::Pml.PokePara.CoreParam self, global::Pml.MonsNo newMonsno, ushort newFormno)
	{
		if (global::NatDex.Missing.Keeps(self) || global::NatDex.Missing.Is((int)newMonsno, newFormno) && !self.IsEgg(global::Pml.PokePara.EggCheckType.ONLY_ILLEGAL_EGG)) return true;
		global::NatDex.TeraTypes.Becoming(self, (int)newMonsno, newFormno);
		return false;
	}
	public static bool Stats__m258(global::Pml.PokePara.CoreParam self, bool keepDead) => global::NatDex.Missing.KeepsStats(self);
	// (a battle works its stats out anew: from another form's row, or from none)
	public static bool Power__m258(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.PowerID powerID, out uint __result)
	{
		bool keeps = global::NatDex.Missing.KeepsStats(self);
		__result = keeps ? self.GetPower(powerID) : 0u;
		return keeps;
	}
	public static bool Learn__m258(global::Pml.PokePara.CoreParam self, global::Pml.WazaNo wazano, out global::Pml.PokePara.WazaLearningResult __result)
	{
		__result = global::Pml.PokePara.WazaLearningResult.FAILED_SAME;
		return global::NatDex.Missing.Keeps(self);
	}
	// (no egg with it in the Day Care)
	public static bool Love__m258(global::Pml.PokePara.CoreParam self, global::Pml.PokePara.CoreParam partner, out global::Pml.PokePara.LoveLevel __result)
	{
		__result = global::Pml.PokePara.LoveLevel.WORST;
		return global::NatDex.Missing.Keeps(self) || global::NatDex.Missing.Keeps(partner);
	}
}
}
