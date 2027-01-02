#if !SWITCH
// Raids: four trainers against one boss. Every number of a raid is here and nowhere else.
// (Values a balance test changes from outside, PcTest "raid set", are fields; the rest are constants.)
// Origin of a number: [Violet] = from its raid tables, [Shield] = BDSP's own battle engine still has it, [ours] = chosen for turn-based play.
using System;

namespace NatDex
{
    public static class RaidTable
    {
        // ---- two difficulties: Normal, where a sensible team usually wins, and Hard, chosen when the raid is started
        public enum Difficulty { Normal, Hard }

        public sealed class Rules
        {
            public int Level, PerfectIvs;               // of the boss (perfect IVs at least: a tear can hold a better one)
            public int Turns, FaintCost;                // the common limit; what a faint of a person's Pokemon takes off it (a computer partner's: nothing)
            public float HpFactor;                      // on the base value of the HP of a boss as sturdy as Kyurem (RaidMaker evens the others out)
            public int ShieldAt, ShieldSize;            // up at this percentage of its HP; breaks after this much of its HP in (reduced) damage
            public int TwiceBelow, TwiceEvery;          // two moves in every n-th turn once its HP are below this percentage; 0 never
            public int TwiceAlwaysBelow;                // ... and in every turn below this one
            public Extra[] Extras;
            public float PlainHp;                       // the HP of an ordinary boss (Terastallization off) beside a Terastallized one's: more,
                                                        // for that one hits harder and has one type to be hit in, not two
        }
        public enum Act { Move, ResetPlayers, ResetBoss, Drain }
        public readonly struct Extra
        {
            public readonly int Hp; public readonly Act Act;                        // at this percentage of its HP
            public Extra(int hp, Act act) { Hp = hp; Act = act; }
        }

        // Shape after Violet's 5-star rows: level 75, 4 perfect IVs, up to six extra actions, its own stat changes reset at half its HP. x20 HP there, for a
        // fight in real time; far less here, where everybody has one move a turn.
        public static readonly Rules Normal = new Rules
        {
            Level = 75, PerfectIvs = 4,                 // [Violet]
            Turns = 15, FaintCost = 1,                  // [ours] (Violet: seconds)
            HpFactor = 11f, PlainHp = 1.1f,             // [ours]
            ShieldAt = 60, ShieldSize = 12,             // [Violet] up at 40 to 65 %, [ours] the size
            Extras = new[] { new Extra(75, Act.ResetPlayers), new Extra(50, Act.ResetBoss), new Extra(25, Act.Move) },      // [ours], its kinds [Violet]
        };
        // ... and after its 6-star rows: level 90, 5 perfect IVs, the shield earlier and tougher. Harder by what the boss does, hardly by its HP.
        public static readonly Rules Hard = new Rules
        {
            Level = 90, PerfectIvs = 5,                 // [Violet]
            Turns = 15, FaintCost = 1,                  // [ours]
            HpFactor = 11.5f, PlainHp = 1.13f,          // [ours] hardly more than on Normal: it moves twice
            ShieldAt = 65, ShieldSize = 16,             // [Violet] up at 35 to 75 %, most 60; [ours] the size
            TwiceBelow = 80, TwiceEvery = 2, TwiceAlwaysBelow = 25,                 // [ours] (Violet's boss acts on its own clock)
            Extras = new[] { new Extra(85, Act.Move), new Extra(70, Act.ResetPlayers), new Extra(50, Act.ResetBoss), new Extra(45, Act.Drain),
                new Extra(30, Act.Move), new Extra(15, Act.ResetPlayers) },         // [ours], its kinds [Violet]
        };
        public static Rules Of(Difficulty d) => d == Difficulty.Hard ? Hard : Normal;

        /// <summary>Every number of a raid in one: two games with different ones cannot fight the same raid (MpTeamData.Sums).</summary>
        public static uint Sum()
        {
            var s = new Udpr.Multiplayer.MpSum();
            long F(float f) => (long)Math.Round(f * 1000.0);
            foreach (var r in new[] { Normal, Hard })
            {
                s = s.Add(r.Level).Add(r.PerfectIvs).Add(r.Turns).Add(r.FaintCost).Add(F(r.HpFactor)).Add(r.ShieldAt).Add(r.ShieldSize).Add(r.TwiceBelow).Add(r.TwiceEvery).Add(r.TwiceAlwaysBelow)
                    .Add(F(r.PlainHp)).Add(r.Extras.Length);
                foreach (var x in r.Extras) s = s.Add(x.Hp).Add((int)x.Act);
            }
            s = s.Add(TurnsOut).Add(Cheers).Add(FullCharge).Add(DrainCost).Add(CatchLevel).Add(Ai).Add(CheerStages).Add(CheerHealPercent).Add(ShieldDamage).Add(ShieldDamageTera)
                .Add(ShieldDamageOther).Add(ShieldDamageZ).Add(ShieldDamageMega).Add(ShieldDamageFocus).Add(ShieldPieces).Add(EvenHp).Add(EvenDefense).Add(EvenSpDef).Add(F(EvenPower)).Add(F(EvenLeast)).Add(F(EvenMost));
            foreach (var t in Partners)
            {
                s = s.Add(t.TrainerType);
                foreach (var (species, moves) in t.Pokemon) { s = s.Add(species); foreach (int m in moves) s = s.Add(m); }
            }
            return s.Value;
        }

        // ---- the raid as a whole ----
        public const int TurnsOut = 1;                  // [ours] turns a fainted trainer sits out before the Pokemon is back at full HP (Shield: 2)
        public const int Cheers = 3;                    // [ours; Violet's number from memory] cheers of each trainer
        public static int FullCharge = 3;                // [ours; Violet's number from memory] attacks that hit before one's own Terastal, or full focus without it
        public const int DrainCost = 2;                 // [ours] charge one drain takes from everybody
        public const int CatchLevel = 75;               // [Violet] captureLv of the 5- and 6-star rows: the caught copy's level at most

