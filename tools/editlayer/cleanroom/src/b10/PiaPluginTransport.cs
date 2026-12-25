// Clean-room implementation of PiaPluginTransport.SetEmulationSetting, written only from
// the clean-room batch 10 spec and its interface.

public partial class PiaPluginTransport
{
    public static global::PiaPlugin.Result SetEmulationSetting(global::PiaPluginTransport.EmulationSetting setting)
    {
        // Forwarded unchanged (null included); the native port body decides the result.
        return SetEmulationSettingNative(setting);
    }
}
