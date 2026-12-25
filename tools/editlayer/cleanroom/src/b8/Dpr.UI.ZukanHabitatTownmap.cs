// Clean-room implementation of Dpr.UI.ZukanHabitatTownmap.GetMapchipData(Vector2Int, HabitatType, TimeZoneType) and
// .SetupHabitat(List<Vector2Int>, SheetDistributionTable, HabitatType, TimeZoneType), written only from
// the clean-room batch 8 spec, the clean-room batch 8 spec
// and its interface.

namespace Dpr.UI
{
    public partial class ZukanHabitatTownmap
    {
        /// <summary>Autotile lookup: 8-bit mask of highlighted neighbours (first neighbour = bit 7), row of DistributionMapchip.</summary>
        private global::XLSXContent.UIDatabase.SheetDistributionMapchip GetMapchipData(global::UnityEngine.Vector2Int grid,
            global::XLSXContent.SheetDistributionTable.HabitatType type, global::XLSXContent.SheetDistributionTable.TimeZoneType timeZone)
        {
            int habitatIndex = global::Dpr.UI.Townmap.Cell.GetHabitatIndex(type, timeZone);

            // Neighbours in the order (-1,-1) (0,-1) (+1,-1) (-1,0) (+1,0) (-1,+1) (0,+1) (+1,+1); bits 7 down to 0.
            int mask = 0;
            int bit = 7;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                    {
                        continue;
                    }

                    int x = grid.x + dx;
                    int y = grid.y + dy;
                    if (x >= 0 && x <= CellNumX - 1 && y >= 0 && y <= CellNumY - 1)
                    {
                        global::Dpr.UI.Townmap.Cell cell = _cells[y, x];
                        if (cell != null && (cell.habitats[habitatIndex] & (int)global::Dpr.UI.Townmap.Cell.HabitatBits.All) != 0)
                        {
                            mask |= 1 << bit;
                        }
                    }
                    bit--;
                }
            }

            return global::Dpr.UI.UIManager.Instance.database.DistributionMapchip[mask];
        }

        /// <summary>Marks the layer's cells Set and places one map-chip icon per new cell (reusing children); hides the rest.</summary>
        private void SetupHabitat(global::System.Collections.Generic.List<global::UnityEngine.Vector2Int> grids,
            global::XLSXContent.SheetDistributionTable distData, global::XLSXContent.SheetDistributionTable.HabitatType type,
            global::XLSXContent.SheetDistributionTable.TimeZoneType timeZone)
        {
            SetupNormal(grids, distData, type, timeZone);

            int habitatIndex = global::Dpr.UI.Townmap.Cell.GetHabitatIndex(type, timeZone);
            global::UnityEngine.RectTransform root = _habitatRoots[habitatIndex];
            _habitatItem.gameObject.SetActive(false); // copies start inactive; the template stays inactive (shipped)

            int placed = 0;
            for (int i = 0; i < grids.Count; i++)
            {
                global::UnityEngine.Vector2Int position = grids[i];
                global::Dpr.UI.Townmap.Cell cell = _cells[position.y, position.x];
                if ((cell.habitats[habitatIndex] & (int)global::Dpr.UI.Townmap.Cell.HabitatBits.Set) != 0)
                {
                    continue;
                }
                cell.habitats[habitatIndex] |= (int)global::Dpr.UI.Townmap.Cell.HabitatBits.Set;

                global::XLSXContent.UIDatabase.SheetDistributionMapchip mapchip = GetMapchipData(position, type, timeZone);

                global::UnityEngine.UI.Image icon;
                if (root.childCount > placed)
                {
                    icon = root.GetChild(placed).GetComponent<global::UnityEngine.UI.Image>();
                }
                else
                {
                    icon = global::UnityEngine.Object.Instantiate<global::UnityEngine.UI.Image>(_habitatItem, root, false);
                }

                icon.transform.position = ToCellIconPos(position);
                icon.sprite = global::Dpr.UI.UIManager.Instance.GetAtlasSprite(global::SpriteAtlasID.ZUKAN, mapchip.SpriteName);
                global::UnityEngine.Vector3 scale = icon.transform.localScale;
                icon.transform.localScale = new global::UnityEngine.Vector3(mapchip.FlipX ? -1f : 1f, mapchip.FlipY ? -1f : 1f, scale.z);
                icon.gameObject.SetActive(true);
                placed++;
            }

            for (int i = placed; i < root.childCount; i++)
            {
                root.GetChild(i).gameObject.SetActive(false);
            }

            // Shipped: reflects whether grids is empty, not whether an icon was placed.
            _notfounds[habitatIndex] = grids.Count == 0;
        }
    }
}
