// Authored engine inventory controls; no game code, purchased components or downloaded packages.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Lustre.Editor.Setup;
using UnityEditor;
using UnityEngine;

public static class UnityScriptInventoryFixture
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    public static void Compiled()
    {
        try
        {
            foreach (var name in new[] { "Assembly-CSharp", "LustreFixture.Extra" })
                Need(File.Exists("Library/ScriptAssemblies/" + name + ".dll"), "The fixture's sources did not compile: " + name);
            UnityEngine.Debug.Log("SCRIPT_SOURCE_COMPILED");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void VerifyCatalog()
    {
        try
        {
            Need(!Directory.Exists("Assets/Scripts") && !Directory.Exists("Assets/ExternalVendor"), "Plugin control contains restored sources");
            Assembly.Load("LustreFixture.Extra"); // Authored script-free metadata fixture only.
            var catalog = GeneratedScriptInventory.CaptureCatalog(new[] { "Assets/Generated/Assembly-CSharp.dll", "Assets/Generated/LustreFixture.Extra.dll" });
            // Unity 7000.0.0a23 adds module/type-registry and embedded-data types: metadata-only inspection counts
            // ten in Assembly-CSharp (including our nested runtime component) and six in Extra.
            Need(catalog.TypeCount == 16 && catalog.ScriptCount == 2 && catalog.Errors.Count == 0,
                "DLL metadata totals differ: types=" + catalog.TypeCount + " scripts=" + catalog.ScriptCount + " errors=" + catalog.Errors.Count);
            Need(catalog.UnboundScripts.Count == 1 && catalog.UnboundScripts[0].Name == "RuntimeOnlyChild",
                "Nested runtime MonoScript must be reported without an invented binding");
            Need(catalog.Scripts.Select(s => s.Type).OrderBy(s => s).SequenceEqual(new[] { "InventoryFixture.ExternalTween", "InventoryFixture.MainBehaviour" }), "Wrong DLL script types");
            string guid = AssetDatabase.AssetPathToGUID("Assets/Generated/Assembly-CSharp.dll");
            Need(catalog.ProjectRoot == Directory.GetCurrentDirectory() && catalog.Plugins.Count == 2 &&
                 catalog.Plugins.All(p => p.Sha256.Length == 64 && p.Guid.Length == 32), "DLL catalog has no project/input provenance");
            Need(catalog.Scripts.All(s => s.Guid == guid && s.FileId != 11500000 && s.FileId != 0), "Catalog invented source-script identifiers");
            Need(catalog.UnboundScripts[0].Guid == guid && catalog.UnboundScripts[0].FileId != 0,
                "Unbound nested MonoScript lost its actual importer identity");
            UnityEngine.Debug.Log("SCRIPT_DLL_INVENTORY_PASS actual imported type/GUID/fileID catalog, nested unbound entry, script-free assembly counted, no runtime sources");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
