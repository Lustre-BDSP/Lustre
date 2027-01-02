#if !SWITCH
// National Dex: the Tera type each Pokemon has of its own (TeraTypeRecord: where it is kept). Only in Luminescent; nothing is stored, shown or changed in
// Brilliant Diamond and Shining Pearl. Nearly every Pokemon has nothing stored and one of its own types; stored are a raid's boss, one changed with
// Tera Shards, a wild Terastallized one, and one whose types an Evolution or a lasting form change would otherwise have taken along.
using System;
using PcPlatform;
using Pml;
using Pml.Personal;
using Pml.PokePara;

namespace NatDex
{
    public static class TeraTypes
    {
        const int Shedinja = 292, Arceus = 493, Silvally = 773, Ogerpon = 1017, Terapagos = 1024;
        // Species with a lasting form of other types: Rotom, Shaymin, Hoopa, Oricorio, Necrozma, Calyrex.
        static bool FormsDiffer(int species) => species is 479 or 492 or 720 or 741 or 800 or 898;

        /// <summary>The option "Each Pokemon's own".</summary>
        public static bool On => Lumi.LumiMode.On && PcGameOptions.On(PcGameOptions.TeraKey) && PcGameOptions.Get(PcGameOptions.TeraKey) == Own;
        public const string Own = "own";

        static readonly string[] s_words = { "Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark", "Fairy" };
        /// <summary>The type's name in the game's language.</summary>
        public static string Word(int type) => PcStartMenuWords.W(type == TeraBattle.Stellar ? "Stellar" : s_words[type]);

        /// <summary>Its name for a list, with its type behind it while each Pokemon has its own.</summary>
        public static string Named(PokemonParam p) => On && Of(p) is var type && type >= 0 ? p.GetNickName() + " (" + Word(type) + ")" : p.GetNickName();

        /// <summary>Its type can be another than the one it was born with: not Ogerpon's and Terapagos', not an egg's, not one's the import lacks.</summary>
        public static bool CanChange(CoreParam p) =>
            Lumi.LumiMode.On && p != null && !p.IsNull() && (int)p.GetMonsNo() is not (Ogerpon or Terapagos) && !p.IsEgg(EggCheckType.BOTH_EGG) && !Missing.Keeps(p);

        /// <summary>What it is now. -1: none (an egg, a Pokemon the import lacks, not in Luminescent).</summary>
        public static int Of(CoreParam p)
        {
            if (!Lumi.LumiMode.On || p == null || p.IsNull() || p.IsEgg(EggCheckType.BOTH_EGG) || Missing.Keeps(p)) return -1;
            int species = (int)p.GetMonsNo(), form = p.GetFormNo();
            if (species == Ogerpon) return TeraBattle.MaskType(form % 4);
            if (species == Terapagos) return TeraBattle.Stellar;
            return Stored(p) is { State: TeraTypeRecord.State.Stored } e ? e.Type : Default(p.GetPersonalRnd(), species, form);
        }

        // (Castform, Darmanitan, Meloetta, Zacian and Zamazenta may stand in a form of the battle's when they are asked: the type is their lasting form's)
        static int Lasting(int species, int form) => species switch { 351 or 648 or 888 or 889 => 0, 555 => form & ~1, _ => form };

        /// <summary>Its type if nothing were stored (tests).</summary>
        internal static int Fallback(CoreParam p) => Of(p) < 0 ? -1 : (int)p.GetMonsNo() is Ogerpon or Terapagos ? Of(p) : Default(p.GetPersonalRnd(), (int)p.GetMonsNo(), p.GetFormNo());

        static int Default(uint personal, int species, int form)
        {
            form = Lasting(species, form);
            if (species is Arceus or Silvally) return 0;                    // (not its plate's or memory's)
            var row = PersonalSystem.GetPersonalData((MonsNo)species, (ushort)form);
            return TeraTypeRecord.Default(personal, (int)row.GetParam(ParamID.TYPE1), (int)row.GetParam(ParamID.TYPE2));
        }

