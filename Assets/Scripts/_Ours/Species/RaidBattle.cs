#if !SWITCH
// Raids: the start and the end of the battle. Our own.
// BDSP's battle engine is Sword and Shield's and still has their raid rule (BTL_RULE_RAID: clients 0-3 on one side, the boss is client 4). No code of
// the game sets it up, so this does; RaidView supplies what the battle's view lacks. Reached from a distortion rift (RiftRoom) with the option on.
// Alone with three computer partners (Start), or with other players (MpRaid; docs/MULTIPLAYER_SECURITY.md, "Raids"): what the raid is made of is a
// RaidSpec, the same in every game of it; Take and Fill turn it into this battle.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.Trainer;
using PcPlatform;
using Pml;
using Pml.PokePara;

namespace NatDex
{
    public static class RaidBattle
    {
        public const string Option = "natdex.raids";

        public static RaidTable.Boss Boss { get; private set; }

        public static bool Is(MainModule main) => main != null && main.GetRule() == BtlRule.BTL_RULE_RAID;
        /// <summary>The first so many of the four trainers are people, the others computer partners (alone: the player).</summary>
        public static int People { get; private set; } = 1;
        /// <summary>(tests) Faints count as if this many people were in the raid.</summary>
        public static int CountAs;
        /// <summary>One of the computer partners of a raid.</summary>
        public static bool Partner(MainModule main, byte client) => Boss != null && client >= People && client < RaidSpec.Places && Is(main);

        /// <summary>For balance tests: partners picked without regard to the boss.</summary>
        public static bool AnyPartners;

        static RaidTable.Difficulty s_difficulty;
        static WazaNo[] s_moves;                        // of the boss before it became one: the caught copy has these again

        /// <summary>From the field, idle: this Pokemon of the player and three computer partners against the boss. poke is the one of the tear (its
        /// shininess, its IVs).</summary>
        public static bool Start(PokemonParam poke, RaidTable.Difficulty difficulty, PokemonParam own)
        {
            if (own == null) return false;
            var spec = RaidSpec.Make(poke, difficulty, 1, TeraCommands.RaidOn, s_random, AnyPartners);
            if (spec == null) return false;
            Take(spec);
            var enemy = new PokeParty();
            enemy.AddMember(spec.Fighter);
            // the arena, the weather and the music as for any wild battle here; the parameters are changed before the battle reads them
            PlayerWork.MovePokemonIndex = -1;                                   // (no roaming Pokemon of the game is meant)
            FieldManager.Instance.EventWildBattle(enemy, false, true, false, true);
            var bsp = PlayerWork.battleSetupParam;
            var mine = new PokeParty();
            mine.AddMember(new PokemonParam(own));
            mine.RecoverAll();
            bsp.party[0] = mine;
            var boss = bsp.party[1];                                            // (as the game made it: with the item a wild one may hold)
            Fill(bsp, spec);
            bsp.party[(int)BTL_CLIENT_ID.BTL_CLIENT_RAID_BOSS] = boss;
            Note(spec, (int)own.GetMonsNo() + " Lv " + own.GetLevel());
            return true;
        }

        /// <summary>The computer plays this place of the team: a partner, or somebody who went away.</summary>
        public static bool Computer(int client) => client >= People && client < RaidSpec.Places || Udpr.Multiplayer.MpTeamBattle.HasLeft(client);

        /// <summary>This raid is the one that is fought now: what the rules, the view and the after-battle ask for.</summary>
        internal static void Take(RaidSpec spec)
        {
            Boss = spec.Boss;
            People = spec.People;
            s_difficulty = spec.Difficulty;
            s_moves = new WazaNo[4];
            for (byte i = 0; i < 4; i++) s_moves[i] = i < spec.Found.GetWazaCount() ? spec.Found.GetWazaNo(i) : WazaNo.NULL;
            RaidGimmicks.Take(spec);
        }

