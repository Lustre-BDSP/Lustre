#if !SWITCH
// Luminescent Platinum support: Luminescent's extra event-script commands, its in-game trade data, its surf check and the
// helpers its Switch code carried along.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/custom_script.cpp, local_trades_extension.cpp, correct_hm.cpp + patches/custom_script.slpatch, local_trades_extension.slpatch, correct_hm.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.EvCmd of its player: PlayerWork_get_defaultPokeNo,
// PlayerWork_get_rivalPokeNo, PlayerWork_get_supportPokeNo, PlayerWork_get_rivalPokeType,
// AssetLogEnqueue, BadgeWork_IsGet, CheckSurfFlags,
// ConvertToFloat, GetWorkOrIntValue, GetWorkOrFloatValue, IsNullOrEgg,
// SetWorkToValue,
// PartyBoxFormsNo, PartyBoxNature, PartyBoxRelease, InstallCheck,
// SetWeather, PartyFormsNo, StopEffect, ToggleCollisionBox,
// ChangeFormNo, RunEvCmdExtended,
// LocalKoukan_GetIndex, LocalKoukan_GetTargetData, LocalKoukan_Language,
// LocalKoukan_CreateTradePokeParam), a port of Luminescent Platinum 2.2F's Switch code by
// Team Luminescent (source: MIT, see above); first reproduced as read from that build.
//
// Script commands (EvCmdID.NAME value; args are the command's _evArg[1..], "int" = a float literal or a work):
//   226  0x0E2 _SET_WEATHER   (stock: no-op)  WeatherWork.WeatherID = int(arg1)                          SetWeather (inlined)
//   1053 0x41D _STOP_EFFECT   (replaced)      effect arg1 (bounds-checked): Stop(fade = arg3, force = arg2 == 1),
//                                             then stops its scale coroutine; nothing without arg2      StopEffect
//   1236 0x4D4 (new)  work arg2 = form no of party slot arg1, -1 if empty / egg                     PartyFormsNo
//   1237 0x4D5 (new)  work arg3 = form no of slot arg1 of tray arg2 (tray < 0: party), -1 if none   PartyBoxFormsNo
//   1238 0x4D6 (new)  work arg3 = nature of slot arg1 of tray arg2, -1 if empty / egg               PartyBoxNature
//   1239 0x4D7 (new)  release (BoxPokemonWork.ClearPokemon) slot arg1 of tray arg2 unless empty/egg PartyBoxRelease
//                                             (only the reset man uses it; its picker, box open id 20, disables the party)
//   1240 0x4D8 (new)  Collider of GameObject named arg1 (string) .enabled = int(arg2) != 0          ToggleCollisionBox (inl.)
//   1241 0x4D9 (new)  work arg1 = 69 (lets scripts check the mod is installed)                       InstallCheck (inlined)
//   1248 0x4E0 (new)  slot arg1 of tray arg2: ChangeFormNo(arg3) + Zukan GET, unless empty / egg     ChangeFormNo
//                                             (a box slot is written back: departs from Luminescent, see ChangeFormNo)
//   any other id: EvDataManager.RunEvCmd as in the stock game.
// AssetLogEnqueue, BadgeWork_IsGet and PlayerWork_get_* are in the class but nothing in the pack player calls them; they are
// kept as read. The pack's other uncalled members (gym gear, script labels, area and zone names) are not here.
using System;
using System.Collections.Generic;
using Dpr.Box;
using Dpr.EvScript;
using Dpr.Message;
using Pml;
using Pml.PokePara;
using SmartPoint.AssetAssistant;
using UnityEngine;
using XLSXContent;
using poketool.poke_memo;
using DataManager = GameData.DataManager;

namespace Lumi
{
    public static class EvCmd
    {
        // ---- starters (work 499 = the player's starter) ----

        public static int PlayerWork_get_defaultPokeNo()
        {
            return PlayerWork.GetInt((EvWork.WORK_INDEX)499);
        }

        public static int PlayerWork_get_rivalPokeNo()
        {
            int def = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (def == 387)
                return 390;
            return def == 390 ? 393 : 387;
        }

        public static int PlayerWork_get_supportPokeNo()
        {
            int def = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (def == 387)
                return 393;
            return def == 390 ? 387 : 390;
        }

        // 9 fire / 10 water / 11 grass
        public static int PlayerWork_get_rivalPokeType()
        {
            int def = PlayerWork.GetInt((EvWork.WORK_INDEX)499);
            if (def == 387)
                return 9;
            return (def != 390 ? 1 : 0) + 10;
        }

        // ---- small helpers ----

