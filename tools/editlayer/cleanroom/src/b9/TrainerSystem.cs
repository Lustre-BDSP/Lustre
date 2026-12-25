using System.Collections.Generic;

public static partial class TrainerSystem
{
    /// <summary>
    /// Draws the opponents of one Battle Tower battle, or gives null when there is nobody to draw.
    /// The lobby, the script and the battle each draw again from the saved seed, so the kind and order
    /// of the random numbers must never change: one for the stock, then one for each Pokemon.
    /// </summary>
    public static global::TowerLotResult CreateTowerLotResult(
        global::TowerLotRule lotRule,
        global::TowerLotCls lotCls,
        int rank,
        int round,
        ulong seed)
    {
        int matchingID = GetTowerMatchingID(lotRule, lotCls, rank, round);
        var matching = GetTowerMatching(matchingID);
        if (matching == null)
        {
            return null;
        }

        var random = new global::Xoroshiro128Plus.Xoroshiro128Plus(seed);
        uint stockID;
        global::TowerTrID firstTrainer;
        global::TowerTrID secondTrainer;
        int pokemonCount;

        if (lotRule == global::TowerLotRule.Single)
        {
            var stock = DrawSingleStock(random, matching);
            if (stock == null)
            {
                return null;
            }

            stockID = stock.ID;
            firstTrainer = stock.TrainerID;
            secondTrainer = global::TowerTrID.NONE;
            pokemonCount = 3;
        }
        else
        {
            var stock = DrawDoubleStock(random, matching);
            if (stock == null)
            {
                return null;
            }

            stockID = stock.ID;
            firstTrainer = stock.TrainerID[0];
            secondTrainer = stock.TrainerID[1];
            pokemonCount = 4;
        }

        var result = new global::TowerLotResult();
        result.matchingID = matchingID;
        result.stockID = stockID;
        result.trainerID[0] = firstTrainer;
        result.trainerID[1] = secondTrainer;
        for (int i = 0; i < pokemonCount; i++)
        {
            result.personalRand[i] = random.NextULong();
        }

        return result;
    }

    /// <summary>Draws a line-up for a single battle with one random number; null when the range has none.</summary>
    private static global::XLSXContent.TowerSingleStockTable.SheetTowerSingleStock DrawSingleStock(
        global::Xoroshiro128Plus.Xoroshiro128Plus random,
        global::XLSXContent.TowerMatchingTable.SheetTowerMatching matching)
    {
        var stocks = new List<global::XLSXContent.TowerSingleStockTable.SheetTowerSingleStock>();
        GetTowerSingleStockRange(stocks, matching.StockIDMin, matching.StockIDMax);

        // The remainder is taken unsigned, the number uses all 32 bits.
        return stocks.Count == 0 ? null : stocks[(int)(random.NextUInt() % (uint)stocks.Count)];
    }

    /// <summary>Draws a line-up for a double battle with one random number; null when the range has none.</summary>
    private static global::XLSXContent.TowerDoubleStockTable.SheetTowerDoubleStock DrawDoubleStock(
        global::Xoroshiro128Plus.Xoroshiro128Plus random,
        global::XLSXContent.TowerMatchingTable.SheetTowerMatching matching)
    {
        var stocks = new List<global::XLSXContent.TowerDoubleStockTable.SheetTowerDoubleStock>();
        GetTowerDoubleStockRange(stocks, matching.StockIDMin, matching.StockIDMax);

        // The remainder is taken unsigned, the number uses all 32 bits.
        return stocks.Count == 0 ? null : stocks[(int)(random.NextUInt() % (uint)stocks.Count)];
    }
}