        /// <summary>What makes a battle's parameters a raid: the rule, the boss, the computer partners. The people's own places are the caller's.</summary>
        internal static void Fill(BATTLE_SETUP_PARAM bsp, RaidSpec spec)
        {
            bsp.rule = BtlRule.BTL_RULE_RAID;
            bsp.multiMode = spec.People switch { 1 => BtlMultiMode.BTL_MULTIMODE_RAID_PAAA_A, 2 => BtlMultiMode.BTL_MULTIMODE_RAID_PPAA_A,
                3 => BtlMultiMode.BTL_MULTIMODE_RAID_PPPA_A, _ => BtlMultiMode.BTL_MULTIMODE_RAID_PPPP_A };
            bsp.party[(int)BTL_CLIENT_ID.BTL_CLIENT_RAID_BOSS] = One(spec.Fighter);
            for (int i = 0; i < spec.Partners.Count; i++)
            {
                int client = spec.People + i;
                Setup.normalTrainer(bsp, (BTL_CLIENT_ID)client, TrainerOf(spec.Partners[i].TrainerType));
                bsp.party[client] = One(spec.Partners[i].Poke);
            }
            // (competitor "wild": every computer client of the battle, partners and boss, plays by these; none would leave the boss without a move)
            bsp.wildPokeAiBitFlag = RaidTable.Ai;
            var raid = bsp.raidBattleParam;
            raid.bossGrade = 5;
            raid.bossCaptureDifficulty = RaidBossCaptureDifficulty.SUCCESS;
            raid.needApplyCaptureCoefForSpGDuplication = false;
            var desc = raid.bossDesc;
            desc.hpCoef = spec.Boss.HpFactor;
            desc.gWazaFrequency = 0;                                            // (no Dynamax moves)
            desc.actNum = 1;                                                    // (RaidRules: a second one in some turns)
            desc.gWallGaugeMax = desc.gWallGaugeInit = RaidTable.ShieldPieces;
            desc.gWallRepairTurn = 0;
            Array.Clear(desc.angryHPThreshold, 0, desc.angryHPThreshold.Length);
        }
        static PokeParty One(PokemonParam poke) { var party = new PokeParty(); party.AddMember(poke); return party; }

        internal static void Note(RaidSpec spec, string own)
        {
            var boss = spec.Boss;
            PcTest.Probe("raid_start_" + spec.Difficulty);
            PcConfig.Log("RAID: " + spec.Difficulty + ", " + spec.People + (spec.People == 1 ? " person" : " people") + ", boss " + boss.Species + "/" + boss.Form + " Lv " + spec.Fighter.GetLevel()
                + " moves " + string.Join(",", boss.Moves) + " (extra " + boss.ExtraMove + ") HP x" + boss.HpFactor.ToString("F1") + (boss.TeraType < 0 ? ", ordinary" : ", Tera type " + boss.TeraType)
                + "; own " + own + "; partners " + string.Join(", ", spec.Partners.ConvertAll(p => (int)p.Poke.GetMonsNo() + (p.Poke.GetItem() != 0 ? " with " + p.Poke.GetItem() : ""))));
        }
        static readonly System.Random s_random = new System.Random();

        internal static PokemonParam Make(int species, int form, int level, int perfect, int[] moves)
        {
            var one = global::Dpr.EncountTools.CreateSimpleParty((MonsNo)species, level, MonsNo.NULL, 1, null, 0xFF, 0xFFFF, 0xFF, 0xFFFF,
                (ushort)form, 0, (byte)perfect).GetMemberPointer(0);
            if (one.GetFormNo() != form) one.ChangeFormNo((ushort)form, null);
            if (moves != null)
                for (int i = 0; i < 4; i++) one.SetWaza((byte)i, i < moves.Length ? (WazaNo)moves[i] : WazaNo.NULL);
            one.RecoverAll();
            return one;
        }

        // any trainer of the class (the five partners of BDSP's story: their classes have models for the near side)
        static TrainerID TrainerOf(int type)
        {
            for (int id = 1; id < (int)TrainerID.MAX; id++)
            {
                var row = TrainerSystem.GetTrainerData((TrainerID)id);
                if (row != null && (int)row.TypeID == type) return (TrainerID)id;
            }
            return (TrainerID)1;
        }