        public static void AssetLogEnqueue(Queue<string> queue, string str)
        {
            queue.Enqueue(str);
        }

        // Luminescent moved the badge system flags: badge 3 is flag 128, badge 4 flag 127, the others 124 + index.
        public static bool BadgeWork_IsGet(int index)
        {
            if (index > 7)
                return false;
            int flag = 0x80;
            if (index != 3)
                flag = index == 4 ? 0x7f : index + 0x7c;
            return PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)flag);
        }

        // FieldPlayerEntity.CheckSwim: surfing needs badge flag 127 and flag 110.
        public static bool CheckSurfFlags(int unused)
        {
            bool badge = PlayerWork.GetSytemFlag((EvWork.SYSFLAG_INDEX)0x7f);
            bool flag = PlayerWork.GetBool((EvWork.FLAG_INDEX)0x6e);
            return flag & badge;
        }

        public static float ConvertToFloat(int value)
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(value), 0);
        }

        public static int GetWorkOrIntValue(EvData.Aregment arg)
        {
            if (arg.argType == EvData.ArgType.Float)
                return (int)ConvertToFloat(arg.data);
            if (arg.argType != EvData.ArgType.Work)
                return 0;
            return PlayerWork.GetInt((EvWork.WORK_INDEX)arg.data);
        }

        public static float GetWorkOrFloatValue(EvData.Aregment arg)
        {
            if (arg.argType == EvData.ArgType.Float)
                return ConvertToFloat(arg.data);
            if (arg.argType != EvData.ArgType.Work)
                return 0f;
            return PlayerWork.GetInt((EvWork.WORK_INDEX)arg.data);
        }

        public static bool IsNullOrEgg(PokemonParam param)
        {
            if (param == null || param.IsNull())
                return true;
            bool tamago = param.GetAccessor().IsTamago();
            return param.GetAccessor().IsFuseiTamago() | tamago;
        }

        public static void SetWorkToValue(EvData.Aregment arg, int value)
        {
            if (arg.argType == EvData.ArgType.Work)
                PlayerWork.SetInt((EvWork.WORK_INDEX)arg.data, value);
        }

        // ---- commands ----

        public static bool PartyBoxFormsNo(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                if (args.Length > 2)
                {
                    int tray = GetWorkOrIntValue(args[2]);
                    PokemonParam param = mgr.Lumi_GetPokemonParam(tray, index);
                    int formNo = -1;
                    if (param != null && !param.IsNull())
                    {
                        bool tamago = param.GetAccessor().IsTamago();
                        if (!param.GetAccessor().IsFuseiTamago() && !tamago)
                            formNo = mgr.Lumi_GetPokemonFormNo(param);
                    }
                    if (args.Length > 3)
                        SetWorkToValue(args[3], formNo);
                }
            }
            return true;
        }

        public static bool PartyBoxNature(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                if (args.Length > 2)
                {
                    int tray = GetWorkOrIntValue(args[2]);
                    PokemonParam param = mgr.Lumi_GetPokemonParam(tray, index);
                    int nature = -1;
                    if (param != null && !param.IsNull())
                    {
                        bool tamago = param.GetAccessor().IsTamago();
                        if (!param.GetAccessor().IsFuseiTamago() && !tamago)
                            nature = (int)param.GetSeikaku();
                    }
                    if (args.Length > 3)
                        SetWorkToValue(args[3], nature);
                }
            }
            return true;
        }

        public static bool PartyBoxRelease(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                if (args.Length > 2)
                {
                    int tray = GetWorkOrIntValue(args[2]);
                    PokemonParam param = mgr.Lumi_GetPokemonParam(tray, index);
                    if (param != null && !param.IsNull())
                    {
                        bool tamago = param.GetAccessor().IsTamago();
                        if (!param.GetAccessor().IsFuseiTamago() && !tamago)
                            BoxPokemonWork.ClearPokemon(tray, index);
                    }
                }
            }
            return true;
        }

        public static bool InstallCheck(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1 && args[1].argType == EvData.ArgType.Work)
                PlayerWork.SetInt((EvWork.WORK_INDEX)args[1].data, 0x45);
            return true;
        }

        public static bool SetWeather(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
                WeatherWork.WeatherID = (SYS_WEATHER)GetWorkOrIntValue(args[1]);
            return true;
        }

        public static bool PartyFormsNo(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                PokemonParam param = PlayerWork.playerParty.GetMemberPointer((uint)index);
                int formNo = -1;
                if (param != null && !param.IsNull())
                {
                    bool tamago = param.GetAccessor().IsTamago();
                    if (!param.GetAccessor().IsFuseiTamago() && !tamago)
                        formNo = mgr.Lumi_GetPokemonFormNo(param);
                }
                if (args.Length > 2)
                    SetWorkToValue(args[2], formNo);
            }
            return true;
        }

        public static bool StopEffect(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                if (args.Length > 2)
                {
                    float fadeTime = 0f;
                    int isForce = GetWorkOrIntValue(args[2]);
                    if (args.Length > 3)
                        fadeTime = GetWorkOrFloatValue(args[3]);

                    global::Effect.EffectInstance[] effects = mgr.Lumi_scriptEffects;
                    if ((ulong)(long)index < (ulong)effects.Length)
                    {
                        if (effects[index] != null)
                            effects[index].Stop(fadeTime, isForce == 1);
                        Coroutine[] coroutines = mgr.Lumi_scriptScaleCorutine;
                        if ((ulong)(long)index < (ulong)coroutines.Length && coroutines[index] != null)
                            Sequencer.Stop(coroutines[index]);
                    }
                }
            }
            return true;
        }

        public static bool ToggleCollisionBox(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1 && args[1].argType == EvData.ArgType.String)
            {
                string name = mgr.Lumi_evData.EvData.GetString(args[1].data);
                GameObject obj = GameObject.Find(name);
                if (obj != null)
                {
                    // source: custom_script.cpp:470 takes the object's BoxCollider, not just any collider
                    Collider collider = obj.GetComponent<BoxCollider>();
                    if (collider != null && args.Length > 2)
                        collider.enabled = GetWorkOrIntValue(args[2]) != 0;
                }
            }
            return true;
        }

        public static bool ChangeFormNo(EvDataManager mgr)
        {
            EvData.Aregment[] args = mgr.Lumi_evArg;
            if (args.Length > 1)
            {
                int index = GetWorkOrIntValue(args[1]);
                if (args.Length > 2)
                {
                    int tray = GetWorkOrIntValue(args[2]);
                    PokemonParam param = mgr.Lumi_GetPokemonParam(tray, index);
                    if (param != null && !param.IsNull())
                    {
                        bool tamago = param.GetAccessor().IsTamago();
                        if (param.GetAccessor().IsFuseiTamago() || tamago)
                            return true;
                        if (args.Length < 4)
                            return true;
                        param.ChangeFormNo((ushort)GetWorkOrIntValue(args[3]));
                        // Departs from Luminescent (Switch and the pack player alike): a box slot's param is a copy, so the new
                        // form was lost for a boxed Pokémon (the Mewtwo nurse's picker allows boxes); write it back.
                        if (tray >= 0)
                            BoxPokemonWork.UpdatePokemon(param, tray, index);
                        ZukanWork.SetPoke(param, global::DPData.GET_STATUS.GET);
                    }
                }
            }
            return true;
        }

        // EvDataManager.UpdateEvdata runs every script command through here.
        public static bool RunEvCmdExtended(EvDataManager mgr, EvCmdID.NAME index)
        {
            global::NatDex.Rifts.Heard(mgr);
            // The gym leader checks the badge on every conversation and sets it on victory.
            // Run the original command first so a loss cannot grant the reward.
            if (index == EvCmdID.NAME._SYS_FLAG_BADGE_SET || index == EvCmdID.NAME._SYS_FLAG_BADGE_GET)
            {
                bool done = mgr.Lumi_RunEvCmd((int)index);
                if (done && PlayerWork.zoneID == ZoneID.C05GYM0113)
                    global::Mega.FantinaGift.Check(mgr);
                return done;
            }
            switch ((int)index)
            {
                case 0xe2:
                    return SetWeather(mgr);
                case 0x41d:
                    return StopEffect(mgr);
                case 0x4d4:
                    return PartyFormsNo(mgr);
                case 0x4d5:
                    return PartyBoxFormsNo(mgr);
                case 0x4d6:
                    return PartyBoxNature(mgr);
                case 0x4d7:
                    return PartyBoxRelease(mgr);
                case 0x4d8:
                    return ToggleCollisionBox(mgr);
                case 0x4d9:
                    return InstallCheck(mgr);
                case 0x4e0:
                    return ChangeFormNo(mgr);
                default:
                    return mgr.Lumi_RunEvCmd((int)index);
            }
        }

        // ---- in-game trades (LocalKoukan) ----
        // Luminescent's LocalKoukanData has one row per trade NPC (indexed by npcindex, no language blocks) and packs more
        // into its fields: monsno = monsno | formno << 16; seikaku = nature (bits 0-4) | ball (5-9, 0 = Poke Ball) |
        // max contest conditions (bit 10) | fixed IVs (bit 11); tokusei = ability index (bits 0-1) | IVs HP, Atk, Def, SpA,
        // SpD, Spe (5 bits each from bit 2); language 0 = the player's.

        public static int LocalKoukan_GetIndex(int npcindex, int lang)
        {
            return npcindex;
        }

        public static LocalKoukanData.Sheetdata LocalKoukan_GetTargetData(int npcindex, int lang)
        {
            return DataManager.LocalKoukanData.data[npcindex];
        }

        // the trade's language: 0 = the player's; the player's own is made foreign (USA, or JPN for a USA player)
        public static int LocalKoukan_Language(int lang)
        {
            int msg = (int)PlayerWork.msgLangID;
            if (lang != 0 && msg == lang)
                return (msg != 2 ? 1 : 0) + 1;
            return lang != 0 ? lang : msg;
        }

        public static PokemonParam LocalKoukan_CreateTradePokeParam(LocalKoukanData.Sheetdata data)
        {
            uint mons = (uint)data.monsno;
            uint seikaku = (uint)data.seikaku;
            uint tokusei = (uint)data.tokusei;

            var spec = new InitialSpec();
            spec.rareRnd = InitialSpec.INIT_SPEC_RARE_FALSE;
            spec.id = (ulong)(long)data.trainerid;
            spec.monsno = (MonsNo)(mons & 0xffff);
            uint ball = seikaku >> 5 & 0x1f;
            spec.tokuseiIndex = (byte)(tokusei & 3);
            if (ball == 0)
                ball = 4;
            spec.isRandomSeedEnable = true;
            spec.randomSeed = (ulong)(long)data.rand;
            spec.personalRnd = (ulong)(long)data.rand;
            spec.formno = (ushort)(mons >> 16);
            spec.level = (ushort)data.level;
            spec.sex = (ushort)(byte)data.sex;
            spec.seikaku = (ushort)(seikaku & 0x1f);
            if ((seikaku >> 11 & 1) != 0)
            {
                ushort[] talent = spec.talentPower;
                int n = talent.Length;
                if (n != 0)
                {
                    talent[0] = (ushort)(tokusei >> 2 & 0x1f);
                    if (n != 1)
                    {
                        talent[1] = (ushort)(tokusei >> 7 & 0x1f);
                        if (n != 2)
                        {
                            talent[2] = (ushort)(tokusei >> 12 & 0x1f);
                            if (n != 3)
                            {
                                ushort hi = (ushort)(tokusei >> 16);
                                talent[3] = (ushort)(hi >> 1 & 0x1f);
                                if (n != 4)
                                {
                                    talent[4] = (ushort)(hi >> 6 & 0x1f);
                                    if (n != 5)
                                        talent[5] = (ushort)(hi >> 11);
                                }
                            }
                        }
                    }
                }
            }

            var param = new PokemonParam(spec);
            MessageManager messages = MessageManager.Instance;
            param.SetNickName(messages.GetNameMessage("dp_scenario3", data.nickname_label));
            param.SetItem((ushort)data.itemno);
            param.SetParentName(messages.GetNameMessage("dp_scenario3", data.name_label));
            int lang = data.language;
            int msg = (int)PlayerWork.msgLangID;
            if (lang == 0 || msg != lang)
            {
                if (lang == 0)
                    lang = msg;
            }
            else
            {
                lang = (msg != 2 ? 1 : 0) + 1;
            }
            param.SetLangId((uint)lang);
            param.SetGetBall(ball);
            if ((seikaku >> 10 & 1) != 0)
            {
                param.SetCondition((Condition)0, 20);
                param.SetCondition((Condition)1, 20);
                param.SetCondition((Condition)2, 20);
                param.SetCondition((Condition)3, 20);
                param.SetCondition((Condition)4, 20);
            }
            WazaNo[] waza = data.waza;
            for (int i = 0; i < waza.Length && i != 4; i++)
                param.SetWaza((byte)i, waza[i]);

            param.UpdateOwnerInfo(new OwnerInfo(PlayerWork.playerStatus));
            poketool_poke_memo.ClearPlaceTime(param, DataType.DATA_TYPE_EGG_TAKEN);
            poketool_poke_memo.SetPlaceTime(param, 30001, DataType.DATA_TYPE_FIRST_CONTACT);
            poketool_poke_memo.SetGetLevel(param);
            poketool_poke_memo.SetVersion(param);
            bool fast = param.StartFastMode();
            param.EndFastMode(fast);
            return param;
        }
    }
}
#endif
