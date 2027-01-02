#if !SWITCH
// National Dex: wild Pokemon that are Terastallized from the start, the wild Tera Pokemon of Scarlet and Violet. Off by default, only while each Pokemon has a
// Tera type of its own (TeraTypes.On). They come up where Alphas do and PcAlphas rolls for both: never one that is both, one at a time.
// What says that a wild one is Terastallized is its stored type (TeraTypes.Set): an ordinary wild Pokemon has none. So nothing else has to be
// kept or sent, and a caught one has its type.
using System;
using PcPlatform;
using Pml.PokePara;

namespace NatDex
{
    public static class TeraWild
    {
        public const string Key = "tera.wild";

        /// <summary>In a session the host's value, whatever this player's own Terastallization is set to meanwhile.</summary>
        public static bool On => Lumi.LumiMode.On && PcGameOptions.On(Key) && (TeraTypes.On || PcGameOptions.SessionValue(Key));

        /// <summary>The type this wild Pokemon is Terastallized into; -1: an ordinary one.</summary>
        /// <param name="team">In a team battle all machines have the same rules, whatever their imports hold.</param>
        public static int Of(CoreParam wild, bool team = false) => On && TeraTypes.CanChange(wild)
            && TeraTypes.Stored(wild) is { State: TeraTypeRecord.State.Stored } e && (team || PcMegaSequence.HasTeraMedia(e.Type)) ? e.Type : -1;

        /// <summary>Tests: the next wild Pokemon that can be one is one, of this type (-1: of the place's).</summary>
        internal static bool Force;
        internal static int ForcedType = -1;

        /// <summary>The type one here gets now. -1: not this species, or the import has no crystal of the type.</summary>
        internal static int Type(int monsNo)
        {
            if ((monsNo & 0xffff) is 1017 or 1024) return -1;       // (Ogerpon, Terapagos: their forms decide)
            int type = ForcedType >= 0 ? ForcedType : Rifts.Champion && PcMegaSequence.HasTeraMedia(TeraBattle.Stellar) && UnityEngine.Random.Range(0, TeraWildRules.StellarOneIn) == 0
                ? TeraBattle.Stellar : Today();
            ForcedType = -1;
            return PcMegaSequence.HasTeraMedia(type) ? type : -1;
        }

        /// <summary>The type of the place the player is at (all of a place's maps have one name) on this day of the player's own clock.</summary>
        internal static int Today()
        {
            int zone = (int)PlayerWork.zoneID;
            var zones = GameManager.mapInfo?.ZoneData;
            string place = zones != null && (uint)zone < (uint)zones.Length ? zones[zone].PokePlaceName : null;
            return TeraWildRules.TypeOf(string.IsNullOrEmpty(place) ? "z" + zone : place, DateTime.Now);
        }

        /// <summary>Its data was just made: three perfect IVs, an attack of its Tera type if it can have one, the type.</summary>
        internal static void Make(PokemonParam p, int type, string where)
        {
            if (!TeraTypes.Set(p, type)) return;
            PcAlphas.Perfect(p);
            if (type != TeraBattle.Stellar) PcAlphas.MoveOf(p, type);
            p.RecoverAll();
            PcConfig.Log("WILD TERA: " + p.GetMonsNo() + " Lv " + p.GetLevel() + ", type " + type + ", " + where);
            PcTest.Probe("wild_tera_" + where);
        }
    }
}
#endif
