#if !SWITCH
// <user folder>/settings.ini (PcPaths: user/ beside the game): the player's own settings (display, frame rate, upscaling, ...), outside the save data.
// Its own file (it was in PcDisplay.cs) because it is part of the player's own assembly, which never references game code
// (docs/PLAYER_PACKAGING.md 1a); PcDisplay's Options rows use the game's UI.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PcPlatform
{
    // <user folder>/settings.ini: `key=value` lines, '#' comments; a write keeps every other line as it is.
    public static class PcSettingsIni
    {
        public static string Get(string key)
        {
            // `-pcset key=value` on the command line (test runs: e.g. vsync=0, ff_speed=8) wins for this session only; the file is
            // neither read nor written for that key
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-pcset" && args[i + 1].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return args[i + 1].Substring(key.Length + 1).Trim();
            foreach (var kv in PcArgs.All("--set"))     // the documented spelling: --set key=value
                if (kv.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return kv.Substring(key.Length + 1).Trim();
            try
            {
                foreach (var raw in Lines())
                {
                    var line = raw.Trim();
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                        return line.Substring(key.Length + 1).Trim();
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] settings.ini: " + e.Message);
            }
            return null;
        }

        // every "key=value" line (keys case-insensitive; the first line of a key wins; # comments skipped) - Backported from uDPRE
        public static Dictionary<string, string> ReadAll()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var raw in Lines())
                {
                    var line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.StartsWith("#") || eq <= 0)
                        continue;
                    string key = line.Substring(0, eq).Trim();
                    if (!d.ContainsKey(key))
                        d[key] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] settings.ini: " + e.Message);
            }
            return d;
        }

        static readonly object FileLock = new object();

        /// <summary>The file's lines (none without a file). Reading and writing take turns: on Windows the file cannot be replaced while another
        /// thread reads it, and the change would be refused.</summary>
        internal static string[] Lines()
        {
            lock (FileLock) return File.Exists(PcFrameRate.SettingsPath) ? File.ReadAllLines(PcFrameRate.SettingsPath) : Array.Empty<string>();
        }

        public static void Set(string comment, params string[] entries) =>
            Replace(Array.Empty<string>(), comment, entries);

        public static bool Remove(params string[] keys) => Replace(keys, null);

        /// <summary>A change could not be saved in this run (PcSaveNotice tells the player once).</summary>
        public static volatile bool NotSaved;

        // Publish removals and replacements together. Preserve unrelated lines and drop duplicate keys.
        internal static bool Replace(IEnumerable<string> keys, string comment, params string[] entries)
        {
            lock (FileLock)
            {
                string tmp = null;
                try
                {
                    string path = PcFrameRate.SettingsPath;
                    var lines = Lines().ToList();
                    var remove = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
                    var pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in entries)
                    {
                        string key = entry.Substring(0, entry.IndexOf('=')).Trim();
                        pending[key] = entry;
                        remove.Add(key);
                    }
                    var output = new List<string>();
                    foreach (string line in lines)
                    {
                        int eq = line.IndexOf('=');
                        string key = eq > 0 ? line.Substring(0, eq).Trim() : null;
                        if (key == null || !remove.Contains(key)) output.Add(line);
                        else if (pending.TryGetValue(key, out string replacement))
                        {
                            output.Add(replacement);
                            pending.Remove(key);
                        }
                    }
                    if (pending.Count > 0 && comment != null && !output.Contains(comment)) output.Add(comment);
                    output.AddRange(pending.Values);
                    if (output.SequenceEqual(lines)) return true;
                    using var _ = PcClosing.Writing();
                    tmp = path + "." + Guid.NewGuid().ToString("N") + ".new";
                    File.WriteAllText(tmp, string.Join("\n", output) + "\n");
                    PcMove.Over(tmp, path);         // (inside Lustre nobody has it open now: FileLock)
                    return true;
                }
                catch (Exception e)
                {
                    // (the names only: some values are the player's folders)
                    UnityEngine.Debug.LogWarning("[PcPlatform] settings.ini: not saved: " + string.Join(", ", entries.Select(x => x.Substring(0, Math.Max(0, x.IndexOf('=')))).Concat(keys)) +
                                                 " (" + e.GetType().Name + ": " + e.Message + ")");
                    NotSaved = true;
                    return false;
                }
                finally
                {
                    try { if (tmp != null) File.Delete(tmp); } catch (Exception) { }
                }
            }
        }
    }
}
#endif
