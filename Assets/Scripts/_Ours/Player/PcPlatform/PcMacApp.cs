#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
// PC platform layer: the Mac app that is played.
//
// The game's code has to lie among the player's own files (PcGenerate.Install), and a Mac app must stay as it was downloaded: its seal would
// break, and in Applications it may not be writable. So the downloaded app makes a copy of itself in the Lustre folder - program/Lustre.app,
// a clone that takes no room on a Mac's own disk -, puts the code there and starts it; later starts go straight to the copy. A new version
// of the app makes a new copy. An app prepared on a PC (--for-app) holds its code already and is played as it is.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PcPlatform
{
    static class PcMacApp
    {
        [DllImport("libSystem.dylib")] static extern int removexattr(string path, string name, int options);

        static string Own => Path.GetDirectoryName(Application.dataPath);                    // (dataPath: <app>/Contents)
        static bool IsCopy => Path.GetFileName(PcPaths.GameDir) == "program";
        static string Copy => Path.Combine(PcPaths.UserDir, "program", Path.GetFileName(Own));
        static string Mark => Path.Combine(PcPaths.UserDir, "program", "made from.txt");
        static string Program => Path.Combine(Copy, "Contents", "MacOS", Path.GetFileName(Environment.ProcessPath));

        /// <summary>The Managed folder the game's code goes into: the copy's, made now when it is missing or another version's. The own one in
        /// the copy itself.</summary>
        public static string Managed()
        {
            if (IsCopy) return PcGameAssembly.ManagedDir();
            if (!Current()) Make();
            return Path.Combine(Copy, "Contents", "Resources", "Data", "Managed");
        }

        /// <summary>Goes on in the copy when there is a current one with the game's code. Returns when there is not.</summary>
        public static void GoOn()
        {
            if (IsCopy || Application.isBatchMode || !PcGameAssembly.NeedsInstall || !PcData.Ready || !Current() ||
                !PcGenerate.Installed(PcGameAssembly.CodeDir, Managed(), out _)) return;
            Start();
        }

        public static void Start() => PcProgram.Relaunch(PcProgram.ArgsFor(new string[0], new string[0]), IsCopy || !Current() ? null : Program);

        static bool Current() => File.Exists(Program) && File.Exists(Mark) && File.ReadAllText(Mark) == Version();

        // the app this one is, by the files that differ between versions (not by its folder: macOS runs a download that was not moved
        // yet from a new place at every start)
        static string Version()
        {
            string data = Application.dataPath;
            return string.Join("\n", new[] { "Info.plist", "Frameworks/UnityPlayer.dylib", "Resources/Data/Managed/Lustre.Player.dll",
                "Resources/Data/StreamingAssets/Lustre/editlayer/manifest.tsv", "_CodeSignature/CodeResources" }.Select(f =>
                {
                    var i = new FileInfo(Path.Combine(data, f));
                    return f + " " + (i.Exists ? i.Length + " " + i.LastWriteTimeUtc.Ticks : "-");
                }));
        }

        static void Make()
        {
            if (File.Exists(Mark)) File.Delete(Mark);
            if (Directory.Exists(Copy)) Directory.Delete(Copy, true);
            foreach (var dir in Directory.GetDirectories(Own, "*", SearchOption.AllDirectories).Prepend(Own))
                Directory.CreateDirectory(Copy + dir.Substring(Own.Length));
            foreach (var file in Directory.GetFiles(Own, "*", SearchOption.AllDirectories))
            {
                string to = Copy + file.Substring(Own.Length);
                File.Copy(file, to, true);
                removexattr(to, "com.apple.quarantine", 0);          // (the mark of a download, which macOS has checked on the app itself)
            }
            File.WriteAllText(Mark, Version());
            Debug.Log("[PcMacApp] " + Own + " copied to " + Copy);
        }
    }
}
#endif
