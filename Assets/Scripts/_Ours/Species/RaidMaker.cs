#if !SWITCH
// Raids: the boss out of any Pokemon of a tear, and the computer partners that suit it. Our own; the numbers are RaidTable's.
// Violet keeps a table of bosses with their moves and Tera types. Behind a tear can be any of some 430 Pokemon, so the same things are worked out here:
//   moves      the best four attacks it learns by its level, of different types, its own types first; one without any gets its types' usual ones
//   Tera type  the type of the strongest of them that is its own (Terastallization on, and its crystal in the import); else an ordinary boss
//   HP         evened out by how sturdy its kind is, so that a raid takes about as long against a frail one as against a wall
using System;
using System.Collections.Generic;
using Pml;
using Pml.Personal;
using Pml.PokePara;
using Pml.WazaData;

namespace NatDex
{
    public static class RaidMaker
    {
        /// <summary>The boss made of this Pokemon (which is changed: its moves, all PP and HP). The same Pokemon gives the same boss in every game with the same tables.</summary>
        public static RaidTable.Boss Boss(PokemonParam poke, RaidTable.Difficulty difficulty, bool tera)
        {
            var rules = RaidTable.Of(difficulty);
            var moves = Moves(poke);
            var boss = new RaidTable.Boss
            {
                Difficulty = difficulty, Rules = rules, Species = (int)poke.GetMonsNo(), Form = poke.GetFormNo(),
                Moves = moves.ToArray(), ExtraMove = moves[0]
            };
            foreach (int move in moves)
                if (WazaDataSystem.GetTarget((WazaNo)move) is WazaTarget.TARGET_ENEMY_ALL or WazaTarget.TARGET_OTHER_ALL) { boss.ExtraMove = move; break; }
            for (byte i = 0; i < 4; i++) poke.SetWaza(i, i < moves.Count ? (WazaNo)moves[i] : WazaNo.NULL);
            poke.RecoverAll();
            boss.TeraType = tera ? TeraCommands.BossType(poke) : -1;
            boss.HpFactor = (float)Math.Round(rules.HpFactor * Even(poke) * (boss.TeraType < 0 ? rules.PlainHp : 1f), 2);       // (as fine as RaidSpec sends it)
            return boss;
        }

        // How sturdy a Pokemon of these base values is at a level, all IVs, no effort.
        static double Sturdy(int hp, int defense, int spDef, int level)
        {
            double Stat(int b) => (2 * b + 31) * level / 100.0 + 5;
            return (Stat(hp) + level + 5) * 2 / (1 / Stat(defense) + 1 / Stat(spDef));
        }
        static float Even(PokemonParam poke)
        {
            var p = PersonalSystem.GetPersonalData(poke.GetMonsNo(), poke.GetFormNo());
            int level = (int)poke.GetLevel();
            double ratio = Sturdy(RaidTable.EvenHp, RaidTable.EvenDefense, RaidTable.EvenSpDef, level) / Sturdy(p.basic_hp, p.basic_def, p.basic_spdef, level);
            return Math.Clamp((float)Math.Pow(ratio, RaidTable.EvenPower), RaidTable.EvenLeast, RaidTable.EvenMost);
        }

        // ---- moves

        // Attacks a boss is not given: they end it, need something it lacks, do nothing most of the time, or come turns later.
        static readonly HashSet<int> s_never = new()
        {
            120, 153, 802, 515,             // Self-Destruct, Explosion, Misty Explosion, Final Gambit
            796, 720, 835, 165,             // Steel Beam, Mind Blown, Chloroblast (half its HP), Struggle
            264, 138, 173, 387, 252, 660,   // Focus Punch, Dream Eater, Snore, Last Resort, Fake Out, First Impression
            389, 909, 918, 562, 485, 255,   // Sucker Punch, Thunderclap, Upper Hand, Belch, Synchronoise, Spit Up
            248, 353, 704, 690, 809, 682, 892, 621      // Future Sight, Doom Desire, Shell Trap, Beak Blast, Poltergeist, Burn Up, Double Shock, Hyperspace Fury
        };

        // A type's usual attacks, physical and special, in the game's order of types: for a kind that learns none (Cosmog) or none of its own type.
        static readonly (int physical, int special)[] s_usual =
        {
            (34, 161), (280, 396), (332, 403), (398, 188), (89, 414), (157, 408), (404, 405), (421, 247), (442, 430),
            (424, 53), (127, 57), (348, 412), (9, 85), (428, 94), (8, 58), (337, 406), (242, 399), (583, 605)
        };

        /// <summary>What an attack is worth to this Pokemon: power, how often it hits, the better of its two attacks, its own type. 0: none for a raid.</summary>
        internal static double Worth(PokemonParam user, WazaNo move, PokeType? against1 = null, PokeType? against2 = null)
        {
            if (move == WazaNo.NULL || !WazaDataSystem.IsValid(move) || !WazaDataSystem.IsDamage(move) || s_never.Contains((int)move)
                || WazaDataSystem.GetCategory(move) == WazaCategory.ICHIGEKI
                || WazaDataSystem.GetFlag(move, WazaFlag.TAME) || WazaDataSystem.GetFlag(move, WazaFlag.TIRE)) return 0;
            double power = WazaDataSystem.GetPower(move);
            if (power < 20 && WazaDataSystem.GetHitCountMax(move) < 2) return 0;       // (its power depends on something: 1 in the table)
            power *= Math.Max(1, (WazaDataSystem.GetHitCountMin(move) + WazaDataSystem.GetHitCountMax(move)) / 2.0);
            if (!WazaDataSystem.IsAlwaysHit(move)) power *= Math.Min(100, (int)WazaDataSystem.GetHitPer(move)) / 100.0;
            bool physical = WazaDataSystem.GetDamageType(move) == WazaDamageType.PHYSIC;
            power *= user.GetPower(physical ? PowerID.ATK : PowerID.SPATK) / 100.0;
            int type = WazaDataSystem.GetType(move);
            if (type == (int)user.GetType1() || type == (int)user.GetType2()) power *= 1.5;
            // (Draco Meteor and the like: strong once, weaker each time after)
            if (WazaDataSystem.GetCategory(move) == WazaCategory.DAMAGE_EFFECT_USER && WazaDataSystem.GetRankEffectCount(move) > 0
                && WazaDataSystem.GetRankEffect(move, 0, out int volume) is WazaRankEffect.ATTACK or WazaRankEffect.SP_ATTACK && volume < 0) power *= .65;
            if (against1 is { } first) power *= Against(type, first, against2 ?? first);
            return power;
        }

