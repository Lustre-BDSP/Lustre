#if UNITY_EDITOR && !SWITCH
// PC platform layer: connect Unity Editor services to source-built or generated game code.
using System;
using UnityEditor;

namespace PcPlatform
{
    [InitializeOnLoad]
    public static class PcEditorPlatform
    {
        static PcEditorPlatform() => Register();

        public static void Register()
        {
            PcEditorServices.AskKeyboard = PcSwkbdWindow.Ask;
            PcEditorServices.ConfirmKeyboard = dialog =>
                EditorUtility.DisplayDialog("Software keyboard", dialog, "OK", "Back");
            PcEditorServices.AtlasIndex = (atlas, suffix) =>
            {
                string path = AssetDatabase.GetAssetPath(atlas);
                return !string.IsNullOrEmpty(path) && path.EndsWith(".spriteatlas", StringComparison.OrdinalIgnoreCase)
                    ? AssetDatabase.LoadAssetAtPath<PcSpriteAtlasIndex>(path + suffix) : null;
            };
        }
    }
}
#endif
