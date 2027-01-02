using System;

// Compile the real m075 hook against a small, game-free TrainerSystem.
namespace Pml
{
    public enum TokuseiNo { Default, Custom }
    namespace PokePara
    {
        public class InitialSpec { }
        public class PokemonParam { }
    }
}
namespace XLSXContent.TrainerTable { public class SheetTrainerType { } }

public static class TrainerSystem
{
    public struct PokeParamForCreate
    {
        public ushort MonsNo, FormNo, Waza1, Waza2, Waza3, Waza4;
        public byte Level;
        public Pml.TokuseiNo TokuseiNo;
    }
    public static PokeParamForCreate Spec, Pokemon;
    public static void setupInitSpec(Pml.PokePara.InitialSpec spec, in PokeParamForCreate row, ulong rand, byte sex) => Spec = row;
    public static void setupPokemon(Pml.PokePara.PokemonParam pokemon, in PokeParamForCreate row,
                                    XLSXContent.TrainerTable.SheetTrainerType type, bool flag) => Pokemon = row;
}
public static class PcRandomizer
{
    public static ushort Species;
    public static byte Level;
    public static bool Trainer(ref ushort species, ref ushort form, ref byte level)
    {
        bool changed = Species != 0 && Species != species;
        if (changed) { species = Species; form = 0; }
        if (Level != 0) level = Level;
        return changed;
    }
}

public static class TrainerMovesChecks
{
    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }
    static bool Moves(TrainerSystem.PokeParamForCreate row, ushort a, ushort b, ushort c, ushort d) =>
        row.Waza1 == a && row.Waza2 == b && row.Waza3 == c && row.Waza4 == d;
    public static void Main()
    {
        var original = new TrainerSystem.PokeParamForCreate {
            MonsNo = 129, FormNo = 1, Level = 5, TokuseiNo = Pml.TokuseiNo.Custom,
            Waza1 = 150, Waza2 = 33, Waza3 = 45, Waza4 = 46
        };
        void Run()
        {
            patch_TrainerSystem_m075.InitSpec__m075(new Pml.PokePara.InitialSpec(), in original, 0, 0);
            patch_TrainerSystem_m075.Pokemon__m075(new Pml.PokePara.PokemonParam(), in original,
                new XLSXContent.TrainerTable.SheetTrainerType(), false);
        }
        PcRandomizer.Species = 37;
        Run();
        foreach (var row in new[] { TrainerSystem.Spec, TrainerSystem.Pokemon })
        {
            Check(row.MonsNo == 37 && row.FormNo == 0 && row.Level == 5, "replacement species and level");
            Check(Moves(row, 0, 0, 0, 0), "replacement must use its own level-up moves");
            Check(row.TokuseiNo == Pml.TokuseiNo.Default, "replacement ability");
        }
        Check(original.MonsNo == 129 && Moves(original, 150, 33, 45, 46), "source row remains unchanged");
        PcRandomizer.Species = 0;
        PcRandomizer.Level = 10;
        Run();
        foreach (var row in new[] { TrainerSystem.Spec, TrainerSystem.Pokemon })
        {
            Check(row.MonsNo == 129 && row.Level == 10, "level-only change");
            Check(Moves(row, 150, 33, 45, 46), "unchanged species retains custom moves");
            Check(row.TokuseiNo == Pml.TokuseiNo.Custom, "unchanged species retains ability");
        }
        Console.Write("ok");
    }
}
