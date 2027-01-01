// Lustre Editor tooling: the private catalog of the generated DLLs' MonoScripts, from Unity's actual import data
// (setup/generated_editor.py binds the project's script references with it).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Lustre.Editor.Setup
{
    public static class GeneratedScriptInventory
    {
        [Serializable] public sealed class ScriptRow
        {
            public string Assembly, Type, Guid;
            public long FileId;
        }
        [Serializable] public sealed class Catalog
        {
            public string ProjectRoot = Directory.GetCurrentDirectory();
            public List<PluginRow> Plugins = new List<PluginRow>();
            public int TypeCount, ScriptCount;
            public List<ScriptRow> Scripts = new List<ScriptRow>();
            public List<ScriptRow> SourceScripts = new List<ScriptRow>();
            public List<UnboundScript> UnboundScripts = new List<UnboundScript>();
            public List<string> Errors = new List<string>();
        }
        [Serializable] public sealed class PluginRow
        {
            public string Path, Guid, Assembly, Sha256;
        }
        [Serializable] public sealed class UnboundScript
        {
            public string Path, Name, Guid;
            public long FileId;
        }

        public static Catalog CaptureCatalog(string[] pluginPaths)
        {
            if (pluginPaths == null || pluginPaths.Length == 0) throw new ArgumentException("Select imported DLL assets");
            if (EditorApplication.isCompiling) throw new InvalidOperationException("Wait for script compilation before taking a catalog");
            var result = new Catalog();
            var assemblies = new HashSet<System.Reflection.Assembly>();
            var types = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in pluginPaths.Distinct(StringComparer.Ordinal))
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                    throw new ArgumentException("Not an imported DLL asset: " + path);
                string name = System.Reflection.AssemblyName.GetAssemblyName(Path.GetFullPath(path)).Name;
                var loaded = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies().Concat(AppDomain.CurrentDomain.GetAssemblies())
                    .Distinct().Where(a => a.GetName().Name == name).ToArray();
                if (loaded.Length != 1) throw new InvalidOperationException("Selected DLL is not uniquely loaded in the Editor: " + path);
                result.Plugins.Add(new PluginRow { Path = path, Guid = AssetDatabase.AssetPathToGUID(path), Assembly = name,
                    Sha256 = Hash(path) });
                assemblies.Add(loaded[0]);
                foreach (var script in AssetDatabase.LoadAllAssetsAtPath(path).OfType<MonoScript>())
                {
                    var type = script.GetClass();
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long id) || id == 0 ||
                        !System.Guid.TryParseExact(guid, "N", out _))
                        throw new InvalidOperationException("Missing DLL MonoScript identity: " + path);
                    // Unity also exposes unbound sub-assets for nested runtime components. Do not invent their type or fileID.
                    // Keep them visible; the required top-level components below must still resolve, and migration must refuse
                    // any source reference with no unique resolved destination.
                    if (type == null)
                    {
                        result.UnboundScripts.Add(new UnboundScript { Path = path, Name = script.name, Guid = guid, FileId = id });
                        continue;
                    }
                    if (!types.Add(type.FullName)) throw new InvalidOperationException("Ambiguous DLL MonoScript type: " + type.FullName);
                    if (type.Assembly != loaded[0]) throw new InvalidOperationException("DLL MonoScript resolves to another assembly: " + path);
                    result.Scripts.Add(new ScriptRow { Assembly = type.Assembly.GetName().Name, Type = type.FullName, Guid = guid, FileId = id });
                }
            }
            if (result.Scripts.Count == 0) throw new InvalidOperationException("Selected DLLs supplied no MonoScripts");
            var allTypes = assemblies.SelectMany(a => a.GetTypes()).ToArray();
            foreach (var type in allTypes.Where(t => !t.IsAbstract && !t.IsNested && !t.ContainsGenericParameters &&
                         (typeof(MonoBehaviour).IsAssignableFrom(t) || typeof(ScriptableObject).IsAssignableFrom(t))))
                if (!types.Contains(type.FullName)) throw new InvalidOperationException("Missing required DLL component binding: " + type.FullName);
            result.TypeCount = allTypes.Length;
            result.ScriptCount = result.Scripts.Count;
            return result;
        }

        public static void ExportCatalog()
        {
            var paths = (Environment.GetEnvironmentVariable("LUSTRE_PLUGIN_PATHS") ?? "Assets/LustreGenerated/Assembly-CSharp.dll")
                .Split(';').Select(s => s.Trim()).ToArray();
            var catalog = CaptureCatalog(paths);
            var sources = (Environment.GetEnvironmentVariable("LUSTRE_SOURCE_SCRIPT_PATHS") ?? "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries);
            foreach (string path in sources)
            {
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                var type = script != null ? script.GetClass() : null;
                if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type) ||
                    !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long id) || id != 11500000)
                    throw new InvalidOperationException("Missing source MonoBehaviour binding: " + path);
                catalog.SourceScripts.Add(new ScriptRow { Assembly = type.Assembly.GetName().Name, Type = type.FullName,
                    Guid = guid, FileId = id });
            }
            WritePrivate(Environment.GetEnvironmentVariable("LUSTRE_SCRIPT_INVENTORY") ?? "SetupWork/generated/dll-scripts.json", catalog);
        }

        static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static string Private(string path)
        {
            string root = Path.GetFullPath("SetupWork") + Path.DirectorySeparatorChar, output = Path.GetFullPath(path);
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!output.StartsWith(root, comparison)) throw new ArgumentException("Keep inventories in the project's private SetupWork folder");
            return output;
        }

        static void WritePrivate(string path, object inventory)
        {
            string output = Private(path);
            if (File.Exists(output)) throw new IOException("Refusing to overwrite a previous script inventory: " + output);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string temp = output + "." + System.Guid.NewGuid().ToString("N") + ".new";
            try { File.WriteAllText(temp, JsonUtility.ToJson(inventory, true)); File.Move(temp, output); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            UnityEngine.Debug.Log("LUSTRE_SCRIPT_INVENTORY_WRITTEN " + output);
        }
    }
}
