#if !SWITCH
// PC platform layer: a bundle of the prepared game that cannot be opened while the game runs. The game would wait for it without end, on a black
// screen; instead it stops with a page that says so and can have the game made again.
//
// Only for a file of the prepared game itself that is not there although the game's catalog has it, or whose bytes are not the ones Lustre wrote.
// A mod's bundle, one that Unity refuses for another reason, and one the catalog does not know go on as they always did (a line in the log).
//
// "Make it again" writes the note "<game>.repair" beside the game's file (the game reads that one now: it cannot be changed). With the note the file
// does not count as ready (PcData), so the next start asks for the player's copy, and the preparation takes the damaged entries out, makes them
// and what is missing, and deletes the note (PcPrepare).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcPlatform
{
    public static class PcBrokenGame
    {
        static readonly Dictionary<string, bool> asked = new Dictionary<string, bool>();
        static readonly List<string> broken = new List<string>();

        /// <summary>A bundle came back as nothing (its path as the game asked for it). True: the prepared game is at fault and the page is up; what
        /// waits for the bundle keeps waiting.</summary>
        public static bool Stops(string path)
        {
            if (asked.TryGetValue(path, out bool known)) return known;
            bool stops = false;
            try { stops = AtFault(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException) { PcConfig.Log("why " + path + " cannot be opened is not known: " + e.Message); }
            asked[path] = stops;
            if (!stops) return false;
            PcConvert.PackFiles.Split(path, out _, out string rel);
            broken.Add(rel);
            UnityEngine.Debug.LogError("[Lustre] the prepared game is damaged or incomplete: " + path);
            if (broken.Count == 1) PcFirstRun.GameIsBroken(rel);
            return true;
        }

        static bool AtFault(string path)
        {
            if (PcMods.Resolve(path) != path || !PcConvert.PackFiles.Split(path, out string file, out string rel)) return false;
            var game = PcConvert.PackFiles.Mount(file);
            if (game == null) return false;
            if (game.TryGet(rel, out var entry)) return !game.Whole(entry);
            return rel.StartsWith(Assistant, StringComparison.OrdinalIgnoreCase) && game.TryGet(Assistant + "Dpr.bin", out var catalog) &&
                   PcConvert.BundleCatalog.Records(game.Bytes(catalog)).Contains(rel.Substring(Assistant.Length), StringComparer.OrdinalIgnoreCase);
        }

        const string Assistant = "AssetAssistant/";

        // ------------------------------------------------------------------ the note

        static string Note(string file) => file.Substring(0, file.Length - PcConvert.PackFile.Extension.Length) + ".repair";

        // (a file that was copied here again, or prepared again, is another one: the note is not about it)
        static string Which(string file) { var f = new FileInfo(file); return f.Length + " " + f.LastWriteTimeUtc.Ticks; }

        public static void Write() => File.WriteAllText(Note(PcData.Root), Which(PcData.Root) + "\n" + string.Join("\n", broken) + "\n");

        const string Begun = "being mended";

        /// <summary>The preparation is about to change the file: the note goes on counting, whatever its size and time are then, until the damaged parts are out
        /// of it (Repaired). Without that a run that ended in between left a damaged game that counts as whole.</summary>
        internal static void Begin(string file, List<string> named)
        {
            string coming = Note(file) + ".new";
            using (var f = new FileStream(coming, FileMode.Create))
            {
                f.Write(System.Text.Encoding.UTF8.GetBytes(Begun + "\n" + string.Join("\n", named) + "\n"));
                f.Flush(true);
            }
            File.Move(coming, Note(file), true);
        }

        /// <summary>The entries of this game file that are to be made again; null: nothing is wrong with it.</summary>
        internal static List<string> ToRepair(string file)
        {
            try
            {
                if (!File.Exists(file) || !File.Exists(Note(file))) return null;
                var lines = File.ReadAllLines(Note(file)).Where(l => l.Length > 0).ToList();
                return lines.Count > 0 && (lines[0] == Which(file) || lines[0] == Begun) ? lines.GetRange(1, lines.Count - 1) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { PcConfig.Log("the note about " + file + " cannot be read: " + e.Message); return null; }
        }

        internal static void Repaired(string file)
        {
            try { File.Delete(Note(file)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { PcConfig.Log(Note(file) + " can be deleted: " + e.Message); }
        }
    }
}
#endif
