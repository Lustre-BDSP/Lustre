#if !SWITCH
// PC platform layer: a help text on the two lines of the options window's box.
// The game shrinks the letters of the whole box until its longest line fits (WindowMessage.CheckTextResize), so a text broken in the
// wrong place came out tiny, with its two lines still a full line's height apart. Here a text is broken by its measured width.
using System;

namespace PcPlatform
{
    public static class PcTextLines
    {
        // (Japanese and Chinese write no spaces: a line can end after these)
        const string Stops = "。、，；：！？";

        /// <summary>text on at most two lines no wider than max (width: a line's width in the box's font). After a sentence where that
        /// leaves both lines fitting, else as late as it fits; never one short word alone on the second line. False when it does not
        /// fit at all (first and second are then the best there is).</summary>
        public static bool Split(string text, float max, Func<string, float> width, out string first, out string second)
        {
            text = (text ?? "").Trim();
            first = text;
            second = "";
            if (width(text) <= max)
                return true;
            int late = -1, sentence = -1;
            for (int i = 1; i < text.Length - 1; i++)
            {
                if (text[i] != ' ' && text[i] != '\u3000' && Stops.IndexOf(text[i - 1]) < 0)
                    continue;
                if (width(text.Substring(0, i).TrimEnd()) > max)
                    break;
                if (late >= 0 && width(text.Substring(i).Trim()) < max * 0.2f && width(text.Substring(late).Trim()) <= max)
                    break;                          // (a word alone below: break before this one, if the rest fits then)
                late = i;
                if (".!?;。！？；".IndexOf(text[i - 1]) >= 0 && width(text.Substring(i).Trim()) <= max)
                    sentence = i;
            }
            int at = sentence >= 0 ? sentence : late;
            if (at < 0)
                return false;
            first = text.Substring(0, at).Trim();
            second = text.Substring(at).Trim();
            return width(second) <= max;
        }

        /// <summary>Two lines written as such: left alone when both fit, else broken anew when that is better.</summary>
        public static bool Lay(ref string first, ref string second, float max, Func<string, float> width)
        {
            first ??= "";
            second ??= "";
            if (width(first) <= max && width(second) <= max)
                return true;
            bool fits = Split(first + " " + second, max, width, out string a, out string b);
            // (neither fits: the one the game has to shrink less)
            if (!fits && Math.Max(width(a), width(b)) >= Math.Max(width(first), width(second)))
                return false;
            first = a;
            second = b;
            return fits;
        }
    }
}
#endif
