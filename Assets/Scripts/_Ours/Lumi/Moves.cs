#if !SWITCH
// Luminescent Platinum support: Luminescent's restored and changed moves, Hidden Power's shown type, escape/switch and move
// selection checks, Leek, Thief, Exp. Share's exp.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/move_restoration.cpp, ability_changes.cpp, leek.cpp, thief_patch.cpp, exp_share_item.cpp, hidden_power_ui.cpp, src/Calc.cpp, src/util.cpp + the matching patches/*.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.Moves of its player: WazaDataSystem_GetType,
// WAZADATA_GetType, checkForbidChangeEscapeCommon, HandlerDorobou, ADD_Return, ...),
// a port of Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
// Not here: ReturnEncounterSlots, ReturnRoamingPokemonEncounter and ReturnWaterEncounter
// (only Lumi.Encounters calls them and they need its accessors on FieldEncount): Encounters.cs ports them; the members nothing
// called; and is_unselectable_waza as a whole: the game's own check runs, RefusedTwiceInARow is what Luminescent adds to it.
using Dpr.Battle.Logic;
using Pml;
using Pml.PokePara;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;

namespace Lumi
{
    public static class Moves
    {
        // set by WazaManagePokemonStausPanel_GetWazaNo, read by WazaManageSubWazaPanel_GetType
        static CoreParam s_wazaManageCoreParam;
        static EventHandlerTable[] s_HandlerTable_Return;
        static EventHandlerTable[] s_HandlerTable_Frustration;
        static EventHandlerTable[] s_HandlerTable_Magnitude;
        static EventHandlerTable[] s_HandlerTable_GlitzyGlow;
        static EventHandlerTable[] s_HandlerTable_BaddyBad;
        static EventHandlerTable[] s_HandlerTable_FreezyFrost;
        static EventHandlerTable[] s_HandlerTable_SparklySwirl;

        // ---- shown move type: Hidden Power shows its real type ----

        public static byte WazaDataSystem_GetType(int waza, CoreParam coreParam)
        {
            if (waza != (int)WazaNo.MEZAMERUPAWAA || coreParam == null)
                return WazaDataSystem.GetType((WazaNo)waza);
            Accessor acc = coreParam.GetAccessor();
            return (byte)CalcTool.CalcMezamerupawaaType((byte)acc.GetTalentHp(), (byte)acc.GetTalentAtk(), (byte)acc.GetTalentDef(),
                (byte)acc.GetTalentAgi(), (byte)acc.GetTalentSpAtk(), (byte)acc.GetTalentSpDef());
        }

        public static byte WAZADATA_GetType(int waza, BTL_POKEPARAM bpp)
        {
            return WazaDataSystem_GetType(waza, bpp.GetSrcData());
        }

        public static byte WazaManageSubWazaPanel_GetType(int waza)
        {
            return WazaDataSystem_GetType(waza, s_wazaManageCoreParam);
        }

        public static WazaNo WazaManagePokemonStausPanel_GetWazaNo(CoreParam coreParam, byte index)
        {
            s_wazaManageCoreParam = coreParam;
            return coreParam.GetAccessor().GetWazaNo(index);
        }

        // ---- sabotage ----

        public static bool Dpr_Battle_Logic_Section_WazaExec_CheckFail_1st_checkSabotageType(Section_WazaExec_CheckFail_1st self, BTL_POKEPARAM bpp)
        {
            return false;
        }

        // ---- escape / switch ----

        // Run Away (the base ability, not the effective one) frees switching and escaping
        public static BTL_CLIENT.CantEscapeCode checkForbidChangeEscapeCommon(BTL_CLIENT client, BTL_POKEPARAM procPoke, ref byte pokeID, ref ushort tokuseiID)
        {
            if (NatDex.CommanderPair.Paired(procPoke))      // (the switch menu and the AI's switch: "can't be switched out")
            {
                pokeID = procPoke.GetID();
                tokuseiID = 0;
                return BTL_CLIENT.CantEscapeCode.CANTESC_TOOSENBOU;
            }
            if (procPoke.GetValue(BTL_POKEPARAM.ValueID.BPP_TOKUSEI) == (int)TokuseiNo.NIGEASI)
                return BTL_CLIENT.CantEscapeCode.CANTESC_NULL;
            return client.Lumi_checkForbidChangeEscapeCommon(procPoke, ref pokeID, ref tokuseiID);
        }

