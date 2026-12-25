// Clean-room implementation (pilot 2, batch 4). Written from specs/EvolveDemoTools.CanEvolve.spec.md and
// interface/EvolveDemoTools.interface.md only.
public static partial class EvolveDemoTools
{
    public static bool CanEvolve(out global::Pml.MonsNo nextMonsNo, out uint evolutionRoot, global::Pml.PokeParty playerParty,
                                 global::Pml.PokePara.PokemonParam poke, global::Pml.PokePara.EvolveSituation situation,
                                 global::Pml.PokePara.PokemonParam pairPoke = null, global::Pml.ItemNo itemNo = (global::Pml.ItemNo)0)
    {
        nextMonsNo = global::Pml.MonsNo.NULL;
        evolutionRoot = 0;

        bool canEvolve;
        if (pairPoke != null)
            canEvolve = poke.CanEvolveByTrade(pairPoke, ref nextMonsNo, ref evolutionRoot);
        else if (itemNo != (global::Pml.ItemNo)0)
            canEvolve = poke.CanEvolveByItem(situation, (ushort)itemNo, ref nextMonsNo, ref evolutionRoot);
        else
            canEvolve = poke.CanEvolve(situation, playerParty, ref nextMonsNo, ref evolutionRoot);

        // Ours: an evolution the Nuzlocke rules block is not possible.
        if (canEvolve && global::Nuzlocke.NzRules.BlocksEvolution(poke, nextMonsNo))
        {
            nextMonsNo = global::Pml.MonsNo.NULL;
            evolutionRoot = 0;
            canEvolve = false;
        }

        return canEvolve;
    }
}
