// Clean-room implementation (pilot 2, batch 2). Written from specs/Dpr.DigFossil.DigDepositViewManager.Initialize.spec.md and
// interface/Dpr.DigFossil.DigDepositViewManager.interface.md only.
using System.Collections.Generic;
using UnityEngine;

namespace Dpr.DigFossil
{
    public partial class DigDepositViewManager
    {
        public void Initialize(List<DigDepositViewManager.PlacementInfo> placementList)
        {
            // Remove the old views (deferred destroy).
            foreach (Transform child in transform)
                Destroy(child.gameObject);

            Vector2 cell = board.GridSize;
            foreach (DigDepositViewManager.PlacementInfo placement in placementList)
            {
                GameObject instance = Instantiate(depositPrefab, transform);
                DigDeposit view = instance.GetComponent<DigDeposit>();
                placement.view = view;

                var deposit = placement.deposit;

                Vector3 position = new Vector3(cell.x * placement.column, -(cell.y * placement.row), 0f);
                int turn = deposit.Turn;
                Vector2 size = turn % 2 == 0
                    ? new Vector2(cell.x * deposit.NormalWidth, cell.y * deposit.NormalHeight)
                    : new Vector2(cell.y * deposit.NormalHeight, cell.x * deposit.NormalWidth);

                view.Initialize(deposit, position, size, turn,
                                global::PcPlatform.PcAtlas.GetSprite(atlas, deposit.TextureName),
                                depositMaterial, effectManager);
            }
        }
    }
}
