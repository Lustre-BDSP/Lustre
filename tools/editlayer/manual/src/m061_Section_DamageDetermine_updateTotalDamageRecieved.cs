// MANUAL (edit layer, ours - National Dex mod: Rage Fist's hit count; nothing for the shipped moves):
// Section_DamageDetermine.updateTotalDamageRecieved (entry) - every damage record a Pokemon took itself counts one hit
// (Gen9Moves.OnDamaged). The game keeps a record for a hit its substitute took too, marked as such: not a hit on the Pokemon.
namespace Dpr.Battle.Logic {
internal static class patch_Section_DamageDetermine_m061
{
	public static void CountHits__m061(global::Dpr.Battle.Logic.Section_DamageDetermine self, global::Dpr.Battle.Logic.DamageCalcResult damage)
	{
		for (uint i = 0; i < damage.GetTargetCount(); i++)
		{
			var hit = damage.record[i];
			if (!hit.isMigawari)
				global::NatDex.Gen9Moves.OnDamaged(self.GetPokeParam(hit.pokeID), hit.damage, self.GetMainModule());
		}
	}
}
}
