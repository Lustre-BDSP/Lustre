// Clean-room implementation of PiaPlugin's managed wrappers around its native counterparts, written only from
// the clean-room batch 10 spec and its interface.
// The *Native counterparts already exist in the host (port bodies, edit layer replace_native); they are only called here.

public partial class PiaPlugin
{
    public static global::PiaPlugin.Result InitializeFramework(global::PiaPlugin.InitializeFrameworkSetting setting)
    {
        // Framework helper is the outer scope, trace-flag helper the inner one: disposed trace-flag first, then framework.
        using (global::PiaPlugin.InitializeFrameworkSettingNative settingNative = new global::PiaPlugin.InitializeFrameworkSettingNative(setting))
        using (global::PiaPlugin.TraceFlagSettingNative traceFlagsNative = new global::PiaPlugin.TraceFlagSettingNative(setting.traceFlags))
        {
            return InitializeFrameworkNative(settingNative, traceFlagsNative);
        }
    }

    public static global::PiaPlugin.Result RegisterInitializeInternetSetting(global::PiaPlugin.InitializeInternetSetting setting)
    {
        using (global::PiaPlugin.InitializeInternetSettingNative settingNative = new global::PiaPlugin.InitializeInternetSettingNative(setting))
        {
            return RegisterInitializeInternetSettingNative(settingNative);
        }
    }

    public static global::PiaPlugin.Result RegisterInitializeLocalSetting(global::PiaPlugin.InitializeLocalSetting setting)
    {
        return RegisterInitializeLocalSettingNative(setting);
    }

    public static global::PiaPlugin.Result RegisterInitializeTransportSetting(global::PiaPlugin.InitializeTransportSetting setting)
    {
        return RegisterInitializeTransportSettingNative(setting);
    }

    public static global::PiaPlugin.Result RegisterInitializeSessionSetting(global::PiaPlugin.InitializeSessionSetting setting)
    {
        return RegisterInitializeSessionSettingNative(setting);
    }

    public static global::PiaPlugin.Result RegisterStartupNetworkSetting(global::PiaPlugin.StartupNetworkSetting setting)
    {
        return RegisterStartupNetworkSettingNative(setting);
    }

    public static global::PiaPlugin.Result RegisterStartupSessionSetting(global::PiaPlugin.StartupSessionSetting setting, global::PiaPlugin.PlayerInfo[] playerInfo)
    {
        // Player helpers first (index order), then the setting helper. Shipped quirk: player helpers created before an
        // exception (null element, null setting, throwing native) are not disposed.
        global::PiaPlugin.PlayerInfoNative[] playerInfoNative = new global::PiaPlugin.PlayerInfoNative[playerInfo.Length];
        for (int i = 0; i < playerInfo.Length; i++)
        {
            playerInfoNative[i] = new global::PiaPlugin.PlayerInfoNative(playerInfo[i]);
        }

        global::PiaPlugin.Result result;
        using (global::PiaPlugin.StartupSessionSettingNative settingNative = new global::PiaPlugin.StartupSessionSettingNative(setting))
        {
            result = RegisterStartupSessionSettingNative(settingNative, playerInfoNative, playerInfo.Length);

            // Shipped disposes a copy of each struct element (foreach iteration variable); same effect.
            foreach (global::PiaPlugin.PlayerInfoNative info in playerInfoNative)
            {
                info.Dispose();
            }
        }
        return result;
    }

    public static global::PiaPlugin.Result RegisterJoinRandomSessionSetting(global::PiaPlugin.JoinRandomSessionSetting setting)
    {
        global::PiaPlugin.Result result;
        using (global::PiaPluginSession.CreateSessionSettingNative createSessionSettingNative = new global::PiaPluginSession.CreateSessionSettingNative(setting.createSessionSetting))
        {
            // Shipped quirk: criteria helpers created before an exception (null element, throwing native) are not disposed.
            global::PiaPluginSession.SessionSearchCriteriaNative[] criteriaNative = new global::PiaPluginSession.SessionSearchCriteriaNative[setting.sessionSearchCriteriaList.Length];
            for (int i = 0; i < criteriaNative.Length; i++)
            {
                criteriaNative[i] = new global::PiaPluginSession.SessionSearchCriteriaNative(setting.sessionSearchCriteriaList[i]);
            }

            result = RegisterJoinRandomSessionSettingNative(createSessionSettingNative, criteriaNative, criteriaNative.Length,
                setting.isMyBlockListUsed, setting.isOthersBlockListUsed, setting.isUniqueKeywordEnabled);

            // Shipped disposes a copy of each struct element (foreach iteration variable); same effect.
            foreach (global::PiaPluginSession.SessionSearchCriteriaNative criteria in criteriaNative)
            {
                criteria.Dispose();
            }
        }
        return result;
    }

    public static global::PiaPlugin.Result HandleErrorAsync(global::PiaPlugin.Result result)
    {
        return HandleErrorAsyncNative(result);
    }
}
