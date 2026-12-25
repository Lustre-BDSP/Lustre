// Clean-room implementation of Dpr.UnderGround.UgFieldManager.CheckWall(), written only from
// the clean-room batch 4 spec and its interface.
// Own lambdas replace the shipped closures <>c__DisplayClass111_0/_1.

namespace Dpr.UnderGround
{
    public partial class UgFieldManager
    {
        /// <summary>Opens the create-hole selector when the player faces a diggable wall and every check passes.</summary>
        private void CheckWall()
        {
            if (OnZoneChangeTime < 1f || !PlayerWork.isPlayerInputActive)
            {
                return;
            }

            System.Nullable<UnityEngine.Vector2Int> wallGridPos = GetWallGridPos();
            if (!wallGridPos.HasValue)
            {
                return;
            }

            UnityEngine.Vector2Int grid = wallGridPos.Value;

            // Default struct when no zone matches.
            var zoneID = PlayerWork.zoneID;
            UgFieldDataManager.FossilPosData fossilPos = dataMng.FossilPosDataList.Find(x => x.zoneID == zoneID);
            if (!fossilPos.CheckWallPos(grid, out DIR dir))
            {
                return;
            }

            if (dir == DIR.DIR_RIGHT)
            {
                dir = fossilPos.CheckRightOrLeft(grid);
            }

            // 5.-6.
            if (CheckSecretBase(grid))
            {
                return;
            }

            if (CheckDigPoint(dir))
            {
                return;
            }

            if (ItemWork.GetItemInfo(1810).count < 1)
            {
                return;
            }

            // Both evaluated, in this order.
            bool existDigPoint = DigPoints.Exists(model => model.gridPos == grid);
            bool existSecretBase = SecretBases.Exists(model => model.gridPos == grid);

            if (isOnline)
            {
                var opcs = ugNetManager.GetTargetStateOpc(OpcState.OnlineState.NOW_DIG_FOSILE);

                // An out-of-range dir (e.g. DIR_NOT) throws IndexOutOfRangeException.
                UnityEngine.Vector2Int checkGrid = (dir == DIR.DIR_LEFT || dir == DIR.DIR_RIGHT)
                    ? grid - global::Dpr.SubContents.Utils.directList[(int)dir]
                    : grid + global::Dpr.SubContents.Utils.directList[(int)dir];

                bool existOpc = opcs.Exists(opc => global::Dpr.SubContents.Utils.IsAdjacent(checkGrid, opc.GetEntity().gridPosition));

                if (existDigPoint || existSecretBase || existOpc)
                {
                    return;
                }
            }
            else if (existDigPoint || existSecretBase)
            {
                return;
            }

            OpenCreateHoleSelector(dir, grid);
        }
    }
}