        /// <summary>How well an attack of this type does against these types: 0 to 4.</summary>
        internal static double Against(int attack, PokeType first, PokeType second)
        {
            if ((uint)attack >= 18) return 1;
            double One(PokeType t) => (int)Pml.Battle.TypeAffinity.CalcAffinity((PokeType)attack, t, false) is int id && id == 0 ? 0 : Math.Pow(2, id - (int)Pml.Battle.TypeAffinity.AffinityID.TYPEAFF_1);
            return first == second ? One(first) : One(first) * One(second);
        }

        static List<int> Moves(PokemonParam poke)
        {
            var found = new List<(int move, int type, double worth)>();
            void Try(int move)
            {
                if (found.Exists(f => f.move == move)) return;
                double worth = Worth(poke, (WazaNo)move);
                if (worth > 0) found.Add((move, WazaDataSystem.GetType((WazaNo)move), worth));
            }
            PersonalSystem.LoadWazaOboeData(poke.GetMonsNo(), poke.GetFormNo());
            int level = (int)poke.GetLevel();
            for (ushort i = 0, n = PersonalSystem.GetWazaOboeNum(); i < n; i++)
                if (PersonalSystem.GetWazaOboeLevel(i) <= level) Try(PersonalSystem.GetWazaOboeWazaNo(i));
            // its own types: at least one attack of a decent power each
            bool strong = poke.GetPower(PowerID.ATK) > poke.GetPower(PowerID.SPATK);
            foreach (int own in new[] { (int)poke.GetType1(), (int)poke.GetType2() })
                if ((uint)own < 18 && !found.Exists(f => f.type == own && WazaDataSystem.GetPower((WazaNo)f.move) >= 60))
                    Try(strong ? s_usual[own].physical : s_usual[own].special);
            found.Sort((a, b) => a.worth != b.worth ? b.worth.CompareTo(a.worth) : a.move.CompareTo(b.move));
            var chosen = new List<int>();
            var types = new HashSet<int>();
            bool Own(int type) => type == (int)poke.GetType1() || type == (int)poke.GetType2();
            foreach (var f in found) if (Own(f.type) && types.Add(f.type)) chosen.Add(f.move);
            foreach (var f in found) if (chosen.Count < 4 && types.Add(f.type)) chosen.Add(f.move);
            foreach (var f in found) if (chosen.Count < 4 && !chosen.Contains(f.move)) chosen.Add(f.move);
            return chosen;
        }

        // ---- the partners

        public const int PartnerIvs = 3;                    // perfect ones at least
        public sealed class Partner { public int TrainerType; public PokemonParam Poke; public bool Tera; }        // Tera: it Terastallizes

        /// <summary>So many of the five (alone three), each with the Pokemon of its own that does best against this boss; no two alike.</summary>
        public static List<Partner> Partners(PokemonParam boss, RaidTable.Boss row, Random random, bool any = false, int count = 3)
        {
            var who = new List<RaidTable.Partner>(RaidTable.Partners);
            var team = new List<Partner>();
            // (a Terastallized boss defends with its Tera type alone)
            PokeType first = row.TeraType >= 0 && row.TeraType < 18 ? (PokeType)row.TeraType : boss.GetType1(),
                second = row.TeraType >= 0 && row.TeraType < 18 ? (PokeType)row.TeraType : boss.GetType2();
            while (team.Count < count)
            {
                var trainer = who[random.Next(who.Count)];
                who.Remove(trainer);
                if (any)        // (balance tests: whatever they have with them, as people do)
                {
                    var (species, moves) = trainer.Pokemon[random.Next(trainer.Pokemon.Length)];
                    team.Add(new Partner { TrainerType = trainer.TrainerType, Poke = RaidBattle.Make(species, 0, row.Rules.Level, PartnerIvs, moves) });
                    continue;
                }
                PokemonParam best = null;
                double most = -1;
                foreach (var (species, moves) in trainer.Pokemon)
                {
                    var one = RaidBattle.Make(species, 0, row.Rules.Level, PartnerIvs, moves);
                    double hit = 0, taken = 0;
                    foreach (int move in moves) hit = Math.Max(hit, Worth(one, (WazaNo)move, first, second));
                    foreach (int move in row.Moves) taken = Math.Max(taken, Worth(boss, (WazaNo)move, one.GetType1(), one.GetType2()));
                    double value = hit / Math.Max(1, taken) * one.GetPower(PowerID.HP) * Math.Min(one.GetPower(PowerID.DEF), one.GetPower(PowerID.SPDEF));
                    if (value > most) { most = value; best = one; }
                }
                team.Add(new Partner { TrainerType = trainer.TrainerType, Poke = best });
            }
            return team;
        }
    }
}
#endif
