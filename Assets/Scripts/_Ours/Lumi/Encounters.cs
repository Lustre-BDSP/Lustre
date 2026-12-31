#if !SWITCH
// Luminescent Platinum support: wild encounter slots and rates.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/encounter_slots.cpp, dualslot_incense.cpp, honeywork.cpp, wild_form.cpp, swarm_form.cpp, radar_fix_ivs.cpp, repel_fix.cpp + the matching patches/*.slpatch (radar_fix_chain_odds, honey_tree).
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.Encounters of its player: UseInfiniteRepelItem,
// IsPartyEmpty, GetAttributeOfTile, DoesTileGiveEncounters,
// DoesCurrentZoneIDHaveEncounters, IsTileAWaterTile, GetBaseEncounterRate,
// GetBaseFishingEncounterRate, CheckRepel, ApplyAbilityToEncounterRate,
// ApplyFishingAbilityToEncounterRate, ApplyLeadItemToEncounterRate,
// FieldEncount_Check_EncounterSlots, PcRollSymbol_EncounterSlots,
// SetFishingEncount_EncounterSlots, SetSweetEncount_EncounterSlots, EncDataSave_CanUseSpray,
// IsUseSpray, HoneyWork_GetMonsNo, HoneyWork_GetLevel,
// Dpr_Field_SwayGrass_RensaTalent, SwarmForm_getAssetBundleName, GetFormNo0,
// GetFormNo1, LastProc, UseDualSlotIncense (+ its lambda), ReplaceSlot,
// GetFieldEncountersOfCurrentZoneID, SetBaseGroundSlots,
// SetBaseFishingSlots, SetTimeOfDaySlots, SetSwarmSlots, SetTrophyGardenSlots,
// SetGBASlots, SetWaterGBASlots, SetSafariSlots, CheckFeebasTiles,
// GetSafariScopeMonster_EncounterSlots, .cctor;
// and the three helpers the pack's metadata files under Lumi.Moves: ReturnEncounterSlots,
// ReturnRoamingPokemonEncounter, ReturnWaterEncounter), a port of Luminescent Platinum 2.2F's Switch code
// by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
//
// A wild slot's monsNo holds species | form << 16 (Luminescent's FieldEncountTable). LastProc strips the forms off
// EncountResult.Enemy into karanaForm (enemy 0's form in the low 16 bits, enemy 1's in the high 16 bits); FieldManager reads
// them back with GetFormNo0 / GetFormNo1. Unown keeps its random form from the zui table.
// Data: Luminescent's FieldEncountTable (ground_mons 12, day / night / tairyo / gba* 2, swayGrass 4, water_mons 5 and the rod
// tables 5 slots, as in the stock table) and MapAttributeTable. Flags / works (Luminescent's save): flag 2195 (0x893) infinite
// repel, flag 1647 (0x66f) Trophy Garden, flags 2561..2565 (0xa01..0xa05) dual-slot cartridges owned, work 495 (0x1ef) the
// dual-slot cartridge (1 Ruby .. 5 Leaf Green), work 263 the partner trainer.
// Not ported: the pack's FieldEncount_Check also rolls a second wild Pokemon for uDPRE's LAN team (PcWorldTeam.WantsSecondWild,
// static at +0xa8), which uDPR does not have, and members without a caller (the radar and incense tables, the level scaling).
// ReplaceSlot (monsNo / 5 args), CheckFeebasTiles, IsPartyEmpty, DoesTileGiveEncounters, DoesCurrentZoneIDHaveEncounters and
// GetBaseFishingEncounterRate have no caller in the pack player; they are kept as read.
using System;
using System.Collections.Generic;
using Dpr.EvScript;
using Dpr.Field;
using Dpr.UI;
using Pml;
using Pml.PokePara;
using UnityEngine;
using XLSXContent;
using ENC_FLD_SPA = Dpr.Field.FieldEncount.ENC_FLD_SPA;
using SWAY_ENC_INFO = Dpr.Field.FieldEncount.SWAY_ENC_INFO;
using BTL_CLIENT_ID = Dpr.Battle.Logic.BTL_CLIENT_ID;

namespace Lumi
{
    public static class Encounters
    {
        const int GROUND_ENCOUNT = 0;
        const int WATER_ENCOUNT = 1;
        const int FISHING_ENCOUNT = 2;
        const EvWork.SYSFLAG_INDEX SYS_FLAG_PAIR = (EvWork.SYSFLAG_INDEX)2;
        const EvWork.SYSFLAG_INDEX SYS_FLAG_SAFARI_MODE = (EvWork.SYSFLAG_INDEX)8;
        const EvWork.FLAG_INDEX FLAG_INFINITE_REPEL = (EvWork.FLAG_INDEX)0x893;
        const EvWork.WORK_INDEX WORK_DUAL_SLOT = (EvWork.WORK_INDEX)0x1ef;

        public static int[] HoneyLevelTable = BuildHoneyLevelTable();
        public static int[] HoneyMonsNoTable = BuildHoneyMonsNoTable();

        // the bag's infinite repel: toggles flag 2195, returns the new state
        public static bool UseInfiniteRepelItem()
        {
            bool on = !PlayerWork.GetBool(FLAG_INFINITE_REPEL);
            PlayerWork.SetBool(FLAG_INFINITE_REPEL, on);
            return on;
        }

        public static bool IsPartyEmpty()
        {
            return PlayerWork.playerParty.GetMemberCount() == 0;
        }

