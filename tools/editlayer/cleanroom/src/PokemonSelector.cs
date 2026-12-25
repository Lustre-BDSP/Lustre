// Clean-room implementation (pilot 2, batch 3). Written from specs/PokemonSelector.Update.spec.md and
// interface/PokemonSelector.interface.md only.
using UnityEngine;

public partial class PokemonSelector
{
    public void Update()
    {
        // Ours: wraps at the last species in use (the game: 493). The shipped asymmetry is kept.
        if (Input.GetKeyDown(KeyCode.Z))
        {
            pokemonID++;
            if (pokemonID > global::Pml.MonsLimit.End)
                pokemonID -= global::Pml.MonsLimit.End;
        }
        if (Input.GetKeyDown(KeyCode.A))
        {
            pokemonID--;
            if (pokemonID < 0)
                pokemonID += global::Pml.MonsLimit.End;
        }
    }
}
