// Lustre: which data files, and files of mods, Unity or Wwise has open. Owned code.
//
// Both open a file for themselves and let others only read it: on Windows nobody can write, replace, rename or delete it then, and a bundle or a
// sound package stays open for as long as the game may need it. (Unity: seen with Wine's file log, sharing 1; its fallback to full sharing
// comes only when somebody writes already, so a test that goes well once proves nothing.) Linux and macOS know no such rule. What is to be
// changed must not be open: nothing here waits or tries again.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcConvert
{
    public static class HeldFiles
    {
        static readonly Dictionary<string, string> holders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Tests (LUSTRE_WINDOWS_FILES=1): Windows' rule on every system, as an error of the same kind.</summary>
        public static bool Strict;

        /// <summary>To be told before the file is opened. It counts until the program ends: when it is closed again is not known here.</summary>
        public static void Opened(string file, string by)
        {
            if (file == null) return;
            lock (holders) holders[Path.GetFullPath(file)] = by;
        }

        /// <summary>Tests: as after a new start.</summary>
        internal static void Forget() { lock (holders) holders.Clear(); }

        /// <summary>Who has a file, or one in this folder, open ("Unity", "Wwise"), or null.</summary>
        public static string Holder(string path)
        {
            if (path == null) return null;
            path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
            lock (holders)
            {
                if (holders.TryGetValue(path, out var by)) return by;
                foreach (var h in holders)
                    if (h.Key.Length > path.Length && h.Key[path.Length] == Path.DirectorySeparatorChar && h.Key.StartsWith(path, StringComparison.OrdinalIgnoreCase)) return h.Value;
                return null;
            }
        }

        /// <summary>Called by everything that writes, replaces, renames or deletes a data file.</summary>
        public static void Changing(string file)
        {
            if (Strict && Holder(file) is string by)
                throw new IOException("The process cannot access the file '" + file + "' because it is being used by another process. (" + by + " has it open)");
        }
    }
}
