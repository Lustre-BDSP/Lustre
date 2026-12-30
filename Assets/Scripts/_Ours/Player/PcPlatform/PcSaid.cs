#if !SWITCH
// PC platform layer: a reason with names or numbers in it, told in English in the log and on the first page, and in the game's language in the menus: those know
// its words again by the text (PcMenuScreen.Told).
using System;
using System.Collections.Generic;

namespace PcPlatform
{
    public static class PcSaid
    {
        static readonly Dictionary<string, (string words, object[] with)> known = new Dictionary<string, (string, object[])>(StringComparer.Ordinal);

        public static string Of(string words, params object[] with)
        {
            string said = string.Format(System.Globalization.CultureInfo.InvariantCulture, words, with);
            lock (known)
            {
                if (known.Count > 200) known.Clear();
                known[said] = (words, with);
            }
            return said;
        }

        /// <summary>The words and names of such a text; false for any other.</summary>
        public static bool Find(string said, out string words, out object[] with)
        {
            lock (known)
            {
                bool found = known.TryGetValue(said ?? "", out var k);
                (words, with) = k;
                return found;
            }
        }
    }
}
#endif
