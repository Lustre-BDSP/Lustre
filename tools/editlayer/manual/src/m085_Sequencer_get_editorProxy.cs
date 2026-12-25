// MANUAL (edit layer, ours - editor glue): Sequencer.editorProxy - Assembly.LoadFile needs an absolute path on .NET (CoreCLR
// refuses a relative one), so both LoadFile calls are wrapped and get the full path: first the relative URI, then the path under
// Library. Only reached in the editor.
namespace SmartPoint.AssetAssistant {
internal partial class patch_Sequencer : global::SmartPoint.AssetAssistant.Sequencer
{
	public static global::System.Reflection.Assembly EditorProxy__m085_rel(string path)
	{
        // Unity 7 keeps the Editor tools loaded, and generated-DLL projects use an explicit assembly scope.
        // Resolve the loaded implementation before the legacy on-disk fallback, preserving its interface identity.
        foreach (var loaded in global::System.AppDomain.CurrentDomain.GetAssemblies())
        {
            var proxy = loaded.GetType(global::PcPlatform.PcGameText.Lit(16102), false);
            if (proxy != null && typeof(global::SmartPoint.AssetAssistant.IUnityEditorProxy).IsAssignableFrom(proxy))
                return loaded;
        }
		return global::System.Reflection.Assembly.LoadFile(global::System.IO.Path.GetFullPath(global::System.Uri.UnescapeDataString(path)));
	}
	public static global::System.Reflection.Assembly EditorProxy__m085_lib(string path)
	{
        // Unity 7 keeps the Editor tools loaded, and generated-DLL projects use an explicit assembly scope.
        // Resolve the loaded implementation before the legacy on-disk fallback, preserving its interface identity.
        foreach (var loaded in global::System.AppDomain.CurrentDomain.GetAssemblies())
        {
            var proxy = loaded.GetType(global::PcPlatform.PcGameText.Lit(16102), false);
            if (proxy != null && typeof(global::SmartPoint.AssetAssistant.IUnityEditorProxy).IsAssignableFrom(proxy))
                return loaded;
        }
		return global::System.Reflection.Assembly.LoadFile(global::System.IO.Path.GetFullPath(path));
	}
}
}
