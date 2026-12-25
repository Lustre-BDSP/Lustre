// PC platform layer: imported Pokémon whose female has a model of its own.
// The games' tables name it beside the male's under the same species and form (Pyroar, Unfezant, Frillish, Jellicent, Hisuian
// Sneasel). In the import it is a look of its own, numbered 64 past its form, so its model, motions, sockets and sizes are files
// like any form's: 668_0 is the male and 668_64 the female. No game has a form 64. Pokémon whose sexes are forms in the games
// (Meowstic, Indeedee, Basculegion, Oinkologne) need none of this.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal static class SourceForms
    {
        /// <summary>The number Luminescent has for a form of the source games (Sun/Moon on, and Brilliant Diamond's own table). They count
        /// Pikachu's caps from 1; Luminescent's 1 to 6 are the cosplay Pikachu, all female, with models of its own, and the caps
        /// follow as 7 to 14. Its partner Pikachu is 15.</summary>
        internal static int Own(int species,int form) => species!=25 ? form : form switch { >=1 and <=7 => form+6, 8 => 15, 9 => 14, _ => form };

        /// <summary>And back: the number a source game has for it, 0 (the ordinary form) for the cosplay Pikachu, which none has.</summary>
        internal static int Source(int species,int form) => species!=25 ? form : form switch { >=7 and <=13 => form-6, 14 => 9, 15 => 8, _ => 0 };
    }

    public static class SexLooks
    {
        internal const int Female = 64;

        /// <summary>The form of a look.</summary>
        public static int Form(int look) => look % Female;

        // Every imported one, of all the games' tables.
        internal static readonly (int species,int form)[] All = { (215,1), (521,0), (592,0), (593,0), (668,0) };

        /// <summary>Whether a National Dex layer has one of their males, or a cap Pikachu under a cosplay Pikachu's number. A layer from
        /// X/Y, Omega Ruby/Alpha Sapphire or Sun/Moon alone lacked the female Meowstic.</summary>
        internal static bool HasMales(string modDir)
        {
            bool Has(int species,int form) => modDir!=null && File.Exists(Path.Combine(modDir,"NatDex","Models",$"{species}_{form}.ref"));
            return All.Any(k=>Has(k.species,k.form)) || Has(25,1) || Has(678,0) && !Has(678,1);
        }

        /// <summary>One entry of a game's model table. The first entry of a form is its look, and a female entry with other files
        /// a second one, for the Pokémon whose models are imported: BDSP has its own species in both sexes.</summary>
        internal static void Add(Dictionary<(int,int),string> folders,int species,int form,int sex,string folder)
        {
            form=SourceForms.Own(species,form);
            if (folders.TryAdd((species,form),folder) || sex!=1 || !NatDexImport.Target(species,form)) return;
            if (folders[(species,form)]!=folder) folders.TryAdd((species,form+Female),folder);
        }
    }
}
