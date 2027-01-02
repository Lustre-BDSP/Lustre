#if !SWITCH
// -pcinput commands for raids (NatDex.RaidBattle). NOT shipped code.
//   raid start <species>[/form] [normal|hard]     from the field, without a rift: the player's first Pokemon and three computer partners against that boss
//   raid boss <species>[/form] [normal|hard]      what such a boss would be (moves, Tera type, HP), without a battle; "all" for every Pokemon of the tears
//   raid state                      where everybody stands, HP; checks that the boss is the raid's own
//   raid menu                       from the action menu: opens the cheers
//   raid cheer <0|1|2> [t=<s>]      from the action menu: Cheer, then attack / defence / heal, until the next turn's menu
//   raid fill                       every free place of the Boxes taken
//   raid scene <1..10>              from the action menu: that scene of Scarlet/Violet (PcConvert.RaidScenes) alone
//   raid files <0|1>              whether the scenes of Scarlet/Violet are there and usable, and so whether a tear offers raids (its option on)
//   raid set scenetime <s>          a scene that runs longer is stopped
//   raid series <species>[/form] <normal|hard> <n> [t=<s>]     n raids one after the other, played by themselves; one line "raidstat ..." each
//   raid set charge|heal|shield|focus <n>, raid set normal|hard turns|faint|hp|plainhp|shieldat|shieldsize|twice|every|always <n>    the table's numbers for this run
//   assert raid result <name>       how the last one ended (BtlResult)
using System;
using System.Text;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static int s_raidStage, s_raidTurn;
        static bool RaidStep(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            switch (a[1])
            {
                case "cheer":
                {
                    if (t == 0f) { s_raidStage = 0; s_raidTurn = -1; }
                    var main = MegaMain();
                    var ui = global::Dpr.Battle.View.BattleViewCore.Instance?.UISystem;
                    if (t > 200f || main?.m_battleEnvForServer == null) { Check(t <= 200f, "raid cheer " + a[2] + " (stage " + s_raidStage + ")"); return true; }
                    if (s_raidTurn < 0) s_raidTurn = TurnCount(main);
                    var list = ui?.ActionList;
                    if (list == null || !list.IsFocus) return false;
                    if (s_raidStage == 2)
                    {
                        if (TurnCount(main) == s_raidTurn) return false;
                        Check(true, "raid cheer " + a[2] + ": over after " + t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                        return true;
                    }
                    if (t % 0.6f > 0.05f) return false;
                    list.SetCursor((global::Dpr.Battle.View.UI.BUIActionList.ActionButtonType)(s_raidStage == 0 ? 2 : I(a[2])));
                    list.ExecuteCurrentButton();
                    s_raidStage++;
                    return false;
                }
                case "set": RaidSet(a); return true;
                case "files":
                {
                    bool want = a[2] == "1", there = PcRaidFiles.Ready;
                    Check(there == want && global::NatDex.RaidTear.On == want, "raid files " + a[2] + ": scenes " + there + ", raids at tears " + global::NatDex.RaidTear.On);
                    return true;
                }
                case "fill":
                {
                    var one = new global::Pml.PokePara.PokemonParam((global::Pml.MonsNo)399, 3, 1ul);
                    for (int tray = 0; tray < 40; tray++)
                        for (int pos = 0; pos < global::Dpr.Box.BoxPokemonWork.TRAY_POKE_MAX; pos++)
                            if (BoxSpecies(tray, pos) == 0) global::Dpr.Box.BoxPokemonWork.UpdatePokemon(one, tray, pos);
                    int left = (int)global::Dpr.Box.BoxPokemonWork.GetSpaceCountAll();
                    Check(left == 0, "raid fill: " + left + " places left in the Boxes");
                    return true;
                }
                case "scene":
                {
                    var view = global::Dpr.Battle.View.BattleViewCore.Instance?.ViewSystem as global::Dpr.Battle.View.Systems.BattleViewSystem;
                    if (view == null) { Check(false, "raid scene: no battle"); return true; }
                    global::NatDex.RaidLook.Play(view, 9000 + I(a[2]), 0);
                    Check(global::NatDex.RaidLook.Waits(view), "raid scene " + a[2]);
                    return true;
                }
                case "series": return RaidSeries(a, t, ref buttons);
                case "menu":
                {
                    var list = global::Dpr.Battle.View.BattleViewCore.Instance?.UISystem?.ActionList;
                    if (list == null || !list.IsFocus) return Wait(false, t, 90f, "raid menu");
                    list.SetCursor(global::Dpr.Battle.View.UI.BUIActionList.ActionButtonType.Bag);
                    list.ExecuteCurrentButton();
                    Log("raid menu: cheers opened");
                    return true;
                }
                case "start":
                    if (!Idle) return Wait(false, t, 30f, "raid start: player not idle");
                    Check(RaidStart(a[2], Hard(a, 3)), "raid start " + a[2]);
                    return true;
                case "boss":
                {
                    var pool = new System.Collections.Generic.List<string>();
                    if (a[2] != "all") pool.Add(a[2]);
                    else foreach (var list in new[] { global::NatDex.Rifts.Pool.Legends, global::NatDex.Rifts.Pool.Paradox, global::NatDex.Rifts.Pool.Strong })
                        foreach (var (species, form) in list) pool.Add(species + "/" + form);
                    foreach (string name in pool)
                    {
                        var hard = Hard(a, 3);
                        var poke = RaidPoke(name, hard);
                        var b = global::NatDex.RaidMaker.Boss(poke, hard, global::NatDex.TeraCommands.RaidOn);
                        Log("raidboss " + name + " " + hard + " moves " + string.Join(",", b.Moves) + " extra " + b.ExtraMove + " tera " + b.TeraType + " hp x"
                            + b.HpFactor.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " = " + (int)(poke.GetMaxHp() * b.HpFactor) + " partners "
                            + string.Join(",", global::NatDex.RaidMaker.Partners(poke, b, new System.Random(1)).ConvertAll(q => (int)q.Poke.GetMonsNo())));
                    }
                    Check(pool.Count > 0, "raid boss: " + pool.Count);
                    return true;
                }
                case "state":
                {
                    var core = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.Battle.View.BattleViewCore>.Instance;
                    var view = core != null ? core.ViewSystem : null;
                    if (view == null)
                    {
                        var party = new StringBuilder("raid state: no battle, party:");
                        for (uint i = 0; i < PlayerWork.playerParty.GetMemberCount(); i++)
                        {
                            var pp = PlayerWork.playerParty.GetMemberPointer(i);
                            party.Append(" | ").Append((int)pp.GetMonsNo()).Append('/').Append(pp.GetFormNo()).Append(" lv ").Append(pp.GetLevel()).Append(" hp ").Append(pp.GetHp()).Append('/')
                                .Append(pp.GetMaxHp()).Append(" ball ").Append(pp.GetGetBall()).Append(" perfect ").Append(pp.GetTalentPowerMaxNum()).Append(" ot ").Append(pp.GetParentName());
                        }
                        Log(party.ToString());
                        return true;
                    }
                    var sb = new StringBuilder("raid state:");
                    for (int v = 0; v < 7; v++)
                    {
                        var m = view.GetPokeModel((global::Dpr.Battle.Logic.BtlvPos)v);
                        var tr = view.GetTrainerModel((global::Dpr.Battle.Logic.BtlvPos)v);
                        var p = view.GetBattlePokeParam((global::Dpr.Battle.Logic.BtlvPos)v);
                        if (m == null && tr == null && p == null) continue;
                        sb.Append(" | place ").Append(v);
                        if (p != null) sb.Append(" no ").Append(p.GetMonsNo()).Append(" hp ").Append(p.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_HP)).Append('/').Append(p.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_MAX_HP));
                        if (m != null) sb.Append(" at ").Append(m.transform.position.ToString("F1")).Append(m.IsDisp ? "" : " hidden");
                        if (tr != null) sb.Append(" trainer ").Append(tr.transform.position.ToString("F1"));
                    }
                    Log(sb.ToString());
                    if (global::NatDex.RaidBattle.Boss is { } boss)
                    {
                        var there = view.GetBattlePokeParam((global::Dpr.Battle.Logic.BtlvPos)1);
                        Check(there != null && (int)there.GetMonsNo() == boss.Species, "the boss is " + boss.Species + " (there: " + (there == null ? "nobody" : ((int)there.GetMonsNo()).ToString()) + "), people "
                            + global::NatDex.RaidBattle.People);
                    }
                    return true;
                }
            }
            throw new FormatException("raid " + a[1]);
        }

        static global::NatDex.RaidTable.Difficulty Hard(string[] a, int at) =>
            a.Length > at && a[at] == "hard" ? global::NatDex.RaidTable.Difficulty.Hard : global::NatDex.RaidTable.Difficulty.Normal;
        static global::Pml.PokePara.PokemonParam RaidPoke(string name, global::NatDex.RaidTable.Difficulty hard)
        {
            var p = name.Split('/');
            var rules = global::NatDex.RaidTable.Of(hard);
            return global::NatDex.RaidBattle.Make(I(p[0]), p.Length > 1 ? I(p[1]) : 0, rules.Level, rules.PerfectIvs, null);
        }
        static bool RaidStart(string name, global::NatDex.RaidTable.Difficulty hard) =>
            global::NatDex.RaidBattle.Start(RaidPoke(name, hard), hard, PlayerWork.playerParty.GetMemberPointer(0));

        static void RaidSet(string[] a)
        {
            var v = float.Parse(a[a.Length - 1], System.Globalization.CultureInfo.InvariantCulture);
            if (a.Length == 4)
                switch (a[2])
                {
                    case "charge": global::NatDex.RaidTable.FullCharge = (int)v; break;
                    case "scenetime": global::NatDex.RaidLook.Longest = v; break;
                    case "heal": global::NatDex.RaidTable.CheerHealPercent = (int)v; break;
                    case "shield": global::NatDex.RaidTable.ShieldDamage = (int)v; break;
                    case "other": global::NatDex.RaidTable.ShieldDamageOther = (int)v; break;
                    case "partners": global::NatDex.RaidBattle.AnyPartners = v != 0; break;         // (1: without regard to the boss)
                    case "people": global::NatDex.RaidBattle.CountAs = (int)v; break;               // (faints count as with this many people)
                    case "focus": global::NatDex.RaidTable.ShieldDamageFocus = (int)v; break;
                    default: throw new FormatException("raid set " + a[2]);
                }
            else
            {
                var r = global::NatDex.RaidTable.Of(Hard(a, 2));
                switch (a[3])
                {
                    case "turns": r.Turns = (int)v; break;
                    case "faint": r.FaintCost = (int)v; break;
                    case "hp": r.HpFactor = v; break;
                    case "plainhp": r.PlainHp = v; break;
                    case "shieldat": r.ShieldAt = (int)v; break;
                    case "shieldsize": r.ShieldSize = (int)v; break;
                    case "twice": r.TwiceBelow = (int)v; break;
                    case "every": r.TwiceEvery = (int)v; break;
                    case "always": r.TwiceAlwaysBelow = (int)v; break;
                    default: throw new FormatException("raid set " + a[3]);
                }
            }
            Log(string.Join(" ", a));
        }

        static int s_seriesDone, s_seriesFinished, s_seriesTurns, s_seriesFaints, s_seriesCheers, s_seriesBoss;
        static bool s_seriesRunning;
        static global::Pml.PokePara.PokemonParam s_seriesOwn;
        static string s_seriesPlayed;
        static float s_seriesTap;
        static bool RaidSeries(string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            if (t == 0f)
            {
                s_seriesDone = 0; s_seriesRunning = false; s_seriesTap = 0f;
                s_seriesOwn = new global::Pml.PokePara.PokemonParam(PlayerWork.playerParty.GetMemberPointer(0));
            }
            float limit = 3000f;
            foreach (var x in a) if (x.StartsWith("t=")) limit = F(x.Substring(2));
            if (t > limit) { Check(false, "raid series: " + s_seriesDone + " done after " + limit + " s"); return true; }
            var main = MegaMain();
            var env = main?.m_battleEnvForServer;
            if (!s_seriesRunning)
            {
                if (s_seriesDone >= I(a[4])) return true;
                if (!Idle || t - s_seriesTap < 2f) return false;
                // (the same Pokemon in every raid, whatever a catch did to the party; the catches of the test go again)
                var party = PlayerWork.playerParty;
                while (party.GetMemberCount() > 1) party.RemoveMember(party.GetMemberCount() - 1);
                s_seriesFinished = global::NatDex.RaidBattle.Finished;
                if (!global::NatDex.RaidBattle.Start(RaidPoke(a[2], Hard(a, 3)), Hard(a, 3), s_seriesOwn)) { Check(false, "raid series: no start"); return true; }
                s_seriesRunning = true;
                return false;
            }
            if (global::NatDex.RaidBattle.Finished != s_seriesFinished)
            {
                if (Idle)
                {
                    s_seriesRunning = false;
                    s_seriesDone++;
                    s_seriesTap = t;
                    Log("raidstat boss " + a[2] + " " + a[3] + " own " + s_seriesPlayed + " mega " + global::Mega.MegaOptions.Mega + " z " + global::Mega.MegaOptions.Z + " tera "
                        + global::NatDex.TeraCommands.RaidOn + " result " + global::NatDex.RaidBattle.LastResult + " turns " + s_seriesTurns + " faints " + s_seriesFaints
                        + " cheers " + s_seriesCheers + " bosshp " + s_seriesBoss + "%");
                    return false;
                }
                if (t % .4f < .1f) buttons |= global::nn.hid.NpadButton.A;      // (what follows a catch)
                return false;
            }
            if (env == null) return false;
            var boss = env.GetPokeCon().GetPartyData(4)?.GetMemberData(0);
            var mine = env.GetPokeCon().GetPartyData(0)?.GetMemberData(0);
            if (boss == null || mine == null) return false;
            s_seriesPlayed = (int)mine.GetMonsNo() + "/" + mine.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_LEVEL)
                + (global::NatDex.RaidBattle.AnyPartners ? " partners any" : " partners suited") + " hp x" + global::NatDex.RaidBattle.Boss?.HpFactor.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            s_seriesTurns = TurnCount(main);
            s_seriesFaints = global::NatDex.RaidRules.Faints(env);
            s_seriesCheers = 4 * global::NatDex.RaidTable.Cheers;
            int low = 0;
            for (byte c = 0; c < 4; c++)
            {
                s_seriesCheers -= global::NatDex.RaidRules.CheersLeft(env, c);
                var p = env.GetPokeCon().GetPartyData(c).GetMemberData(0);
                if (!p.IsDead() && p.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_HP) * 100 < p.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_MAX_HP) * 45) low++;
            }
            s_seriesBoss = 100 * boss.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_HP) / boss.GetValue(global::Dpr.Battle.Logic.BTL_POKEPARAM.ValueID.BPP_MAX_HP);
            if (t - s_seriesTap < .5f) return false;
            var ui = global::Dpr.Battle.View.BattleViewCore.Instance?.UISystem;
            var list = ui?.ActionList;
            if (list != null && list.IsFocus && !list.isButtonAction)
            {
                s_seriesTap = t;
                bool second = list._actionButtons[1].gameObject.activeSelf;        // (the page of cheers)
                bool heal = !mine.IsDead() && low >= 2 && global::NatDex.RaidRules.CheersLeft(env, 0) > 0;
                list.SetCursor((global::Dpr.Battle.View.UI.BUIActionList.ActionButtonType)(second || heal ? 2 : 0));
                list.ExecuteCurrentButton();
                return false;
            }
            var moves = ui?.WazaList;
            if (moves != null && moves.IsFocus && global::Mega.MegaUi.ListOpen)
            {
                s_seriesTap = t;
                byte best = 0;
                int most = -1;
                var view = global::Dpr.Battle.View.BattleViewCore.Instance.ViewSystem;
                for (byte k = 0; k < mine.WAZA_GetCount(); k++)
                {
                    if (mine.WAZA_GetPP(k) == 0) continue;
                    int hit = global::Dpr.Battle.Logic.WAZADATA.IsDamage(mine.WAZA_GetID(k)) ? view.m_battleSimulator.CalcDamage(mine.GetID(), boss.GetID(), mine.WAZA_GetID(k), true, false)
                        * Math.Max(1, (int)global::Dpr.Battle.Logic.WAZADATA.GetHitPer(mine.WAZA_GetID(k))) : 0;
                    if (hit > most) { most = hit; best = k; }
                }
                global::Mega.MegaUi.Arm();
                moves.SetSelect(best);
                buttons |= global::nn.hid.NpadButton.A;
                return false;
            }
            if (boss.IsDead() && t % .5f < .1f) buttons |= global::nn.hid.NpadButton.A;         // (the ball)
            return false;
        }
    }
}
#endif
