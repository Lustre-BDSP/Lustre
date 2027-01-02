// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of Dpr.Field.SwayGrass.LotSwayGrass(ref Vector2Int, float), written only from
// the clean-room batch 4 spec and its interface.

namespace Dpr.Field
{
    public static partial class SwayGrass
    {
        /// <summary>Poke Radar lottery: up to 4 shaking-grass patches in the 9x9 area around grid; LOT_NO_GRASS/FAIL/OK.</summary>
        public static int LotSwayGrass(ref UnityEngine.Vector2Int grid, float height)
        {
            // Reset every slot.
            for (int i = 0; i < grass_data.Length; i++)
            {
                if (grass_data[i] == null)
                {
                    grass_data[i] = new SwayGrass.GrassData();
                }

                grass_data[i].enable = false;
            }

            // Survey (index = y * 9 + x, y outer, x inner).
            int[] rankMap = new int[SWAY_GRASS_SEARCH_SIZE * SWAY_GRASS_SEARCH_SIZE];
            int[] attributeMap = new int[SWAY_GRASS_SEARCH_SIZE * SWAY_GRASS_SEARCH_SIZE];
            int grassCount = 0;
            int maxRank = 0;

            for (int y = 0; y < SWAY_GRASS_SEARCH_SIZE; y++)
            {
                for (int x = 0; x < SWAY_GRASS_SEARCH_SIZE; x++)
                {
                    int index = y * SWAY_GRASS_SEARCH_SIZE + x;

                    // Centre cell: rank 0, no attribute lookup.
                    if (x == 4 && y == 4)
                    {
                        rankMap[index] = 0;
                        continue;
                    }

                    UnityEngine.Vector2Int worldGrid = new UnityEngine.Vector2Int(grid.x + x - 4, grid.y + y - 4);
                    GameManager.GetAttribute(worldGrid, out int code, out int stop, false);
                    var row = GameManager.GetAttributeTable(code);
                    attributeMap[index] = row.Code;

                    if (!AttributeID.MATR_IsGrass(row.Code))
                    {
                        rankMap[index] = 0;
                        continue;
                    }

                    // Ring distance from the centre.
                    int rank;
                    if (x == 0 || x == 8 || y == 0 || y == 8)
                    {
                        rank = 4;
                    }
                    else if (x == 1 || x == 7 || y == 1 || y == 7)
                    {
                        rank = 3;
                    }
                    else if (x == 2 || x == 6 || y == 2 || y == 6)
                    {
                        rank = 2;
                    }
                    else
                    {
                        rank = 1;
                    }

                    rankMap[index] = rank;
                    grassCount++;
                    if (rank > maxRank)
                    {
                        maxRank = rank;
                    }
                }
            }

            if (grassCount == 0)
            {
                return LOT_NO_GRASS;
            }

            int rensaNum = global::Lumi.ShinyOdds.Radar(RensaNum(rensa_count)); // ours: the option "Shiny odds"
            int lotCount = grassCount < SWAY_GRASS_MAX ? grassCount : SWAY_GRASS_MAX;
            int rankLimit = maxRank;

            // Draw order per slot: picks, then iro, then kakure.
            for (int i = 0; i < lotCount; i++)
            {
#if !SWITCH
                // Ours: the draw below ends only on a cell at the rank limit or above. When no such cell is left (one
                // outer-ring cell picked first, then only inner-ring grass), it would draw forever and freeze the game.
                // Only then the limit drops to the best rank left; every layout that ends anyway draws exactly as shipped.
                int bestLeft = 0;
                for (int c = 0; c < rankMap.Length; c++)
                {
                    if (rankMap[c] > bestLeft)
                    {
                        bestLeft = rankMap[c];
                    }
                }
                if (bestLeft < rankLimit)
                {
                    rankLimit = bestLeft;
                }
#endif
                int pick;
                do
                {
                    pick = RandomGroupWork.RandomValue(SWAY_GRASS_SEARCH_SIZE * SWAY_GRASS_SEARCH_SIZE);
                }
                while (rankMap[pick] < rankLimit);

                int offsetX = pick % SWAY_GRASS_SEARCH_SIZE - 4;
                int offsetY = pick / SWAY_GRASS_SEARCH_SIZE - 4;
                UnityEngine.Vector2 position = FieldObjectEntity.GridToPosition(new UnityEngine.Vector2Int(grid.x + offsetX, grid.y + offsetY));

                SwayGrass.GrassData grass = grass_data[i];
                grass.position = new UnityEngine.Vector3(position.x, height + 2f, position.y);

                if (UnityEngine.Physics.Raycast(grass.position, new UnityEngine.Vector3(0f, -1f, 0f), out UnityEngine.RaycastHit hit, 3f, Layer.Ground))
                {
                    grass.position.y = hit.point.y;
                    grass.enable = true;
                }
                else
                {
                    grass.enable = false;
                }

                grass.effectTime = 0f;
                grass.random_iro = RandomGroupWork.RandomValue(rensaNum);
                grass.random_kakure = RandomGroupWork.RandomValue(128);
                grass.rank = rankMap[pick];
                grass.attricode = attributeMap[pick];

                rankMap[pick] = -1;
                rankLimit -= 2;
                if (rankLimit < 1)
                {
                    rankLimit = 1;
                }
            }

            // Whole array, not only the filled slots.
            bool anyEnabled = false;
            for (int i = 0; i < grass_data.Length; i++)
            {
                if (grass_data[i].enable)
                {
                    anyEnabled = true;
                    break;
                }
            }

            if (!anyEnabled)
            {
                return LOT_FAIL;
            }

            // Success.
            swayZone = PlayerWork.zoneID;
            is_swaygrass_flag = true;
            TairyouHasseiPokeManager.ForceStop = true;

            for (int i = 0; i < grass_data.Length; i++)
            {
                // Plain reference check; the slot keeps the old reference.
                if (_grassAudio[i] is not null)
                {
                    _grassAudio[i].Stop();
                }

                SwayGrass.GrassData grass = grass_data[i];
                if (!grass.enable)
                {
                    continue;
                }

                if (grass.transObject == null)
                {
                    grass.transObject = new UnityEngine.GameObject();
                    grass.transObject.transform.SetParent(RootGrass.transform);
                    grass.transObject.name = string.Format(global::PcPlatform.PcGameText.Lit(16813), i);
                }

                grass.transObject.transform.position = grass.position;

                _grassAudio[i] = Audio.AudioManager.Instance.CreateSe(AK.EVENTS.S_ENV001, AK.EVENTS.STOP_S_ENV001,
                    UnityEngine.Vector3.zero, UnityEngine.Quaternion.identity, grass.transObject.transform);
                _grassAudio[i].Play(OnAudioInstanceFinished, false);
            }

            _callSwayBGM = true;
            return LOT_OK;
        }
    }
}
