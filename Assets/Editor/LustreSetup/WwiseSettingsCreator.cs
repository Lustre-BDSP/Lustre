// PC platform layer: developer setup settings made by the locally installed Wwise SDK. NOT shipped game code.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Lustre.Editor.Setup
{
    public static class WwiseSettingsCreator
    {
        const string Folder = "Assets/Wwise/ScriptableObjects/";
        static readonly string[] Names = { "AkWwiseInitializationSettings", "Mac", "Windows" };

        [Serializable] sealed class AssetRecord { public string Path, Guid; }
        [Serializable] sealed class Report { public string UnityVersion; public AssetRecord[] Assets; }
        [Serializable] sealed class Request { public string Project, Nonce; public string[] FreshAssets; }

        static Type SdkType(string name)
        {
            // This assembly also supplies the package-free setup window. Resolve the installed SDK only when invoked,
            // rather than making that window depend on AkWwise at compile time.
            var type = Type.GetType(name + ", AkWwise", throwOnError: false);
            if (type == null || type.IsAbstract || !typeof(ScriptableObject).IsAssignableFrom(type))
                throw new InvalidOperationException("The installed AkWwise SDK does not supply " + name);
            return type;
        }

        static FieldInfo ListField(Type settings, string name, Type element)
        {
            var field = settings.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field == null || field.FieldType != typeof(List<>).MakeGenericType(element))
                throw new InvalidOperationException("The installed AkWwise settings API differs: " + name);
            return field;
        }

        static ScriptableObject CreateAt(Type type, string name)
        {
            string path = Folder + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath(path, type) as ScriptableObject;
            if (asset != null) return asset;
            if (File.Exists(path)) throw new InvalidOperationException("Unexpected Wwise settings type at " + path);
            // The SDK's GetOrCreateAsset searches every folder and can select an exported game asset.
            // Instantiate the SDK type itself so its constructors supply defaults, and keep all other assets untouched.
            asset = ScriptableObject.CreateInstance(type);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static void Create()
        {
            string report = Environment.GetEnvironmentVariable("LUSTRE_WWISE_SETTINGS_REPORT");
            if (string.IsNullOrEmpty(report) || !Path.IsPathRooted(report) || File.Exists(report))
                throw new InvalidOperationException("Select a fresh private Wwise settings report path");

            var request = JsonUtility.FromJson<Request>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(report), "request.json")));
            if (request == null || Path.GetFullPath(request.Project) != Path.GetFullPath(Path.Combine(Application.dataPath, "..")) ||
                !Guid.TryParseExact(request.Nonce, "N", out _) || request.FreshAssets == null || request.FreshAssets.Length != Names.Length)
                throw new InvalidOperationException("A fresh Wwise settings preflight for this project is required");
            for (int i = 0; i < Names.Length; i++)
                if (request.FreshAssets[i] != Folder + Names[i] + ".asset")
                    throw new InvalidOperationException("Unexpected Wwise settings preflight path");
            var settingsType = SdkType("AkWwiseInitializationSettings");
            var macType = SdkType("AkMacSettings");
            var windowsType = SdkType("AkWindowsSettings");
            var platformType = settingsType.GetNestedType("PlatformSettings", BindingFlags.Public);
            if (platformType == null || !platformType.IsAssignableFrom(macType) || !platformType.IsAssignableFrom(windowsType))
                throw new InvalidOperationException("The installed AkWwise platform settings API differs");
            var namesField = ListField(settingsType, "PlatformSettingsNameList", typeof(string));
            var settingsField = ListField(settingsType, "PlatformSettingsList", platformType);
            // The preflight proved these paths absent before the owned import. Adopt any SDK-created canonical assets only.
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var settings = CreateAt(settingsType, Names[0]);
            var mac = CreateAt(macType, "Mac");
            var windows = CreateAt(windowsType, "Windows");
            var names = namesField.GetValue(settings) as IList;
            var platforms = settingsField.GetValue(settings) as IList;
            if (names == null || platforms == null)
                throw new InvalidOperationException("The installed AkWwise settings lists are not initialized");
            names.Clear(); platforms.Clear();
            names.Add("Mac"); platforms.Add(mac);
            names.Add("Windows"); platforms.Add(windows);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            var result = new Report { UnityVersion = Application.unityVersion, Assets = new AssetRecord[Names.Length] };
            for (int i = 0; i < Names.Length; i++)
            {
                string path = Folder + Names[i] + ".asset";
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid) || !File.Exists(path))
                    throw new InvalidOperationException("SDK did not create Wwise settings: " + path);
                result.Assets[i] = new AssetRecord { Path = path, Guid = guid };
            }
            Directory.CreateDirectory(Path.GetDirectoryName(report));
            File.WriteAllText(report, JsonUtility.ToJson(result, true));
            Debug.Log("LUSTRE_WWISE_SETTINGS_CREATED " + report);
        }
    }
}
