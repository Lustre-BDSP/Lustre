// PC platform layer: the files of Luminescent Platinum that the National Dex import reads as the mod has them.
//
// The import builds its tables, texts and effect shaders on the mod's own files, before their conversion. ModImport keeps these few of them
// (68 MB) in the mod's data file, under originals/: the game asks for no path there. So the import needs no Luminescent folder of
// the player's, not even when the download is long gone. What is the same after the conversion is not kept twice (Look).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    public static class LumiOriginals
    {
        /// <summary>The mod whose originals are kept (ModImport.Known).</summary>
        public const string Id="luminescent";
        /// <summary>Their folder in the mod's data file. It is laid out like the mod: romfs/Data/StreamingAssets/...</summary>
        public const string Folder="originals";
        const string Assets="romfs/Data/StreamingAssets", Sounds="Audio/GeneratedSoundBanks/";

        /// <summary>The bundles kept, below AssetAssistant. An import that reads another one of the mod's needs it here.</summary>
        public static readonly string[] Bundles={
            "Battle/battle_masterdatas","DigFossil/dig/digfossilcontroller","Dpr/ev_script","Dpr/masterdatas","Dpr/scriptableobjects/gamesettings",
            "Dpr/shaders","Pml/personal_masterdatas","UIs/masterdatas/uimasterdatas","UnderGround/data/ugdata",
            "Message/common_msbt","Message/english","Message/french","Message/german","Message/italian","Message/jpn","Message/jpn_kanji",
            "Message/korean","Message/simp_chinese","Message/spanish","Message/trad_chinese"
        };

        /// <summary>Where a bundle's original goes in the data file of the mod, null for one that is not kept.</summary>
        internal static string Place(string bundle) => Bundles.Contains(bundle) ? Folder+"/"+Assets+"/AssetAssistant/"+bundle : null;

        /// <summary>The originals of the mod at `place` (its data file or folder), null when one is not there: it was imported before they
        /// were kept.</summary>
        public static string Of(string place)
        {
            string root=Path.Combine(place,Folder);
            return Bundles.All(b=>File.Exists(Path.Combine(root,Assets,"AssetAssistant",b))) ? root : null;
        }

        /// <summary>The originals the installed Luminescent keeps, or null.</summary>
        public static string Installed() => DataPlaces.ModRoots().Select(Of).FirstOrDefault(r=>r!=null);

        /// <summary>A file (below StreamingAssets) of which the import needs only what the conversion leaves as it is - a picture's name, a
        /// sound bank, whether it is there: the mod's own in a folder of the player's, else the converted one beside the originals.</summary>
        internal static string Look(string lumi,string path)
        {
            string own=Path.Combine(lumi,Assets,path);
            if (File.Exists(own) || Path.GetFileName(lumi)!=Folder) return own;
            string mod=Path.GetDirectoryName(lumi);
            if (!path.StartsWith(Sounds,StringComparison.Ordinal)) return Path.Combine(mod,path);
            // (the sounds lie in a folder of the platform's name)
            string banks=Path.Combine(mod,Sounds.TrimEnd('/')), name=Path.GetFileName(path);
            return Directory.Exists(banks) ? Directory.GetDirectories(banks).Select(d=>Path.Combine(d,name)).FirstOrDefault(File.Exists) ?? own : own;
        }
    }
}
