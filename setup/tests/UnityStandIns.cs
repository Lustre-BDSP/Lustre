#nullable disable
// What the owned install and cache code touches of UnityEngine.CoreModule, for a run without Unity (run_runtime_install.py): the real
// assembly's calls need the engine around them. The numbers are Unity's own.
namespace UnityEngine
{
    public enum RuntimePlatform { OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7, IPhonePlayer = 8, Android = 11, LinuxPlayer = 13, LinuxEditor = 16 }
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
    public enum LogType { Error, Assert, Warning, Log, Exception }
    public static class Application
    {
        public static RuntimePlatform platform => RuntimePlatform.LinuxPlayer;
        public static bool isMobilePlatform => false;
        public static string dataPath => System.IO.Path.Combine(System.AppContext.BaseDirectory, "no player");
        public static string streamingAssetsPath => System.IO.Path.Combine(dataPath, "StreamingAssets");
        public static string persistentDataPath => System.IO.Path.Combine(dataPath, "persistent");
        public static string buildGUID => "";
        public static string identifier => "";
        public static string version => "0";
    }
    public static class Debug
    {
        public static void Log(object message) => System.Console.WriteLine("log: " + message);
        public static void LogWarning(object message) => System.Console.WriteLine("warning: " + message);
        public static void LogError(object message) => System.Console.WriteLine("error: " + message);
        public static void LogException(System.Exception e) => System.Console.WriteLine("exception: " + e);
    }
    public class Object { }
    public class Component : Object { }
    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour { }
    public class ScriptableObject : Object { }
    public class Shader : Object { }
    public class AsyncOperation { }
    public class ResourceRequest : AsyncOperation { }
    public class ResourcesAPI
    {
        public static ResourcesAPI overrideAPI { get; set; }
        protected internal virtual Object[] FindObjectsOfTypeAll(System.Type type) => null;
        protected internal virtual Shader FindShaderByName(string name) => null;
        protected internal virtual Object Load(string path, System.Type type) => null;
        protected internal virtual Object[] LoadAll(string path, System.Type type) => null;
        protected internal virtual ResourceRequest LoadAsync(string path, System.Type type) => null;
        protected internal virtual void UnloadAsset(Object asset) { }
    }
}
