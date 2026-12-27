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
        static void Hook()
        {
            PcFirstRun.NewerSave = () => Newer(PcMods.Game);
            PcFirstRun.OtherGamesSave = () => OtherGames(PcMods.Game);
        }

        /// <summary>The save is Luminescent Platinum's by its version word (0xFFFFxxxx, SaveDex). Brilliant Diamond and Shining Pearl would read its
        /// trainers and Pokedex as their own and write it back in their form; the other way round Luminescent takes theirs over, as the mod does.</summary>
        public static bool IsLuminescent(byte[] save) => save != null && save.Length >= 4 && (BitConverter.ToUInt32(save, 0) & 0xFFFF0000u) == 0xFFFF0000u;

        // (a developer's build can hold Luminescent without the mod: every game in it is Luminescent)
        static bool BuiltIn => Lumi.LumiMode.On && !PcMods.CodeOn("Luminescent");

        /// <summary>This game cannot use that save.</summary>
        public static bool OtherGames(string gameId, byte[] save) => !BuiltIn && !PcMods.RunsCode(gameId, "Luminescent") && IsLuminescent(save);

        static string OtherGames(string gameId)
        {
            if (Lumi.LumiMode.On) return null;
            string folder = PcSaveFiles.Folder(gameId);
            // (the backup only where it is the save that would be used: beside a good save it is replaced at the next saving)
            if (!OtherGames(gameId, Read(Path.Combine(folder, PcSaveFiles.Main)) ?? Read(Path.Combine(folder, PcSaveFiles.Backup)))) return null;
            return "The save in " + PcMods.GameLabel + "'s folder was made with Luminescent Platinum. " + PcMods.GameLabel + " cannot use it and would damage it, so it was not started. " +
                "The save was not changed. Take it out of this folder, then import it for Luminescent Platinum in the start menu: " + folder;
        }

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
