// The game's side of PcMods: the bundles the data mods in use add (PcMods.AddedBundles) go into the game's asset manifest
// (Dpr.bin), which the game needs to find a bundle and its dependencies; the ones the manifest has stay as they are.
// Separate from PcMods because it uses the game's manifest types: PcMods is part of the player's own assembly, which never
// references game code (docs/PLAYER_PACKAGING.md 1a); this file is compiled with the game.
using System.Collections.Generic;

namespace PcPlatform
{
    public static class PcModsBundles
    {
        /// <summary>Called once the manifest is loaded (AssetManager.SetupOperation).</summary>
        public static void AddBundleRecords(SmartPoint.AssetAssistant.AssetBundleDownloadManifest manifest)
        {
            if (manifest == null) return;
            var add = new List<SmartPoint.AssetAssistant.AssetBundleRecord>();
            foreach (var b in PcMods.AddedBundles())
            {
                if (manifest.IsExist(b.Name)) continue;
                add.Add(new SmartPoint.AssetAssistant.AssetBundleRecord
                {
                    projectName = b.Project,
                    assetBundleName = b.Name,
                    allDependencies = b.Dependencies,
                    assetPaths = b.Assets,
                    size = b.Size,
                    lastWriteTime = b.LastWriteTime,
                });
            }
            if (add.Count > 0)
                UnityEngine.Debug.Log("[PcPlatform] mods: bundles added to the manifest: " + manifest.PcAddMissing(add) + " of " + add.Count);
        }
    }
}