        // ---- exp ----

        // A holder of Exp. Share (item 216) counts as having faced the fainted Pokemon
        public static bool CONFRONT_REC_IsMatch(BTL_POKEPARAM deadPoke, byte pokeID, BTL_POKEPARAM bpp)
        {
            if (deadPoke.CONFRONT_REC_IsMatch(pokeID))
                return true;
            if (bpp == null)
                return false;
            return bpp.GetItem() == (ushort)ItemNo.GAKUSYUUSOUTI;
        }

        // ---- items ----

        // Leek works for Farfetch'd (83) and Sirfetch'd (865)
        public static void Dpr_Battle_Logic_Handler_Item_handler_Leek(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            ushort monsno = Common.GetPokeParam(args, pokeID).GetMonsNo();
            if (monsno != 83 && monsno != 865)
                return;
            int rank = Common.GetEventVar(args, EventVar.Label.CRITICAL_RANK);
            args.pEventSystem.EVENTVAR_RewriteValue(EventVar.Label.CRITICAL_RANK, rank + 2);
        }

        // ---- G-Max moves of Eevee / Pikachu (Let's Go partner moves) ----

        // Light Screen for 5 turns
        public static void HandlerGlitzyGlowDamageprocEndHitReal(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            BtlSide side = Common.PokeIDtoSide(args, pokeID);
            BTL_SICKCONT cont = SICKCONT.MakeTurn(pokeID, 5);
            Dpr.Battle.Logic.Handler.Waza.common_SideEffectCore(args, pokeID, side, BtlSideEffect.BTL_SIDEEFF_HIKARINOKABE, cont,
                BtlStrType.BTL_STRTYPE_STD, (uint)BTL_STRID_STD.HikariNoKabe, (int)side, true);
        }

        // Reflect for 5 turns
        public static void HandlerBaddyBadDamageprocEndHitReal(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            BtlSide side = Common.PokeIDtoSide(args, pokeID);
            BTL_SICKCONT cont = SICKCONT.MakeTurn(pokeID, 5);
            Dpr.Battle.Logic.Handler.Waza.common_SideEffectCore(args, pokeID, side, BtlSideEffect.BTL_SIDEEFF_REFLECTOR, cont,
                BtlStrType.BTL_STRTYPE_STD, (uint)BTL_STRID_STD.Reflector, (int)side, true);
        }

        // Resets every stat change on the field
        public static void HandlerFreezyFrostDamageprocEndHitReal(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            var resetDesc = new Section_FromEvent_RankReset.Description();
            var exPos = new ExPokePos(ExPokePos.ExPosType.FULL_ALL, Common.GetExistFrontPokePos(args, pokeID));
            resetDesc.pokeCount = Common.ExpandExistPokeID(args, exPos, resetDesc.pokeID);
            Common.RankReset(args, resetDesc);
            var msgDesc = new Section_FromEvent_Message.Description();
            msgDesc.pokeID = pokeID;
            msgDesc.message.Setup(BtlStrType.BTL_STRTYPE_STD, BTL_STRID_STD.RankReset);
            Common.Message(args, msgDesc);
        }

        // Cures the user's and its allies' status
        public static void HandlerSparklySwirlDamageprocEndHitReal(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            var desc = new Section_CureSick.Description();
            desc.targetPokeCount = 1;
            desc.targetPokeID[0] = pokeID;
            desc.pokeID = pokeID;
            desc.sick = (WazaSickEx)(int)bpp.GetPokeSick();
            Common.CureSick(args, desc);
            Dpr.Battle.Logic.Handler.Waza.common_CureFriendPokeSick(args, pokeID, true, true);
        }

        // ---- Return / Frustration / Magnitude ----

