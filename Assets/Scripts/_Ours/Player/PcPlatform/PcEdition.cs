#if !SWITCH
// PC platform layer: Brilliant Diamond or Shining Pearl.
//
// The two v1.3.0 RomFS are the same game data: all 18,004 shared files byte-identical, every bundle included; Shining Pearl has its
// own movies (StreamingAssets/Movie/pea where Brilliant Diamond has Movie/dia), and Dpr.bin, resources.assets,
// globalgamemanagers and global-metadata.dat differ in build fingerprints only (checked 2026-11-22). So the data file of
// the edition prepared first serves both; the other one's dump adds a file with only its movies ("Shining Pearl.lustre", kind "edition").
//
// The code differs in a handful of places (the two shipped main NSOs compared method by
// method): the save's rom_code (0 / 1 -> PlayerWork.cassetVersion 48 / 49, which the encounter tables, contests,
// Hall of Fame, staff roll and others follow), GameManager.OnUpdate restarting on a save of the other edition, Title's
// _diaVersion (the title and ending movies), the warp to Spear Pillar (D05R0114 in Brilliant Diamond, D05R0115 in Shining
// Pearl), and the play report's version. The save directory is the edition's title id (PcConfig.ApplicationId).
//
// Shining Pearl is played as the game "pearl" (PcMods.Pearl): its saves in saves/Shining Pearl, data mods made for Brilliant Diamond
// on it too (the same files). A game mod released for both editions with the same data (Luminescent Platinum 2.2F BD / SP: all
// romfs files identical, only the exefs built per edition - our port of its code is the same for both) is played on Shining
// Pearl as "<id>@pearl" once its Shining Pearl release is imported (mod.json "editions"), its saves in a folder of their own.
using System;
using System.IO;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcEdition
    {
        /// <summary>This run plays Shining Pearl.</summary>
        public static bool ShiningPearl => PcMods.IsPearl(PcMods.Game);

        /// <summary>The data folder holds Shining Pearl (its movies, copied whole).</summary>
        public static bool HasPearl => Has("pea");

        /// <summary>The data folder holds Brilliant Diamond (its movies; data without either edition's movies counts as it).</summary>
        public static bool HasDiamond => Has("dia") || !HasPearl;

        /// <summary>Its own movies are there.</summary>
        internal static bool HasDiamondMovies => Has("dia");

        static bool Has(string edition) => MovieHome(edition) != null;

        /// <summary>The data (a data file, or a development player's own files) that holds an edition's movies ("dia", "pea"), or null.</summary>
        public static string MovieHome(string edition)
        {
            if (Directory.Exists(Path.Combine(PcData.StreamingAssets, "Movie", edition))) return PcData.StreamingAssets;
            return PcConvert.DataPlaces.Files(PcConvert.DataPlaces.KindEdition).Find(f => Directory.Exists(Path.Combine(f, "Movie", edition)));
        }

        /// <summary>A movie's path under the game's data -> where it is, when the other edition's file holds it.</summary>
        internal static string Movie(string rel)
        {
            if (!rel.StartsWith("Movie/", StringComparison.OrdinalIgnoreCase)) return null;
            string home = MovieHome(rel.Split('/')[1]);
            return home == null || home == PcData.StreamingAssets ? null : Path.Combine(home, rel);
        }
    }
}
#endif