        public static MapAttributeTable.SheetData GetAttributeOfTile(Vector2Int position)
        {
            int code;
            int stop;
            GameManager.GetAttribute(position, out code, out stop);
            return GameManager.GetAttributeTable(code);
        }

        public static bool DoesTileGiveEncounters(Vector2Int position)
        {
            return GetAttributeOfTile(position).Encount;
        }

        public static bool DoesCurrentZoneIDHaveEncounters()
        {
            return GetFieldEncountersOfCurrentZoneID() != null;
        }

        public static bool IsTileAWaterTile(Vector2Int position)
        {
            MapAttributeTable.SheetData attribute = GetAttributeOfTile(position);
            return GameManager.GetAttributeTable(attribute.Code).Water;
        }

        public static int GetBaseEncounterRate(Vector2Int position)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            bool water = IsTileAWaterTile(position);
            return water ? data.encRate_wat : data.encRate_gr;
        }

        public static int GetBaseFishingEncounterRate(FishingRod rod)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            switch (rod)
            {
                case FishingRod.BoroiTurizao:
                    return data.encRate_turi_boro;
                case FishingRod.IiTurizao:
                    return data.encRate_turi_ii;
                case FishingRod.SugoiTurizao:
                    return data.encRate_sugoi;
            }
            return 0;
        }

        // the Repel check: level of the first party Pokemon that can fight (1 if none)
        public static void CheckRepel(ref ENC_FLD_SPA spa)
        {
            PokeParty party = PlayerWork.playerParty;
            if (!EncountDataWork.EncDataSave_CanUseSpray())
                return;
            int level = 1;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam member = party.GetMemberPointer(i);
                if (!member.IsEgg(EggCheckType.BOTH_EGG) && !member.IsHpZero() && !NatDex.Missing.SitsOut(member, party))
                {
                    level = (int)member.GetLevel();
                    break;
                }
            }
            spa.SpMyLv = level;
            spa.SprayCheck = true;
        }

        // the lead's ability: x2 for Illuminate (35), Arena Trap (71), No Guard (99); /2 for Stench (1), White Smoke (73),
        // Quick Feet (95), Infiltrator (151), Sand Veil (8) in weather 10, Snow Cloak (81) in weather 5; at most 100
        public static int ApplyAbilityToEncounterRate(ref ENC_FLD_SPA spa, int rate)
        {
            if (spa.Egg)
                return rate;
            int ability = (int)spa.Spa;
            int weather = (int)PlayerWork.FieldWeather;
            bool halve = false;
            switch (ability)
            {
                case 0x23:
                case 0x47:
                case 99:
                    rate *= 2;
                    break;
                case 1:
                case 0x49:
                case 0x5f:
                case 0x97:
                    halve = true;
                    break;
                case 8:
                    halve = weather == 10;
                    break;
                case 0x51:
                    halve = weather == 5;
                    break;
            }
            int result = halve ? rate / 2 : rate;
            if (result > 100)
                result = 100;
            return result;
        }

        // Suction Cups (21) / Sticky Hold (60) double the fishing rate, at most 100
        public static int ApplyFishingAbilityToEncounterRate(ref ENC_FLD_SPA spa, int rate)
        {
            if (!spa.Egg)
            {
                if ((int)spa.Spa == 0x15 || (int)spa.Spa == 0x3c)
                    rate *= 2;
                if (rate > 100)
                    rate = 100;
            }
            return rate;
        }

        // Pure Incense (320) / Cleanse Tag (224) on the lead: rate * 2 / 3
        public static int ApplyLeadItemToEncounterRate(int rate)
        {
            ushort item = PlayerWork.playerParty.GetMemberPointer(0).GetItem();
            if (item == 0x140 || item == 0xe0)
                rate = rate * 2 / 3;
            return rate;
        }

        // FieldEncount.FieldEncount_Check
        public static EncountResult FieldEncount_Check_EncounterSlots(FieldObjectEntity entity, bool inGridmove)
        {
            if (PlayerWork.playerParty.GetMemberCount() == 0)
                return null;
            if (!GetAttributeOfTile(entity.gridPosition).Encount)
                return null;
            if (GetFieldEncountersOfCurrentZoneID() == null)
                return null;
            int rate = GetBaseEncounterRate(entity.gridPosition);
            if (rate == 0)
                return null;

            ENC_FLD_SPA spa = new ENC_FLD_SPA();
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            FieldEncount.LumiAccess.SetSpaStruct(lead, data, ref spa);
            CheckRepel(ref spa);
            rate = ApplyAbilityToEncounterRate(ref spa, rate);
            rate = ApplyLeadItemToEncounterRate(rate);
            bool isEncount = FieldEncount.LumiAccess.MapEncountCheck((uint)rate, GetAttributeOfTile(entity.gridPosition).Code, inGridmove);
            SWAY_ENC_INFO sway = new SWAY_ENC_INFO();
            if (SwayGrass.SwayGrass_CheckSpEncount(ref sway, ref entity.worldPosition, 0.48f))
                sway.Enc = true;
            else if (!isEncount)
                return null;

            EncountResult result = new EncountResult();
            MonsLv[] slots = new MonsLv[12];
            bool isSafari = false;
            if (!PlayerWork.GetSytemFlag(SYS_FLAG_PAIR))
            {
                int movePokeIndex = FieldEncount.Lumi_CheckMovePokeEnc();
                // source: encounter_slots.cpp:569 tests swayInfo->Enc, so a roamer never takes over the radar patch entered now
                if (movePokeIndex >= 0)
                    PcPlatform.PcTest.Probe(sway.Enc ? "roamer_held_back_by_radar" : "roamer_battle");
                if (!sway.Enc && movePokeIndex >= 0)
                {
                    result.Type = EncountResult.BtlType.MovePoke;
                    result.MP_SaveIndex = movePokeIndex;
                }
                else if (PlayerWork.GetSytemFlag(SYS_FLAG_SAFARI_MODE))
                {
                    result.Type = EncountResult.BtlType.Safari;
                    isSafari = true;
                }
                else
                {
                    result.Type = EncountResult.BtlType.Single;
                }
            }
            else
            {
                result.Type = EncountResult.BtlType.Double;
            }

            if (result.Type == EncountResult.BtlType.MovePoke)
                return ReturnRoamingPokemonEncounter(ref result, ref spa);
            // uDPRE 0.5.15 roaming: settings.ini roaming=2 - the visible wild Pokemon replace the random encounters
            if (!sway.Enc && result.Type != EncountResult.BtlType.Double)
            {
                if (global::PcPlatform.PcRoaming.NoRandomEncounters)
                    return null;
            }
            if (IsTileAWaterTile(entity.gridPosition))
                return ReturnWaterEncounter(ref result, ref spa, slots, false);

            SetBaseGroundSlots(ref result, slots);
            SetTimeOfDaySlots(slots);
            if (EncountDataWork.IsTairyouHassei())
                SetSwarmSlots(slots);
            if (ZoneWork.IsHillBackZone(PlayerWork.zoneID) & ZukanWork.GetZenkokuFlag())
                SetTrophyGardenSlots(slots);
            SetGBASlots(slots);
            #if !SWITCH
            // National Dex mod: its own wild Pokemon per zone in its share of encounters (NatDexWild; not the Great Marsh).
            // The Poke Radar too (for shiny chains): a patch draws from the refilled slots like a walk, and
            // the Radar's own Pokemon goes back into slot 1 just below; a chain's locked patches keep its Pokemon.
            if (!isSafari)
                global::NatDexWild.Apply(slots, 12, false, EncountDataWork.IsTairyouHassei() ? 2 : 0);
            #endif

            bool ok;
            if (!PlayerWork.GetSytemFlag(SYS_FLAG_PAIR))
            {
                if (isSafari)
                    SetSafariSlots(slots);
                if (sway.Enc)
                {
                    // the Poke Radar: slot 9 takes slot 1, slot 1 the swayGrass[3] Pokemon (the pack: SetRadarSlots)
                    FieldEncountTable.Sheettable current = GetFieldEncountersOfCurrentZoneID();
                    if (slots.Length > 1)
                        ReplaceSlot(slots, 9, slots[1]);
                    if (current.swayGrass.Length > 3)
                        ReplaceSlot(slots, 1, current.swayGrass[3]);
                }
                ok = FieldEncount.LumiAccess.WildEncSingle(lead, ref result, data, slots, spa, sway);
                // PcWorldTeam.WantsSecondWild (uDPRE's LAN team, a second wild Pokemon) left out: not in uDPR
            }
            else
            {
                result.Partner = (Dpr.Trainer.TrainerID)PlayerWork.GetInt((EvWork.WORK_INDEX)0x107);
                if (!FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, GROUND_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result))
                    return null;
                ok = FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, GROUND_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY2, ref result);
            }
            return ReturnEncounterSlots(ok, ref result, ref spa, slots, true, false);
        }

        // FieldEncount.PcRollSymbol: one visible wild Pokemon (PcPlatform.PcRoaming) from the slots above, no rate / Repel / Radar
        public static EncountResult PcRollSymbol_EncounterSlots(bool water)
        {
            if (PlayerWork.playerParty.GetMemberCount() == 0)
                return null;
            if (GetFieldEncountersOfCurrentZoneID() == null)
                return null;
            if (PlayerWork.GetSytemFlag(SYS_FLAG_PAIR))
                return null;

            ENC_FLD_SPA spa = new ENC_FLD_SPA();
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            FieldEncount.LumiAccess.SetSpaStruct(lead, data, ref spa);
            EncountResult result = new EncountResult();
            MonsLv[] slots = new MonsLv[12];
            bool isSafari = PlayerWork.GetSytemFlag(SYS_FLAG_SAFARI_MODE);
            result.Type = isSafari ? EncountResult.BtlType.Safari : EncountResult.BtlType.Single;
            if (!water)
            {
                SetBaseGroundSlots(ref result, slots);
                SetTimeOfDaySlots(slots);
                if (EncountDataWork.IsTairyouHassei())
                    SetSwarmSlots(slots);
                if (ZoneWork.IsHillBackZone(PlayerWork.zoneID) && ZukanWork.GetZenkokuFlag())
                    SetTrophyGardenSlots(slots);
                SetGBASlots(slots);
                #if !SWITCH
                // National Dex mod: its own wild Pokemon per zone in its share of encounters (NatDexWild; not the Great Marsh)
                if (!isSafari)
                    global::NatDexWild.Apply(slots, 12, false, EncountDataWork.IsTairyouHassei() ? 2 : 0);
                #endif
                if (isSafari)
                    SetSafariSlots(slots);
                bool ok = FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, GROUND_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result);
                result = ReturnEncounterSlots(ok, ref result, ref spa, slots, false, false);
            }
            else
            {
                result = ReturnWaterEncounter(ref result, ref spa, slots, false);
            }
            if (result == null)
                return null;
            MonsNo[] enemy = result.Enemy;
            if (enemy == null || enemy.Length == 0)
                return null;
            if (enemy[0] == MonsNo.NULL)
                return null;
            return result;
        }

        // FieldEncount.SetFishingEncount (also reached from FieldFishing.Update)
        public static EncountResult SetFishingEncount_EncounterSlots(FishingRod inRodType, Vector2Int position)
        {
            if (GetFieldEncountersOfCurrentZoneID() == null)
                return null;
            FieldEncountTable.Sheettable rates = GetFieldEncountersOfCurrentZoneID();
            int rate;
            switch (inRodType)
            {
                case FishingRod.BoroiTurizao:
                    rate = rates.encRate_turi_boro;
                    break;
                case FishingRod.IiTurizao:
                    rate = rates.encRate_turi_ii;
                    break;
                case FishingRod.SugoiTurizao:
                    rate = rates.encRate_sugoi;
                    break;
                default:
                    return null;
            }
            if (rate == 0)
                return null;

            ENC_FLD_SPA spa = new ENC_FLD_SPA();
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            FieldEncount.LumiAccess.SetSpaStruct(lead, data, ref spa);
            rate = ApplyFishingAbilityToEncounterRate(ref spa, rate);
            if (RandomGroupWork.RandomValue(100) >= rate)
                return null;

            EncountResult result = new EncountResult();
            MonsLv[] slots = new MonsLv[5];
            SetBaseFishingSlots(ref result, slots, inRodType);
            CheckFeebasTiles(slots, position);
            result.Type = PlayerWork.GetSytemFlag(SYS_FLAG_SAFARI_MODE) ? EncountResult.BtlType.Safari : EncountResult.BtlType.Single;
            bool ok = FieldEncount.Lumi_SetEncountData(lead, inRodType, spa, slots, FISHING_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result);
            return ReturnEncounterSlots(ok, ref result, ref spa, slots, false, false);
        }

        // FieldEncount.SetSweetEncount (Sweet Scent / Honey)
        public static EncountResult SetSweetEncount_EncounterSlots()
        {
            if (PlayerWork.playerParty.GetMemberCount() == 0)
                return null;
            FieldPlayerEntity player = EntityManager.activeFieldPlayer;
            if (!GetAttributeOfTile(player.gridPosition).Encount)
                return null;
            if (GetFieldEncountersOfCurrentZoneID() == null)
                return null;
            if (GetBaseEncounterRate(player.gridPosition) == 0)
                return null;

            ENC_FLD_SPA spa = new ENC_FLD_SPA();
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            FieldEncount.LumiAccess.SetSpaStruct(lead, data, ref spa);
            EncountResult result = new EncountResult();
            MonsLv[] slots = new MonsLv[12];
            bool isSafari = false;
            if (!PlayerWork.GetSytemFlag(SYS_FLAG_PAIR))
            {
                int movePokeIndex = FieldEncount.Lumi_CheckMovePokeEnc();
                if (movePokeIndex < 0)
                {
                    if (PlayerWork.GetSytemFlag(SYS_FLAG_SAFARI_MODE))
                    {
                        result.Type = EncountResult.BtlType.Safari;
                        isSafari = true;
                    }
                    else
                    {
                        result.Type = EncountResult.BtlType.Single;
                    }
                }
                else
                {
                    result.Type = EncountResult.BtlType.MovePoke;
                    result.MP_SaveIndex = movePokeIndex;
                }
            }
            else
            {
                result.Type = EncountResult.BtlType.Double;
            }

            if (result.Type == EncountResult.BtlType.MovePoke)
                return ReturnRoamingPokemonEncounter(ref result, ref spa);
            if (IsTileAWaterTile(player.gridPosition))
                return ReturnWaterEncounter(ref result, ref spa, slots, true);

            SetBaseGroundSlots(ref result, slots);
            SetTimeOfDaySlots(slots);
            if (EncountDataWork.IsTairyouHassei())
                SetSwarmSlots(slots);
            if (ZoneWork.IsHillBackZone(PlayerWork.zoneID) & ZukanWork.GetZenkokuFlag())
                SetTrophyGardenSlots(slots);
            SetGBASlots(slots);
            #if !SWITCH
            // National Dex mod: its own wild Pokemon per zone in its share of encounters (NatDexWild; not the Great Marsh)
            if (!isSafari)
                global::NatDexWild.Apply(slots, 12, false, EncountDataWork.IsTairyouHassei() ? 2 : 0);
            #endif

            bool ok;
            if (!PlayerWork.GetSytemFlag(SYS_FLAG_PAIR))
            {
                if (isSafari)
                    SetSafariSlots(slots);
                ok = FieldEncount.LumiAccess.WildEncSingle(lead, ref result, data, slots, spa, new SWAY_ENC_INFO());
            }
            else
            {
                result.Partner = (Dpr.Trainer.TrainerID)PlayerWork.GetInt((EvWork.WORK_INDEX)0x107);
                if (!FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, GROUND_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result))
                    return null;
                ok = FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, GROUND_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY2, ref result);
            }
            return ReturnEncounterSlots(ok, ref result, ref spa, slots, true, true);
        }

        // EncountDataWork.EncDataSave_CanUseSpray: a Repel step left, or the infinite repel on
        public static bool EncDataSave_CanUseSpray()
        {
            short sprayCount = PlayerWork.Enc_SV_Data.SprayCount;
            bool on = Toggles.InfiniteRepel;
            if (sprayCount > 0)
                on = true;
            return on;
        }

        // ItemWork.IsUseSpray for FieldManager.CheckAvailableFieldItem and the bag: also true with the infinite repel on
        public static bool IsUseSpray(ref ItemNo itemno)
        {
            byte type = PlayerWork.Enc_SV_Data.SprayType;
            itemno = (ItemNo)0;
            bool use;
            if (type == 0)
            {
                use = false;
            }
            else
            {
                if (type == 1)
                    itemno = (ItemNo)0x4f;
                else if (type == 2)
                    itemno = (ItemNo)0x4c;
                else if (type == 3)
                    itemno = (ItemNo)0x4d;
                use = true;
            }
            return Toggles.InfiniteRepel | use;
        }

        // HoneyWork.GetMonsNo: Luminescent's own table, ten Pokemon per zone (the tree's rarity is not used)
        public static int HoneyWork_GetMonsNo(int tableType, int tblMonsNo)
        {
            int zone = (int)PlayerWork.zoneID;
            uint random = Pml.Local.Random.GetValue();
            return HoneyMonsNoTable[(long)(random % 10) + (long)zone * 10];
        }

        // EvDataManager.EvCmdHoneyTreeBattleSet: the honey tree level is the zone's (min / max not used)
        public static int HoneyWork_GetLevel(int min, int max)
        {
            int[] table = HoneyLevelTable;
            return table[(int)PlayerWork.zoneID];
        }

        // SwayGrass.RensaTalent: guaranteed perfect IVs of a Poke Radar chain - 1 from 20, 2 from 40, 3 from 60, 4 from 80,
        // 5 from 100
        public static byte Dpr_Field_SwayGrass_RensaTalent()
        {
            uint count = SwayGrass.rensa_count + 1;
            if (count > 0x13 && SwayGrass.SwayGrass_CheckValid())
            {
                if (count < 0x28)
                    return 1;
                if (count < 0x3c)
                    return 2;
                if (count < 0x50)
                    return 3;
                return (byte)((count > 99 ? 1 : 0) + 4);
            }
            return 0;
        }

        // TairyouHasseiPokeManager.Loading: the swarm Pokemon's field model by its form and sex (format / boxed number unused)
        public static string SwarmForm_getAssetBundleName(string format, object boxedMonsNo, TairyouHasseiPokeManager manager)
        {
            MonsLv[] monsLvs = ZoneWork.TairyouHassei_MonsLv(manager.Lumi_targetZone);
            uint value = (uint)monsLvs[0].monsNo;
            MonsNo monsNo = (MonsNo)(value & 0xffff);
            int formNo = (int)(value >> 16);
            PersonalTable.SheetPersonal personal = Pml.Personal.PersonalSystem.GetPersonalData(monsNo, (ushort)formNo);
            Sex sex;
            if (personal.sex == 0xfe)
                sex = Sex.FEMALE;
            else if (personal.sex == 0xff)
                sex = Sex.UNKNOWN;
            else
                sex = Sex.MALE;
            PokemonInfo.SheetCatalog catalog = GameData.DataManager.GetPokemonCatalog(monsNo, formNo, sex, false, false);
            return string.Concat("pokemons/field/", catalog.AssetBundleName);
        }

        // FieldManager.ResultSetUpWildBattle / its Sweet Scent lambda: enemy 0's form
        public static ushort GetFormNo0(FieldManager fieldManager, MonsNo mons, int karana, int anno)
        {
            if (mons != MonsNo.ANNOON)
                return (ushort)karana;
            return fieldManager.Lumi_GetFormNo(mons, karana, anno);
        }

        // FieldManager.ResultSetUpWildBattle: enemy 1's form
        public static ushort GetFormNo1(FieldManager fieldManager, MonsNo mons, int karana, int anno)
        {
            if (mons != MonsNo.ANNOON)
                return (ushort)((uint)karana >> 16);
            return fieldManager.Lumi_GetFormNo(mons, karana, anno);
        }

        // FieldEncount.LastProc: Compound Eyes / Super Luck; the slot forms move from Enemy[] into karanaForm, Unown's table
        // into annoForm
        public static void LastProc(ref EncountResult result, ref ENC_FLD_SPA spa)
        {
            // the wild Pokemon randomizer (PcRandomizer): every Luminescent-mode field encounter ends here (its walking / water /
            // roamer / fishing paths call this directly, the others through FieldEncount.LastProc) - before the slot forms move
            global::PcRandomizer.ApplyField(result);
            if (result.HatudouTokusei == TokuseiNo.NULL && !spa.Egg && ((int)spa.Spa == 0x69 || (int)spa.Spa == 0xe))
                result.HatudouTokusei = spa.Spa;
            MonsNo[] enemy = result.Enemy;
            if (enemy.Length == 0)
                return;
            uint forms = 0;
            for (int i = 0; i < enemy.Length; i++)
            {
                uint value = (uint)enemy[i];
                if (i == 0)
                    forms = value >> 16;
                else if (i == 1)
                    forms |= value & 0xffff0000;
                enemy[i] = (MonsNo)(value & 0xffff);
                if ((value & 0xffff) == (uint)MonsNo.ANNOON)
                    result.annoForm = spa.AnnoonTblType;
            }
            result.karanaForm = (int)forms;
        }

        // the bag's dual-slot incense: a menu of the owned cartridges (ContextMenuID 114 = none while one is set, 115..119 =
        // Ruby .. Leaf Green except the current one, 120 = cancel); Lumi.ItemsUI.onSelected acts on the choice
        public static void UseDualSlotIncense(UIManager uiManager, UIBag uiBag)
        {
            List<global::ContextMenuID> ids = new List<global::ContextMenuID>();
            int current = PlayerWork.GetInt(WORK_DUAL_SLOT);
            if (current != 0)
                ids.Add((global::ContextMenuID)0x72);
            for (int i = 1; i != 6; i++)
            {
                bool owned = PlayerWork.GetBool((EvWork.FLAG_INDEX)(i + 0xa00));
                if (current != i && owned)
                    ids.Add((global::ContextMenuID)(i + 0x72));
            }
            ids.Add((global::ContextMenuID)0x78);
            Action<global::ContextMenuID> onSelected = id => ItemsUI.onSelected(uiBag, (int)id);
            // source: dualslot_incense.cpp:303-321 opens it centred on (1040, 360), pivot (0.5, 0.5) as the Rotom form menu
            uiBag.Lumi_OpenContextMenu(ids.ToArray(), onSelected, new Vector2(0.5f, 0.5f), new Vector3(1040f, 360f, 0f), null, false, false);
            uiBag.Lumi_msgWindowController.OpenMsgWindow("ss_bag", "SS_bag_368", false, true, null, null);
        }

        public static void ReplaceSlot(MonsLv[] slots, int index, int monsNo, int minlv, int maxlv)
        {
            if (index >= 0 && index < slots.Length)
            {
                slots[index].maxlv = maxlv;
                slots[index].minlv = minlv;
                slots[index].monsNo = (MonsNo)monsNo;
            }
        }

        public static void ReplaceSlot(MonsLv[] slots, int index, int monsNo)
        {
            if (index >= 0 && index < slots.Length)
                slots[index].monsNo = (MonsNo)monsNo;
        }

        public static void ReplaceSlot(MonsLv[] slots, int index, MonsLv mon)
        {
            if (index >= 0 && index < slots.Length)
            {
                slots[index].maxlv = mon.maxlv;
                slots[index].minlv = mon.minlv;
                slots[index].monsNo = mon.monsNo;
            }
        }

        public static FieldEncountTable.Sheettable GetFieldEncountersOfCurrentZoneID()
        {
            return GameManager.GetFieldEncountData(PlayerWork.zoneID);
        }

        // the land arena, then ground_mons
        public static void SetBaseGroundSlots(ref EncountResult result, MonsLv[] slots)
        {
            ZoneID zone = PlayerWork.zoneID;
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            ArenaID[] battleBg = GameManager.mapInfo[(int)zone].BattleBg;
            if (battleBg.Length != 0)
                result.BattleBG = battleBg[0];
            MonsLv[] ground = data.ground_mons;
            for (int i = 0; i < slots.Length && i < ground.Length; i++)
                slots[i] = ground[i];
        }

        // the water arena, then the rod's table
        public static void SetBaseFishingSlots(ref EncountResult result, MonsLv[] slots, FishingRod rod)
        {
            ZoneID zone = PlayerWork.zoneID;
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            ArenaID[] battleBg = GameManager.mapInfo[(int)zone].BattleBg;
            if (battleBg.Length > 1)
                result.BattleBG = battleBg[1];
            MonsLv[] table;
            switch (rod)
            {
                case FishingRod.IiTurizao:
                    table = data.ii_mons;
                    break;
                case FishingRod.SugoiTurizao:
                    table = data.sugoi_mons;
                    break;
                case FishingRod.BoroiTurizao:
                    table = data.boro_mons;
                    break;
                default:
                    return;
            }
            for (int i = 0; i < slots.Length && i < table.Length; i++)
                slots[i] = table[i];
        }

        // slots 2 / 3: day (Daytime, Evening) or night (Night, Midnight); nothing in the Morning
        public static void SetTimeOfDaySlots(MonsLv[] slots)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            int period = (int)GameManager.currentPeriodOfDay;
            MonsLv[] table;
            if (period < 3)
            {
                if (period < 1)
                    return;
                table = data.day;
            }
            else
            {
                if ((uint)(period - 3) > 1)
                    return;
                table = data.night;
            }
            if (table.Length != 0)
            {
                ReplaceSlot(slots, 2, table[0]);
                if (table.Length > 1)
                    ReplaceSlot(slots, 3, table[1]);
            }
        }

        // slot 0: the swarm Pokemon, in the swarm's zone
        public static void SetSwarmSlots(MonsLv[] slots)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            if (PlayerWork.zoneID == ZoneWork.TairyouHassei_ZoneID())
            {
                MonsLv[] tairyo = data.tairyo;
                if (tairyo.Length != 0)
                    ReplaceSlot(slots, 0, tairyo[0]);
            }
        }

        // slots 6 / 7: today's Trophy Garden Pokemon, with flag 1647
        public static void SetTrophyGardenSlots(MonsLv[] slots)
        {
            if (!PlayerWork.GetBool((EvWork.FLAG_INDEX)0x66f))
                return;
            MonsNo first = GameManager.GetUrayamaMonsNo(EncountDataWork.GetUrayamaIndex(0));
            MonsNo second = GameManager.GetUrayamaMonsNo(EncountDataWork.GetUrayamaIndex(1));
            if (slots.Length > 6)
                slots[6].monsNo = first;
            if (slots.Length > 7)
                slots[7].monsNo = second;
        }

        static MonsLv[] DualSlotTable(FieldEncountTable.Sheettable data, int dualSlot)
        {
            switch (dualSlot)
            {
                case 1:
                    return data.gbaRuby;
                case 2:
                    return data.gbaSapp;
                case 3:
                    return data.gbaEme;
                case 4:
                    return data.gbaFire;
                case 5:
                    return data.gbaLeaf;
            }
            return null;
        }

        // the dual-slot cartridge (work 495): slots 4 / 5 move to 10 / 11, the cartridge's two Pokemon take 4 / 5
        public static void SetGBASlots(MonsLv[] slots)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            int dualSlot = PlayerWork.GetInt(WORK_DUAL_SLOT);
            if (dualSlot < 1 || dualSlot > 5)
                return;
            MonsLv[] table = DualSlotTable(data, dualSlot);
            if (table == null)
                return;
            if (slots.Length > 4)
            {
                ReplaceSlot(slots, 10, slots[4]);
                if (slots.Length > 5)
                    ReplaceSlot(slots, 11, slots[5]);
            }
            if (table.Length != 0)
            {
                ReplaceSlot(slots, 4, table[0]);
                if (table.Length > 1)
                    ReplaceSlot(slots, 5, table[1]);
            }
        }

        // surfing: water slot 1 takes the cartridge table's third Pokemon
        public static void SetWaterGBASlots(MonsLv[] slots)
        {
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            int dualSlot = PlayerWork.GetInt(WORK_DUAL_SLOT);
            if (dualSlot < 1 || dualSlot > 5)
                return;
            MonsLv[] table = DualSlotTable(data, dualSlot);
            if (table != null && table.Length > 2)
                ReplaceSlot(slots, 1, table[2]);
        }

        // slots 6 / 7: the Great Marsh area's Pokemon of the day (SafariRandSeed, 5 bits per area, +32 with the National Dex)
        public static void SetSafariSlots(MonsLv[] slots) { SetSafariSlots(slots, PlayerWork.zoneID); }

        public static void SetSafariSlots(MonsLv[] slots, ZoneID zone)
        {
            int seed = PlayerWork.Enc_SV_Data.SafariRandSeed;
            bool zenkoku = ZukanWork.GetZenkokuFlag();
            int pos = ZoneWork.SafariZonePosID(zone);
            int index = (seed >> ((pos * 5) & 0x1f)) & 0x1f;
            if (zenkoku)
                index |= 0x20;
            MonsNo monsNo = GameManager.GetSafariMonsNo(index);
            if (slots.Length > 6)
                slots[6].monsNo = monsNo;
            if (slots.Length > 7)
                slots[7].monsNo = monsNo;
        }

        // the Feebas tiles of Mt. Coronet's lake: every fishing slot is Feebas (349)
        public static void CheckFeebasTiles(MonsLv[] slots, Vector2Int position)
        {
            if (ZoneWork.IsSpFishingZone(PlayerWork.zoneID) && SpFishing.CheckPoint(ref position))
            {
                for (int i = 0; i < slots.Length; i++)
                    slots[i].monsNo = (MonsNo)0x15d;
            }
        }

        // FieldEncount.GetSafariScopeMonster: slot 6 after the time-of-day, cartridge and Great Marsh changes (the first two read
        // the current zone's table). Departs from the pack: the Great Marsh Pokemon is that of the area looked at (zoneId), not of
        // the zone the player stands in, which is the scope's own while it is used, so every area showed the same Pokemon.
        public static MonsNo GetSafariScopeMonster_EncounterSlots(ZoneID zoneId)
        {
            MonsLv[] slots = new MonsLv[12];
            MonsLv[] ground = GameManager.GetFieldEncountData(zoneId).ground_mons;
            for (int i = 0; i < slots.Length && i < ground.Length; i++)
                slots[i] = ground[i];
            SetTimeOfDaySlots(slots);
            SetGBASlots(slots);
            SetSafariSlots(slots, zoneId);
            if (slots.Length < 7)
                return (MonsNo)1;
            return (MonsNo)(ushort)slots[6].monsNo;
        }

        // Lumi.Moves.ReturnEncounterSlots (sic, the pack's metadata files it there)
        static EncountResult ReturnEncounterSlots(bool ok, ref EncountResult result, ref ENC_FLD_SPA spa, MonsLv[] slots, bool stopSwayGrassSE, bool resetWalkCount)
        {
            if (!ok)
                return null;
            LastProc(ref result, ref spa);
            if (stopSwayGrassSE)
                SwayGrass.StopSE();
            if (resetWalkCount)
                PlayerWork.WalkEncountCount = 0;
            return result;
        }

        // Lumi.Moves.ReturnRoamingPokemonEncounter: the roaming Pokemon (picked again), unless Repel keeps it away
        static EncountResult ReturnRoamingPokemonEncounter(ref EncountResult result, ref ENC_FLD_SPA spa)
        {
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            int index = FieldEncount.Lumi_CheckMovePokeEnc();
            DPData.MV_POKE_DATA movePoke = new DPData.MV_POKE_DATA();
            EncountDataWork.GetMovePokeData(index, ref movePoke);
            byte lv = movePoke.Lv;
            if (spa.SprayCheck && spa.SpMyLv > lv)
                return null;
            FieldEncount.Lumi_EncountParamSet((MonsNo)movePoke.MonsNo, lv, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, spa, lead, ref result);
            LastProc(ref result, ref spa);
            return result;
        }

        // Lumi.Moves.ReturnWaterEncounter: the water arena, water_mons, the cartridge's water slot
        static EncountResult ReturnWaterEncounter(ref EncountResult result, ref ENC_FLD_SPA spa, MonsLv[] slots, bool resetWalkCount)
        {
            PokemonParam lead = PlayerWork.playerParty.GetMemberPointer(0);
            FieldEncountTable.Sheettable data = GetFieldEncountersOfCurrentZoneID();
            ZoneID zone = PlayerWork.zoneID;
            ArenaID[] battleBg = GameManager.mapInfo[(int)zone].BattleBg;
            if (battleBg.Length > 1)
                result.BattleBG = battleBg[1];
            MonsLv[] water = data.water_mons;
            for (int i = 0; i < slots.Length && i < water.Length; i++)
                slots[i] = water[i];
            SetWaterGBASlots(slots);
#if !SWITCH
            // National Dex mod: its own surfing Pokemon per zone in its share of encounters (NatDexWild)
            global::NatDexWild.Apply(slots, 5, true);
#endif
            if (!FieldEncount.Lumi_SetEncountData(lead, FishingRod.None, spa, slots, WATER_ENCOUNT, BTL_CLIENT_ID.BTL_CLIENT_ENEMY1, ref result))
                return null;
            LastProc(ref result, ref spa);
            if (resetWalkCount)
                PlayerWork.WalkEncountCount = 0;
            return result;
        }

        static void HoneyRow(int[] table, int zone, params int[] mons)
        {
            for (int i = 0; i < mons.Length; i++)
                table[zone * 10 + i] = mons[i];
        }

        // Luminescent's honey tree tables (the .cctor's two RuntimeHelpers.InitializeArray blobs, written out by zone).
        // HoneyLevelTable: 658 entries (one per ZoneID): 69, except these zones
        static int[] BuildHoneyLevelTable()
        {
            int[] table = new int[658];
            for (int i = 0; i < table.Length; i++)
                table[i] = 69;
            table[197] = 12;
            table[199] = 15;
            table[201] = 40;
            table[253] = 12;
            table[359] = 12;
            table[361] = 16;
            table[362] = 21;
            table[364] = 21;
            table[365] = 23;
            table[367] = 27;
            table[373] = 29;
            table[375] = 37;
            table[378] = 18;
            table[379] = 25;
            table[383] = 34;
            table[385] = 33;
            table[392] = 30;
            table[394] = 28;
            table[400] = 39;
            table[404] = 39;
            table[407] = 54;
            return table;
        }

        // HoneyMonsNoTable: 6580 entries (ten per ZoneID, read at zone * 10 + random % 10): 181, except these zones
        static int[] BuildHoneyMonsNoTable()
        {
            int[] table = new int[6580];
            for (int i = 0; i < table.Length; i++)
                table[i] = 181;
            HoneyRow(table, 197, 190, 190, 190, 287, 287, 10, 10, 13, 13, 446);
            HoneyRow(table, 199, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15);
            HoneyRow(table, 201, 415, 415, 415, 205, 413, 414, 267, 269, 214, 416);
            HoneyRow(table, 253, 420, 420, 420, 285, 285, 102, 102, 273, 273, 114);
            HoneyRow(table, 359, 415, 415, 415, 412, 412, 204, 204, 265, 265, 214);
            HoneyRow(table, 361, 396, 396, 396, 16, 16, 163, 163, 276, 276, 83);
            HoneyRow(table, 362, 415, 415, 415, 412, 412, 204, 204, 266, 268, 214);
            HoneyRow(table, 364, 190, 190, 190, 287, 287, 11, 11, 14, 14, 446);
            HoneyRow(table, 365, 420, 420, 420, 285, 285, 102, 102, 273, 273, 114);
            HoneyRow(table, 367, 397, 397, 397, 17, 17, 164, 164, 277, 277, 83);
            HoneyRow(table, 373, 415, 415, 415, 204, 204, 266, 268, 413, 414, 214);
            HoneyRow(table, 375, 397, 397, 397, 17, 17, 164, 164, 277, 277, 83);
            HoneyRow(table, 378, 190, 190, 190, 287, 287, 11, 11, 14, 14, 446);
            HoneyRow(table, 379, 420, 420, 420, 285, 285, 102, 102, 274, 274, 114);
            HoneyRow(table, 383, 421, 421, 421, 285, 285, 102, 102, 274, 274, 114);
            HoneyRow(table, 385, 397, 397, 397, 17, 17, 164, 164, 277, 277, 83);
            HoneyRow(table, 392, 190, 190, 190, 288, 288, 12, 12, 15, 15, 446);
            HoneyRow(table, 394, 190, 190, 190, 288, 288, 11, 11, 14, 14, 446);
            HoneyRow(table, 400, 415, 415, 415, 205, 413, 414, 267, 269, 214, 416);
            HoneyRow(table, 404, 421, 421, 421, 285, 285, 102, 102, 274, 274, 114);
            HoneyRow(table, 407, 114, 114, 114, 214, 214, 214, 83, 83, 83, 143);
            return table;
        }
    }
}
#endif
