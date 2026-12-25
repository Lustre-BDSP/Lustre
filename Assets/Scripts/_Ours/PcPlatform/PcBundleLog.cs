#if !SWITCH
// PC platform layer: which AssetBundles a run loads.
// settings.ini / --set bundle_log=1 logs every bundle the game's AssetManager loads, once, as "[PcPlatform] bundle: <name>".
// The test runner collects them to build only those bundles (+ their dependencies) while iterating - a subset build
// (setup/stages/winbuild_plan.py --subset) takes minutes where the full 13,651-bundle build takes the better part of an hour.
using System.Collections.Generic;

namespace PcPlatform
{
    public static class PcBundleLog
    {
        static int on = -1;
        static readonly HashSet<string> seen = new HashSet<string>();

        public static void Loaded(string name)
        {
            if (on < 0)
            {
                string v = PcSettingsIni.Get("bundle_log");
                on = v != null && v.Trim() == "1" ? 1 : 0;
            }
            if (on == 1 && name != null && seen.Add(name))
                PcConfig.Log("bundle: " + name);
        }
    }
}
#endif
