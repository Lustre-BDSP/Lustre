#if !SWITCH
// PC platform layer: saves of a newer Lustre. docs/UPDATES.md.
// The save itself has the game's own form. What Lustre adds is in the files beside it, each with a version; one this Lustre does not know would
// be left out by the game that is played now, and then no longer fit the save. So such a save is not started and not imported.
using System;
using System.IO;

namespace PcPlatform
{
    public static class PcSaveVersions
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() => PcFirstRun.NewerSave = () => Newer(PcMods.Game);

        /// <summary>A file beside this save was written by a newer Lustre.</summary>
        public static bool NewerBeside(string save) =>
            global::ZukanWorkEx.Newer(Read(save + global::ZukanWorkEx.FileSuffix)) || global::Nuzlocke.NzRun.Newer(Read(save + global::Nuzlocke.NzRun.FileSuffix));

        static byte[] Read(string path)
        {
            if (!File.Exists(path)) path += ".old";             // (as SaveSystem.ReadSideFile, which reads the file of a replacing that was cut off)
            try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        static string Newer(string gameId)
        {
            string folder = PcSaveFiles.Folder(gameId);
            if (!NewerBeside(Path.Combine(folder, PcSaveFiles.Main)) && !NewerBeside(Path.Combine(folder, PcSaveFiles.Backup))) return null;
            return "Your save of " + PcMods.GameLabel + " was written by a newer version of Lustre. Please update Lustre to play it. The save was not changed: " + folder;
        }
    }
}
#endif
