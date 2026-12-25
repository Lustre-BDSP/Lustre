// Owned managed fixture: these empty API doubles isolate the two production Editor lookup wrappers; no game code is used.
using System;
using System.IO;
using System.Reflection;

namespace SmartPoint.AssetAssistant
{
    public interface IUnityEditorProxy { }
    public class Sequencer { }
}

static class EditorProxyChecks
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static void MissingFile(Func<Assembly> lookup)
    {
        try { lookup(); }
        catch (FileNotFoundException) { return; }
        throw new Exception("Missing legacy files must still fail when no compatible loaded proxy exists");
    }

    static void Main(string[] args)
    {
        var fallbackPath = Path.GetFullPath(args[0]);
        Assembly.LoadFile(Path.GetFullPath(args[1])); // Same full proxy name, deliberately incompatible interface.
        MissingFile(() => SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_lib("missing-proxy.dll"));
        MissingFile(() => SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_rel("missing-proxy.dll"));
        Require(SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_lib(fallbackPath).GetName().Name == "fallback",
            "Legacy absolute file fallback changed or selected an incompatible proxy");
        Require(SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_rel(Uri.EscapeDataString(fallbackPath)).GetName().Name == "fallback",
            "Legacy escaped URI fallback changed or selected an incompatible proxy");
        var proxy = Assembly.LoadFile(Path.GetFullPath(args[2]));
        Require(SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_lib("missing-proxy.dll") == proxy,
            "Library lookup did not select the compatible proxy's loaded assembly");
        Require(SmartPoint.AssetAssistant.patch_Sequencer.EditorProxy__m085_rel("missing-proxy.dll") == proxy,
            "URI lookup did not select the compatible proxy's loaded assembly");
        Console.WriteLine("EDITOR_PROXY_CHECKS_PASS both loaded-proxy branches; incompatible interface ignored; file/escaped URI fallback and missing-file failures preserved");
    }
}
