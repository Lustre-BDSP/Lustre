#if !SWITCH
// Luminescent Platinum support: wild / trainer battle setup, the level-capped EXP formula, escape rules, affection, the EXP
// Share switch and the battle counter.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/battle_escape.cpp, trainer_double_battle.cpp, turn_counter.cpp, level_cap.cpp, badge_check.cpp, static_held_items.cpp, src/toggles/exp_share.cpp, affection.cpp + the matching patches/*.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.BattleSetup of its player: GetMaxFollowPokeLevel,
// MainModule_IsEscapeEnableBattle, MainModule_GetEscapeMode, setSubProcForSetup,
// setSrcPartyToBattleEnv, expandPokePos_raid, LoadFromFile,
// BATTLE_SETUP_Wild, GetClientCoverPosNum, setup_alone_double_multi_04,
// Dpr_Battle_Logic_Exp_getexp_calc_adjust_level,
// EventWildBattle_SetWildPokemonItem, Dpr_EncountTools_SetupBattleTrainer, bc_init,
// IncBattleCount, affection, expShare, penalty, .cctor), a port of
// Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
// Flags / works read (Luminescent's save, set at its PCs and by its scripts): 2196 (0x894) every trainer battle is a double,
// 2197 (0x895) level cap on, 2198 (0x896) EXP Share, 2199 (0x897) affection, 2538 (0x9ea) level cap off, 2591 (0xa1f) no
// escape; work 449 (0x1c1) = turns of the current battle.
// In the pack player the methods whose bodies the IL2CPP build folded into shared stubs (setSubProcForSetup,
// setSrcPartyToBattleEnv, expandPokePos_raid, LoadFromFile, GetClientCoverPosNum, setup_alone_double_multi_04,
// penalty) return what those stubs return; GetMaxFollowPokeLevel and BATTLE_SETUP_Wild have no caller
// there. All are kept as read. Not here: its other battle setups without a caller (raid, forced double, incense).
using Dpr.Battle.Logic;
using Dpr.EvScript;
using Dpr.Trainer;
using Pml;
using Pml.PokePara;

namespace Lumi
{
    public static class BattleSetup
    {
        public static int s_battleCount;
        public static bool[] EscapeEnableByCompetitor = new bool[] { true, false, true, true };
        public static int[] EscapeModeByCompetitor = new int[] { 0, 1, 2, 2 };

        public static byte GetMaxFollowPokeLevel(MainModule mainModule)
        {
            return 100;
        }

        // MainModule.IsEscapeEnableBattle: never with flag 2591, never in a raid, else by competitor (wild / inst / comm)
        public static bool MainModule_IsEscapeEnableBattle(MainModule mainModule)
        {
            if (Toggles.NoEscape)
                return false;
            if (mainModule.GetRule() == BtlRule.BTL_RULE_RAID)
                return false;
            uint competitor = (uint)mainModule.GetBattleSetupParam().competitor;
            if (competitor < 4)
                return EscapeEnableByCompetitor[competitor];
            return false;
        }

        public static BtlEscapeMode MainModule_GetEscapeMode(MainModule mainModule)
        {
            if (Toggles.NoEscape)
                return BtlEscapeMode.BTL_ESCAPE_MODE_NG;
            if (mainModule.GetRule() == BtlRule.BTL_RULE_RAID)
                return BtlEscapeMode.BTL_ESCAPE_MODE_NG;
            uint competitor = (uint)mainModule.GetBattleSetupParam().competitor;
            if (competitor < 4)
                return (BtlEscapeMode)EscapeModeByCompetitor[competitor];
            return BtlEscapeMode.BTL_ESCAPE_MODE_NG;
        }

        public static void setSubProcForSetup(MainModule mainModule, BATTLE_SETUP_PARAM setupParam)
        {
        }

        public static void setSrcPartyToBattleEnv(MainModule mainModule, BattleEnv battleEnv, byte clientID, bool flag)
        {
        }

        public static bool expandPokePos_raid(ExPokePos exPos, object result, byte basePos)
        {
            return false;
        }

        public static bool LoadFromFile(string path)
        {
            return false;
        }

        // a raid-rule wild battle (boss grade 5, HP x3) with trainers 1, 2, 3 and 483, the wild party in slot 4
        public static void BATTLE_SETUP_Wild(BATTLE_SETUP_PARAM bp, PokeParty playerParty, PokeParty partyEnemy, int partner, BTL_FIELD_SITUATION sit, int rule)
        {
            Setup.BATTLE_SETUP_Wild(bp, playerParty, partyEnemy, (TrainerID)0, sit, BtlRule.BTL_RULE_RAID);
            bp.multiMode = (BtlMultiMode)3;
            RaidBattleParam raid = bp.raidBattleParam;
            raid.bossGrade = 5;
            RaidBossDesc desc = raid.bossDesc;
            desc.gWallGaugeInit = 1;
            desc.gWallRepairTurn = 3;
            desc.hpCoef = 3f;
            desc.gWazaFrequency = 0;
            desc.actNum = 1;
            desc.gWallGaugeMax = 3;
            Setup.normalTrainer(bp, (BTL_CLIENT_ID)1, (TrainerID)1);
            Setup.normalTrainer(bp, (BTL_CLIENT_ID)2, (TrainerID)2);
            Setup.normalTrainer(bp, (BTL_CLIENT_ID)3, (TrainerID)3);
            Setup.normalTrainer(bp, (BTL_CLIENT_ID)4, (TrainerID)0x1e3);
            bp.party[4].CopyFrom(partyEnemy);
        }

