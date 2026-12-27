#if !SWITCH
// PC platform layer: where Lustre keeps the player's files.
//
// One folder with the same things in it on every system (docs/DATA_FILES.md):
//   data/          one file per prepared game and import (PcData; --data)
//   mods/          one folder per mod; downloaded ones are dropped here too
//   saves/<game>/  the save, with backups/ and earlier saves/; saves/Multiplayer/; saves/exported/
//   gifts/  screenshots/  settings.ini  logs/
//   cache/         working files: all of it may be deleted while Lustre is closed
// Desktops: it is the folder Lustre is in (the program's own files are in program/ there, or lie beside it). Nothing goes to a per-user
// folder: when that folder cannot be written (a system folder, a read-only mount), Problem says so and the player refuses to start - the
// first-start screen shows it, --prepare exits with 4. --user-dir <folder> (or BDSP_USER_DIR) is another such folder (tests use it).
// RecompLauncher (docs/RECOMPLAUNCHER.md) gives a folder of its own for this game (RECOMPLAUNCHER_DATA): used when neither of those is given.
// Unity's own files are moved by the launchers, which run before the engine starts: Lustre.sh (Linux) and our Lustre.exe (Windows,
// native/windows_launcher) set TMPDIR / TEMP to cache/, pass -logFile logs/Lustre.log, and keep the engine prefs (PlayerPrefs) in
// settings.ini between runs, putting them where Unity reads them only while the game runs (docs/PLAYER_PACKAGING.md, section 2).
// The editor and the phones keep Unity's per-user folder (Application.persistentDataPath): there is no program folder to write.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PcPlatform
{
    public static class PcPaths
    {
        static string _userDir, _gameDir;

        /// <summary>RecompLauncher started this run.</summary>
        public static bool FromLauncher => Environment.GetEnvironmentVariable("RECOMPLAUNCHER") == "1";

        // the folder holding the executable (the .app's folder on macOS); the project folder in the editor
        public static string GameDir
        {
            get
            {
                if (_gameDir == null)
                {
                    string data = Application.dataPath;      // <game>/Lustre_Data, <game>/Lustre.app/Contents, <project>/Assets
                    _gameDir = Application.platform == RuntimePlatform.OSXPlayer
                        ? Path.GetDirectoryName(Path.GetDirectoryName(data))
                        : Path.GetDirectoryName(data);
                }
                return _gameDir;
            }
        }

        /// <summary>The Drives page of the start menu's file browsers: Drives(), and network drives too. (Linux names every mount there is, its own ones like /proc among them.)</summary>
        public static List<string> BrowseDrives()
        {
            if (Application.platform == RuntimePlatform.OSXPlayer) return Drives();
            var l = new List<string>(Directory.GetLogicalDrives());
            if (Application.platform == RuntimePlatform.LinuxPlayer)
                l.RemoveAll(x => x != "/" && !x.StartsWith("/run/media/") && !x.StartsWith("/media/") && !x.StartsWith("/mnt/") && x != "/home");
            return l;
        }

        /// <summary>Where a folder browser can begin: the disks of this computer that a person knows.</summary>
        public static List<string> Drives()
        {
            var l = new List<string>();
            if (Application.platform == RuntimePlatform.OSXPlayer)
            {
                // (every disk in the Finder's side bar lies in /Volumes, also one read through a program of its own, which .NET may take for a
                // network drive or for nothing it knows; the start disk is a link there)
                l.Add("/");
                try { l.AddRange(Directory.GetDirectories("/Volumes").Where(d => !Path.GetFileName(d).StartsWith(".") && new DirectoryInfo(d).LinkTarget == null).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)); }
                catch (Exception) { }
                return l;
            }
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                    if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) l.Add(d.RootDirectory.FullName);
            }
            catch (Exception) { }
            if (Application.platform == RuntimePlatform.LinuxPlayer)
                l.RemoveAll(x => x != "/" && !x.StartsWith("/run/media") && !x.StartsWith("/media") && !x.StartsWith("/mnt"));
            return l;
        }

        /// <summary>The folder of the programs that belong to Lustre (the Kraken helper): inside a Mac's app, where its signature covers them.</summary>
        public static string Helpers => Application.platform == RuntimePlatform.OSXPlayer
            ? Path.Combine(Application.dataPath, "Helpers") : Path.Combine(GameDir, "Resources", "ooz");

        /// <summary>The folder the player sees as Lustre's: the one the program is in, or the one above when its files are in program/.</summary>
        public static string LustreDir => Path.GetFileName(GameDir) == "program" ? Path.GetDirectoryName(GameDir) : GameDir;

        public static string Saves => Path.Combine(UserDir, "saves");
        public static string Gifts => Path.Combine(UserDir, "gifts");
        public static string Screenshots => Path.Combine(UserDir, "screenshots");
        public static string Settings => Path.Combine(UserDir, "settings.ini");
        public static string Logs => Path.Combine(UserDir, "logs");
        public static string Cache => Path.Combine(UserDir, "cache");
        public static string Multiplayer => Path.Combine(Saves, "Multiplayer");

        /// <summary>The converter's idea of the places (PcConvert.DataPlaces), before anything uses it.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void SetPlaces()
        {
            if (PcConvert.DataPlaces.Data != null) return;
            PcConvert.DataPlaces.Data = PcData.Folder;
            PcConvert.DataPlaces.Mods = PcData.ModsDir;
            PcConvert.DataPlaces.Cache = Cache;
            PcConvert.DataPlaces.Problem = (file, why) => UnityEngine.Debug.LogError("[PcData] " + why);
            PcConvert.HeldFiles.Strict = PcEnvironment.Get("WINDOWS_FILES") == "1";
            PcConvert.InPlace.Log = line => UnityEngine.Debug.LogWarning("[PcData] " + line);
            if (Problem != null) return;                                     // (a folder of a newer Lustre, or one that cannot be written: nothing is changed in it)
            // imports that wait for their place and deleted mods, now that nothing is open yet (a folder that cannot be written is told later: Problem)
            try
            {
                Changing = PcConvert.DataUse.Begin(PcConvert.DataPlaces.Data, PcConvert.DataPlaces.Data, PcConvert.DataPlaces.Mods) ? null
                    : "Another Lustre window is changing the data in " + PcConvert.DataPlaces.Data + ". Wait until it is done, then start Lustre again.";
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning("[PcData] " + x.Message); }
            string loose = PcArgs.Get("--loose");
            if (!string.IsNullOrEmpty(loose)) { PcConvert.PackFiles.Loose = Path.GetFullPath(loose); Note("loose files in " + PcConvert.PackFiles.Loose + " go over the data files"); }
        }

        /// <summary>Why the data cannot be used in this run (another window has been changing it since the start), or null. Known once the data was
        /// looked for (PcData.Ready); the player refuses to start then (PcFirstRun).</summary>
        public static string Changing { get; private set; }

        /// <summary>Why the user folder cannot be used (the game folder is not writable, --user-dir cannot be made); null when
        /// it can. The player refuses to start while it is set (PcFirstRun).</summary>
        public static string Problem
        {
            get
            {
                if (_userDir == null) _userDir = Resolve();
                return _problem;
            }
        }
        static string _problem;

        public static string UserDir
        {
            get
            {
                if (_userDir == null)
                    _userDir = Resolve();
                return _userDir;
            }
        }

        static string Resolve()
        {
            // BDSP_USER_DIR: the same as --user-dir, also in the editor - editor test runs (BdspPlay) keep the user's own saves out
            string chosen = Environment.GetEnvironmentVariable("BDSP_USER_DIR");
            if (string.IsNullOrEmpty(chosen))
                chosen = PcArgs.Get("--user-dir");
            string how = "--user-dir";
            if (string.IsNullOrEmpty(chosen) && !Application.isEditor)
            {
                chosen = Environment.GetEnvironmentVariable("RECOMPLAUNCHER_DATA");
                how = "RecompLauncher's";
            }
            if (!string.IsNullOrEmpty(chosen))
            {
                chosen = Path.GetFullPath(chosen);
                if (!Writable(chosen))
                    _problem = "Lustre cannot write to " + chosen + " (" + how + "). Give a folder you can write to.";
                else
                    _problem = CacheProblem(chosen) ?? Form(chosen);
                Note("files in " + chosen + " (" + how + ")");
                return chosen;
            }
            if (Application.isEditor || Application.isMobilePlatform)
                return Application.persistentDataPath;       // (no game folder to write: the editor's project, a phone's app package)
            string portable = LustreDir;
            if (PcArgs.Has("--help"))
                return portable;                             // (--help creates nothing)
            // a Mac app is one thing without a folder of its own, and may lie anywhere: the usual place for what belongs to it, unless its
            // data already lies beside it (or it is the copy in program/ there: PcMacApp)
            if (Application.platform == RuntimePlatform.OSXPlayer && portable == GameDir && !(Directory.Exists(Path.Combine(portable, "data")) && Writable(portable)))
                portable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Lustre");
            if (!Writable(portable))
            {
                _problem = "Lustre keeps everything in its own folder, and it cannot write to " + portable + ". Move the Lustre " +
                           "folder somewhere you can write to (your home folder or a games folder, not a system folder or a " +
                           "read-only mount) and start it from there.";
                Note(portable + " is not writable: the player stops");
                return portable;
            }
            _problem = CacheProblem(portable) ?? Form(portable);
            Note("files in " + portable + " (--user-dir <folder> to change)");
            return portable;
        }

        // the folder is brought up to this version's form, or is a newer Lustre's (PcFolder), before anything in it is read
        static string Form(string user)
        {
            if (PcArgs.Has("--help")) return null;
            PcFolder.Log = Note;
            return PcFolder.Open(user);
        }

        // cache/: the launchers (Lustre.sh, our Lustre.exe) keep Unity's temporary files there; when it cannot be made or
        // written they leave them where Unity puts them otherwise, outside the folder - so the player stops, as for the folder itself
        static string CacheProblem(string user)
        {
            string cache = Path.Combine(user, "cache");
            if (Writable(cache)) return null;
            Note(cache + " is not writable: the player stops");
            return "Lustre keeps its temporary files in " + cache + ", and it cannot write there. Make that a folder you can " +
                   "write to (or remove what is in its way) and start Lustre again.";
        }

        /// <summary>A file can be made in `dir` (made when missing). The probe has a name of its own, made only when no file has
        /// it, and goes when closed: nothing already in the folder is touched.</summary>
        public static bool Writable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".lustre-write-test-" + Guid.NewGuid().ToString("N"));
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static void Note(string s) { UnityEngine.Debug.Log("[PcPlatform] paths: " + s); }
    }
}
#endif
