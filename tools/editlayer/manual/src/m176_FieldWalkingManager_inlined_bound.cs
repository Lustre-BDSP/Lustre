// MANUAL (edit layer, ours): five partner methods have IsPokeParaOK's vanilla species limit inlined. Each selected GetMonsNo
// result is used ONLY by that range test: a valid added species is given as a valid vanilla one there, so the generated egg / HP
// / map / state checks and the Pokemon itself stay as they are. All other reads, including CreatePartner's separate GetMonsNo for
// loading the model (#2/4), keep the real species. CreatePartner has THREE copies of the test (#0, #1, #3), all covered.
// COVERS-INLINED-LOCAL: Dpr.Field.Walking.FieldWalkingManager::IsPokeParaOK(PokemonParam)
// IsCanTurearuki now carries this same bound-only edit; its inlined copies in CreatePartner use the guarded validation reads too.
// COVERS-INLINED-LOCAL: Dpr.Field.Walking.FieldWalkingManager::IsCanTurearuki(PokemonParam)
namespace Dpr.Field.Walking {
internal static class patch_FieldWalkingManager_m176
{
    public static global::Pml.MonsNo BoundSpecies__m176(global::Pml.PokePara.CoreParam parameter)
    {
        var number = parameter.GetMonsNo();
        return (int)number > 493 && (int)number <= global::Pml.MonsLimit.End ? (global::Pml.MonsNo)1 : number;
    }
}
}
