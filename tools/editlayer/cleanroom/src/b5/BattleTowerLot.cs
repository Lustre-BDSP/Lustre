// Clean-room implementation of BattleTowerLot.GetMatchingIndex / LotTrainer, written only from
// the clean-room batch 5 spec, the clean-room batch 5 spec and
// its interface.

public static partial class BattleTowerLot
{
    /// <summary>Index of the matching-table row for (tower class, rank, round), or -1.</summary>
    public static int GetMatchingIndex(uint towerclass, uint rank, uint round)
    {
        uint classOffset;
        uint ruleOffset;
        switch (towerclass)
        {
            case 0: classOffset = 1000; ruleOffset = 10000; break; // normal single
            case 1: classOffset = 1000; ruleOffset = 20000; break; // normal double
            case 2: classOffset = 2000; ruleOffset = 10000; break; // master single
            case 3: classOffset = 2000; ruleOffset = 20000; break; // master double
            default: classOffset = 0; ruleOffset = 0; break;
        }

        // 32-bit unsigned, wraps.
        uint wantedId = unchecked(round + rank * 10u + classOffset + ruleOffset);

        global::XLSXContent.TowerMatchingTable.SheetTowerMatching[] rows = global::GameData.DataManager.TowerMatchingTable.TowerMatching;
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].ID == wantedId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Draws the 7 opponents of one challenge set and outputs the per-round stock ids (seeds).</summary>
    public static void LotTrainer(ulong random, uint daychalleng, uint towerclass, uint rank, ref ulong[] stockids)
    {
        const int RoundCount = 7;

        // Output replaced first (incoming value ignored).
        stockids = new ulong[RoundCount];

        global::TowerTrID[] trainers = new global::TowerTrID[RoundCount];
        for (int i = 0; i < RoundCount; i++)
        {
            trainers[i] = global::TowerTrID.NONE;
        }

        ulong[] seeds = new ulong[RoundCount];
        int[] shuffleMarks = new int[RoundCount];

        ulong baseSeed = unchecked(random + (ulong)daychalleng);
        ulong step = (baseSeed & 0x1FUL) + 1UL;

        global::TowerLotRule rule;
        global::TowerLotCls cls;
        switch (towerclass)
        {
            case 1: rule = global::TowerLotRule.Double; cls = global::TowerLotCls.Normal; break;
            case 2: rule = global::TowerLotRule.Single; cls = global::TowerLotCls.Master; break;
            case 3: rule = global::TowerLotRule.Double; cls = global::TowerLotCls.Master; break;
            default: rule = global::TowerLotRule.Single; cls = global::TowerLotCls.Normal; break;
        }

        // Phase 1: one trainer per round; the running seed is carried across rounds.
        ulong seed = baseSeed;
        for (int round = 1; round <= RoundCount; round++)
        {
            int slot = round - 1;
            int retry = 0;
            global::TowerTrID candidate;
            global::XLSXContent.TowerMatchingTable.SheetTowerMatching row;
#if !SWITCH
            // Ours: the seed-independent row is looked up once per round, not once per attempt (shipped
            // repeated it up to ten times; the first lottery draw still comes first, the row is the same).
            bool rowFound = false;
            row = null;
#endif

            while (true)
            {
                global::TowerLotResult lotResult = global::TrainerSystem.CreateTowerLotResult(rule, cls, (int)rank, round, seed);
                candidate = lotResult.GetTrainerID(0);

                // Seed-independent lookup (-1 throws the normal index exception).
#if !SWITCH
                if (!rowFound)
                {
                    row = global::GameData.DataManager.TowerMatchingTable.TowerMatching[GetMatchingIndex(towerclass, rank, (uint)round)];
                    rowFound = true;
                }
#else
                row = global::GameData.DataManager.TowerMatchingTable.TowerMatching[GetMatchingIndex(towerclass, rank, (uint)round)];
#endif

                // Compared against all 7 slots, empty (NONE) ones included.
                bool duplicate = false;
                for (int j = 0; j < RoundCount; j++)
                {
                    if (trainers[j] == candidate)
                    {
                        duplicate = true;
                        break;
                    }
                }

                // Not a duplicate, or the 10th attempt (duplicate kept).
                if (!duplicate || retry == 9)
                {
                    break;
                }

                retry++;
                seed = unchecked(seed + (ulong)retry + step);
            }

            trainers[slot] = candidate;
            shuffleMarks[slot] = row.shuffle ? 1 : 0;
            seeds[slot] = seed;
            seed = unchecked(seed + step);
        }

        // Phase 2: shuffle rounds keep their seed; the others are dealt cyclically from `start`.
        uint start = unchecked((uint)baseSeed) % 7u;
        for (int i = 0; i < RoundCount; i++)
        {
            if (shuffleMarks[i] == 1)
            {
                stockids[i] = seeds[i];
                continue;
            }

            for (uint probe = 0; probe < 7u; probe++)
            {
                int target = (int)((start + probe) % 7u);
                if (shuffleMarks[target] == 0)
                {
                    stockids[target] = seeds[i];
                    shuffleMarks[target] = 2;
                    break;
                }
            }
        }
    }
}
