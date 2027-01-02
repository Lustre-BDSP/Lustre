#if !SWITCH
// PC platform layer: where the game's data comes from.
//
// A Lustre player ships no game content: on its first start it converts the player's own RomFS into one file, data/Brilliant
// Diamond.lustre (PcPrepare, PcConvert.PackFile), and every later start reads from there. Imports are files of their own beside it. The
// folder is --data <folder> when given; data/ in the Lustre folder on desktops; the app's own storage on the phones. A data file counts
// once it has the fact "ready", the last thing a conversion writes.
// To the code a data file is a folder (PcConvert.PackFiles): Root is ".../Brilliant Diamond.lustre", and AssetAssistant/, Movie/ ... are in it.
// A development build that still carries the bundles in StreamingAssets keeps reading them from there.
// The game's StreamingAssets readers (AssetManager, MoviePlayer) ask StreamingAssets for their root. Wwise (the user's own copy of
// the integration, set up by setup/stages/wwise.py, so not edited) starts with the player's StreamingAssets as its bank folder;
// PcDataWwise gives it the data files, which are Wwise packages too, before the game loads any bank (its settings asset only exists
// once the AudioManager prefab is loaded - touching them earlier makes Wwise run on a default settings object).
using System;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcData
    {
        public const int Format = 1;                 // the fact "format": data of another format is made anew
        public const string BrilliantDiamond = "Brilliant Diamond", ShiningPearl = "Shining Pearl";
        static string _folder, _root;
        static bool _chosen;
        static string readyFor;                      // the shader writer identity _root was answered for

        /// <summary>The folder with the data files.</summary>
        public static string Folder
        {
            get
            {
                if (_folder != null) return _folder;
                string chosen = PcArgs.Get("--data");
                _chosen = !string.IsNullOrEmpty(chosen);
                if (_chosen) return _folder = Path.GetFullPath(chosen);
                string picked = PcSettingsIni.Get(PcPreparedFile.FolderKey);          // (the first start: a prepared file used where it lies)
                return _folder = !string.IsNullOrEmpty(picked) && Directory.Exists(picked) ? picked : Path.Combine(PcPaths.UserDir, "data");
            }
        }

        /// <summary>The folder the data files were left in, when it is not there now (a disk that is not connected); else null.</summary>
        public static string Away
        {
            get
            {
                string picked = string.IsNullOrEmpty(PcArgs.Get("--data")) ? PcSettingsIni.Get(PcPreparedFile.FolderKey) : null;
                return string.IsNullOrEmpty(picked) || Directory.Exists(picked) ? null : picked;
            }
        }

        /// <summary>What to say about a game prepared by a version from before the data files (loose files in the data folder), or null. Those
        /// files are neither used nor touched: the game is prepared once more, as one file.</summary>
        public static string OldLayout
        {
            get
            {
                if (Ready || !System.IO.Directory.Exists(Path.Combine(Folder, "AssetAssistant"))) return null;
                string saves = Path.Combine(PcPaths.UserDir, "user", "nn", "save");
                return "The folders in " + Folder + " are a game prepared by an early test version. Lustre keeps a prepared game as one file now and " +
                       "prepares it once more; afterwards you can delete those folders." +
                       (System.IO.Directory.Exists(saves) ? " Your saves of that version are in " + saves + ": copy SaveData.bin into " +
                                                            Path.Combine(PcPaths.Saves, BrilliantDiamond) + " to go on with it." : "");
            }
        }

        /// <summary>The mods: mods/ in the Lustre folder, or in the folder --data names.</summary>
        public static string ModsDir { get { string f = Folder; return Path.Combine(_chosen ? f : PcPaths.UserDir, "mods"); } }

        /// <summary>The data folder was changed in the settings: looks there.</summary>
        internal static void Elsewhere()
        {
            _folder = null;
            PcConvert.DataPlaces.Data = Folder;
            Invalidate();
        }

        /// <summary>The data file of an edition.</summary>
        public static string GameFile(bool pearl) => Path.Combine(Folder, (pearl ? ShiningPearl : BrilliantDiamond) + PcConvert.PackFile.Extension);

        /// <summary>The game's data file (whether it is there yet or not).</summary>
        public static string Root { get { Look(); return _root ?? GameFile(false); } }

        /// <summary>The converted data is complete (a conversion finished) and this player's.</summary>
        public static bool Ready { get { Look(); return _root != null; } }

        // (the identity checked is the one now registered: a writer registered after a cached answer asks again)
        static void Look()
        {
            string identity = PcConvert.ShaderRewriters.Identity ?? "";
            if (readyFor == identity) return;
            PcPaths.SetPlaces();
            _root = PcConvert.DataPlaces.Files(PcConvert.DataPlaces.KindGame).Find(Current);
            readyFor = identity;
        }

        /// <summary>A finished game file this player reads: its format, and the shader writer it was converted with (none: the pack).</summary>
        static bool Current(string file) =>
            PcConvert.DataPlaces.Fact(file, "format") == Format.ToString() && PcConvert.ShaderRewriters.Current(PcConvert.DataPlaces.Fact(file, "shaders")) &&
            OurTweens(file) && PcBrokenGame.ToRepair(file) == null;

        /// <summary>The fact of a game or mod converted by a player with the free DOTween (setup/lib/tween_route.py). Without it: DOTween Pro.</summary>
        public const string TweensFact = "dotween";

        /// <summary>The game's animations in this file are the ones this player's code plays.</summary>
        internal static bool OurTweens(string file) => (PcConvert.DataPlaces.Fact(file, TweensFact) ?? Lustre.Graft.EditLayer.Pro) == PcGenerate.Tweens;

        /// <summary>The fact with the release number (PcFolder.Release) of the newest Lustre that worked on a game file.</summary>
        public const string ReleaseFact = "release";

        /// <summary>A newer Lustre made this file. (That alone does not matter while everything in it fits this one.)</summary>
        public static bool MadeByNewer(string file) =>
            PcConvert.PackFile.Newer(file) || int.TryParse(PcConvert.DataPlaces.Fact(file, ReleaseFact), out int n) && n > PcFolder.Release;

        /// <summary>What to say when the game was prepared by a newer Lustre and does not fit this one, or null. It is neither prepared again nor
        /// changed: perhaps its owner has no other copy, or goes back to the newer version tomorrow.</summary>
        public static string NewerGame
        {
            get
            {
                // (finished and of this version's form: only the game's code in it can be the newer one's)
                if (Ready && (!PcGameAssembly.NeedsInstall || PcGenerate.Fits(PcGameAssembly.CodeDir))) return null;
                return Ready ? Newer(Root) : Newer(GameFile(false)) ?? Newer(GameFile(true));
            }
        }

        /// <summary>What to say when a newer Lustre worked on this game file, or null. A preparation changes no such file, also when this version can
        /// play it: its HOME colours would be the older ones again, and a game that does not fit this version would become a mere file of movies.</summary>
        internal static string Newer(string file) => !System.IO.File.Exists(file) || !MadeByNewer(file) ? null :
            "Your prepared game was made by a newer version of Lustre: " + file + ". Please update Lustre. The file was not changed. To stay with this " +
            "older version, move the file to another place; Lustre then prepares the game again.";

        /// <summary>A game file that is damaged, or that was and is not made again yet (DataPlaces.Aside), or that the game
        /// could not go on with (PcBrokenGame); else null. Only without a game that is ready.</summary>
        public static string DamagedGame
        {
            get
            {
                if (Ready || NewerGame != null) return null;
                foreach (string file in new[] { GameFile(false), GameFile(true) })
                    try { if (PcConvert.PackFile.Damage(file) != null || File.Exists(PcConvert.DataPlaces.Aside(file)) || PcBrokenGame.ToRepair(file) != null) return file; }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }          // (not damage: the preparation says what it is)
                return null;
            }
        }

        /// <summary>Looks again (a conversion finished, a data file came or went).</summary>
        public static void Invalidate() { readyFor = null; _root = null; }

        public static bool ReadyNow() { Invalidate(); return Ready; }

        /// <summary>The player's own StreamingAssets hold the game's bundles (a development build).</summary>
        public static bool BuiltIn => File.Exists(Path.Combine(Application.streamingAssetsPath, "AssetAssistant", "Dpr.bin"));

        /// <summary>No game data anywhere: the first start converts the RomFS.</summary>
        public static bool NeedsFirstRun => !Ready && !BuiltIn;

        /// <summary>The root of the game's StreamingAssets files (AssetAssistant/, Audio/, Movie/).</summary>
        public static string StreamingAssets => Ready ? Root : Application.streamingAssetsPath;

        /// <summary>Files the player itself ships (packs, bundle list): always the player's StreamingAssets.</summary>
        public static string Shipped(string rel) => Path.Combine(PcShipped.Dir, rel);     // (on Android extracted from the APK)

        /// <summary>The sound bank folder Wwise reads on this platform: Wwise's own platform name (AkBasePathGetter) with
        /// PcWwisePlatform's Linux override (Linux editors and players read the Windows banks). Our own copy of that mapping: this
        /// assembly never references the game's code, and on the phones Wwise's C# side comes with the generated game assembly.</summary>
        public static string WwiseBankFolder
        {
            get
            {
#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR) || UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                return "Windows";
#elif UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
                return "Mac";
#elif UNITY_IOS
                return "iOS";
#elif UNITY_ANDROID
                return "Android";
#else
                return "Unknown";
#endif
            }
        }

    }
}
#endif
