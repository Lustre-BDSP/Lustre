// Authored setup entry controls: no game, player or purchased code is loaded.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Lustre.Editor.Setup;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

public static class UnitySetupEditorFixture
{
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static object Field(LustreSetupWindow window, string name) => typeof(LustreSetupWindow)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);

    public static void Verify()
    {
        try
        {
            string active = Directory.GetCurrentDirectory();
            string target = Environment.GetEnvironmentVariable("LUSTRE_SETUP_TARGET") ?? throw new Exception("Missing target");
            string marker = Path.Combine(active, ".lustre-setup-editor.json"), original = File.ReadAllText(marker);
            Require(SetupConfiguration.ResolveTargetProject(active) == target, "Setup targets the starter instead of the checkout");
            var compiled = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
            Require(compiled.Single(a => a.name == "Lustre.Setup.Editor").sourceFiles.Length == 3 &&
                compiled.SelectMany(a => a.sourceFiles).Count(f => Path.GetFullPath(f).StartsWith(Path.GetFullPath("Assets") + Path.DirectorySeparatorChar)) == 3 &&
                compiled.All(a => a.name == "Lustre.Setup.Editor" || a.name.StartsWith("Unity.Sysroot") || a.name.StartsWith("Unity.Toolchain")),
                "Unexpected setup compiler inputs");
            var loaded = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).ToArray();
            Require(!new[] { "Assembly-CSharp", "Lustre.Player", "AkWwise", "DOTween", "DOTweenPro" }.Any(loaded.Contains),
                "Game/player/vendor code loaded in the setup project");
            try
            {
                foreach (string invalid in new[] { "[]", "{\"Format\":\"1\"}", "{\"Format\":1,\"ProjectRoot\":\"\"}",
                    "{\"Format\":1,\"ProjectRoot\":\"relative\"}", "{\"Format\":1,\"ProjectRoot\":\"/missing-checkout\"}" })
                {
                    File.WriteAllText(marker, invalid);
                    bool refused = false;
                    try { SetupConfiguration.ResolveTargetProject(active); }
                    catch (InvalidDataException) { refused = true; }
                    Require(refused, "Invalid marker accepted: " + invalid);
                }
                LustreSetupWindow.ShowSetup();
                var broken = Resources.FindObjectsOfTypeAll<LustreSetupWindow>().Single();
                Require(Field(broken, "values") == null && ((string)Field(broken, "error")).Contains("target checkout"),
                    "Invalid target must show a usable error window");
                broken.Close();
            }
            finally { File.WriteAllText(marker, original); }

            LustreSetupWindow.ShowSetup();
            var window = Resources.FindObjectsOfTypeAll<LustreSetupWindow>().Single();
            Require(window.titleContent.text == "Lustre Setup", "Setup window did not open");
            var values = (Dictionary<string, string>)Field(window, "values");
            Require(values != null && values["work"] == Path.Combine(target, "SetupWork"), "Wrong default work folder");
            string command = SetupConfiguration.Command(target, values, false, "", "", "");
            Require(command.Contains(Path.Combine(target, "setup.sh")) && !command.Contains(Path.Combine(active, "setup.sh")), "Wrong command target");
            string config = Environment.GetEnvironmentVariable("BDSP_SETUP_CONFIG");
            Require(!File.Exists(config), "Opening the setup window wrote configuration");
            window.Close();

            string authored = Path.Combine(active, "..", "authored-config.json");
            File.WriteAllText(authored, "{\"custom\":{\"keep\":42},\"dump\":\"old\"}");
            var settings = SetupConfiguration.Load(authored);
            settings["dump"] = "fixture folder with 'quotes'";
            SetupConfiguration.Save(authored, settings);
            using (var parsed = JsonDocument.Parse(File.ReadAllText(authored)))
                Require(parsed.RootElement.GetProperty("custom").GetProperty("keep").GetInt32() == 42 &&
                    parsed.RootElement.GetProperty("dump").GetString() == settings["dump"], "Local settings lost unrelated options");
            string stub = Environment.GetEnvironmentVariable("LUSTRE_SETUP_STUB_TARGET") ?? throw new Exception("Missing authored setup target");
            try
            {
                File.WriteAllText(marker, JsonSerializer.Serialize(new { Format = 1, ProjectRoot = stub }));
                LustreSetupWindow.ShowSetup();
                window = Resources.FindObjectsOfTypeAll<LustreSetupWindow>().Single();
                values = (Dictionary<string, string>)Field(window, "values");
                values["dump"] = values["wwise"] = Path.Combine(stub, "local inputs");
                values["unity"] = values["assetripper"] = Environment.GetEnvironmentVariable("LUSTRE_SETUP_STUB_TOOL");
                values["dotween_pro"] = values["dotween"] = "";
                // Verify a missing input keeps the window open and writes no request.
                values["dump"] += "-missing";
                var prepare = typeof(LustreSetupWindow).GetMethod("PrepareHandoff", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(!(bool)prepare.Invoke(window, null), "Missing local inputs accepted");
                Require(!File.Exists(Environment.GetEnvironmentVariable("LUSTRE_SETUP_HANDOFF_PATH")), "Bad inputs wrote a setup request");
                values["dump"] = Path.Combine(stub, "local inputs");
                Require((bool)prepare.Invoke(window, null), "Could not prepare explicit setup request: " + Field(window, "error"));
                Require(!File.Exists(Path.Combine(stub, "ran.json")), "Setup started while its Editor is still running");
                window.Close();
            }
            finally { File.WriteAllText(marker, original); }
            UnityEngine.Debug.Log("SETUP_EDITOR_ENTRY_PASS actual window; isolated compiler inputs; checkout paths; invalid marker error; preserved settings; no automatic process");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { UnityEngine.Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
