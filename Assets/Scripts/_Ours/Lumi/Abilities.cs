#if !SWITCH
// Luminescent Platinum support: the abilities Luminescent adds to the battle handler tables.
// Source: Luminescent Platinum 2.2F (github.com/SaltContainer/Luminescent a8b0bf44, MIT, = the 2.2F release; checked function by function 2026-11-17):
//   src/patches/ability_restoration.cpp, ability_changes.cpp, move_restoration.cpp (Waza table size) + patches/ability_restoration.slpatch, ability_changes.slpatch.
// Where this file departs from that source, the comment at the spot says so.
// Backported from uDPRE's Luminescent pack 1.3.13 (Lumi.Abilities of its player: ADD_QuickDraw,
// ADD_CuriousMedicine, HandlerQuickDrawCheckSpPriority, HandlerQuickDrawTurncheckDone,
// HandlerCuriousMedicineMemberInEvo, the generic Tokusei/Waza_system_array_new, ...), a port
// of Luminescent Platinum 2.2F's Switch code by Team Luminescent (source: MIT, see above); first reproduced as read from that build.
// Only Quick Draw (259) and Curious Medicine (261) are wired into Tokusei's table by the pack (Tokusei_system_array_new);
// the tables it builds for other abilities are referenced by nothing in it and are not here. Three of their handlers are, for
// Species/Gen9Abilities.cs, which registers them itself: Purifying Salt's sleep check, Zero to Hero, Mycelium Might's start.
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;
using EventHandlerTable = Dpr.Battle.Logic.EventFactor.EventHandlerTable;
using EventHandlerArgs = Dpr.Battle.Logic.EventFactor.EventHandlerArgs;
using EventHandler = Dpr.Battle.Logic.EventFactor.EventHandler;

namespace Lumi
{
    public static class Abilities
    {
        static EventHandlerTable[] s_QuickDraw;
        static EventHandlerTable[] s_CuriousMedicine;

        // ---- Quick Draw (TokuseiNo 259) ----

        public static EventHandlerTable[] ADD_QuickDraw(ref EventPriority prio)
        {
            if (s_QuickDraw != null)
                return s_QuickDraw;
            s_QuickDraw = CreateEventHandlerTable(2);
            s_QuickDraw[0] = CreateEventHandler((ushort)EventID.CHECK_SP_PRIORITY, HandlerQuickDrawCheckSpPriority);
            s_QuickDraw[1] = CreateEventHandler((ushort)EventID.TURNCHECK_DONE, HandlerQuickDrawTurncheckDone);
            return s_QuickDraw;
        }

