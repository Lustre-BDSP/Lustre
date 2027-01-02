#if !SWITCH
// -pcinput commands for multiplayer team battles (Udpr.Multiplayer.MpTeam*). Our own.
//   mpteam state                         log what the team, the asking and the battle are doing
//   mpteam wait team|noteam|asked|holding|free|battle|over|lobby <people> [timeout=<s>]    lobby: a raid's starter waits and so many are in; free: nothing asked or held; battle: it runs; over: it ran and is left
//                                        (over press=A: taps A while the battle runs - its turns, messages, the next Pokemon)
//   mpteam wait menu [press=A]           Fight / Pokemon / Bag / Run is open for this player (press=A: taps A until then)
//   mpteam join | alone                  the answers to the pinned row (A / B)
//   mpteam leave                         leaves the team
//   mpteam result <text>                 the last battle's result contains this
//   mpteam wild <species> <level>        meets a wild Pokemon as walking in the grass does (it is held for the team)
//   mpteam unbeaten <TrainerID>          this player has not beaten the Trainer yet;  mpteam beaten <TrainerID> yes|no   checks it
//   mpteam money                         remembers the money;  mpteam earned yes|no|less   more, as much or less since then
//   mpteam pin <n>|off | notices         shows the n-th pinned row; posts every notice (their length in each language)
//   mpteam lacks <species,...>|0         as if this game's import did not have these species (0: it has them again)
//   mpteam said <text>                   one of the last notices has this (waits 20 s for it)
//   mpteam party                         log this player's party: species, level, experience, HP, status, item, moves with PP
using System.Globalization;
using System.Text;
using Pml.PokePara;
using Udpr.Multiplayer;

namespace PcPlatform
{
    public static partial class PcTest
    {

        // What moves a battle on: A; on the party screen after one fainted, down until one that can fight is chosen; B out of a summary.
        static global::nn.hid.NpadButton TeamTap()
        {
            var w = PcMouseUi.CurrentWindow;
            if (w is global::Dpr.UI.PokemonStatusWindow) return global::nn.hid.NpadButton.B;
            if (w is global::Dpr.UI.PokemonBattleWindow party && (party._currentPokemon == null || !party._currentPokemon.IsFightEnable() || party._currentPokemon == party._param.leftPokeParam
                || party._currentPokemon == party._param.rightPokeParam)) return global::nn.hid.NpadButton.Down;
            return global::nn.hid.NpadButton.A;
        }

        static long teamMoney;

