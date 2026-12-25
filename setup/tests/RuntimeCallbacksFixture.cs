// Authored startup metadata and install payload, never game code.
using System;
using System.IO;
using UnityEngine;

namespace OwnedCallbacks
{
    public static class Outer
    {
        public static class Inner
        {
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Subsystem() => Record("subsystem");
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
            static void Assemblies() => Record("assemblies");
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
            static void Splash() => Record("splash");
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
            static void Before() => Record("before");
            [RuntimeInitializeOnLoadMethod]
            static void After() => Record("after");
            static void Record(string phase)
            {
                string path = Environment.GetEnvironmentVariable("LUSTRE_OWNED_CALLBACK_LOG");
                if (path != null) File.AppendAllText(path, phase + "\n");
            }
        }
    }
}