        public static uint GetClientCoverPosNum(int rule, byte multiMode, int clientID)
        {
            return (uint)rule;
        }

        public static void setup_alone_double_multi_04(MainModule mainModule, ref int value)
        {
        }

        // Exp.getexp_calc_adjust_level: the stock formula (square roots in double), then exactly 1 EXP for a Pokemon at or above
        // the level cap while flag 2197 is set and flag 2538 is not (source level_cap.cpp: exp *= 0; exp += 1)
        public static uint Dpr_Battle_Logic_Exp_getexp_calc_adjust_level(uint base_exp, ushort getpoke_lv, ushort deadpoke_lv)
        {
            float dead = (float)deadpoke_lv;
            float sum = (float)getpoke_lv + dead + 10f;
            float twice = dead + dead + 10f;
            float numer = (float)System.Math.Sqrt((double)twice) * (twice * twice);
            float denom = (float)System.Math.Sqrt((double)sum) * (sum * sum);
            float exp = numer / denom * (float)(double)base_exp + 1f;
            // (Luminescent: flag 2197 set, 2538 not; the unmodded game: its option; in a multiplayer team battle another person's Pokemon: theirs)
            int cap = Udpr.Multiplayer.MpTeamBattle.BadgeCap(Toggles.LevelCap ? Toggles.MaxLevel : -1);
            if (cap >= 0 && cap <= getpoke_lv)
                exp = exp * 0f + 1f;
            return (uint)(int)exp;
        }

        // FieldManager.EventWildBattle: the wild held item (rates 50 / 20, 60 / 20 with a Compound Eyes / Super Luck lead),
        // then the party member the caller goes on with
        public static PokemonParam EventWildBattle_SetWildPokemonItem(PokeParty party, uint index)
        {
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            int rate = 50;
            if (!lead.IsEgg(EggCheckType.BOTH_EGG))
            {
                TokuseiNo tokusei = lead.GetTokuseiNo();
                if ((int)tokusei == 0xe || (int)tokusei == 0x69)
                    rate = 60;
            }
            Dpr.EncountTools.SetWildPokemonItem(party.GetMemberPointer(0), UnityEngine.Random.Range(0, 100), rate, 20);
            return party.GetMemberPointer(index);
        }

        // EvDataManager.BattleTrainer: every trainer battle is a double while flag 2196 is set
        public static void Dpr_EncountTools_SetupBattleTrainer(BATTLE_SETUP_PARAM battleSetupParam, global::ArenaID arenaID, global::AttributeData.MapAttributeEx mapAttrib, global::SYS_WEATHER weatherType, BtlRule rule, TrainerID enemyID0, TrainerID enemyID1, TrainerID partnerID)
        {
            Dpr.EncountTools.SetupBattleTrainer(battleSetupParam, arenaID, mapAttrib, weatherType, Toggles.Doubles ? BtlRule.BTL_RULE_DOUBLE : rule, enemyID0, enemyID1, partnerID);
            // Two places on each side need two Pokemon: with one alone the battle would wait for the second one's model for ever. Such a battle stays as the game has it.
            if (rule != BtlRule.BTL_RULE_DOUBLE && battleSetupParam.rule == BtlRule.BTL_RULE_DOUBLE &&
                (One(battleSetupParam, BTL_CLIENT_ID.BTL_CLIENT_PLAYER, BTL_CLIENT_ID.BTL_CLIENT_PARTNER) || One(battleSetupParam, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, BTL_CLIENT_ID.BTL_CLIENT_ENEMY2)))
                Dpr.EncountTools.SetupBattleTrainer(battleSetupParam, arenaID, mapAttrib, weatherType, rule, enemyID0, enemyID1, partnerID);
        }

        static bool One(BATTLE_SETUP_PARAM setup, BTL_CLIENT_ID one, BTL_CLIENT_ID other)
        {
            uint Of(BTL_CLIENT_ID client) => setup.party[(int)client]?.GetMemberCountEx(Pml.PokeParty.CountType.NOT_EGG) ?? 0;
            return Of(one) + Of(other) < 2;
        }

        // BattleCounter's constructor / BattleEnv.Initialize: the stock reset, then the turn count of this battle back to 0
        public static void bc_init(BattleCounter counter, MainModule mainModule)
        {
            counter.Initialize(mainModule);
            s_battleCount = 0;
            PlayerWork.SetInt((EvWork.WORK_INDEX)0x1c1, 0);
        }

        // Section_TurnEnd.Execute: the stock count, and each turn into work 449
        public static void IncBattleCount(ServerCommandPutter putter, byte counterID)
        {
            putter.IncBattleCount((BattleCounter.UniqueCounter)counterID);
            if (counterID == 0)
            {
                s_battleCount++;
                PlayerWork.SetInt((EvWork.WORK_INDEX)0x1c1, s_battleCount);
            }
        }

        // MainModule.IsFriendshipActive (so also GetPokeFriendship and Kawaigari): affection is the option flag 2199 alone
        public static bool affection(MainModule mainModule, BTL_POKEPARAM bpp)
        {
            return PlayerWork.GetBool((EvWork.FLAG_INDEX)0x897);
        }

        // MainModule.HasPlayerGakusyuSouti: the EXP Share is the option flag 2198
        public static bool expShare(MainModule mainModule)
        {
            return Toggles.ExpShare;
        }

        public static bool penalty(object work)
        {
            return true;
        }
    }
}
#endif
