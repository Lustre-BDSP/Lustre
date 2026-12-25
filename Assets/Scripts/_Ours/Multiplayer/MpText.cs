#if !SWITCH
// Multiplayer: text from other players is inert (docs/MULTIPLAYER_SECURITY.md rule 6).
//
// A name or chat line from the network is cleaned once when it arrives (Clean: length-limited, no control or format
// characters - bidi overrides, zero-width joiners - no lone surrogates, spaces collapsed) and escaped where it is shown
// (Show: TextMeshPro rich text off for it, <noparse>), so it can never style, link, spoof or break the UI.
using System.Text;

namespace Udpr.Multiplayer
{
    public static class MpText
    {
        /// <summary>The game's trainer names: up to 12 characters.</summary>
        public const int MaxName = 12;

        /// <summary>The text with only printable characters, at most max of them (by UTF-16 unit, never splitting a pair),
        /// runs of white space as one space, trimmed. Never null.</summary>
        public static string Clean(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || max <= 0) return "";
            var sb = new StringBuilder(System.Math.Min(s.Length, max));
            bool space = false;
            for (int i = 0; i < s.Length && sb.Length < max; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c))
                {
                    // a pair only when whole and when both units (and the separator before them, if one is due) fit
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) && Allowed(char.GetUnicodeCategory(s, i))
                        && sb.Length + (space && sb.Length > 0 ? 3 : 2) <= max)
                    {
                        if (space && sb.Length > 0) sb.Append(' ');
                        space = false;
                        sb.Append(c).Append(s[i + 1]);
                    }
                    i++;
                    continue;
                }
                if (char.IsLowSurrogate(c)) continue;                   // a lone half
                if (char.IsWhiteSpace(c)) { space = true; continue; }
                if (!Allowed(char.GetUnicodeCategory(c))) continue;
                if (space && sb.Length > 0)
                {
                    if (sb.Length + 2 > max) break;                         // (the separator and this character must both fit)
                    sb.Append(' ');
                }
                space = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        static bool Allowed(System.Globalization.UnicodeCategory cat)
        {
            switch (cat)
            {
                case System.Globalization.UnicodeCategory.Control:          // C0 / C1, DEL
                case System.Globalization.UnicodeCategory.Format:           // bidi overrides, zero-width (joiners), BOM, tags
                case System.Globalization.UnicodeCategory.Surrogate:
                case System.Globalization.UnicodeCategory.PrivateUse:
                case System.Globalization.UnicodeCategory.OtherNotAssigned:
                case System.Globalization.UnicodeCategory.LineSeparator:
                case System.Globalization.UnicodeCategory.ParagraphSeparator:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Cleaned text for the game's message boxes (which measure the text to wrap it, so no tags around it): '<' and
        /// '>' shown as look-alikes, so nothing in it can be read as a tag.</summary>
        public static string Plain(string cleaned) => string.IsNullOrEmpty(cleaned) ? "" : cleaned.Replace('<', '\u2039').Replace('>', '\u203A');

        /// <summary>Cleaned text for a TextMeshPro field: its rich-text tags shown as typed, never applied.</summary>
        public static string Show(string cleaned)
        {
            if (string.IsNullOrEmpty(cleaned)) return "";
            // inside <noparse> the only tag TextMeshPro reads is </noparse>: a zero-width space after every '<' of the text
            // (Clean never lets one through, so it is only ever ours) means the text cannot close it
            return "<noparse>" + cleaned.Replace("<", "<\u200B") + "</noparse>";
        }
    }
}
#endif
