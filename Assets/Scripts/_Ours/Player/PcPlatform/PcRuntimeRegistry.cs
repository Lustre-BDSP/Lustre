#if !SWITCH && (!ENABLE_IL2CPP || UNITY_EDITOR)
// PC platform layer: native CoreCLR startup registration for code installed on first start.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AsmResolver.DotNet;

namespace PcPlatform
{
    internal static class PcRuntimeRegistry
    {
        internal sealed class Update
        {
            internal string Path, Text;
            internal bool Apply()
            {
                if (Text == null) return false;
                File.WriteAllText(Path + ".new", Text, new UTF8Encoding(false));
                File.Move(Path + ".new", Path, true);
                return true;
            }
        }

        // Read metadata only: loading this assembly here would run code in the converter's current process.
        internal static Update Prepare(string assemblyPath, string managedDir, string phasesPath = null)
        {
            var module = ModuleDefinition.FromFile(assemblyPath);
            string assemblyName = module.Assembly.Name.ToString();
            var phases = new Dictionary<string, int>(StringComparer.Ordinal);
            if (phasesPath != null)
                foreach (var line in File.ReadAllLines(phasesPath))
                {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                    var fields = line.Split('\t');
                    if (fields.Length != 3 || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int phase) ||
                        phase < 0 || phase > 4 || !phases.TryAdd(fields[0] + "::" + fields[1], phase))
                        throw new InvalidDataException("Invalid edit-layer startup phase record");
                }
            var callbacks = new List<object>();
            foreach (var type in module.GetAllTypes())
                foreach (var method in type.Methods)
                    foreach (var attr in method.CustomAttributes)
                    {
                        if (attr.Constructor?.DeclaringType?.FullName != "UnityEngine.RuntimeInitializeOnLoadMethodAttribute") continue;
                        if (!method.IsStatic || method.Signature == null || method.Signature.ParameterTypes.Count != 0 ||
                            method.Signature.ReturnType.FullName != "System.Void" || method.GenericParameters.Count != 0)
                            throw new InvalidDataException("Invalid runtime startup method in " + assemblyName);
                        int phase = 0; // The attribute's parameterless constructor means AfterSceneLoad.
                        var signature = attr.Signature ?? throw new InvalidDataException("Unreadable runtime startup attribute");
                        if (signature.FixedArguments.Count == 1)
                            phase = Convert.ToInt32(signature.FixedArguments[0].Elements.Single(), CultureInfo.InvariantCulture);
                        else if (signature.FixedArguments.Count != 0)
                            throw new InvalidDataException("Unknown runtime startup attribute constructor");
                        if (phase < 0 || phase > 4) throw new InvalidDataException("Unknown runtime startup phase " + phase);
                        var names = new Stack<string>();
                        var root = type;
                        for (var current = type; current != null; current = current.DeclaringType)
                        {
                            names.Push(current.Name.ToString());
                            root = current;
                            if (current.GenericParameters.Count != 0) throw new InvalidDataException("Generic runtime startup type");
                        }
                        string ns = root.Namespace?.ToString() ?? "", name = string.Join("/", names);
                        string key = (ns.Length == 0 ? name : ns + "." + name) + "::" + method.Name;
                        if (phases.Remove(key, out int portPhase)) phase = portPhase;
                        callbacks.Add(new Dictionary<string, object> {
                            ["assemblyName"] = assemblyName, ["nameSpace"] = ns,
                            // Native Unity names nested types with '/', as verified against a Unity-built authored fixture.
                            ["className"] = name, ["methodName"] = method.Name.ToString(),
                            ["loadTypes"] = (long)phase, ["isUnityClass"] = false
                        });
                    }
            if (phases.Count != 0) throw new InvalidDataException("An edit-layer startup method is missing from the generated code");
            string path = RegistryPath(managedDir);
            // Do not invent an empty registry when a damaged/unsupported player is missing its other startup methods.
            var document = PcConvert.Json.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
            if (document == null || !document.TryGetValue("root", out var value) || value is not List<object> entries ||
                entries.Any(e => e is not Dictionary<string, object> d || !d.TryGetValue("assemblyName", out var a) || a is not string))
                throw new InvalidDataException("Invalid native runtime startup registry");
            bool IsOurs(object entry) => (string)((Dictionary<string, object>)entry)["assemblyName"] == assemblyName;
            // Compare as sets: native ordering within one phase is unspecified. Keep an already correct registry byte-for-byte.
            string Key(object entry) => Write(entry);
            var previous = entries.Where(IsOurs).Select(Key).OrderBy(s => s, StringComparer.Ordinal);
            var next = callbacks.Select(Key).OrderBy(s => s, StringComparer.Ordinal);
            if (previous.SequenceEqual(next)) return new Update { Path = path };
            entries.RemoveAll(e => IsOurs(e));
            entries.AddRange(callbacks);
            return new Update { Path = path, Text = Write(document) + "\n" };
        }

