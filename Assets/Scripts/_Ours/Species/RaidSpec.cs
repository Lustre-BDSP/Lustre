#if !SWITCH
// Raids: what one raid is made of - everything that has to be the same in every game that takes part. Our own.
// The one who starts it makes it (Make): the Pokemon behind the tear, how strong, with Terastallization or without, the computer partners for the empty places.
// What follows from that (the boss's moves, its HP, its Tera type) every game works out itself with the same RaidMaker; a raid between players also sends the
// results, only to be compared. Fault says what in a raid from somebody else cannot have come out of Make.
using System;
using System.Collections.Generic;
using Pml;
using Pml.PokePara;

namespace NatDex
{
    public sealed class RaidSpec
    {
        public RaidTable.Difficulty Difficulty;
        public bool Tera;                                   // everybody can use Terastallization, and the boss is Terastallized if there is a crystal of its type
        public PokemonParam Found;                          // the Pokemon behind the tear as it is caught: its own moves, its ordinary HP
        public readonly List<RaidMaker.Partner> Partners = new();
        // worked out of it
        public PokemonParam Fighter;                        // Found as the boss
        public RaidTable.Boss Boss;

        public const int Places = 4;
        public int People => Places - Partners.Count;

        /// <summary>A raid with this Pokemon (which is not changed) for so many people. any: partners picked without regard to the boss (balance tests).</summary>
        public static RaidSpec Make(PokemonParam found, RaidTable.Difficulty difficulty, int people, bool tera, Random random, bool any = false)
        {
            if (found == null || people < 1 || people > Places || !Pml.Personal.PersonalSystem.CheckPokeExist(found.GetMonsNo(), found.GetFormNo()) || Missing.Is((int)found.GetMonsNo(), found.GetFormNo())) return null;
            var spec = new RaidSpec { Difficulty = difficulty, Tera = tera, Found = new PokemonParam(found) };
            spec.Found.RecoverAll();
            spec.WorkOut();
            spec.Partners.AddRange(RaidMaker.Partners(spec.Fighter, spec.Boss, random, any, Places - people));
            RaidGimmicks.Equip(spec.Partners, tera);
            return spec;
        }

        /// <summary>The boss of Found.</summary>
        public void WorkOut()
        {
            Fighter = new PokemonParam(Found);
            Boss = RaidMaker.Boss(Fighter, Difficulty, Tera);
        }

        // ---- a raid that came from somebody else

        /// <summary>Why this cannot be a raid of RaidSpec.Make, or null. Asked before anything of it is used; its Pokemon have passed the checks of every
        /// Pokemon from outside already.</summary>
        public string Fault()
        {
            var rules = RaidTable.Of(Difficulty);
            int species = (int)Found.GetMonsNo(), form = Found.GetFormNo();
            if (!Rifts.Pool.Has(species, form)) return "a boss that is behind no tear: " + species + "/" + form;
            if (Found.GetLevel() != rules.Level) return "a boss of level " + Found.GetLevel();
            if (Found.GetTalentPowerMaxNum() < rules.PerfectIvs) return "a boss with " + Found.GetTalentPowerMaxNum() + " perfect IVs";
            // (everybody who wins gets it: nothing a wild one could not have)
            var kind = Pml.Personal.PersonalSystem.GetPersonalData(Found.GetMonsNo(), Found.GetFormNo());
            if (Found.GetItem() is var item && item != 0 && item != kind.item1 && item != kind.item2 && item != kind.item3) return "a boss with item " + item;
            for (int i = 0; i < 6; i++) if (Found.GetEffortPower((PowerID)i) != 0) return "a boss with training";
            for (byte i = 0; i < 4; i++)
                if (Found.GetWazaNo(i) is var move && move != WazaNo.NULL && !Learns(Found, move)) return "a boss with move " + (int)move;
            if (Partners.Count > Places - 2) return Partners.Count + " computer partners";
            var seen = new HashSet<int>();
            foreach (var p in Partners)
            {
                var trainer = Array.Find(RaidTable.Partners, t => t.TrainerType == p.TrainerType);
                if (trainer == null || !seen.Add(p.TrainerType)) return "a partner of class " + p.TrainerType;
                var row = Array.Find(trainer.Pokemon, x => x.species == (int)p.Poke.GetMonsNo());
                if (row.moves == null || p.Poke.GetFormNo() != 0 || p.Poke.GetLevel() != rules.Level || p.Poke.GetTalentPowerMaxNum() < RaidMaker.PartnerIvs) return "a partner's " + (int)p.Poke.GetMonsNo();
                for (byte i = 0; i < 4; i++) if ((int)p.Poke.GetWazaNo(i) != (i < row.moves.Length ? row.moves[i] : 0)) return "a partner with move " + (int)p.Poke.GetWazaNo(i);
                if (!RaidGimmicks.CanBe(p, Tera)) return "a partner with item " + p.Poke.GetItem() + (p.Tera ? " and a Tera type" : "");
            }
            return null;
        }

        static bool Learns(PokemonParam poke, WazaNo move)
        {
            Pml.Personal.PersonalSystem.LoadWazaOboeData(poke.GetMonsNo(), poke.GetFormNo());
            for (ushort i = 0, n = Pml.Personal.PersonalSystem.GetWazaOboeNum(); i < n; i++)
                if (Pml.Personal.PersonalSystem.GetWazaOboeWazaNo(i) == (int)move && Pml.Personal.PersonalSystem.GetWazaOboeLevel(i) <= poke.GetLevel()) return true;
            return false;
        }

        /// <summary>The HP factor as it goes over the wire: hundredths.</summary>
        public int HpHundredths => (int)Math.Round(Boss.HpFactor * 100f);
    }
}
#endif
