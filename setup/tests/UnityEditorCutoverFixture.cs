// Authored generated-DLL cutover integration controls. No game sources, data or purchased dependencies.
using System;
using System.IO;
using System.Linq;
using Lustre.Editor.Setup;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

public static class UnityEditorCutoverFixture
{
    static void Need(bool value, string reason) { if (!value) throw new Exception(reason); }
    static Type MainType => Type.GetType("CutoverFixture.MainBehaviour, Assembly-CSharp", true);
    static Type TweenType => Type.GetType("CutoverFixture.ExternalTween, Assembly-CSharp", true);
    const string Prefab = "Assets/Authored.prefab";
    static void Save(string name, object value)
    {
        Directory.CreateDirectory("SetupWork/cutover-fixture");
        string path = "SetupWork/cutover-fixture/" + name + ".json";
        if (File.Exists(path)) throw new IOException("Refusing previous fixture output: " + path);
        File.WriteAllText(path, JsonUtility.ToJson(value, true));
    }
    static void Run(Action body, string marker)
    {
        try { body(); UnityEngine.Debug.Log(marker); EditorApplication.Exit(0); }
        catch (Exception error) { UnityEngine.Debug.LogException(error); EditorApplication.Exit(1); }
    }

    public static void Capture() => Run(() => {
        var gameObject = new GameObject("Authored cross-source-root reference");
        var main = gameObject.AddComponent(MainType);
        var tween = gameObject.AddComponent(TweenType);
        MainType.GetField("Number").SetValue(main, 73);
        MainType.GetField("Other").SetValue(main, tween);
        TweenType.GetField("Duration").SetValue(tween, 1.75f);
        Need(PrefabUtility.SaveAsPrefabAsset(gameObject, Prefab), "Authored prefab was not saved");
        UnityEngine.Object.DestroyImmediate(gameObject);
        foreach (var name in new[] { "Assembly-CSharp", "Assembly-CSharp-firstpass" })
            Need(File.Exists("Library/ScriptAssemblies/" + name + ".dll"), "The fixture's sources did not compile: " + name);
    }, "EDITOR_CUTOVER_SOURCE_PASS");

    public static void Catalog() => Run(() => {
        var roster = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
        var files = roster.SelectMany(a => a.sourceFiles).Select(Path.GetFullPath).ToArray();
        foreach (var source in new[] { "Assets/Scripts/MainBehaviour.cs", "Assets/ExternalVendor/ExternalTween.cs",
                                      "Assets/Plugins/FixtureModules/RuntimeModule.cs" })
            Need(!files.Contains(Path.GetFullPath(source)), "Disabled source still compiles: " + source);
        foreach (var source in new[] { "Assets/Scripts/Kept/KeptBehaviour.cs", "Assets/Scripts/Wwise/KeptFacade.cs",
                                      "Assets/Plugins/FixtureModules/Editor/ModuleInspector.cs" })
            Need(files.Contains(Path.GetFullPath(source)), "Retained or moved source stopped compiling: " + source);
        Need(roster.Single(a => a.name == "Lustre.Fixture.Modules.Editor").flags.HasFlag(AssemblyFlags.EditorAssembly),
             "Retained vendor inspector is not Editor-only");
        var catalog = GeneratedScriptInventory.CaptureCatalog(new[] { "Assets/Generated/Assembly-CSharp.dll", "Assets/Generated/Assembly-CSharp-firstpass.dll" });
        Need(catalog.ScriptCount == 2 && catalog.UnboundScripts.Count == 1 && catalog.UnboundScripts[0].Name == "RuntimeOnlyChild",
             "Importer lost actual script bindings or nested runtime-only report");
        Need(catalog.Plugins.Count == 2 && catalog.ProjectRoot == Directory.GetCurrentDirectory() &&
             catalog.Plugins.All(p => p.Sha256.Length == 64 && p.Guid.Length == 32), "Importer provenance is incomplete");
        Save("catalog", catalog);
    }, "EDITOR_CUTOVER_IMPORT_PASS");

    static void CheckPrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Need(prefab, "Authored prefab did not import");
        Need(prefab.GetComponents<Component>().All(c => c), "Prefab contains a missing script");
        var main = prefab.GetComponent(MainType);
        var tween = prefab.GetComponent(TweenType);
        Need(main && tween, "Source-to-DLL component binding failed");
        Need((int)MainType.GetField("Number").GetValue(main) == 73, "Authored serialized number changed");
        Need(Math.Abs((float)TweenType.GetField("Duration").GetValue(tween) - 1.75f) < 0.0001f, "External component data changed");
        Need(MainType.GetField("Other").GetValue(main) == tween, "Cross-component reference was lost");
        Need((int)MainType.GetMethod("ModuleValue").Invoke(main, null) == 17, "Firstpass DLL dependency failed");
    }
    public static void VerifyBound() => Run(CheckPrefab, "EDITOR_CUTOVER_BINDING_PASS");
    public static void VerifyRollback() => Run(() => {
        Need(!Directory.Exists("Assets/Generated"), "Generated cutover artifacts remain");
        CheckPrefab();
    }, "EDITOR_CUTOVER_ROLLBACK_PASS");
}