        // Power = friendship / 2.5
        public static void handler_Return_WazaPow(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            args.pEventSystem.EVENTVAR_RewriteValue(EventVar.Label.WAZA_POWER, (int)(bpp.GetFriendship() / 2.5));
        }

        // Power = (255 - friendship) / 2.5
        public static void handler_Frustration_WazaPow(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            BTL_POKEPARAM bpp = Common.GetPokeParam(args, pokeID);
            args.pEventSystem.EVENTVAR_RewriteValue(EventVar.Label.WAZA_POWER, (int)((255 - bpp.GetFriendship()) / 2.5));
        }

        public static EventHandlerTable[] ADD_Return()
        {
            if (s_HandlerTable_Return != null)
                return s_HandlerTable_Return;
            s_HandlerTable_Return = new EventHandlerTable[1];
            s_HandlerTable_Return[0] = new EventHandlerTable(EventID.WAZA_POWER, handler_Return_WazaPow);
            return s_HandlerTable_Return;
        }

        public static EventHandlerTable[] ADD_Frustration()
        {
            if (s_HandlerTable_Frustration != null)
                return s_HandlerTable_Frustration;
            s_HandlerTable_Frustration = new EventHandlerTable[1];
            s_HandlerTable_Frustration[0] = new EventHandlerTable(EventID.WAZA_POWER, handler_Frustration_WazaPow);
            return s_HandlerTable_Frustration;
        }

        // Earthquake's damage/hide handlers
        public static EventHandlerTable[] ADD_Magnitude()
        {
            if (s_HandlerTable_Magnitude != null)
                return s_HandlerTable_Magnitude;
            s_HandlerTable_Magnitude = new EventHandlerTable[3];
            s_HandlerTable_Magnitude[0] = new EventHandlerTable(EventID.WAZA_POWER, handler_Magnitude_WazaPow);
            s_HandlerTable_Magnitude[1] = new EventHandlerTable(EventID.WAZA_DMG_PROC3, Dpr.Battle.Logic.Handler.Waza.handler_Jisin_damage);
            s_HandlerTable_Magnitude[2] = new EventHandlerTable(EventID.CHECK_POKE_HIDE, Dpr.Battle.Logic.Handler.Waza.handler_Jisin_checkHide);
            return s_HandlerTable_Magnitude;
        }

        public static EventHandlerTable[] ADD_GlitzyGlow()
        {
            if (s_HandlerTable_GlitzyGlow != null)
                return s_HandlerTable_GlitzyGlow;
            s_HandlerTable_GlitzyGlow = new EventHandlerTable[1];
            s_HandlerTable_GlitzyGlow[0] = new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, HandlerGlitzyGlowDamageprocEndHitReal);
            return s_HandlerTable_GlitzyGlow;
        }