        static bool TeamStep(Run r, string[] a, float t, ref global::nn.hid.NpadButton buttons)
        {
            switch (a.Length > 1 ? a[1] : "")
            {
                case "state": Log("mpteam: " + MpTeam.Describe()); return true;
                case "wait":
                {
                    bool ok = false;
                    switch (a[2])
                    {
                        case "team": ok = MpTeam.InTeam; break;
                        case "noteam": ok = !MpTeam.InTeam; break;
                        case "asked": ok = MpTeamField.Asked; break;
                        case "holding": ok = MpTeamField.Holding; break;
                        case "lobby": ok = MpTeam.Current is { Kind: MpTeam.FightKind.Raid, Leader: true } raid && raid.Joined >= I(a[3]); break;
                        case "free": ok = !MpTeamField.Asked && !MpTeamField.Holding && !MpTeamBattle.Active; break;
                        case "battle": ok = MpTeamBattle.InBattle && PlayerWork.isBattling; break;
                        case "menu":
                        {
                            var ui = global::Dpr.Battle.View.BattleViewCore.Instance != null ? global::Dpr.Battle.View.BattleViewCore.Instance.UISystem : null;
                            ok = ui != null && ui.ActionList != null && ui.ActionList.IsFocus && t > 0.5f;
                            if (!ok && Opt(a, "press=") == "A" && t % 0.6f < 0.1f && !(ui != null && ui.ActionList != null && ui.ActionList.IsFocus)) buttons |= TeamTap();
                            break;
                        }
                        case "over":
                            ok = !MpTeamBattle.Active && MpTeamBattle.LastResult.StartsWith("battled", System.StringComparison.Ordinal);
                            if (!ok && Opt(a, "press=") == "A" && PlayerWork.isBattling && t % 0.4f < 0.1f)
                                buttons |= TeamTap();
                            break;
                        case "left": ok = MpTeamBattle.HasLeft(I(a[3])); break;
                        case "won": ok = MpTeamBattle.WonSaid; if (!ok && Opt(a, "press=") == "A" && PlayerWork.isBattling && t % 0.4f < 0.1f) buttons |= TeamTap(); break;
                        default: Check(false, "mpteam wait: what is " + a[2]); return true;
                    }
                    if (!ok && t >= r.timeout) Log("mpteam wait: " + MpTeam.Describe());
                    if (ok) Log("mpteam wait " + a[2] + ": yes after " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + MpTeam.Describe());
                    return Wait(ok, t, r.timeout, "mpteam wait " + a[2]);
                }
                case "join": Check(MpTeamField.TestJoin(), "mpteam join"); return true;
                case "alone": Check(MpTeamField.TestAlone(), "mpteam alone"); return true;
                case "leave": MpTeam.Leave(); return true;
                case "stall": Check(MpTeamBattle.TestStall(), "mpteam stall"); return true;
                case "lacks": global::NatDex.Missing.TestLacks = a[2] == "0" ? null : System.Array.ConvertAll(a[2].Split(','), I); return true;
                case "said":
                {
                    string want = string.Join(" ", a, 2, a.Length - 2);
                    bool there = false;
                    foreach (var l in MpChat.Lines) there |= l.Kind == MpChat.LineKind.Notice && l.Text.Contains(want);
                    if (!there && t < 20f) return false;
                    Check(there, "mpteam said " + want);
                    return true;
                }
                case "pin": MpTeamField.TestPin = a[2] == "off" ? -1 : I(a[2]); return true;
                case "notices":
                {
                    var texts = MpTeamField.TestTexts();
                    // (mpteam notices <from> <count>: the feed holds only a few at a time; without numbers all of them)
                    int from = MpTeamField.PinnedTexts + (a.Length > 2 ? I(a[2]) : 0), to = a.Length > 3 ? System.Math.Min(texts.Length, from + I(a[3])) : texts.Length;
                    for (int i = from; i < to; i++) MpChat.Notice(texts[i]);
                    return true;
                }
                case "result": Check(MpTeamBattle.LastResult.Contains(a[2]), "mpteam result " + a[2] + ": " + MpTeamBattle.LastResult); return true;
                case "wild": global::FieldManager.Instance.EventWildBattle((global::Pml.MonsNo)I(a[2]), I(a[3]), false, false); return true;
                case "unbeaten": TrainerWork.ResetWinFlag(TrainerWork.GetTrainerID(a[2])); return true;
                case "beaten": Check(TrainerWork.GetWinFlag(TrainerWork.GetTrainerID(a[2])) == (a[3] == "yes"), "mpteam beaten " + a[2] + " " + a[3]); return true;
                case "money": teamMoney = PlayerWork.GetMoney(); return true;
                case "earned":
                {
                    long more = PlayerWork.GetMoney() - teamMoney;
                    Check(a[2] == "yes" ? more > 0 : a[2] == "less" ? more < 0 : more == 0, "mpteam earned " + a[2] + ": " + more);
                    return true;
                }
                case "party":
                {
                    var party = PlayerWork.playerParty;
                    for (uint i = 0; i < party.GetMemberCount(); i++)
                    {
                        var p = party.GetMemberPointer(i);
                        var sb = new StringBuilder("mpteam party " + i + ": " + p.GetMonsNo() + " lv " + p.GetLevel() + " exp " + p.GetExp() + " hp " + p.GetHp() + "/" + p.GetMaxHp()
                            + " sick " + p.GetSick() + " item " + p.GetItem() + " friendship " + p.GetFriendship() + " moves");
                        for (byte m = 0; m < 4; m++) sb.Append(' ').Append((int)p.GetWazaNo(m)).Append(':').Append(p.GetWazaPP(m));
                        Log(sb.ToString());
                    }
                    Log("mpteam party: money " + PlayerWork.GetMoney());
                    return true;
                }
                default: Check(false, "mpteam: what is " + string.Join(" ", a)); return true;
            }
        }
    }
}
#endif
