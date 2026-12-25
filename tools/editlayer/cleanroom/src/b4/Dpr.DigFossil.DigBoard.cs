// Clean-room implementation of four Dpr.DigFossil.DigBoard members (.ctor, DigHumerOrPickaxe, GetTreasurePartsRandomMax<T>,
// RandomBuildUp), written only from the clean-room batch 4 spec and
// its interface.

namespace Dpr.DigFossil
{
    public partial class DigBoard
    {
        /// <summary>Instance constructor: boxRatio 50, two separate zeroed 10x13 maps, an empty placement list.</summary>
        /// <remarks>
        /// The interface lists boxRatio and the get-only auto properties as existing declarations, so the values are assigned
        /// here (get-only auto properties are assignable in a constructor) instead of as initialisers - see QUESTIONS 3.
        /// </remarks>
        public DigBoard()
        {
            boxRatio = 50;
            BuildupMap = new int[DIGMAP_HEIGHT, DIGMAP_WIDTH];
            DepositMap = new int[DIGMAP_HEIGHT, DIGMAP_WIDTH];
            DepositPlacementInfos = new System.Collections.Generic.List<DigDepositViewManager.PlacementInfo>();
        }

        /// <summary>Damages the rock around the struck cell (not the cell itself); true if any layer broke.</summary>
        private bool DigHumerOrPickaxe(int mapX, int mapY, bool bIsPickaxe)
        {
            bool isBroken = false;

            // Off-map neighbours are skipped; DigMap decrements a non-zero cell n times and reports a break.
            void Dig(int x, int y, int count)
            {
                if (x < 0 || x >= DIGMAP_WIDTH || y < 0 || y >= DIGMAP_HEIGHT)
                {
                    return;
                }

                if (DigMap(x, y, count))
                {
                    isBroken = true;
                }
            }

            if (bIsPickaxe)
            {
                Dig(mapX, mapY + 1, 1);
                Dig(mapX, mapY - 1, 1);
                Dig(mapX - 1, mapY, 1);
                Dig(mapX + 1, mapY, 1);
            }
            else
            {
                Dig(mapX + 1, mapY + 1, 1);
                Dig(mapX - 1, mapY - 1, 1);
                Dig(mapX - 1, mapY + 1, 1);
                Dig(mapX + 1, mapY - 1, 1);

                Dig(mapX, mapY + 1, 2);
                Dig(mapX, mapY - 1, 2);
                Dig(mapX - 1, mapY, 2);
                Dig(mapX + 1, mapY, 2);
            }

            return isBroken;
        }

        /// <summary>Sum of GetRatio(id) over the list in order (plain int addition); 0 for an empty list.</summary>
        private int GetTreasurePartsRandomMax<T>(in System.Collections.Generic.List<T> inList, DigMasterDataManager.RatioId id)
            where T : DigMasterDataManager.IDeposit
        {
            int total = 0;
            foreach (T deposit in inList)
            {
                total += deposit.GetRatio(id);
            }

            return total;
        }

        /// <summary>Random rock layout: all 2, ten LARGE stamps, fifteen SMALL stamp attempts (shipped Random call order).</summary>
        private void RandomBuildUp()
        {
            int[,] large = new int[8, 8]
            {
                { 0, 0, 4, 4, 4, 4, 0, 0 },
                { 0, 4, 4, 4, 4, 4, 4, 0 },
                { 4, 4, 4, 4, 4, 4, 0, 0 },
                { 4, 4, 4, 4, 4, 4, 0, 0 },
                { 4, 4, 4, 4, 4, 4, 0, 0 },
                { 4, 4, 4, 4, 4, 4, 0, 0 },
                { 0, 4, 4, 4, 4, 4, 4, 0 },
                { 0, 0, 4, 4, 4, 4, 0, 0 },
            };
            int[,] small = new int[5, 5]
            {
                { 0, 6, 6, 6, 0 },
                { 6, 6, 6, 6, 6 },
                { 6, 6, 6, 6, 6 },
                { 6, 6, 6, 6, 6 },
                { 0, 6, 6, 6, 0 },
            };

            int[,] map = BuildupMap;

            // Overwrites in-map cells with the non-zero pattern values; off-map / zero cells skipped.
            void Stamp(int[,] pattern, int originX, int originY)
            {
                for (int r = 0; r < pattern.GetLength(0); r++)
                {
                    for (int c = 0; c < pattern.GetLength(1); c++)
                    {
                        int x = originX + c;
                        int y = originY + r;
                        if (x < 0 || x >= DIGMAP_WIDTH || y < 0 || y >= DIGMAP_HEIGHT || pattern[r, c] == 0)
                        {
                            continue;
                        }

                        map[y, x] = pattern[r, c];
                    }
                }
            }

            // Every cell = 2.
            for (int y = 0; y < map.GetLength(0); y++)
            {
                for (int x = 0; x < map.GetLength(1); x++)
                {
                    map[y, x] = 2;
                }
            }

            // Ten LARGE stamps (X drawn before Y).
            for (int n = 0; n < 10; n++)
            {
                int posX = UnityEngine.Random.Range(0, 21);
                int posY = UnityEngine.Random.Range(0, 18);
                Stamp(large, posX - 8, posY - 5);
            }

            // Fifteen SMALL attempts; fit test reads the LARGE pattern's top-left 5x5 (shipped quirk, kept).
            for (int n = 0; n < 15; n++)
            {
                int posX = UnityEngine.Random.Range(0, 18);
                int posY = UnityEngine.Random.Range(0, 15);
                int originX = posX - 5;
                int originY = posY - 5;

                bool fits = true;
                for (int r = 0; r < 5 && fits; r++)
                {
                    for (int c = 0; c < 5; c++)
                    {
                        int x = originX + c;
                        int y = originY + r;
                        if (x < 0 || x >= DIGMAP_WIDTH || y < 0 || y >= DIGMAP_HEIGHT || large[r, c] == 0)
                        {
                            continue;
                        }

                        if (map[y, x] < 4)
                        {
                            fits = false;
                            break;
                        }
                    }
                }

                if (fits)
                {
                    Stamp(small, originX, originY);
                }
            }
        }
    }
}