        public const uint Ai = 1 | 2 | 4 | 8;           // the game's AI scripts: basic, strong, expert, several battlers (as its Battle Tower doubles)

        // ---- sizes on the field, metres; ours ----
        public const float Tallest = 2.6f, TallestBoss = 6.5f, Larger = 1.6f;      // (Larger: how much larger than its species the boss stands)

        // ---- cheers (whole team) ----
        public const int CheerStages = 1;               // [ours] stages of both attacks / both defences
        public static int CheerHealPercent = 50;         // [ours] share of its HP each partner gets back; conditions are cured too

        // ---- the shield, in percent of the ordinary damage, by what the attacker can use ----
        public static int ShieldDamage = 20;             // [Violet] powerChargeDamageRate, all 4- to 6-star rows
        public const int ShieldDamageTera = 75;         // [Violet] powerChargeGemDamageRate, 5 and 6 stars: a Terastallized attacker's own Tera type
        // [ours] a Terastallized attacker's other moves: as much as full focus, or turning Terastallization on would be a disadvantage (Violet, which has
        // no focus: 35, powerChargeChangeGemDamageRate)
        public static int ShieldDamageOther = 50;
        public const int ShieldDamageZ = 75;            // [ours] a Z-Move: once a battle, as strong an answer as the Tera type
        public const int ShieldDamageMega = 50;         // [ours] a Mega Evolved Pokemon (also Primal Reversion, Ultra Burst), every move
        public static int ShieldDamageFocus = 50;        // [ours] full focus: a Pokemon that cannot Terastallize in this battle, after three attacks that hit
        public const int ShieldPieces = 20;             // [ours] how finely the bar is drawn (the engine's gauge counts in pieces)

        // ---- how the boss is made from any Pokemon of a tear (RaidMaker) ----
        // [ours] the sturdiness the HP factors are meant for: Kyurem's base HP, Defense and Sp. Def, with which they were measured. A frailer boss gets
        // more HP, a sturdier one less, most of the way (the power) and within bounds.
        public const int EvenHp = 125, EvenDefense = 90, EvenSpDef = 90;
        public const float EvenPower = .75f, EvenLeast = .45f, EvenMost = 2.2f;

        public sealed class Boss
        {
            public Difficulty Difficulty;
            public Rules Rules;
            public int Species, Form, TeraType = -1;    // (-1: an ordinary boss, Terastallization is off)
            public float HpFactor;
            public int[] Moves;
            public int ExtraMove;                       // for Act.Move: the one that hits everybody, if it has one
        }

        // ---- the computer partners: the five who walk with the player in BDSP's story. Their classes have a battle model seen from behind. Three of them come,
        // each with the one of its Pokemon that suits the boss best, at the boss's level. [ours]
        public sealed class Partner { public int TrainerType; public (int species, int[] moves)[] Pokemon; }
        public static readonly Partner[] Partners =
        {
            new Partner { TrainerType = 95, Pokemon = new[] {
                (407, new[] { 412, 188, 605, 402 }),        // Roserade: Energy Ball, Sludge Bomb, Dazzling Gleam, Seed Bomb
                (134, new[] { 57, 58, 352, 151 }),          // Vaporeon: Surf, Ice Beam, Water Pulse, Acid Armor
                (468, new[] { 605, 403, 396, 86 }) } },     // Togekiss: Dazzling Gleam, Air Slash, Aura Sphere, Thunder Wave
            new Partner { TrainerType = 96, Pokemon = new[] {
                (65, new[] { 94, 247, 411, 605 }),          // Alakazam: Psychic, Shadow Ball, Focus Blast, Dazzling Gleam
                (462, new[] { 85, 430, 161, 393 }),         // Magnezone: Thunderbolt, Flash Cannon, Tri Attack, Magnet Rise
                (121, new[] { 57, 94, 58, 85 }) } },        // Starmie: Surf, Psychic, Ice Beam, Thunderbolt
            new Partner { TrainerType = 97, Pokemon = new[] {
                (448, new[] { 370, 430, 396, 14 }),         // Lucario: Close Combat, Flash Cannon, Aura Sphere, Swords Dance
                (376, new[] { 309, 428, 89, 418 }),         // Metagross: Meteor Mash, Zen Headbutt, Earthquake, Bullet Punch
                (373, new[] { 337, 89, 53, 242 }) } },      // Salamence: Dragon Claw, Earthquake, Flamethrower, Crunch
            new Partner { TrainerType = 98, Pokemon = new[] {
                (59, new[] { 394, 242, 370, 245 }),         // Arcanine: Flare Blitz, Crunch, Close Combat, Extreme Speed
                (461, new[] { 420, 400, 8, 404 }),          // Weavile: Ice Shard, Night Slash, Ice Punch, X-Scissor
                (169, new[] { 440, 403, 404, 109 }) } },    // Crobat: Cross Poison, Air Slash, X-Scissor, Confuse Ray
            new Partner { TrainerType = 99, Pokemon = new[] {
                (344, new[] { 414, 94, 58, 246 }),          // Claydol: Earth Power, Psychic, Ice Beam, Ancient Power
                (467, new[] { 53, 85, 411, 94 }),           // Magmortar: Flamethrower, Thunderbolt, Focus Blast, Psychic
                (464, new[] { 89, 157, 224, 9 }) } },       // Rhyperior: Earthquake, Rock Slide, Megahorn, Thunder Punch
        };
    }
}
#endif
