// Authored metadata fixture; none of these callbacks may execute during grafting.
using System;
namespace AuthoredStartup
{
    public static class Callbacks
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod]
        public static void Default() => throw new Exception("Metadata inspection executed a callback");
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void AlreadyBefore() { }
        [Obsolete("Keep this unrelated attribute")]
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSplashScreen)]
        public static void Untouched() { }
        public static class Nested
        {
            [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
            public static void ExplicitDefault() { }
        }
    }
    public class InvalidCallbacks
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod] public void Instance() { }
        [UnityEngine.RuntimeInitializeOnLoadMethod] public static void Parameters(int unused) { }
        [UnityEngine.RuntimeInitializeOnLoadMethod] public static int ReturnsValue() => 1;
        [UnityEngine.RuntimeInitializeOnLoadMethod] public static void Generic<T>() { }
    }
    public class GenericOwner<T>
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod] public static void Callback() { }
    }
}
