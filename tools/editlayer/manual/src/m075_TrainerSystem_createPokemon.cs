// MANUAL (edit layer, ours - the randomizer's trainer level options (PcRandomizer.Trainer: no change unless "levels" is on)):
// TrainerSystem.createPokemon - the trainer's Pokemon is set up from a copy of its row with the randomized species / form / level
// (a changed species takes its own ability: TokuseiNo 0; a random one its own moves). The setupInitSpec and setupPokemon calls are wrapped, and each makes
// the copy from the row it gets; PcRandomizer.Trainer always gives the same answer for the same row and settings, so both copies
// are equal. The personal random number stays the original's.
internal static class patch_TrainerSystem_m075
{
	static global::TrainerSystem.PokeParamForCreate Randomized(in global::TrainerSystem.PokeParamForCreate pokeData)
	{
		var pd = pokeData;
		// (another species: the moves it has learnt by its level, as Pokemon without moves of their own in the table)
		if (global::PcRandomizer.Trainer(ref pd.MonsNo, ref pd.FormNo, ref pd.Level)) pd.Waza1 = pd.Waza2 = pd.Waza3 = pd.Waza4 = 0;
		if (pd.MonsNo != pokeData.MonsNo) pd.TokuseiNo = (global::Pml.TokuseiNo)0;
		return pd;
	}
	public static void InitSpec__m075(global::Pml.PokePara.InitialSpec pInitSpec, in global::TrainerSystem.PokeParamForCreate pokeData, ulong personalRand, byte sex)
	{
		var pd = Randomized(in pokeData);
		global::TrainerSystem.setupInitSpec(pInitSpec, in pd, personalRand, sex);
	}
	public static void Pokemon__m075(global::Pml.PokePara.PokemonParam pPokeParam, in global::TrainerSystem.PokeParamForCreate pokeData, global::XLSXContent.TrainerTable.SheetTrainerType trainerTypeData, bool flag)
	{
		var pd = Randomized(in pokeData);
		global::TrainerSystem.setupPokemon(pPokeParam, in pd, trainerTypeData, flag);
	}
}