        /// <summary>EncountTools.OnPostBattle (entry): the game reads the caught Pokemon from party 1 and writes party 0 back over the player's.
        /// In a raid 1 is a partner and 0 a healed copy: the boss goes where the game looks, the player's party stays as it was. A lost raid is
        /// no defeat of the player: no blackout. And nothing the copies went through (a faint, a turn) belongs to a Pokemon of the party.</summary>
        public static void AfterBattle(BATTLE_SETUP_PARAM bsp, PokeParty player)
        {
            if (bsp == null || bsp.rule != BtlRule.BTL_RULE_RAID) return;
            PcConfig.Log("RAID: over, " + bsp.result);
            LastResult = bsp.result;
            Finished++;
            var same = new PokeParty();
            same.CopyFrom(player);
            bsp.party[0] = same;
            bsp.party[1] = bsp.party[4];
            if (bsp.result == BtlResult.BTL_RESULT_CAPTURE)
            {
                Copy(bsp.party[1].GetMemberPointer(0));
                Keep(bsp.party[1].GetMemberPointer(0), Boss?.TeraType ?? -1);
            }
            if (Won) TeraShards.Won(Boss?.TeraType ?? -1, s_difficulty);
            bsp.capturedPokeIdx = 0;
            bsp.getMoney = 0;
            if (bsp.pokeResult != null) foreach (var one in bsp.pokeResult) one?.Clear();
            if (bsp.result == BtlResult.BTL_RESULT_LOSE || bsp.result == BtlResult.BTL_RESULT_DRAW) bsp.result = BtlResult.BTL_RESULT_RUN;
            Boss = null;
        }
        /// <summary>A caught boss that was Terastallized keeps its type (none for an ordinary one, -1).</summary>
        internal static void Keep(PokemonParam caught, int type) { if (type >= 0) TeraTypes.Set(caught, type); }
        // the player's own copy: healed, with the moves its kind has at that level, and no higher than the level such a raid gives
        static void Copy(PokemonParam caught)
        {
            if (s_moves != null)
                for (byte i = 0; i < 4; i++) caught.SetWaza(i, s_moves[i]);
            if (caught.GetLevel() > RaidTable.CatchLevel)
            {
                Pml.Personal.PersonalSystem.LoadGrowTable(caught.GetMonsNo(), caught.GetFormNo());
                caught.SetExp((uint)Pml.Personal.PersonalSystem.GetMinExp((byte)RaidTable.CatchLevel));
            }
            caught.RecoverAll();
        }
        public static BtlResult LastResult { get; private set; }
        public static bool Won => LastResult == BtlResult.BTL_RESULT_CAPTURE || LastResult == BtlResult.BTL_RESULT_WIN;
        public static int Finished { get; private set; }          // (tests)
    }

    /// <summary>The battle gimmicks of the computer partners, by the options of the one who starts the raid: with only Terastallization on all do it; with several
    /// on each takes another one, as far as its Pokemon can.</summary>
    static class RaidGimmicks
    {
        static readonly bool[] s_tera = new bool[RaidSpec.Places];
        public static bool Terastallizes(byte client) => client < s_tera.Length && s_tera[client];

        internal static void Take(RaidSpec spec)
        {
            Array.Clear(s_tera, 0, s_tera.Length);
            for (int i = 0; i < spec.Partners.Count; i++) s_tera[spec.People + i] = spec.Partners[i].Tera;
        }

        static int Item(PokemonParam poke, Mega.Gimmick kind) =>
            kind == Mega.Gimmick.Mega ? Mega.TrainerGimmicks.MegaStone(poke, 0) : kind == Mega.Gimmick.Z ? Mega.TrainerGimmicks.Crystal(poke) : 0;

        public static void Equip(List<RaidMaker.Partner> partners, bool tera)
        {
            var on = new List<Mega.Gimmick>();
            if (Mega.MegaOptions.Mega) on.Add(Mega.Gimmick.Mega);
            if (Mega.MegaOptions.Z) on.Add(Mega.Gimmick.Z);
            if (tera) on.Add(Mega.Gimmick.Tera);
            for (int i = 0; i < partners.Count; i++)
                for (int k = 0; k < on.Count; k++)
                {
                    var poke = partners[i].Poke;
                    var kind = on[(i + k) % on.Count];
                    int item = Item(poke, kind);
                    if (item != 0) poke.SetItem((ushort)item);
                    else if (kind == Mega.Gimmick.Tera && TeraCommands.TrainerType(poke) >= 0) partners[i].Tera = true;
                    else continue;
                    break;
                }
        }

        /// <summary>A partner of a raid from somebody else: nothing, the one item of a gimmick that is on, or Terastallization.</summary>
        public static bool CanBe(RaidMaker.Partner p, bool tera)
        {
            int item = p.Poke.GetItem();
            if (p.Tera) return tera && item == 0;
            return item == 0 || Mega.MegaOptions.Mega && item == Item(p.Poke, Mega.Gimmick.Mega) || Mega.MegaOptions.Z && item == Item(p.Poke, Mega.Gimmick.Z);
        }
    }
}
#endif
