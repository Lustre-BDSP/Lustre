#if !SWITCH
// PC platform layer: Editor services supplied to player-compiled game code.
using System;
using nn.swkbd;
using UnityEngine.U2D;

namespace PcPlatform
{
    public static class PcEditorServices
    {
        public delegate bool KeyboardPrompt(KeyboardConfig config, int maxLength, ref string text, string error);

        // The Editor registers these without making the generated runtime assembly reference UnityEditor.
        public static KeyboardPrompt AskKeyboard;
        public static Func<string, bool> ConfirmKeyboard;
        public static Func<SpriteAtlas, string, PcSpriteAtlasIndex> AtlasIndex;
    }
}
#endif
