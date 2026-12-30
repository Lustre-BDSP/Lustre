#if !SWITCH
// PC platform layer, phones: a game's copy or a mod's archive chosen with the system's chooser, for an import. An iPhone reads it where it lies. Android lets an app read what was chosen, but not
// under a path: there a working copy of what the import needs lies in this folder until the import is done with it. The player's own copy is never touched.
using System;
using System.IO;

namespace PcPlatform
{
    public static class PcPickedCopy
    {
        /// <summary>Only the choosers' copies lie here.</summary>
        public static string Folder => Path.Combine(PcPaths.UserDir, ".picked-copy");

        /// <summary>The games chosen for the National Dex, a folder for each: they stay until it is done, over a restart too.</summary>
        public static string Games => Path.Combine(PcPaths.UserDir, ".picked-games");
        public static string Game(string key) => Path.Combine(Games, key);

        public static bool IsCopy(string path) => path != null && ((path + "/").StartsWith(Folder + "/", StringComparison.Ordinal) || (path + "/").StartsWith(Games + "/", StringComparison.Ordinal));

        /// <summary>The copy of one of those games, or null: a file (a 3DS game) or its folder.</summary>
        public static string GameHere(string key)
        {
            string folder = Game(key);
            try
            {
                if (!Directory.Exists(folder)) return null;
                if (Directory.GetDirectories(folder).Length > 0) return folder;
                foreach (string f in Directory.GetFiles(folder)) if (!f.EndsWith(".coming", StringComparison.Ordinal)) return f;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return null;
        }

        public static void ForgetGame(string key) { Remove(Game(key)); Remove(Game(key) + ".coming"); }
        public static void ForgetGames() => Remove(Games);

        /// <summary>The working copy that is there, or null: one file, or the folder itself.</summary>
        public static string Here()
        {
            try
            {
                if (!Directory.Exists(Folder)) return null;
                if (Directory.GetDirectories(Folder).Length > 0) return Folder;
                foreach (string f in Directory.GetFiles(Folder)) if (!f.EndsWith(".coming", StringComparison.Ordinal)) return f;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return null;
        }

        static bool tidied;

        /// <summary>Once in a run, when the menu opens: what an earlier run left goes, unless the phone ended the app in the middle of that import (it can then begin again).</summary>
        public static void Tidy()
        {
            if (tidied) return;
            tidied = true;
            string what = PcStageLog.Stopped?.What ?? "";
            if (!what.StartsWith("music", StringComparison.Ordinal) && !what.StartsWith("mod: ", StringComparison.Ordinal)) Forget();
        }

        public static void Forget() { Remove(Folder); Remove(Folder + ".coming"); }

        static void Remove(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[PcPickedCopy] " + e.Message); }
        }
    }
}
#endif
