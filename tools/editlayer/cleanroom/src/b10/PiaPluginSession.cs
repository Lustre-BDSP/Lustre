// Clean-room implementation (batch 10, c2) from specs/PiaPluginSession.*.spec.md only.
public partial class PiaPluginSession
{
    public static global::PiaPlugin.Result BrowseSessionAsync(global::PiaPluginSession.SessionSearchCriteria criteria)
    {
        using (global::PiaPluginSession.SessionSearchCriteriaNative criteriaNative = new global::PiaPluginSession.SessionSearchCriteriaNative(criteria))
        {
            return BrowseSessionAsyncNative(criteriaNative);
        }
    }

    public static global::PiaPlugin.Result CreateSessionAsync(global::PiaPluginSession.CreateSessionSetting setting)
    {
        using (global::PiaPluginSession.CreateSessionSettingNative settingNative = new global::PiaPluginSession.CreateSessionSettingNative(setting))
        {
            return CreateSessionAsyncNative(settingNative);
        }
    }

    public static global::PiaPlugin.Result JoinSessionAsync(global::PiaPluginSession.JoinSessionSetting setting)
    {
        using (global::PiaPluginSession.JoinSessionSettingNative settingNative = new global::PiaPluginSession.JoinSessionSettingNative(setting))
        {
            return JoinSessionAsyncNative(settingNative);
        }
    }

    public static global::PiaPlugin.Result UpdateSessionSettingAsync(global::PiaPluginSession.UpdateSessionSetting setting)
    {
        using (global::PiaPluginSession.UpdateSessionSettingNative settingNative = new global::PiaPluginSession.UpdateSessionSettingNative(setting))
        {
            global::PiaPlugin.DateTime startedTime = setting.GetStartedTime();
            return UpdateSessionSettingAsyncNative(settingNative, startedTime);
        }
    }

    public static global::PiaPluginSession.SessionProperty GetBrowsedSessionProperty(uint listIndex)
    {
        // Shipped: the native struct is not disposed here.
        global::PiaPluginSession.SessionPropertyNative propertyNative = GetBrowsedSessionPropertyNative(listIndex);
        return new global::PiaPluginSession.SessionProperty(propertyNative);
    }
}
