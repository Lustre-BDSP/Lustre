// Lustre: what a preparation could not make. Owned code.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PcConvert
{
    /// <summary>Parts of the game that are not in its data file when a preparation ends. The first time the run fails and the next start tries
    /// them again; what fails that try as well is left out and named, and the game starts: nobody prepares the same game for ever.</summary>
    static class MissingParts
    {
        /// <summary>The fact with the parts that were missing, one per line.</summary>
        internal const string Fact = "missing";

        /// <summary>True: each of these was missing after the run before this one too, so the game goes without them. False: not all of them; they
        /// are written down for the next run.</summary>
        internal static bool GoOn(PackFile file, IEnumerable<string> parts)
        {
            var before = new SortedSet<string>((file.Fact(Fact) ?? "").Split('\n'), StringComparer.Ordinal);
            before.Remove("");
            var now = parts.ToList();
            if (now.All(before.Contains)) return true;
            before.UnionWith(now);                       // (all that ever were: two that take turns do not go on for ever either)
            file.SetFact(Fact, string.Join("\n", before));
            file.Commit();
            return false;
        }

        internal static bool WasMissing(PackFile file, string part) => ("\n" + file.Fact(Fact) + "\n").Contains("\n" + part + "\n");

        /// <summary>For the player to read before the game starts.</summary>
        internal static string Text(List<string> parts) =>
            (parts.Count == 1 ? "One file of the game" : parts.Count + " files of the game") + " could not be prepared, even at the second try:\n\n" +
            string.Join("\n", parts.Take(6)) + (parts.Count > 6 ? "\nand " + (parts.Count - 6) + " more, all named in the log" : "") +
            "\n\nThe game starts without " + (parts.Count == 1 ? "it" : "them") + ". Where it needs " + (parts.Count == 1 ? "it" : "one of them") +
            ", something can be missing or the game can stop.";
    }
}
