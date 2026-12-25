// Clean-room implementation of TowerLotResult.GetSealTemplates(int), written only from
// the clean-room batch 9 spec and its interface.

public partial class TowerLotResult
{
    /// <summary>Ball-seal template of each Pokemon one opponent trainer sends out; null when the trainer slot is empty or unknown.</summary>
    public global::Dpr.Trainer.SealTemplateID[] GetSealTemplates(int trainerIndex)
    {
        // The GetTrainerData check (bounds-checked read; the trainer data is only null-tested).
        global::TowerTrID towerTrId = trainerID[trainerIndex];
        if (towerTrId == global::TowerTrID.NONE)
        {
            return null;
        }

        if (global::TrainerSystem.GetTowerTrainerData(towerTrId) == null)
        {
            return null;
        }

        // IsSingle: the ten-thousands digit of matchingID is 1.
        if (matchingID / 10000 % 10 == 1)
        {
            global::Dpr.Trainer.SealTemplateID[] singleSeals = new global::Dpr.Trainer.SealTemplateID[3];
            global::XLSXContent.TowerSingleStockTable.SheetTowerSingleStock singleStock = global::TrainerSystem.GetTowerSingleStock(stockID);
            for (int i = 0; i < 3; i++)
            {
                global::XLSXContent.TowerTrainerTable.SheetTrainerPoke poke = global::TrainerSystem.GetTowerPoke(singleStock.PokeID[i]);
                if (poke == null)
                {
                    poke = global::TrainerSystem.GetTowerPokeByIndex(0);
                }

                singleSeals[i] = poke.Seal;
            }

            return singleSeals;
        }

        global::XLSXContent.TowerDoubleStockTable.SheetTowerDoubleStock doubleStock = global::TrainerSystem.GetTowerDoubleStock(stockID);

        // Two trainers: 2 Pokemon each; one trainer fields all four.
        int pokeCount = trainerID[1] != global::TowerTrID.NONE ? 2 : 4;
        global::Dpr.Trainer.SealTemplateID[] doubleSeals = new global::Dpr.Trainer.SealTemplateID[pokeCount];
        for (int i = 0; i < pokeCount; i++)
        {
            int position = unchecked(pokeCount * trainerIndex + i) % 4; // C# remainder semantics
            global::XLSXContent.TowerTrainerTable.SheetTrainerPoke poke = global::TrainerSystem.GetTowerPoke(doubleStock.PokeID[position]);
            if (poke == null)
            {
                poke = global::TrainerSystem.GetTowerPokeByIndex(0);
            }

            doubleSeals[i] = poke.Seal;
        }

        return doubleSeals;
    }
}
