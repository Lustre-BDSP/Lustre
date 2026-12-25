// Clean-room implementation (pilot 2, batch 2). Written from specs/UgMainProc.LoadSymbols.spec.md and
// interface/UgMainProc.interface.md only.
using Pml;
using Pml.PokePara;

public partial class UgMainProc
{
    public void LoadSymbols()
    {
        var saved = PlayerWork.ugSaveData.EncountPokes;
        var positions = PlayerWork.ugSaveData.EncountPokePositions;

        for (int i = 0; i < saved.Length; i++)
        {
            if (saved[i].buffer == null)
                break;

            PokemonParam pokemon = new PokemonParam();
            pokemon.Deserialize_Full(saved[i]);
            MonsNo monsNo = pokemon.GetMonsNo();
            ushort formNo = pokemon.GetFormNo();
            Sex sex = pokemon.GetSex();

            if (pokemon.IsNull())
                break;
            if (sex > Sex.UNKNOWN)
                break;
            // Ours: the bound follows the loaded species count (the game: 493).
            if ((int)monsNo < (int)MonsNo.HUSIGIDANE || (int)monsNo > global::Pml.MonsLimit.End)
                break;
            if (pokemon.IsEgg(EggCheckType.BOTH_EGG))
                break;
            if (!CheckFormNo(monsNo, formNo))
                break;

            CreatePoke(pokemon, positions[i]);
        }

        SmartPoint.AssetAssistant.Sequencer.Start(CreateObject());
    }
}
