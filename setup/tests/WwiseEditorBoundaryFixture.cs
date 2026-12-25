// Authored API fixtures for the optional SDK boundary. No Wwise or game source.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

#if ENGINE_FIXTURE
namespace UnityEngine
{
    public class Object { }
    public class ScriptableObject : Object
    {
        public static ScriptableObject CreateInstance(Type type) => (ScriptableObject)Activator.CreateInstance(type);
    }
    public static class Application { public static string dataPath; public static string unityVersion => "authored-fixture"; }
    public static class Debug { public static void Log(object value) { } }
    public static class JsonUtility
    {
        public static T FromJson<T>(string text)
        {
            var value = (T)Activator.CreateInstance(typeof(T), true);
            using var json = JsonDocument.Parse(text);
            foreach (var field in typeof(T).GetFields())
            {
                var item = json.RootElement.GetProperty(field.Name);
                field.SetValue(value, field.FieldType == typeof(string) ? (object)item.GetString() : item.EnumerateArray().Select(x => x.GetString()).ToArray());
            }
            return value;
        }
        public static string ToJson(object value, bool pretty) => JsonSerializer.Serialize(value, value.GetType(), new JsonSerializerOptions { IncludeFields = true });
    }
}
namespace UnityEditor
{
    public enum ImportAssetOptions { ForceSynchronousImport }
    public static class AssetDatabase
    {
        public static readonly Dictionary<string, UnityEngine.Object> Assets = new Dictionary<string, UnityEngine.Object>();
        static readonly Dictionary<string, string> Guids = new Dictionary<string, string>();
        public static int Created, Refreshed;
        public static UnityEngine.Object LoadAssetAtPath(string path, Type type) => Assets.TryGetValue(path, out var value) && type.IsInstanceOfType(value) ? value : null;
        public static void CreateAsset(UnityEngine.Object value, string path)
        { if (File.Exists(path)) throw new IOException("fixture overwrite"); Assets.Add(path, value); File.WriteAllText(path, "authored asset"); Guids.Add(path, (++Created).ToString("x32")); }
        public static string AssetPathToGUID(string path) => Guids.TryGetValue(path, out var value) ? value : "";
        public static void Refresh(ImportAssetOptions flags) { Refreshed++; }
        public static void SaveAssets() { }
    }
    public static class EditorUtility { public static void SetDirty(UnityEngine.Object value) { } }
}
#elif SDK_FIXTURE
public class AkWwiseInitializationSettings : UnityEngine.ScriptableObject
{
    public abstract class PlatformSettings : UnityEngine.ScriptableObject { }
#if BAD_NAMES
    public List<int> PlatformSettingsNameList = new List<int>();
#else
    public List<string> PlatformSettingsNameList = new List<string> { "old fixture name" };
#endif
#if !MISSING_LIST
    public List<PlatformSettings> PlatformSettingsList =
#if NULL_LIST
        null;
#else
        new List<PlatformSettings>();
#endif
#endif
    public int AuthoredConstructorDefault = 17;
}
public class AkMacSettings : AkWwiseInitializationSettings.PlatformSettings { }
#if BAD_PLATFORM
public class AkWindowsSettings : UnityEngine.ScriptableObject { }
#else
public class AkWindowsSettings : AkWwiseInitializationSettings.PlatformSettings { }
#endif
#elif CONTROLS
public static class WwiseEditorBoundaryControls
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    public static int Main(string[] args)
    {
        string mode = args[0];
        string folder = "Assets/Wwise/ScriptableObjects/";
        string[] names = { "AkWwiseInitializationSettings", "Mac", "Windows" };
        Directory.CreateDirectory("Assets"); Directory.CreateDirectory("work");
        UnityEngine.Application.dataPath = Path.GetFullPath("Assets");
        string report = Path.GetFullPath("work/report.json");
        Environment.SetEnvironmentVariable("LUSTRE_WWISE_SETTINGS_REPORT", report);
        string[] fresh = names.Select(n => folder + n + ".asset").ToArray();
        if (mode == "wrong-request") fresh[2] = folder + "Unrelated.asset";
        File.WriteAllText("work/request.json", JsonSerializer.Serialize(new { Project = Directory.GetCurrentDirectory(), Nonce = Guid.NewGuid().ToString("N"), FreshAssets = fresh }));
        object reused = null;
        if (mode == "sdk-created" || mode == "foreign-file")
        {
            Directory.CreateDirectory(folder);
            if (mode == "foreign-file") File.WriteAllText(folder + names[0] + ".asset", "preserve unrelated bytes");
            else
            {
                foreach (string name in new[] { "AkWwiseInitializationSettings", "AkMacSettings", "AkWindowsSettings" })
                {
                    string assetName = name == "AkMacSettings" ? "Mac" : name == "AkWindowsSettings" ? "Windows" : names[0];
                    var value = UnityEngine.ScriptableObject.CreateInstance(Type.GetType(name + ", AkWwise", true));
                    UnityEditor.AssetDatabase.CreateAsset(value, folder + assetName + ".asset");
                    if (assetName == names[0]) reused = value;
                }
            }
        }
        bool success = mode == "fresh" || mode == "sdk-created";
        Exception failure = null;
        try { Lustre.Editor.Setup.WwiseSettingsCreator.Create(); } catch (Exception error) { failure = error; }
        Need(success == (failure == null), "wrong invocation verdict: " + failure);
        if (success)
        {
            Need(UnityEditor.AssetDatabase.Created == 3, "unexpected asset creation count");
            var settings = UnityEditor.AssetDatabase.Assets[folder + names[0] + ".asset"];
            if (reused != null) Need(ReferenceEquals(reused, settings), "replaced SDK-created settings");
            var type = settings.GetType();
            Need((int)type.GetField("AuthoredConstructorDefault").GetValue(settings) == 17, "lost SDK defaults");
            var labels = (IList)type.GetField("PlatformSettingsNameList").GetValue(settings);
            var platforms = (IList)type.GetField("PlatformSettingsList").GetValue(settings);
            Need(labels.Count == 2 && (string)labels[0] == "Mac" && (string)labels[1] == "Windows", "platform labels differ");
            Need(platforms.Count == 2 && ReferenceEquals(platforms[0], UnityEditor.AssetDatabase.Assets[folder + "Mac.asset"])
                && ReferenceEquals(platforms[1], UnityEditor.AssetDatabase.Assets[folder + "Windows.asset"]), "platform references differ");
            using var json = JsonDocument.Parse(File.ReadAllText(report));
            Need(json.RootElement.GetProperty("Assets").GetArrayLength() == 3, "report differs");
            Need(json.RootElement.GetProperty("Assets").EnumerateArray().Select(a => a.GetProperty("Guid").GetString()).Distinct().Count() == 3, "report identities are not distinct");
        }
        else
        {
            Need(!File.Exists(report), "failure published success report");
            if (mode != "null-list") Need(UnityEditor.AssetDatabase.Created == 0, "incompatible input created assets");
            if (mode == "foreign-file") Need(File.ReadAllText(folder + names[0] + ".asset") == "preserve unrelated bytes", "overwrote foreign asset");
            if (mode != "null-list" && mode != "foreign-file") Need(UnityEditor.AssetDatabase.Refreshed == 0, "API refusal imported assets");
        }
        Console.WriteLine("WWISE_EDITOR_BOUNDARY_PASS " + mode); return 0;
    }
}
#endif
