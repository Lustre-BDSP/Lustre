#if !SWITCH
// PC platform layer: .NET runtime settings the player needs before anything else runs.
//
// Unity 7000's IL2CPP player has no resources for the .NET runtime's own messages: an exception whose message the runtime
// looks up (KeyNotFoundException, ArgumentException, ...) recursed through the resource lookup ("Encountered infinite
// recursion while looking up resource 'MissingManifestResource_NoNeutralAsm' in System.Private.CoreLib") and the game died
// with SIGILL - even where the game catches the exception. .NET's own switch for runtimes without those resources makes the
// messages their resource keys instead (e.g. "Arg_KeyNotFoundWithKey, 1"). settings.ini resource_keys=0 turns it off
// (tests: proves the crash; PcTest "throwbcl").
using System;
using UnityEngine;

namespace PcPlatform
{
    public static class PcRuntime
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResourceKeys()
        {
            if (PcSettingsIni.Get("resource_keys") == "0")
                return;
            AppContext.SetSwitch("System.Resources.UseSystemResourceKeys", true);
        }
    }
}
#endif
