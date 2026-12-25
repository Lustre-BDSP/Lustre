// Clean-room implementation of the coroutines Dpr.SecretBase.StatuePlacementEditController.ApplyRoom(AssetRequestOperation) and
// StatueItemOperation(List<StatueEffectData>), written only from
// the clean-room batch 7 spec,
// the clean-room batch 7 spec and
// its interface.
// Both are C# iterator methods: ApplyRoom replaces <ApplyRoom>d__58 (its lambdas are inline, so the compiler makes the
// <>c__DisplayClass58_* closures and <>c.<ApplyRoom>b__58_0); StatueItemOperation replaces <StatueItemOperation>d__63.

namespace Dpr.SecretBase
{
    public partial class StatuePlacementEditController
    {
        /// <summary>Rebuilds the room's placed statues from the save data, then refreshes the statue icon list.</summary>
        public System.Collections.IEnumerator ApplyRoom(global::SmartPoint.AssetAssistant.AssetRequestOperation pedestalLoadOperation)
        {
            placementManager.Initialize();

            if (global::Dpr.SecretBase.SecretBaseSaveDataWork.statues != null)
            {
                // Save entries -> records (static converter lambda).
                global::Dpr.SecretBase.StatueItemData[] records = System.Linq.Enumerable.ToArray(
                    System.Linq.Enumerable.Select(
                        global::Dpr.SecretBase.SecretBaseSaveDataWork.statues,
                        (global::DPData.UgStoneStatue saveData) => new global::Dpr.SecretBase.StatueItemData(saveData)));

                var loaded = new System.Collections.Generic.List<(global::Dpr.SecretBase.StatueItemData, global::Dpr.SecretBase.StatueEffectData, global::UnityEngine.GameObject)>();

                for (int i = 0; i < records.Length; i++)
                {
                    // Per-iteration captures (record, type).
                    global::Dpr.SecretBase.StatueItemData record = records[i];

                    if (record.statueId == 0)
                    {
                        continue; // empty slot
                    }

                    if (!global::Dpr.UnderGround.UgFieldManager.Instance.isOtherBase)
                    {
                        // Own base: consume the stock.
                        if (!statueItemNum.ContainsKey(record.statueId))
                        {
                            continue;
                        }
                        statueItemNum[record.statueId] = statueItemNum[record.statueId] - 1;

                        if (record.pedestalId > 0)
                        {
                            if (!pedestalsNum.ContainsKey(record.pedestalId))
                            {
                                continue; // shipped quirk: the statue count stays lowered
                            }
                            pedestalsNum[record.pedestalId] = pedestalsNum[record.pedestalId] - 1;
                        }
                    }

                    global::Dpr.SecretBase.StatueEffectData statue = masterData.GetStatueEffectData(record.statueId);
                    statueModelLoader.AppendRequest(statue, (global::UnityEngine.GameObject model) =>
                    {
                        loaded.Add((record, statue, model));
                    });
                }

                // All load callbacks done, then the pedestal list (null -> one-frame wait).
                yield return statueModelLoader.DispatchRequests();
                yield return pedestalLoadOperation;

                global::SmartPoint.AssetAssistant.AssetBundleCache cache = pedestalLoadOperation.assetBundleRequest.cache;
                PedestalModels = (cache.loadedFirstAsset as global::PedestalList).assets;
                global::SmartPoint.AssetAssistant.AssetBundleCache.ReleaseFromAssetBundleChache(cache, false);
                pedestalLoadOperation = null;

                // Placement in callback order.
                foreach ((global::Dpr.SecretBase.StatueItemData, global::Dpr.SecretBase.StatueEffectData, global::UnityEngine.GameObject) entry in loaded)
                {
                    global::Dpr.SecretBase.StatueItemData placed = entry.Item1;
                    global::XLSXContent.Pedestal.SheetInfo pedestalRow = System.Linq.Enumerable.FirstOrDefault(
                        masterData.PedestalData.Info,
                        (global::XLSXContent.Pedestal.SheetInfo row) => placed.pedestalId == row.pedestalId);

                    global::Dpr.SecretBase.PlacementData placement = new global::Dpr.SecretBase.PlacementData(
                        entry.Item3, placed, entry.Item2, pedestalRow, masterData.GetStatueRect(placed),
                        placementManager.PlacementCursor, true, placementManager.StatueRoot);
                    global::Dpr.SecretBase.SecretBaseSaveDataWork.placementData.Add(placement);
                }

                statueModelLoader.UnloadHistories();
            }

            // Fallback: no saved statues (parameter still set).
            if (pedestalLoadOperation != null)
            {
                yield return pedestalLoadOperation;

                global::SmartPoint.AssetAssistant.AssetBundleCache cache = pedestalLoadOperation.assetBundleRequest.cache;
                PedestalModels = (cache.loadedFirstAsset as global::PedestalList).assets;
                global::SmartPoint.AssetAssistant.AssetBundleCache.ReleaseFromAssetBundleChache(cache, false);
            }

            IconListUpdate();
        }

        /// <summary>Fills the statue select window (one frame pause after the 1st, 9th, 17th ... added entry), then sorts and lays out.</summary>
        public System.Collections.IEnumerator StatueItemOperation(System.Collections.Generic.List<global::Dpr.SecretBase.StatueEffectData> effectDatas)
        {
            int added = 0;
            foreach (global::Dpr.SecretBase.StatueEffectData effectData in effectDatas)
            {
                if (!statueItemNum.ContainsKey(effectData.statueId))
                {
                    continue; // no stock entry: skipped, no pause
                }

                AddStatueWindowItem(effectData);

                int before = added;
                added++;
                if (before % 8 == 0)
                {
                    yield return null;
                }
            }

            statueSelectWindow.SortIcon(IsStatueMax());
            yield return null;
            IconListUpdate();
            statueSelectWindow.PreBuildLayout();
        }
    }
}