        public static void HandlerQuickDrawTurncheckDone(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID))
                return;
            Common.SetWorkValue(args, 0, 0);
            Common.SetWorkValue(args, 1, 0);
            args.pMyFactor.GetWork()[2] = 0;
        }

        public static void HandlerMessage(in EventHandlerArgs args, byte pokeID, bool isDisplayTokuseiWindow)
        {
            var desc = new Section_FromEvent_Message.Description();
            desc.pokeID = pokeID;
            desc.isDisplayTokuseiWindow = isDisplayTokuseiWindow;
            Common.Message(args, desc);
        }

        // 30% chance per turn to move first in its priority bracket with a damaging move
        public static void HandlerQuickDrawCheckSpPriority(in EventHandlerArgs args, byte pokeID)
        {
            if (Common.GetEventVar(args, EventVar.Label.SP_PRIORITY) != 1)
                return;
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID))
                return;
            PokeAction action = Common.SearchByPokeID(args, pokeID, true, true);
            if (action == null)
                return;
            if (!WAZADATA.IsDamage(PokeAction.GetWazaID(action)))
                return;
            if (args.pPokeActionContainer.IsAllActDoneByPokeID(pokeID))
                return;

            if (Common.GetWorkValue(args, 0) == 0)
            {
                Common.SetWorkValue(args, 0, 1);
                Common.SetWorkValue(args, 1, calc.IsOccurPer(30) ? 1 : 0);
            }
            if (Common.GetWorkValue(args, 1) == 0)
                return;
            if (!Common.RewriteEventVar(args, EventVar.Label.SP_PRIORITY, 2))
                return;
            if (Common.GetWorkValue(args, 2) != 0)
                return;
            Common.SetWorkValue(args, 2, 1);
            var desc = new Section_FromEvent_Message.Description();
            desc.pokeID = pokeID;
            desc.isDisplayTokuseiWindow = true;
            // (Lustre: the window alone in Luminescent; with the National Dex layer Sword/Shield's line too)
            if (NatDex.BattleText.Has(NatDex.BattleText.QuickDraw))
                NatDex.BattleText.Setup(desc.message, NatDex.BattleText.QuickDraw, pokeID, (int)TokuseiNo.KUIKKUDOROU);
            Common.Message(args, desc);
        }

        // ---- Purifying Salt ----

        public static void handler_PurifyingSalt_InemuriCheck(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID))
                return;
            args.pEventSystem.EVENTVAR_RewriteValue(EventVar.Label.FAIL_FLAG, 1);
        }

        // ---- Zero to Hero ----

        public static void handler_ZeroToHero_MemberOutFixed(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID))
                return;
            var desc = new Section_FromEvent_FormChange.Description();
            desc.pokeID = pokeID;
            desc.formNo = 1;
            desc.isDontResetFormByOut = true;
            desc.isEnableInCaseOfDead = false;
            desc.isDisplayTokuseiWindow = false;
            desc.isDisplayChangeEffect = false;
            desc.successMessage.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.ChangeForm);
            desc.successMessage.AddArg(pokeID);
            Common.FormChange(args, desc);
        }

        // ---- Mycelium Might ----

        // Status moves ignore abilities (Katayaburi skip check)
        public static void handler_MyceliumMight_Start(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID_ATK))
                return;
            WazaNo waza = (WazaNo)Common.GetEventVar(args, EventVar.Label.WAZAID);
            if ((int)WAZADATA.GetDamageType(waza) != 0)
                return;
            if (Common.GetWorkValue(args, 0) != 0)
                return;
            EventFactor.SkipCheckHandler handler = Common.Katayaburi_SkipCheck;
            Common.AttachSkipCheckHandler(args, handler);
            Common.SetWorkValue(args, 0, 1);
        }

        // ---- Curious Medicine (TokuseiNo 261) ----

        public static EventHandlerTable[] ADD_CuriousMedicine(ref EventPriority prio)
        {
            if (s_CuriousMedicine != null)
                return s_CuriousMedicine;
            s_CuriousMedicine = CreateEventHandlerTable(1);
            s_CuriousMedicine[0] = CreateEventHandler((ushort)EventID.MEMBER_IN, HandlerCuriousMedicineMemberInEvo);
            return s_CuriousMedicine;
        }

        // Resets the stat changes of the allies next to it
        public static void HandlerCuriousMedicineMemberInEvo(in EventHandlerArgs args, byte pokeID)
        {
            if (pokeID != Common.GetEventVar(args, EventVar.Label.POKEID))
                return;
            var exPos = new ExPokePos(ExPokePos.ExPosType.AREA_FRIENDS, Common.GetExistFrontPokePos(args, pokeID));
            byte[] pokeIDs = new byte[5];
            byte count = Common.ExpandExistPokeID(args, exPos, pokeIDs);
            if (count == 0)
                return;

            Common.TokuseiWindow_In(args, pokeID);
            var resetDesc = new Section_FromEvent_RankReset.Description();
            resetDesc.pokeCount = count;
            for (int i = 0; i < count; i++)
                resetDesc.pokeID[i] = pokeIDs[i];
            resetDesc.pokeCount = count;
            Common.RankReset(args, resetDesc);
            for (int i = 0; i < count; i++)
            {
                var msgDesc = new Section_FromEvent_Message.Description();
                msgDesc.pokeID = pokeIDs[i];
                msgDesc.message.Setup(BtlStrType.BTL_STRTYPE_SET, BTL_STRID_SET.RankReset);
                msgDesc.message.AddArg(pokeIDs[i]);
                Common.Message(args, msgDesc);
            }
            Common.TokuseiWindow_Out(args, pokeID);
        }

        // ---- table helpers ----

        public static T[] system_array_new<T>(uint n)
        {
            return new T[n];
        }

        public static EventHandlerTable[] CreateEventHandlerTable(uint n)
        {
            return new EventHandlerTable[n];
        }

        // (the Switch code also copied a template's MethodInfo onto the new function pointer; a C# delegate needs nothing)
        public static EventHandlerTable CreateEventHandler(ushort eventID, EventHandler fn)
        {
            return new EventHandlerTable((EventID)eventID, fn);
        }

        public static void AddHandler<T>(T[] table, ref uint idx, int no, Dpr.Battle.Logic.Handler.Tokusei.HandlerGetFunc fn,
            System.Func<int, Dpr.Battle.Logic.Handler.Tokusei.HandlerGetFunc, T> makeElem)
        {
            table[idx] = makeElem(no, fn);
            idx++;
        }

        // generic instance (called by Tokusei.Lumi_GrowFuncTable with the shipped table's length)
        public static T[] Tokusei_system_array_new<T>(uint n, System.Func<int, Dpr.Battle.Logic.Handler.Tokusei.HandlerGetFunc, T> makeElem)
        {
            T[] table = system_array_new<T>(n + 2);
            uint idx = n;
            AddHandler(table, ref idx, (int)TokuseiNo.KUIKKUDOROU, ADD_QuickDraw, makeElem);       // 259 Quick Draw
            AddHandler(table, ref idx, (int)TokuseiNo.KIMYOUNAKUSURI, ADD_CuriousMedicine, makeElem); // 261 Curious Medicine
            return table;
        }

        public static void AddHandler<T>(T[] table, ref uint idx, int no, Dpr.Battle.Logic.Handler.Waza.HandlerGetFunc fn,
            System.Func<int, Dpr.Battle.Logic.Handler.Waza.HandlerGetFunc, T> makeElem)
        {
            table[idx] = makeElem(no, fn);
            idx++;
        }

        // generic instance (called by Waza.Lumi_GrowFuncTable with the shipped table's length)
        public static T[] Waza_system_array_new<T>(uint n, System.Func<int, Dpr.Battle.Logic.Handler.Waza.HandlerGetFunc, T> makeElem)
        {
            T[] table = system_array_new<T>(n + 10);
            uint idx = n;
            AddHandler(table, ref idx, (int)WazaNo.ONGAESI, Moves.ADD_Return, makeElem);                          // 216 Return
            AddHandler(table, ref idx, (int)WazaNo.YATUATARI, Moves.ADD_Frustration, makeElem);                   // 218 Frustration
            AddHandler(table, ref idx, (int)WazaNo.MAGUNITYUUDO, Moves.ADD_Magnitude, makeElem);                  // 222 Magnitude
            AddHandler(table, ref idx, (int)WazaNo.AYASIIKAZE, Dpr.Battle.Logic.Handler.Waza.ADD_GensiNoTikara, makeElem); // 466 Ominous Wind
            AddHandler(table, ref idx, (int)WazaNo.GINIRONOKAZE, Dpr.Battle.Logic.Handler.Waza.ADD_GensiNoTikara, makeElem); // 318 Silver Wind
            AddHandler(table, ref idx, (int)WazaNo.DOBADOBAOORA, Moves.ADD_GlitzyGlow, makeElem);                 // 736 Glitzy Glow
            AddHandler(table, ref idx, (int)WazaNo.WARUWARUZOON, Moves.ADD_BaddyBad, makeElem);                   // 737 Baddy Bad
            AddHandler(table, ref idx, (int)WazaNo.KOTIKOTIHUROSUTO, Moves.ADD_FreezyFrost, makeElem);            // 739 Freezy Frost
            AddHandler(table, ref idx, (int)WazaNo.KIRAKIRASUTOOMU, Moves.ADD_SparklySwirl, makeElem);            // 740 Sparkly Swirl
            AddHandler(table, ref idx, (int)WazaNo.BUIBUIBUREIKU, Moves.ADD_Return, makeElem);                    // 741 Veevee Volley
            return table;
        }

        // Referenced by nothing in the pack
        public static string[] BTL_STRID_SET_system_array_new(uint n)
        {
            return new string[n];
        }

        // Referenced by nothing in the pack; the label slots are written as read (357 + 3k)
        public static object[] BTL_STRID_STD_system_array_new(uint n)
        {
            object[] labels = new object[n];
            labels[357] = "BTL_STRID_STD_Magnitude1";
            labels[360] = "BTL_STRID_STD_Magnitude2";
            labels[363] = "BTL_STRID_STD_Magnitude3";
            labels[366] = "BTL_STRID_STD_Magnitude4";
            labels[369] = "BTL_STRID_STD_Magnitude5";
            labels[372] = "BTL_STRID_STD_Magnitude6";
            labels[375] = "BTL_STRID_STD_Magnitude7";
            return labels;
        }
    }
}
#endif