        /// <summary>Its four bytes. A mark that is not ours is told once and left alone.</summary>
        public static TeraTypeRecord.Entry Stored(CoreParam p)
        {
            var record = new byte[TeraTypeRecord.Size];
            p.GetAccessor().Serialize_CoreData(record);
            var e = TeraTypeRecord.Read(record);
            if (!e.MayWrite && !s_told) { s_told = true; PcConfig.Log("TERA TYPE: " + p.GetMonsNo() + " has bytes that are " + e.State + "; left as they are"); }
            return e;
        }
        static bool s_told;

        /// <summary>Gives it this type. False: it cannot have another one, or its bytes are not ours; then nothing has changed.</summary>
        public static bool Set(CoreParam p, int type)
        {
            if (!CanChange(p) || !TeraTypeRecord.Valid(type)) return false;
            var e = Stored(p);
            if (!e.MayWrite) return false;
            Span<byte> four = stackalloc byte[4];
            TeraTypeRecord.Write(four, type, e.State == TeraTypeRecord.State.Stored ? e.First : Of(p));
            return Write(p, four);
        }

        // The record with four other bytes takes the place of the old one only if the game's own coding of it comes to the same bytes.
        internal static bool Write(CoreParam p, ReadOnlySpan<byte> four)
        {
            var accessor = p.GetAccessor();
            bool stats = accessor.HaveCalcData();
            var old = new byte[stats ? Accessor.FULL_SERIALIZE_DATA_SIZE : Accessor.CORE_SERIALIZE_DATA_SIZE];
            if (stats) accessor.Serialize_FullData(old); else accessor.Serialize_CoreData(old);
            byte[] made = TeraTypeRecord.With(old, four);
            var games = new byte[TeraTypeRecord.Size];
            Buffer.BlockCopy(made, 0, games, 0, games.Length);
            TeraTypeRecord.Crypt(games);
            Accessor.updateChecksumAndEncode_Core(games);
            if (!games.AsSpan().SequenceEqual(made.AsSpan(0, games.Length))) { PcConfig.Log("TERA TYPE: not stored, the coded record differs"); return false; }
            Put(accessor, made, stats);
            var back = new byte[old.Length];
            if (stats) accessor.Serialize_FullData(back); else accessor.Serialize_CoreData(back);
            if (back.AsSpan().SequenceEqual(made)) return true;
            Put(accessor, old, stats);
            PcConfig.Log("TERA TYPE: not stored, the record did not come back as written");
            return false;
        }
        static void Put(Accessor accessor, byte[] record, bool stats) { if (stats) accessor.Deserialize_FullData(record); else accessor.Deserialize_CoreData(record); }

        // ---- it keeps its type

        // Before its species or form changes: the type it had is stored if it would have another one afterwards.
        static void Keep(CoreParam p, int species, int form)
        {
            if (!On || !CanChange(p) || species is Ogerpon or Terapagos || Stored(p).State != TeraTypeRecord.State.Empty) return;
            int before = Of(p);
            if (Default(p.GetPersonalRnd(), species, form) == before) return;
            if (Set(p, before)) PcTest.Probe("tera_type_kept");
        }

        /// <summary>CoreParam.Evolve (m258), before anything changes. The form it gets is read as the game reads it.</summary>
        public static void Evolving(CoreParam p, int species, uint route)
        {
            if (!On || !CanChange(p)) return;
            PersonalSystem.LoadEvolutionTable(p.GetMonsNo(), p.GetFormNo());
            Keep(p, species, PersonalSystem.IsEvolvedFormNoSpecified((byte)route) ? PersonalSystem.GetEvolvedFormNo((byte)route) : p.GetFormNo());
        }

        /// <summary>CoreParam.ChangeMonsNo (m258): Shedinja comes from a copy of the Pokemon beside it, without evolving.</summary>
        public static void Becoming(CoreParam p, int species, int form) { if (species == Shedinja) Keep(p, species, form); }

        /// <summary>CoreParam.ChangeFormNo (m223). Not a form that a battle gives and takes back, and not a Pokemon that is only being made: one without a
        /// Trainer (what a wild one has stored says that it is Terastallized).</summary>
        public static void FormChanging(CoreParam p, int form)
        {
            if (FormsDiffer((int)p.GetMonsNo()) && !PlayerWork.isBattling && !string.IsNullOrEmpty(p.GetParentName())) Keep(p, (int)p.GetMonsNo(), form);
        }
    }
}
#endif