        public static EventHandlerTable[] ADD_BaddyBad()
        {
            if (s_HandlerTable_BaddyBad != null)
                return s_HandlerTable_BaddyBad;
            s_HandlerTable_BaddyBad = new EventHandlerTable[1];
            s_HandlerTable_BaddyBad[0] = new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, HandlerBaddyBadDamageprocEndHitReal);
            return s_HandlerTable_BaddyBad;
        }

        public static EventHandlerTable[] ADD_FreezyFrost()
        {
            if (s_HandlerTable_FreezyFrost != null)
                return s_HandlerTable_FreezyFrost;
            s_HandlerTable_FreezyFrost = new EventHandlerTable[1];
            s_HandlerTable_FreezyFrost[0] = new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, HandlerFreezyFrostDamageprocEndHitReal);
            return s_HandlerTable_FreezyFrost;
        }

        public static EventHandlerTable[] ADD_SparklySwirl()
        {
            if (s_HandlerTable_SparklySwirl != null)
                return s_HandlerTable_SparklySwirl;
            s_HandlerTable_SparklySwirl = new EventHandlerTable[1];
            s_HandlerTable_SparklySwirl[0] = new EventHandlerTable(EventID.DAMAGEPROC_END_HIT_REAL, HandlerSparklySwirlDamageprocEndHitReal);
            return s_HandlerTable_SparklySwirl;
        }

        // Rand(20): 0 -> 10, 1-2 -> 30, 3-6 -> 50, 7-12 -> 70, 13-16 -> 90, 17-18 -> 110, 19 -> 150
        public static void handler_Magnitude_WazaPow(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            uint r = calc.GetRand(20);
            int power;
            if (r == 0)
                power = 10;
            else if (r <= 2)
                power = 30;
            else if (r <= 6)
                power = 50;
            else if (r <= 12)
                power = 70;
            else if (r <= 16)
                power = 90;
            else if (r < 19)
                power = 110;
            else
                power = 150;
            args.pEventSystem.EVENTVAR_RewriteValue(EventVar.Label.WAZA_POWER, power);
        }

        // ---- Thief ----

        // In wild battles Thief always works (the item goes to the bag, see HandlerDorobou)
        public static bool Dorobou_CheckEnable(in EventHandlerArgs args, byte pokeID)
        {
            ushort item = args.pBattleEnv.GetPokeCon().GetPokeParamConst(pokeID).GetItem();
            if (Common.GetCompetitor(args) == BtlCompetitor.BTL_COMPETITOR_WILD)
                return true;
            int[] work = args.pMyFactor.GetWork();
            if (work.Length != 0 && work[0] != 0)
                return false;
            return item == 0;
        }

        // Against a wild Pokemon the stolen item is removed and put in the bag; against trainers it is swapped
        public static void HandlerDorobou(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            if (!Common.Dorobou_CheckEnable(args, pokeID))
                return;
            byte targetPokeID = (byte)Common.GetEventVar(args, EventVar.Label.POKEID_TARGET1);
            if (targetPokeID == PokeID.INVALID)
                return;
            ushort item = Common.GetPokeParam(args, targetPokeID).GetItem();
            if (item == 0)
                return;
            if (Common.CheckCantStealPoke(args, pokeID, targetPokeID))
                return;

            if (Common.GetCompetitor(args) == BtlCompetitor.BTL_COMPETITOR_WILD)
            {
                var desc = new Section_FromEvent_SetItem.Description();
                desc.userPokeID = pokeID;
                desc.targetPokeID = targetPokeID;
                desc.itemID = 0;
                desc.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.Dorobou);
                desc.successMessage.AddArg(pokeID);
                desc.successMessage.AddArg(targetPokeID);
                desc.successMessage.AddArg(item);
                if (Common.SetItem(args, desc) && ItemWork.IsAddItem(item, 1))
                    ItemWork.AddItem(item, 1);
            }
            else
            {
                var desc = new Section_FromEvent_SwapItem.Description();
                desc.userPokeID = pokeID;
                desc.targetPokeID = targetPokeID;
                desc.isIncRecordCount_StealItemFromWildPoke = true;
                desc.successMessage1.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.Dorobou);
                desc.successMessage1.AddArg(pokeID);
                desc.successMessage1.AddArg(targetPokeID);
                desc.successMessage1.AddArg(item);
                if (Common.SwapItem(args, desc))
                {
                    var effDesc = new Section_FromEvent_SetWazaEffectIndex.Description();
                    effDesc.effectIndex = 1;
                    Common.SetWazaEffectIndex(args, effDesc);
                }
            }
        }

        // ---- move selection ----

        // Luminescent's own rule for choosing a move: move 603 (HAPPIITAIMU's slot) cannot be used twice in a row (SET 1926).
        // The game's own check runs first; its hook (is_unselectable_waza) asks this only for a move the game allows.
        public static bool RefusedTwiceInARow(BTL_POKEPARAM bpp, WazaNo waza, BTLV_STRPARAM strParam)
        {
            if ((int)waza != 603 || bpp.GetPrevOrgWazaID() != waza)
                return false;
            if (strParam != null)
            {
                BTLV_STRPARAM.Setup(strParam, BtlStrType.BTL_STRTYPE_SET, 1926);
                BTLV_STRPARAM.AddArg(strParam, bpp.GetID());
                BTLV_STRPARAM.AddArg(strParam, (int)waza);
            }
            return true;
        }
    }
}
#endif