        /// <summary>The native script assembly index (ScriptingAssemblies.json, beside the start-up registry) naming the installed
        /// assembly as a user assembly (type 16). A game-free player is built without the game assembly in it; CoreCLR still
        /// loads the DLL from Managed/, but a type named by string ("SomeType, Assembly-CSharp": the start-up settings
        /// object's initialise methods) only resolves in an indexed assembly - unindexed, the game stops in the boot scene. Null Text: already listed.</summary>
        internal static Update PrepareIndex(string assemblyPath, string managedDir)
        {
            string file = ModuleDefinition.FromFile(assemblyPath).Assembly.Name + ".dll";
            string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(RegistryPath(managedDir)), "ScriptingAssemblies.json");
            var document = PcConvert.Json.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
            if (document == null || !document.TryGetValue("names", out var n) || n is not List<object> names ||
                !document.TryGetValue("types", out var t) || t is not List<object> types || names.Count != types.Count ||
                names.Any(x => x is not string))
                throw new InvalidDataException("Invalid native script assembly index");
            int at = names.FindIndex(x => (string)x == file);
            const long UserAssembly = 16;
            if (at >= 0 && types[at] is long kind && kind == UserAssembly) return new Update { Path = path };
            if (at >= 0) types[at] = UserAssembly;
            else { names.Add(file); types.Add(UserAssembly); }
            return new Update { Path = path, Text = Write(document) + "\n" };
        }

        /// <summary>The native start-up registry of the player whose managed folder this is: <data>/RuntimeInitializeOnLoads.json
        /// beside <data>/Managed (Linux), or in the one *_Data folder beside a top-level Managed (Windows).</summary>
        internal static string RegistryPath(string managedDir)
        {
            // the running player's own data folder (Application.dataPath), not a guess among the folders beside Managed/
            string own = PcShipped.PlayerDataDir, running = own != null ? PcGameAssembly.ManagedDir() : null;
            if (running == null || System.IO.Path.GetFullPath(managedDir) != System.IO.Path.GetFullPath(running)) own = null;      // (else another app: --for-app, PcMacApp)
            if (own != null)
            {
                string registry = System.IO.Path.Combine(own, "RuntimeInitializeOnLoads.json");
                if (!File.Exists(registry)) throw new InvalidDataException("The player has no native runtime startup registry");
                return registry;
            }
            // (no running player: tools and tests) beside Managed/ (Linux), else the one *_Data folder (the Windows layout)
            string parent = Directory.GetParent(System.IO.Path.GetFullPath(managedDir)).FullName;
            string beside = System.IO.Path.Combine(parent, "RuntimeInitializeOnLoads.json");
            if (File.Exists(beside)) return beside;
            var found = Directory.GetDirectories(parent, "*_Data").Select(d => System.IO.Path.Combine(d, "RuntimeInitializeOnLoads.json"))
                .Where(File.Exists).ToList();
            if (found.Count == 1) return found[0];
            throw new InvalidDataException(found.Count == 0 ? "The player has no native runtime startup registry"
                                                            : "The player has more than one native runtime startup registry");
        }

        // Preserve other assemblies and unknown schema fields, including nested values. No new JSON runtime dependency.
        static string Write(object value)
        {
            var text = new StringBuilder();
            void String(string s)
            {
                text.Append('"');
                foreach (char c in s)
                {
                    if (c == '"' || c == '\\') text.Append('\\').Append(c);
                    else if (c < 32) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                }
                text.Append('"');
            }
            void Value(object item)
            {
                switch (item)
                {
                    case null: text.Append("null"); break;
                    case string s: String(s); break;
                    case bool b: text.Append(b ? "true" : "false"); break;
                    case long n: text.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                    case double n: text.Append(n.ToString("R", CultureInfo.InvariantCulture)); break;
                    case Dictionary<string, object> d:
                        text.Append('{'); bool firstField = true;
                        foreach (var field in d.OrderBy(p => p.Key, StringComparer.Ordinal))
                        {
                            if (!firstField) text.Append(','); firstField = false;
                            String(field.Key); text.Append(':'); Value(field.Value);
                        }
                        text.Append('}'); break;
                    case List<object> list:
                        text.Append('['); bool firstItem = true;
                        foreach (var element in list) { if (!firstItem) text.Append(','); firstItem = false; Value(element); }
                        text.Append(']'); break;
                    default: throw new InvalidDataException("Unsupported JSON value in runtime startup registry");
                }
            }
            Value(value);
            return text.ToString();
        }
    }
}
#endif
