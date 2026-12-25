// The game's side of PcData: the prepared data's sounds for Wwise. Separate from PcData because it calls Wwise's C# API, which comes
// with the game's code (on the phones: with the generated game assembly); PcData is part of the player's own assembly, which never
// references game code (docs/PLAYER_PACKAGING.md 1a).
using System;
using System.IO;
using UnityEngine;

namespace PcPlatform
{
    public static class PcDataWwise
    {
        static bool given;

        // Before Wwise starts (the AudioManager prefab starts it): what it calls for the sounds. The hook is in Wwise's own assembly,
        // which the player brings (_Ours/Wwise/PcWwisePlatform.cs): found by name, so this side also builds against a player made before it.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            typeof(AkSoundEngine).Assembly.GetType("PcWwiseStart")?.GetField("Banks")?.SetValue(null, (Func<string>)GiveSounds);
        }

        /// <summary>The engine runs and is about to get its base path: the data files with sounds, which are Wwise packages too, and the
        /// mods' over them. The package loaded last is searched first, and every package before any loose file - so a mod's loose sounds
        /// become a package of their own first. Returns the folder for Wwise's own path: the working files, where no sounds lie.</summary>
        static string GiveSounds()
        {
            if (PcData.BuiltIn || !PcData.Ready)
                return null;
            var sources = PcMods.LayerDirs;             // (top first)
            sources.Add(PcData.Root);
            for (int i = sources.Count - 1; i >= 0; i--)
            {
                string package = PcConvert.SoundPackage.For(sources[i]);
                if (package == null) continue;
                AkSoundEngine.AddBasePath(Path.GetDirectoryName(package));
                var r = AkSoundEngine.LoadFilePackage(Path.GetFileName(package), out _);
                UnityEngine.Debug.Log("[PcData] sounds from " + package + " (" + r + ")");
            }
            given = true;
            return PcConvert.DataPlaces.Cache;
        }

        /// <summary>Called by the game's AudioManager.Start, before the game loads its first bank: with a player whose Wwise has no hook
        /// for GiveSounds, Wwise started without the sounds and gets them now.</summary>
        public static void WwiseBanks()
        {
            if (!given && AkSoundEngine.IsInitialized() && GiveSounds() != null)
                AkBankManager.LoadInitBank();
        }
    }
}
