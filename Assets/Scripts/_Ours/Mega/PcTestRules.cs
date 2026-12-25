#if !SWITCH
// -pcinput commands for the battle-rule tests: whole turns chosen by script and the battle's state set and read between them, so one
// battle can check many rules. Our own (2026-12-22). <c> is a client (0 the player, 1 the opponent, 3 the second
// opponent of a double, * any), <sp> a species. Everything set here is set on the host's battle and on this player's copy, while the
// action menu waits; every check wants both copies equal.
//   mega turn <move> [<move of the second Pokemon>] [t=<s>]   from the action menu: FIGHT with these moves (a move the Pokemon lacks
//                                       replaces its first), then until the next turn's action menu (end=1: or until the battle is over;
//                                       pick=1: only until the moves are chosen, for a move that opens the party)
//   mega ready [t=<s>]                  until the battle's first action menu waits (before the commands that set or read its state)
//   mega foe <move>|off [at=<sp>]       every opponent uses this move from now on (at the player's Pokemon of that species)
//   mega seed <n>                       the battle's random numbers start from n
//   mega set <c> <sp> hp <n>[%] | item <id> | ability <id> | rank <1..7> <stage> | sick <WazaSick> | cure | pp <move>
//   mega hostset ...                    the same on the host's copy only (an answer the host must refuse)
//   mega mark                           remember every HP; assert mega lost <c> <sp> <min %> <max %>   of max HP lost since (negative: gained)
//   mega calc <name> <c> <sp> <c> <sp> <move>    the battle's own damage for that hit now (no random part, no critical); 0 = no effect
//   mega loss <name> <c> <sp>          the HP lost since the mark, kept under that name (for the ratios)
//   mega cmdlimit <s>                   the local player has <s> seconds for each choice from now on (0: no limit)
//   mega recplay 1|0                    the battle believes it plays a recording (nothing in the game plays one)
//   mega hits <name> <c> <sp> <c> <sp> <move> <n>  the battle's own accuracy check, rolled n times: the hits in tenths of a percent
//   assert mega hits <name> <min %> <max %>
//   assert mega searchrow <row> blank|set    a row of the Box's search panel (4 = TM; the Box is open): nothing chosen there | a text
//   assert mega ratio <name> <name> <min %> <max %>        first / second
//   assert mega rank <c> <sp> <1..7> <stage> | sick <c> <sp> <WazaSick> yes|no | crit <c> <sp> <stage> | sub <c> <sp> yes|no
//   assert mega type <c> <sp> <t1> <t2> | stat <c> <sp> <max_hp|attack|...> <min> <max>    of the form it has now
//   assert mega front <c> <sp>          that species is the client's first Pokemon on the field
//   assert mega priority <c> <sp> <move> <value>  | side <c> <BtlSideEffect> yes|no
using System;
using System.Collections.Generic;
using System.Globalization;
using Dpr.Battle.Logic;
using Pml;
using Pml.WazaData;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static int s_foeMove, s_foeAt;
        static readonly Dictionary<string, int> s_calc = new Dictionary<string, int>();
        static readonly Dictionary<byte, int> s_markHp = new Dictionary<byte, int>();
        static int s_turnFrom = -1, s_turnListed, s_turnPicked;
        static float s_listAt = -1f, s_pickedAt;
        static bool s_menuSeen;

        /// <summary>MegaBattle.OnStoreActions: the scripted opponents' move of this turn (mega foe), before its order is worked out.</summary>
        internal static void FoeActions(MainModule main, PokeActionContainer container)
        {
            if (main != null) OnStore(main);        // (PcTestLines.cs)
            if (s_foeMove == 0 || container == null || main == null)
                return;
            for (byte i = 0; i < container.GetCount(); i++)
            {
                var action = container.Get(i);
                if (action.actionCategory == PokeActionCategory.Fight && action.bpp != null && action.clientID != main.GetPlayerClientID()
                    && !main.IsFriendClientID(action.clientID, main.GetPlayerClientID()) && !action.bpp.CheckSick(WazaSick.WAZASICK_TAMELOCK))
                {
                    action.actionParam_Fight.waza = (WazaNo)s_foeMove;
                    var at = s_foeAt == 0 ? null : On(main.m_battleEnvForServer, main.GetPlayerClientID().ToString(), s_foeAt);
                    if (at != null) action.actionParam_Fight.targetPos = main.PokeIDtoPokePos(main.m_battleEnvForServer.m_pokecon, at.GetID());
                }
            }
        }

        static BTL_POKEPARAM On(BattleEnv env, string client, int species)
        {
            for (int c = 0; env?.m_pokecon != null && c < 5; c++)
            {
                var party = client == "*" || c == I(client) ? env.m_pokecon.GetPartyData((uint)c) : null;
                for (byte m = 0; party != null && m < party.GetMemberCount(); m++)
                    if (party.GetMemberData(m)?.GetMonsNo() == species)
                        return party.GetMemberData(m);
            }
            return null;
        }

        static int TurnCount(MainModule main) => (int)main.m_battleEnvForServer.GetBattleCounter().Get(BattleCounter.UniqueCounter.BATTLE_TURN_COUNT);

        static bool RulesTurn(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            var main = MegaMain();
            if (t == 0f) { s_turnFrom = -1; s_turnPicked = 0; s_listAt = -1f; s_menuSeen = global::Mega.MegaUi.ListOpen; s_turnListed = global::Mega.MegaUi.SelectStarts - (global::Mega.MegaUi.ListOpen ? 1 : 0); }
            float limit = 90f;
            bool untilEnd = false, pickOnly = false;
            var moves = new List<int>();
            for (int i = 2; i < a.Length; i++)
                if (a[i].StartsWith("t=", StringComparison.Ordinal)) limit = float.Parse(a[i].Substring(2), CultureInfo.InvariantCulture);
                else if (a[i] == "end=1") untilEnd = true;
                else if (a[i] == "pick=1") pickOnly = true;
                else moves.Add(I(a[i]));
            if (main?.m_battleEnvForServer == null && untilEnd && s_turnPicked > 0) { Log("mega turn: the battle is over"); return true; }
            if (t > limit)
            {
                Check(false, "mega turn " + string.Join(" ", a, 2, a.Length - 2) + ": " + (main == null ? "no battle" : "not over after " + limit + " s (picked " + s_turnPicked + ")"));
                return true;
            }
            if (main?.m_battleEnvForServer == null) return false;       // (not started yet)
            if (s_turnFrom < 0) s_turnFrom = TurnCount(main);
            var ui = global::Dpr.Battle.View.BattleViewCore.Instance?.UISystem;
            bool menu = ui != null && ui.ActionList != null && ui.ActionList.IsFocus;
            bool tap = t % 0.5f < 0.1f;
            if (a[1] == "ready" && menu) { Log("mega ready after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s"); return true; }
            if (a[1] == "turn" && s_turnPicked >= moves.Count && TurnCount(main) > s_turnFrom && menu)
            {
                Log("mega turn " + string.Join(" ", a, 2, a.Length - 2) + ": over after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                return true;
            }
            var list = ui?.WazaList;
            s_menuSeen |= menu;     // (a move that asks for its target shows the list again behind it: only a list after the menu counts)
            if (s_menuSeen && global::Mega.MegaUi.ListOpen && global::Mega.MegaUi.SelectStarts > s_turnListed && s_turnPicked < moves.Count)
            {
                // (the list takes A only a moment after it opens: press until it closes)
                if (s_listAt < 0f) s_listAt = t;
                for (byte k = 0; k < list._btlPokeParam.WAZA_GetCount(); k++)
                    if ((int)list._btlPokeParam.WAZA_GetID(k) == moves[s_turnPicked]) list.SetSelect(k);
                if (t - s_listAt > 0.4f && tap) buttons |= global::nn.hid.NpadButton.A;
                return false;
            }
            if (s_listAt >= 0f)
            {
                s_listAt = -1f;
                s_turnPicked++;
                s_menuSeen = false;
                s_pickedAt = t;
                s_turnListed = global::Mega.MegaUi.SelectStarts;
            }
            if (pickOnly && s_turnPicked >= moves.Count && t - s_pickedAt > 1.5f && !(ui?.TargetSelect != null && ui.TargetSelect.IsFocus))
            {
                Log("mega turn " + string.Join(" ", a, 2, a.Length - 2) + ": chosen");
                return true;
            }
            if (menu && s_turnPicked < moves.Count && tap)
            {
                // the Pokemon whose turn it is to choose: give it the move first, the list is built when it opens
                var front = main.m_battleEnvForClient.m_pokecon.GetPartyData(main.GetPlayerClientID()).GetMemberData((byte)s_turnPicked);
                if (front != null && front.WAZA_SearchIdx((WazaNo)moves[s_turnPicked]) >= front.WAZA_GetCount())
                    foreach (var env in new[] { main.m_battleEnvForServer, main.m_battleEnvForClient })
                        env.m_pokecon.GetPokeParam(front.GetID()).WAZA_UpdateID(0, (WazaNo)moves[s_turnPicked], 0, false);
                buttons |= global::nn.hid.NpadButton.A;
            }
            else if (!menu && s_turnPicked > 0 && TurnCount(main) == s_turnFrom && ui?.TargetSelect != null && ui.TargetSelect.IsFocus && tap)
                buttons |= global::nn.hid.NpadButton.A;        // (a double's target: the first offered)
            return false;
        }

        static bool RulesStep(string[] a)
        {
            var main = MegaMain();
            switch (a[1])
            {
                case "foe":
                    s_foeMove = a[2] == "off" ? 0 : I(a[2]);
                    s_foeAt = a.Length > 3 ? I(a[3].Substring(3)) : 0;
                    Log("mega foe " + a[2]);
                    return true;
                case "seed":
                    calc.GetRandGenerator().Initialize((ulong)I(a[2]));
                    Log("mega seed " + a[2]);
                    return true;
                case "mark":
                    s_markHp.Clear();
                    for (int c = 0; c < 5; c++)
                    {
                        var party = main?.m_battleEnvForServer?.m_pokecon.GetPartyData((uint)c);
                        for (byte m = 0; party != null && m < party.GetMemberCount(); m++)
                            if (party.GetMemberData(m) is { } b) s_markHp[b.GetID()] = b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                    }
                    Log("mega mark: " + s_markHp.Count + " Pokemon");
                    return true;
                case "loss":
                {
                    var b = On(main?.m_battleEnvForServer, a[3], I(a[4]));
                    if (b == null || !s_markHp.TryGetValue(b.GetID(), out int had)) { Check(false, "mega loss: no mark for " + a[4]); return true; }
                    s_calc[a[2]] = had - b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                    Log("mega loss " + a[2] + ": " + a[4] + " lost " + s_calc[a[2]] + " HP");
                    return true;
                }
                case "set":
                case "hostset":
                {
                    var driver = main?.m_server?.m_battleDriver;
                    foreach (var env in new[] { main?.m_battleEnvForServer, a[1] == "set" ? main?.m_battleEnvForClient : null })
                    {
                        if (env == null && a[1] == "hostset") continue;
                        var b = On(env, a[2], I(a[3]));
                        if (b == null) { Check(false, "mega set: no " + a[3] + " of client " + a[2]); return true; }
                        bool server = env == main.m_battleEnvForServer;
                        switch (a[4])
                        {
                            case "hp":
                            {
                                int max = b.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP), hp = b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP);
                                int want = a[5].EndsWith("%", StringComparison.Ordinal) ? Math.Max(1, max * I(a[5].TrimEnd('%')) / 100) : I(a[5]);
                                if (want < hp) b.HpMinus((ushort)(hp - want)); else b.HpPlus((ushort)(want - hp));
                                break;
                            }
                            case "item":
                                if (server) Dpr.Battle.Logic.Handler.Item.Remove(driver.m_eventSystem, b);
                                b.SetItem((ushort)I(a[5]));
                                if (server) Dpr.Battle.Logic.Handler.Item.Add(driver.m_eventSystem, b);
                                break;
                            case "ability":
                                if (server) Dpr.Battle.Logic.Handler.Tokusei.Remove(driver.m_eventSystem, b);
                                b.ChangeTokusei((TokuseiNo)I(a[5]));
                                if (server) Dpr.Battle.Logic.Handler.Tokusei.Add(driver.m_eventSystem, b);
                                break;
                            case "rank":
                                b.RankSet((BTL_POKEPARAM.ValueID)I(a[5]), (byte)(BTL_POKEPARAM.RANK_STATUS_DEFAULT + I(a[6])));
                                break;
                            case "sick":
                                b.SetWazaSick((WazaSick)I(a[5]), calc.MakeDefaultPokeSickCont((Pml.PokePara.Sick)I(a[5]), b.GetID(), true));
                                break;
                            case "cure":
                                b.CurePokeSick();
                                break;
                            case "pp":              // full PP again
                                for (byte k = 0; k < b.WAZA_GetCount(); k++)
                                    if ((int)b.WAZA_GetID(k) == I(a[5])) b.WAZA_UpdateID(k, (WazaNo)I(a[5]), 0, false);
                                break;
                            default:
                                Check(false, "mega set: what is " + a[4]);
                                return true;
                        }
                    }
                    Log("mega set " + string.Join(" ", a, 2, a.Length - 2));
                    return true;
                }
                case "cmdlimit":            // the local player's time for a choice, in seconds (as a link battle's rule)
                {
                    var local = main.m_client[main.m_myClientID];
                    local.m_cmdLimitTime = (ushort)I(a[2]);
                    local.m_gameTimer.SetTime(GameTimer.TimerType.COMMAND, (uint)I(a[2]));      // (the open menu's, too)
                    local.m_gameTimer.StartCountDown(GameTimer.TimerType.COMMAND, TimerControlLevel.CLIENT);
                    Log("mega cmdlimit " + a[2]);
                    return true;
                }
                case "recplay":             // the battle believes it plays a recording (nothing in the game does)
                    main.m_setupParam.recordDataMode = a[2] == "1" ? BtlRecordDataMode.BTL_RECORDDATA_PLAY : 0;
                    Log("mega recplay " + a[2]);
                    return true;
                case "hits":
                {
                    var env = main?.m_battleEnvForServer;
                    BTL_POKEPARAM atk = On(env, a[3], I(a[4])), def = On(env, a[5], I(a[6]));
                    if (atk == null || def == null) { Check(false, "mega hits: missing battler"); return true; }
                    var launcher = main.m_server.m_battleDriver.m_eventLauncher;
                    var waza = (WazaNo)I(a[7]);
                    var move = new WazaParam();
                    launcher.Event_GetWazaParam(waza, waza, waza, 0, atk, move);
                    int rolls = I(a[8]), landed = 0;
                    for (int i = 0; i < rolls; i++)
                        if (launcher.Event_CheckHit(atk, def, move, out _)) landed++;
                    s_calc[a[2]] = (int)Math.Round(1000.0 * landed / rolls);
                    Log("mega hits " + a[2] + ": move " + a[7] + " landed " + landed + " of " + rolls);
                    return true;
                }
                case "calc":
                {
                    var env = main?.m_battleEnvForServer;
                    BTL_POKEPARAM atk = On(env, a[3], I(a[4])), def = On(env, a[5], I(a[6]));
                    if (atk == null || def == null) { Check(false, "mega calc: missing battler"); return true; }
                    var driver = main.m_server.m_battleDriver;
                    var waza = (WazaNo)I(a[7]);
                    // the move's own handler as the battle registers it for the action
                    Dpr.Battle.Logic.Handler.Waza.Add(driver.m_eventSystem, atk, waza, 0);
                    var result = new Section_Simulation_Damage.Result();
                    try
                    {
                        driver.m_sectionContainer.GetSection_Simulation_Damage().Execute(result, new Section_Simulation_Damage.Description {
                            atkPokeID = atk.GetID(), defPokeID = def.GetID(), waza = waza, isAffinityEnable = true, isRandomEnable = false });
                    }
                    finally { Dpr.Battle.Logic.Handler.Waza.Remove(driver.m_eventSystem, atk, waza); }
                    s_calc[a[2]] = result.damage;
                    Log("mega calc " + a[2] + ": " + a[4] + " move " + a[7] + " on " + a[6] + " = " + result.damage);
                    return true;
                }
            }
            return false;
        }

        // both copies of a battler; a failed check when they differ in what is asked
        static bool Both(string client, int species, string what, Func<BTL_POKEPARAM, int> read, out int value)
        {
            var main = MegaMain();
            var there = On(main?.m_battleEnvForServer, client, species);
            var here = On(main?.m_battleEnvForClient, client, species);
            value = 0;
            if (here == null || there == null && main?.m_battleEnvForServer != null && main.m_server != null)
            {
                Check(false, what + ": no " + species + " of client " + client);
                return false;
            }
            value = read(here);
            if (there != null && read(there) != value)
                Check(false, what + ": the host has " + read(there) + ", this player " + value);
            return true;
        }

        static bool RulesAssert(string[] a)
        {
            int got;
            switch (a[2])
            {
                case "lost":
                {
                    if (!Both(a[3], I(a[4]), "HP", b => b.GetValue(BTL_POKEPARAM.ValueID.BPP_HP), out got)) return true;
                    var now = On(MegaMain().m_battleEnvForClient, a[3], I(a[4]));
                    int max = now.GetValue(BTL_POKEPARAM.ValueID.BPP_MAX_HP);
                    double lost = s_markHp.TryGetValue(now.GetID(), out int before) ? 100.0 * (before - got) / max : double.NaN;
                    Check(lost >= I(a[5]) && lost <= I(a[6]), "species " + a[4] + " lost " + lost.ToString("0.0", CultureInfo.InvariantCulture)
                        + "% (" + before + " -> " + got + " of " + max + "), expected " + a[5] + ".." + a[6]);
                    return true;
                }
                case "rank":
                    if (Both(a[3], I(a[4]), "rank", b => b.GetValue((BTL_POKEPARAM.ValueID)I(a[5])) - BTL_POKEPARAM.RANK_STATUS_DEFAULT, out got))
                        Check(got == I(a[6]), "species " + a[4] + " " + (BTL_POKEPARAM.ValueID)I(a[5]) + " stage " + a[6] + " (got " + got + ")");
                    return true;
                case "sick":
                    if (Both(a[3], I(a[4]), "condition", b => b.CheckSick((WazaSick)I(a[5])) ? 1 : 0, out got))
                        Check(got == (a[6] == "yes" ? 1 : 0), "species " + a[4] + " " + (WazaSick)I(a[5]) + ": " + a[6]);
                    return true;
                case "type":
                    if (Both(a[3], I(a[4]), "type", b => PokeTypePair.GetType1(b.GetPokeType()) * 100 + PokeTypePair.GetType2(b.GetPokeType()), out got))
                        Check(got == I(a[5]) * 100 + I(a[6]), "species " + a[4] + " types " + a[5] + " " + a[6] + " (got " + got / 100 + " " + got % 100 + ")");
                    return true;
                case "stat":
                    if (Both(a[3], I(a[4]), "value", b => b.GetValue((BTL_POKEPARAM.ValueID)Enum.Parse(typeof(BTL_POKEPARAM.ValueID), "BPP_" + a[5], true)), out got))
                        Check(got >= I(a[6]) && got <= I(a[7]), "species " + a[4] + " " + a[5] + " " + got + ", expected " + a[6] + ".." + a[7]);
                    return true;
                case "crit":
                    if (Both(a[3], I(a[4]), "critical stage", b => b.GetCriticalRank(), out got))
                        Check(got == I(a[5]), "species " + a[4] + " critical stage " + a[5] + " (got " + got + ")");
                    return true;
                case "sub":
                    if (Both(a[3], I(a[4]), "substitute", b => b.MIGAWARI_IsExist() ? 1 : 0, out got))
                        Check(got == (a[5] == "yes" ? 1 : 0), "species " + a[4] + " substitute: " + a[5]);
                    return true;
                case "front":
                {
                    int here = MegaMain()?.m_battleEnvForClient?.m_pokecon.GetPartyData((uint)I(a[3]))?.GetMemberData(0)?.GetMonsNo() ?? -1;
                    Check(here == I(a[4]), "client " + a[3] + " has " + a[4] + " in front (got " + here + ")");
                    return true;
                }
                case "priority":
                {
                    var main = MegaMain();
                    var b = On(main?.m_battleEnvForServer, a[3], I(a[4]));
                    got = b == null ? -99 : main.m_server.m_battleDriver.m_eventLauncher.Event_GetWazaPriority((WazaNo)I(a[5]), b) - 7;
                    Check(got == I(a[6]), "species " + a[4] + " move " + a[5] + " priority " + a[6] + " (got " + got + ")");
                    return true;
                }
                case "side":
                {
                    var main = MegaMain();
                    var side = main.GetClientSide((byte)I(a[3]));
                    bool on = main.m_battleEnvForServer.GetSideEffectStatus(side, (BtlSideEffect)I(a[4])).IsEffective();
                    Check(on == (a[5] == "yes"), "side of client " + a[3] + " " + (BtlSideEffect)I(a[4]) + ": " + a[5]);
                    return true;
                }
                case "hits":
                {
                    if (!s_calc.TryGetValue(a[3], out int landed)) { Check(false, "assert mega hits: no " + a[3]); return true; }
                    Check(landed >= 10 * I(a[4]) && landed <= 10 * I(a[5]), a[3] + " landed " + (landed / 10.0).ToString("0.0", CultureInfo.InvariantCulture)
                        + "%, expected " + a[4] + ".." + a[5]);
                    return true;
                }
                case "searchrow":
                {
                    System.Collections.Generic.List<string> rows = null;
                    foreach (var panel in UnityEngine.Resources.FindObjectsOfTypeAll<global::Dpr.UI.BoxSearchPanel>())
                        if (panel._selectedItemList != null && panel._selectedItemList.Count > I(a[3])) rows = panel._selectedItemList;
                    if (rows == null) { Check(false, "mega searchrow: no search panel"); return true; }
                    var blankText = global::Dpr.Message.MessageManager.Instance.GetMsgFile(global::Dpr.UI.BoxWindow.BoxMsgFileName)
                        .GetTextDataModel(global::Dpr.UI.BoxWindow.BoxMsgSearchBlank);
                    blankText.ApplyFormat();
                    string blank = blankText.GetAllText();
                    string row = rows[I(a[3])];
                    Check((row == blank) == (a[4] == "blank"), "Box search row " + a[3] + " is " + a[4] + " (text \"" + row + "\", blank \"" + blank + "\")");
                    return true;
                }
                case "ratio":
                {
                    if (!s_calc.TryGetValue(a[3], out int x) || !s_calc.TryGetValue(a[4], out int y)) { Check(false, "mega ratio: no calc " + a[3] + " / " + a[4]); return true; }
                    double r = y != 0 ? 100.0 * x / y : x == 0 ? 0 : 99999;
                    Check(r >= I(a[5]) && r <= I(a[6]), a[3] + " / " + a[4] + " = " + x + " / " + y + " = " + r.ToString("0.0", CultureInfo.InvariantCulture) + "%, expected " + a[5] + ".." + a[6]);
                    return true;
                }
            }
            return false;
        }
    }
}
#endif
