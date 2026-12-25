// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation (pilot 2, batch 3). Written from specs/SmartPoint.AssetAssistant.AssetManager.cachePath.spec.md and
// interface/SmartPoint.AssetAssistant.AssetManager.interface.md only.
using System.IO;

namespace SmartPoint.AssetAssistant
{
    public partial class AssetManager
    {
        public static string cachePath
        {
            get
            {
                // Ours: the player's own user folder (the game: the persistent-data path).
                if (_cacheEnabled)
                    return global::PcPlatform.PcPaths.UserDir + global::PcPlatform.PcGameText.Lit(454);

                // Ours: the converted data folder (the game: Unity's streaming-assets path).
                if (StartupSettings.assetBundleTarget == AssetBundleTarget.StreamingAssets)
                    return global::PcPlatform.PcData.StreamingAssets + global::PcPlatform.PcGameText.Lit(451);

                string targetUri = StartupSettings.assetBundleTargetURI;
                if (string.IsNullOrEmpty(targetUri))
                    return Directory.GetCurrentDirectory() + global::PcPlatform.PcGameText.Lit(452) + StartupSettings.platformName;

                string combined = Path.Combine(targetUri, global::PcPlatform.PcGameText.Lit(453) + StartupSettings.platformName);
                if (!Path.IsPathRooted(targetUri))
                    return Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), combined));
                return combined;
            }
        }
    }
}
