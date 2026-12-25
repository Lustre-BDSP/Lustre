#if !SWITCH
// Luminescent Platinum support: the switch.
// One player serves the unmodded game and Luminescent Platinum 2.2F. Lumi is on when the game chosen at start is the imported
// Luminescent mod (PcPlatform.PcMods: the player's own 2.2F download, converted on import), or - a development build - when
// the setup of a project whose dump carries the Luminescent layer (setup/stages/check.py, config dump_layers) wrote
// StreamingAssets/Lustre/layers.txt, one layer name a line. The Lumi
// code (first ported from uDPRE's Luminescent pack, then checked against the mod's own source, github.com/SaltContainer/
// Luminescent a8b0bf44, MIT - see each file's header and THIRD_PARTY.md) runs only when that file names
// Luminescent; every hook in the game's classes asks LumiMode.On first, so the unmodded game behaves exactly as before.
// Its saves are kept apart: through the mod, in <user>/luminescent/nn (PcMods.SaveRoot); a development build, by the project's
// company name (DefaultCompanyLumi, as uDPRE does).
using System;
using System.IO;
using UnityEngine;

namespace Lumi
{
    public static class LumiMode
    {
        public const string MarkerPath = "Lustre/layers.txt";
        static int _on = -1;

        public static bool On
        {
            get
            {
                if (_on < 0)
                    _on = Detect() ? 1 : 0;
                return _on == 1;
            }
        }

        static bool Detect()
        {
            // the game chosen at start is Luminescent Platinum (its mod imported: PcPlatform.PcMods)
            if (PcPlatform.PcMods.CodeOn("Luminescent"))
            {
                PcPlatform.PcConfig.Log("Luminescent Platinum mode (the game mod " + PcPlatform.PcMods.GameMod.Label + ")");
                return true;
            }
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, MarkerPath);
                if (!File.Exists(path))
                    return false;
                foreach (var line in File.ReadAllLines(path))
                {
                    if (line.Trim().StartsWith("Luminescent", StringComparison.OrdinalIgnoreCase))
                    {
                        PcPlatform.PcConfig.Log("Luminescent Platinum mode (" + line.Trim() + ")");
                        return true;
                    }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Lumi] " + MarkerPath + ": " + e.Message);
            }
            return false;
        }
    }
}
#endif
