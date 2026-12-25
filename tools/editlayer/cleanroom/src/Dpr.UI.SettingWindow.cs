// Clean-room implementation (pilot 2, batch 3). Written from specs/Dpr.UI.SettingWindow.InitializeSettings.spec.md and
// interface/Dpr.UI.SettingWindow.interface.md only.
using System.Collections.Generic;

namespace Dpr.UI
{
    public partial class SettingWindow
    {
        private void InitializeSettings()
        {
            // Ours: the multiplayer mode of this window resets only the multiplayer settings.
            if (global::PcPlatform.PcMultiplayerOptions.Active)
            {
                global::PcPlatform.PcMultiplayerOptions.ResetToDefault();
                return;
            }

            global::ConfigWork.Reset(ref _tempConfig);
            PlayerWork.config = _tempConfig;

            // Ours: the rows of every options page (the game: the window's current rows).
            List<SettingMenuItem> rows = global::PcPlatform.PcOptionsPages.AllOr(_activeItems);
            for (int i = 0; i < rows.Count; i++)
            {
                SettingMenuItem item = rows[i];
                if (item.isPcRow)
                    continue;
                item.SetSelectIndex(_tempConfig.GetValue(item.configId), true, true);
            }

            // Ours, last: the PC display / controls settings back to their defaults.
            global::PcPlatform.PcDisplayOptions.ResetToDefault();
        }
    }
}
