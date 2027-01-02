#if !SWITCH
// PC platform layer: the characters the game draws its own pictures with never come from the computer's fonts.
//
// The Bag's pocket icons in "... put the Potion in your Bag's Medicine pocket." are characters of Unicode's private area (U+E000-E008), drawn
// from the game's picture sheet (FontManager.spriteFontAsset). TextMesh Pro of Unity 7 asks the computer's fonts for whatever it has not found,
// and keeps the answer in the font all texts share, where it is found before the sheet. The sheet had lost the places of its pictures in the
// conversion until 1.2.0 (Packs.cs), so Windows' symbol font gave a magnifying glass, a tick and an empty square for Medicine, Poke Balls and
// Berries. What a private character means is for each font to say, so none is ever asked for there; real letters the game's fonts lack (a
// player's name, a song's title) still are.
//
// OnCharacterRequest is called right before the computer's fonts are asked (TMP_Text.GetTextElement).
using TMPro;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFontFallback
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            TMP_Text.OnCharacterRequest -= Asked;
            TMP_Text.OnCharacterRequest += Asked;
        }

        static TMP_FontAsset Asked(uint unicode, TMP_Text text)
        {
            bool real = !Private(unicode);
            if (TMP_Settings.useOSFontFallbacks != real) TMP_Settings.useOSFontFallbacks = real;
            return null;
        }

        /// <summary>A character of Unicode's private areas: it has no meaning outside the font it was made for.</summary>
        internal static bool Private(uint c) => (c >= 0xE000 && c <= 0xF8FF) || (c >= 0xF0000 && c <= 0x10FFFD);
    }
}
#endif
