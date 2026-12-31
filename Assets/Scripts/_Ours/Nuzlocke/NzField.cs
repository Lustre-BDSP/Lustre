#if !SWITCH
// Nuzlocke mode, field side: starting and ending the run, the per-frame step (dead Pokemon boxed or released, marked Pokemon out of
// the party, held items, starter retirement, level cap, nicknames), field messages and questions, obtained Pokemon, the Pokemon
// Center rule, the gym lock and boss trainer checks.
// Backported from uDPRE 0.5.15 (NzField of its player: ResetState, Watch, Show, Ask,
// StartRun, EndRun, Tick, Busy, Done, Queued, Join,
// Living, LivingInParty, StepChampion, StepDead (+ <>c__DisplayClass24_0),
// Revive (+ <>c__DisplayClass25_0/9e0), Bury, BuryAt, OrderFill,
// GraveyardTray, ToBox, Release, WithdrawToParty, NextInBox,
// StepMarked, StepHeldItems, StepStarter, StepNickname (+ <>c__DisplayClass37_0
///ad0), AskNickname (+ <>c, <>c__DisplayClass38_0), AskNicknameRequired
// (+ <>c__DisplayClass39_0), AskAgainNextFrame (+ d__40 MoveNext), StepCap,
// SetPendingKind, TakePendingKind, OnObtain, OnTrade, OnWhiteoutScript,
// PcHeal (+ <>c__DisplayClass47_0), IsGymZone, HasBadgeOf, DoorLocked
// (+ <>c), IsBossTrainer, BeforeTrainerBattle, StarterCursor, .cctor),
// reproduced as read from that build.
//
// While a field step shows a message or asks something, _busy is set and the player's input is off (Busy/Done); Watch gives the
// input back if that window is gone for 1.5 s without closing normally.
using System;
using System.Collections;
using System.Collections.Generic;
using Dpr.BallDeco;
using Dpr.Box;
using Dpr.EvScript;
using Dpr.MsgWindow;
using Dpr.Trainer;
using Dpr.UI;
using Pml;
using Pml.PokePara;
using SmartPoint.AssetAssistant;
using UnityEngine;
using SYSFLAG_INDEX = Dpr.EvScript.EvWork.SYSFLAG_INDEX;

namespace Nuzlocke
{
    public static class NzField
    {
        const float LostWindowSeconds = 1.5f;

        static bool _busy;
        static bool _whiteoutScript;
        static int _pcState;                  // 0 idle, 1 refusal shown, 2 refusal closed (the heal is skipped once)
        static string _gymCity;
        static ObtainKind _pendingKind = ObtainKind.Gift;
        static MsgWindow _window;
        static MsgWindow _pcWindow;
        static bool _keyboard;
        static float _lostSince = -1f;
        static float _pcLostSince = -1f;
        // the run's starter is dead (party or box) and kept in NzRun.Starter: Revive retires it if it is brought back (Lustre; not
        // in the uDPRE build, which dropped the identity once the starter was dead)
        static bool _starterDead;

        public static void ResetState()
        {
            _whiteoutScript = false;
            _starterDead = false;
            _gymCity = null;
            if (_pcState == 2)
                _pcState = 0;
            _pendingKind = ObtainKind.Gift;
            if (_busy && !_keyboard && (_window == null || !_window.IsOpen))
                Done();
        }

        // FieldManager.postLateUpdate: gives the input back when a field step lost its window
        public static void Watch()
        {
            if (!_busy)
            {
                _lostSince = -1f;
                return;
            }
            if (_keyboard || (_window != null && _window.IsOpen))
            {
                _lostSince = -1f;
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (_lostSince < 0f)
            {
                _lostSince = now;
                return;
            }
            if (now - _lostSince > LostWindowSeconds)
            {
                NzConfig.Log("watchdog: a field step lost its window - input given back");
                _lostSince = -1f;
                Done();
            }
        }

        public static void Show(string text, Action then)
        {
            _window = NzText.Show(text, then, null, true);
        }

        public static void Ask(string text, Action<bool> onAnswer)
        {
            _window = NzText.Ask(text, onAnswer);
        }

        public static void StartRun()
        {
            if (!NzConfig.On || NzRun.State != RunState.None)
                return;
            NzRun.Reset();
            NzRun.State = RunState.Active;
            NzRun.StartBadges = EvDataManager.Instanse == null ? 0 : EvDataManager.Instanse.GetBadgeCount();
            NzRun.StartedAfterClear = FlagWork.GetSysFlag(SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR);
            PokeParty party = PlayerWork.playerParty;
            uint count = party.GetMemberCount();
            for (uint i = 0; i < count; i++)
            {
                PokemonParam pp = party.GetMemberPointer(i);
                if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG))
                    continue;
                NzRun.Owned.Add((int)pp.GetMonsNo());
                NzRun.Order.Add(NzRun.Identity(pp));
            }
            NzRun.FirstCatchDone = count > 1;
            NzRun.Say("Your Nuzlocke run has begun: catch only each area's first Pokémon, and fainting is death!"
                + (NzConfig.Revives < 1 ? "" : " You have " + NzText.Plural(NzConfig.Revives, "revive") + " to bring the dead back."));
            NzConfig.Log("run started (badges " + NzRun.StartBadges + ")");
        }

        public static void EndRun(bool won, string message)
        {
            if (NzRun.State != RunState.Active)
                return;
            NzRun.State = won ? RunState.Won : RunState.Lost;
            if (!string.IsNullOrEmpty(message))
                NzRun.Messages.Add(message);
            NzConfig.Log("run " + (won ? "won" : "lost"));
        }

        // FieldManager.postLateUpdate: one field step a frame while no step is busy
        public static void Tick()
        {
            try
            {
                if (_busy || !NzConfig.On)
                    return;
                _whiteoutScript = false;
                if (NzRun.State == RunState.None)
                    StartRun();
                if (NzRun.State == RunState.Active)
                {
                    StepChampion();
                    if (NzRun.State == RunState.Active)
                    {
                        StepStarter();
                        while (StepMarked())
                        {
                        }
                        while (StepHeldItems())
                        {
                        }
                        StepCap();
                        if (StepDead())
                            return;
                    }
                }
                if (NzRun.Messages.Count > 0)
                {
                    Busy();
                    Show(Queued(), Done);
                }
                else if (NzRun.State == RunState.Active)
                {
                    StepNickname();
                }
            }
            catch (Exception e)
            {
                Done();
                NzConfig.Log("field step: " + e);
            }
        }

        public static void Busy()
        {
            _busy = true;
            PlayerWork.isPlayerInputActive = false;
        }

        public static void Done()
        {
            _busy = false;
            PlayerWork.isPlayerInputActive = true;
        }

        // the queued run messages as one text (the queue is emptied)
        public static string Queued()
        {
            if (NzRun.Messages.Count == 0)
                return "";
            string text = string.Join(" ", NzRun.Messages.ToArray());
            NzRun.Messages.Clear();
            return text;
        }

        public static string Join(string a, string b)
        {
            a = (a ?? "").Trim();
            b = (b ?? "").Trim();
            if (a.Length == 0)
                return b;
            if (b.Length == 0)
                return a;
            return a + " " + b;
        }

        // a usable party member: not empty, not an egg, not marked
        public static bool Living(PokemonParam pp)
        {
            return pp != null && !pp.IsNull() && !pp.IsEgg(EggCheckType.BOTH_EGG) && NzMark.Reason(pp) == MarkReason.None;
        }

        // (`missing`: also those the National Dex import lacks. They do not fight beside others, so they do not count as an Egg does not)
        public static int LivingInParty(int except, bool missing = false)
        {
            PokeParty party = PlayerWork.playerParty;
            int n = 0;
            for (uint i = 0; i < party.GetMemberCount(); i++)
                if (i != (uint)except && Living(party.GetMemberPointer(i)) && (missing || !NatDex.Missing.Keeps(party.GetMemberPointer(i))))
                    n++;
            return n;
        }

        public static bool StepChampion()
        {
            if (NzRun.StartedAfterClear || !FlagWork.GetSysFlag(SYSFLAG_INDEX.SYS_FLAG_GAME_CLEAR))
                return false;
            int deaths = NzRun.Deaths.Count;
            EndRun(true, "You beat the Champion! Nuzlocke run WON with " + (deaths == 0 ? "no deaths" : NzText.Plural(deaths, "death"))
                + " - its rules are off now.");
            return true;
        }

        // the first dead party member: a revive is offered (revives left), else it is boxed or released
        public static bool StepDead()
        {
            PokeParty party = PlayerWork.playerParty;
            int idx = -1;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam m = party.GetMemberPointer(i);
                // (one the National Dex import lacks is never released: with every box full it stays in the party until there is room)
                if (m != null && NzMark.IsDead(m) && !(global::NatDex.Missing.Keeps(m) && BoxPokemonWork.GetSpaceCountAll() == 0))
                {
                    idx = (int)i;
                    break;
                }
            }
            if (idx < 0)
                return false;
            PokemonParam pp = party.GetMemberPointer((uint)idx);
            string nick = NzRules.SpeciesNick(pp);
            Busy();
            if (NzRun.RevivesLeft > 0)
            {
                string queued = Queued();
                Ask(Join(queued, nick + " fainted and is dead. Use a revive to bring it back? (" + NzRun.RevivesLeft + " left)"), yes =>
                {
                    if (yes)
                    {
                        Revive(pp);
                        Show(nick + " is back!", Done);
                        return;
                    }
                    string buried = Bury(pp, nick);
                    Show(Join(buried, Queued()), Done);
                });
                return true;
            }
            string said = Bury(pp, "It");
            string head = NzRun.State == RunState.Active ? nick + " fainted and is dead." : "";
            string rest = Queued();
            Show(Join(head, Join(said, rest)), Done);
            return true;
        }

        public static void Revive(PokemonParam pp)
        {
            pp.SetPalma(0);
            pp.RecoverAll();
            NzRun.RevivesUsed++;
            ulong id = NzRun.Identity(pp);
            if (_starterDead && NzRun.Starter == id)
            {
                _starterDead = false;
                NzRun.Starter = 0;
                if (NzConfig.RetireStarter && NzRun.FirstCatchDone)
                    NzMark.Set(pp, MarkReason.RetiredStarter);
            }
            int i = NzRun.Deaths.FindLastIndex(d => d.Id == id);
            if (i < 0)
            {
                i = NzRun.Deaths.FindLastIndex(d => d.Id == 0 && d.MonsNo == (int)pp.GetMonsNo());
                if (i < 0)
                    return;
            }
            NzRun.Deaths[i].Cause = NzRun.Deaths[i].Cause + " (revived)";
        }

        // a dead party member leaves the party; the whiteout rule, the encounter order rule and the run's end are applied
        public static string Bury(PokemonParam pp, string subject)
        {
            int tray = 0, pos = 0;
            PokeParty party = PlayerWork.playerParty;
            uint idx = party.GetMemberIndex(pp);
            if (idx >= party.GetMemberCount() || (int)idx < 0)
                return "";
            if (LivingInParty((int)idx, NatDex.Missing.Keeps(pp)) < 1)
            {
                if (NzConfig.Whiteout == WhiteoutRule.Continue)
                {
                    PokemonParam next = NextInBox(ref tray, ref pos, true, true);
                    if (next != null)
                    {
                        uint count = party.GetMemberCount();
                        string said = count < 6 ? "" : BuryAt((int)idx, subject);
                        WithdrawToParty(next, tray, pos);
                        if (count < 6)
                            said = BuryAt((int)idx, subject);
                        return Join(said, "Your whole party has fainted, so " + NzRules.SpeciesNick(next)
                            + " joins from your boxes and the run goes on.");
                    }
                }
                // (one the National Dex import lacks fights when nobody else can: the run is not lost over it)
                if (LivingInParty((int)idx, true) < 1)
                {
                    EndRun(false, "All your Pokémon have fainted: your Nuzlocke run is over, and its rules are off now.");
                    for (uint i = 0; i < party.GetMemberCount(); i++)
                        party.GetMemberPointer(i).RecoverAll();
                    return "";
                }
            }
            string text = BuryAt((int)idx, subject);
            tray = 0;
            pos = 0;
            string joined = "";
            if (NzConfig.EncounterOrder && PlayerWork.playerParty.GetMemberCount() < NzRules.PartyLimit())
            {
                PokemonParam next = NextInBox(ref tray, ref pos, false, true);
                if (next != null)
                {
                    WithdrawToParty(next, tray, pos);
                    joined = "Next in line, " + NzRules.SpeciesNick(next) + " joins your party.";
                }
            }
            return Join(text, joined);
        }

        public static string BuryAt(int idx, string subject)
        {
            if (NzConfig.Death != Permadeath.Release || global::NatDex.Missing.Keeps(PlayerWork.playerParty.GetMemberPointer((uint)idx)))
            {
                string box = ToBox(idx, NzConfig.GraveyardBox);
                if (box != null)
                    return subject + " went to the box \"" + box + "\".";
            }
            PokeParty party = PlayerWork.playerParty;
            PokemonParam pp = party.GetMemberPointer((uint)idx);
            ushort item = pp.GetItem();
            if (item != 0)
                ItemWork.AddItem(item, 1);
            party.RemoveMember((uint)idx);
            if (NzConfig.Death == Permadeath.Release)
                return subject + " was released" + (item != 0 ? ", and its held item went to your bag." : ".");
            return subject + " was released as every box is full." + (item != 0 ? " Its held item went to your bag." : "");
        }

        // encounter order rule: the next living box Pokemon joins a party below the limit
        public static string OrderFill()
        {
            int tray = 0, pos = 0;
            if (NzConfig.EncounterOrder && PlayerWork.playerParty.GetMemberCount() < NzRules.PartyLimit())
            {
                PokemonParam next = NextInBox(ref tray, ref pos, false, true);
                if (next != null)
                {
                    WithdrawToParty(next, tray, pos);
                    return "Next in line, " + NzRules.SpeciesNick(next) + " joins your party.";
                }
            }
            return "";
        }

        // the run's graveyard box: the last open box, named "Graveyard" unless the player renamed it
        public static int GraveyardTray()
        {
            if (NzRun.Graveyard < 0 || NzRun.Graveyard >= BoxWork.GetOpenTrayMax())
                NzRun.Graveyard = Math.Max(0, BoxWork.GetOpenTrayMax() - 1);
            int tray = NzRun.Graveyard;
            string name = BoxWork.GetTrayName(tray);
            if (string.IsNullOrEmpty(name) || name.Trim().EndsWith((tray + 1).ToString()))
                BoxWork.SetTrayName("Graveyard", tray);
            return tray;
        }

        // party member idx to a box (the graveyard box first when asked); -> the box's name, null when every box is full
        public static string ToBox(int idx, bool graveyard)
        {
            PokeParty party = PlayerWork.playerParty;
            PokemonParam src = party.GetMemberPointer((uint)idx);
            var copy = new PokemonParam(src);
            int capsule = BallDecoWork.GetAttachCapsuleId(src.GetID(), src.GetPersonalRnd(), -1, idx);
            int tray = 0, pos = 0;
            bool put = false;
            if (graveyard)
            {
                tray = GraveyardTray();
                put = BoxPokemonWork.PutPokemonEmptyTray(copy, tray, out pos);
            }
            if (!put)
            {
                tray = 0;
                if (!BoxPokemonWork.PutPokemonEmptyTrayAll(copy, ref tray, out pos))
                    return null;
            }
            party.RemoveMember((uint)idx);
            if (capsule >= 0)
                BallDecoWork.SetAttachCapsule(capsule, copy.GetID(), copy.GetPersonalRnd(), tray, pos);
            return BoxWork.GetTrayName(tray);
        }

        // -> true when it held an item (it went to the bag)
        public static bool Release(int idx)
        {
            PokeParty party = PlayerWork.playerParty;
            ushort item = party.GetMemberPointer((uint)idx).GetItem();
            if (item != 0)
                ItemWork.AddItem(item, 1);
            party.RemoveMember((uint)idx);
            return item != 0;
        }

        public static void WithdrawToParty(PokemonParam boxCopy, int tray, int pos)
        {
            int capsule = BallDecoWork.GetAttachCapsuleId(boxCopy.GetID(), boxCopy.GetPersonalRnd(), tray, pos);
            PokeParty party = PlayerWork.playerParty;
            party.AddMember(new PokemonParam(boxCopy));
            BoxPokemonWork.ClearPokemon(tray, pos);
            BoxWork.DeleteTeam(tray, pos, true);
            int count = (int)PlayerWork.playerParty.GetMemberCount();
            if (capsule >= 0)
                BallDecoWork.SetAttachCapsule(capsule, boxCopy.GetID(), boxCopy.GetPersonalRnd(), -1, count - 1);
        }

        // the next living box Pokemon: the earliest caught one under the encounter order rule, else the first one when anyLiving.
        // forParty (the automatic withdrawals: the whiteout rule, the encounter order refill): boxes are walked as usual but a
        // Pokemon the party rules refuse (NzRules.PartyRefusal against the party as it is now, a dead member still in it
        // included: unique types, the team size, a marked one) is skipped, so the run never puts a Pokemon in its own party that
        // its rules forbid. Departs from uDPRE, whose automatic withdrawals ignore those rules. None passing: null, as when the
        // boxes hold nothing. The withdrawal gate for the player's own withdrawals (NzUi) leaves it false.
        // (one the National Dex import lacks only when there is no other)
        public static PokemonParam NextInBox(ref int tray, ref int pos, bool anyLiving, bool forParty = false) =>
            NextInBox(ref tray, ref pos, anyLiving, forParty, false) ?? NextInBox(ref tray, ref pos, anyLiving, forParty, true);

        static PokemonParam NextInBox(ref int tray, ref int pos, bool anyLiving, bool forParty, bool missing)
        {
            pos = -1;
            tray = -1;
            var where = new Dictionary<ulong, ValueTuple<int, int>>();
            PokemonParam first = null;
            int firstTray = -1, firstPos = -1;
            for (int t = 0; t < 40; t++)
            {
                for (int p = 0; p < 30; p++)
                {
                    var pp = new PokemonParam();
                    BoxPokemonWork.GetPokemon(pp, t, p);
                    if (!Living(pp) || !missing && NatDex.Missing.Keeps(pp))
                        continue;
                    if (forParty && NzRules.PartyRefusal(pp, -1) != null)
                        continue;
                    where[NzRun.Identity(pp)] = new ValueTuple<int, int>(t, p);
                    if (first == null)
                    {
                        first = pp;
                        firstTray = t;
                        firstPos = p;
                    }
                }
            }
            if (NzConfig.EncounterOrder)
            {
                foreach (ulong id in NzRun.Order)
                {
                    ValueTuple<int, int> at;
                    if (where.TryGetValue(id, out at))
                    {
                        tray = at.Item1;
                        pos = at.Item2;
                        var found = new PokemonParam();
                        BoxPokemonWork.GetPokemon(found, tray, pos);
                        return found;
                    }
                }
            }
            if (!anyLiving || first == null)
                return null;
            tray = firstTray;
            pos = firstPos;
            return first;
        }

        // a marked (unusable / retired) party member goes to a box while another party member can fight
        public static bool StepMarked()
        {
            PokeParty party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam pp = party.GetMemberPointer(i);
                if (pp == null)
                    continue;
                MarkReason reason = NzMark.Reason(pp);
                if ((int)reason <= 1)
                    continue;
                if (LivingInParty((int)i) == 0)
                    continue;
                string nick = NzRules.SpeciesNick(pp);
                string box = ToBox((int)i, false);
                if (box == null)
                    continue;
                if (reason == MarkReason.RetiredStarter)
                    NzRun.Say("Your starter " + nick + " retires after your first catch and went to \"" + box + "\".");
                else
                    NzRun.Say(nick + (reason == MarkReason.Retired ? " was put in a box before (box rule) and went back to \""
                        : " cannot be used under your rules and went to \"") + box + "\".");
                return true;
            }
            return false;
        }

        public static bool StepHeldItems()
        {
            if (!NzConfig.HeldItemsBanned)
                return false;
            PokeParty party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam pp = party.GetMemberPointer(i);
                if (pp.IsNull() || pp.IsEgg(EggCheckType.BOTH_EGG) || pp.GetItem() == 0)
                    continue;
                ItemWork.AddItem(pp.GetItem(), 1);
                pp.SetItem(0);
                NzRun.Say("Held items are banned: " + NzRules.SpeciesNick(pp) + "'s item went to your bag.");
                return true;
            }
            return false;
        }

        // starter rule: after the first catch the starter is marked retired (party or box); StepMarked boxes it
        public static bool StepStarter()
        {
            if (!NzConfig.RetireStarter || !NzRun.FirstCatchDone || NzRun.Starter == 0 || _starterDead)
                return false;
            ulong id = NzRun.Starter;
            PokeParty party = PlayerWork.playerParty;
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                PokemonParam pp = party.GetMemberPointer(i);
                if (NzRun.Identity(pp) != id)
                    continue;
                if (NzMark.IsDead(pp))
                {
                    _starterDead = true;    // kept: a revive (StepDead or the box) retires it then
                    return false;
                }
                if (!NzMark.IsMarked(pp))
                {
                    NzRun.Starter = 0;
                    NzMark.Set(pp, MarkReason.RetiredStarter);
                    return false;
                }
            }
            var box = new PokemonParam();
            for (int t = 0; t < 40; t++)
            {
                for (int p = 0; p < 30; p++)
                {
                    BoxPokemonWork.GetPokemon(box, t, p);
                    if (box.IsNull() || NzRun.Identity(box) != id)
                        continue;
                    if (NzMark.IsDead(box))
                    {
                        _starterDead = true;
                        return false;
                    }
                    if (NzMark.IsMarked(box))
                        continue;
                    NzRun.Starter = 0;
                    NzMark.Set(box, MarkReason.RetiredStarter);
                    BoxPokemonWork.UpdatePokemon(box, t, p);
                    return false;
                }
            }
            NzRun.Starter = 0;
            return false;
        }

        // nickname rule (always): the first queued Pokemon without a nickname is named through the keyboard
        public static bool StepNickname()
        {
            if (NzRun.NeedNickname.Count == 0)
                return false;
            ulong id = NzRun.NeedNickname[0];
            PokeParty party = PlayerWork.playerParty;
            PokemonParam pp = null;
            for (uint i = 0; i < party.GetMemberCount(); i++)
                if (NzRun.Identity(party.GetMemberPointer(i)) == id)
                    pp = party.GetMemberPointer(i);
            if (pp != null && NzConfig.Nickname == NicknameRule.Always && !pp.HaveNickName())
            {
                Busy();
                Action<bool> named = ok =>
                {
                    if (ok)
                        NzRun.NeedNickname.Remove(id);
                    Done();
                };
                Show("Every Pokémon of your run needs a nickname. Name your " + NzRules.SpeciesName((int)pp.GetMonsNo()) + "!",
                    () => AskNickname(pp, named));
                return true;
            }
            NzRun.NeedNickname.RemoveAt(0);
            return false;
        }

        // the game's nickname keyboard; done(true) when a nickname was set
        public static void AskNickname(PokemonParam pp, Action<bool> done)
        {
            _keyboard = true;
            bool open = PcPlatform.NicknameKeyboard.Ask(pp, (named, text) =>
            {
                _keyboard = false;
                if (named)
                    pp.SetNickName(text);
                done(named);
            });
            if (open)
                return;
            _keyboard = false;
            done(false);
        }

        // the keyboard again (next frame) until a nickname is given
        public static void AskNicknameRequired(PokemonParam pp, Action named)
        {
            if (pp.IsEgg(EggCheckType.BOTH_EGG))        // (it cannot get a name: asking would never end)
            {
                named();
                return;
            }
            AskNickname(pp, ok =>
            {
                if (ok)
                    named();
                else
                    Sequencer.Start(AskAgainNextFrame(pp, named));
            });
        }

        public static IEnumerator AskAgainNextFrame(PokemonParam pp, Action named)
        {
            yield return null;
            AskNicknameRequired(pp, named);
        }

        // level cap rule: a message when the cap changes
        public static void StepCap()
        {
            int cap = NzRules.Cap();
            if (cap == NzRun.LastCap)
                return;
            int old = NzRun.LastCap;
            NzRun.LastCap = cap;
            int ace = 0, teamSize = 0;
            int boss = NzRules.NextBoss(ref ace, ref teamSize);
            if (cap < 1)
            {
                if (old < 1)
                    return;
                NzRun.Say("There is no level cap any more.");
                return;
            }
            NzRun.Say("Level cap: Lv " + cap + " until you beat " + NzRules.BossName(boss) + ".");
        }

        public static void SetPendingKind(ObtainKind kind)
        {
            _pendingKind = kind;
        }

        // the kind of the next registered Pokemon (a gift unless a caller set another one)
        public static ObtainKind TakePendingKind()
        {
            ObtainKind kind = _pendingKind;
            _pendingKind = ObtainKind.Gift;
            return kind;
        }

        // a Pokemon joins the player (catch, gift, egg, starter, trade): area / order / starter records, the gift and trade
        // rules, the species filters, perfect IVs and the held item rule; -> why it cannot be used (it is marked), or null
        public static string OnObtain(PokemonParam pp, ObtainKind kind)
        {
            if (!NzConfig.On || pp == null || pp.IsNull())
                return null;
            if (NzRun.State == RunState.None)
                StartRun();
            if (!NzRun.Active)
                return null;
            bool egg = pp.IsEgg(EggCheckType.BOTH_EGG);
            int monsno = (int)pp.GetMonsNo();
            int form = pp.GetFormNo();
            ulong id = NzRun.Identity(pp);
            string why = null;
            if (!egg)
                NzRun.Owned.Add(monsno);
            bool filters = true;
            KindRule rule = KindRule.Area;
            bool ruled = false;
            switch (kind)
            {
                case ObtainKind.Capture:
                    NzRun.FirstCatchDone = true;
                    if (!NzRun.Order.Contains(id))
                        NzRun.Order.Add(id);
                    break;
                case ObtainKind.Gift:
                case ObtainKind.GiftEgg:
                case ObtainKind.MysteryGift:
                    rule = NzConfig.Gifts;
                    ruled = true;
                    break;
                case ObtainKind.BredEgg:
                case ObtainKind.Hatch:
                    if (!NzRun.Order.Contains(id))
                        NzRun.Order.Add(id);
                    break;
                case ObtainKind.Starter:
                    if (NzRun.Starter != id)
                        _starterDead = false;       // (a replacement starter is not the dead one: StepStarter must see it)
                    NzRun.Starter = id;
                    if (!NzRun.Order.Contains(id))
                        NzRun.Order.Insert(0, id);
                    if (NzConfig.Nickname == NicknameRule.Always)
                        NzRun.NeedNickname.Add(id);
                    break;
                case ObtainKind.Trade:
                    rule = NzConfig.Trades == KindRule.Own ? NzConfig.Gifts : NzConfig.Trades;
                    ruled = true;
                    break;
            }
            if (ruled)
            {
                if (rule == KindRule.Banned)
                {
                    why = "your rules ban " + (kind == ObtainKind.Trade ? "traded" : "gift") + " Pokémon";
                }
                else if (rule == KindRule.Area && NzConfig.FirstEncounter)
                {
                    string name = null;
                    string key = NzRules.AreaKey(PlayerWork.zoneID, EncKind.Walk, ref name);
                    NzArea area = NzRun.Area(key, false);
                    if (area != null && !string.Equals(area.Status, "open"))
                    {
                        why = name + "'s encounter was already used";
                    }
                    else
                    {
                        area = NzRun.Area(key, true);
                        area.Status = "caught";
                        area.MonsNo = monsno;
                        area.Form = form;
                        area.Result = kind == ObtainKind.Trade ? "trade" : egg ? "egg gift" : "gift";
                        area.Name = name;
                    }
                }
                if (why != null)
                {
                    NzMark.Set(pp, MarkReason.Unusable);
                    filters = false;
                }
                else if (!NzRun.Order.Contains(id))
                {
                    NzRun.Order.Add(id);
                }
            }
            if (filters && !egg && kind != ObtainKind.Starter && !NzConfig.FreeSpecies.Contains(monsno))
            {
                why = NzRules.Filtered(monsno, form);
                if (why != null)
                    NzMark.Set(pp, MarkReason.Unusable);
            }
            if (NzConfig.PerfectIvs && !egg)
                for (int i = 0; i < 6; i++)
                    pp.ChangeTalentPower((PowerID)i, 31);
            if (NzConfig.HeldItemsBanned && !egg && pp.GetItem() != 0)
            {
                ItemWork.AddItem(pp.GetItem(), 1);
                pp.SetItem(0);
            }
            if (why == null && kind != ObtainKind.Hatch && kind != ObtainKind.Starter && kind != ObtainKind.Trade)
            {
                string refusal = NzRules.PartyRefusal(pp, -1);
                if (refusal != null)
                    why = refusal;
            }
            return why;
        }

        // a trade: the received Pokemon is obtained; giving a marked Pokemon away makes the received one unusable
        public static void OnTrade(PokemonParam received, bool givenMarked)
        {
            OnObtain(received, ObtainKind.Trade);
            if (givenMarked && NzRun.Active && !NzMark.IsMarked(received))
                NzMark.Set(received, MarkReason.Unusable);
        }

        // EvDataManager.FieldZoneChange: the whiteout script runs (its Pokemon Center heal is not refused)
        public static void OnWhiteoutScript()
        {
            _whiteoutScript = true;
        }

        // EvDataManager's Pokemon Center heal (label common_pc_kaihuku_comoon): 0 heal, 1 wait (the refusal is shown), 2 skip the heal
        public static int PcHeal(string label)
        {
            if (_pcState == 1)
            {
                if (_pcWindow != null && _pcWindow.IsOpen)
                {
                    _pcLostSince = -1f;
                    return 1;
                }
                float now = Time.realtimeSinceStartup;
                if (_pcLostSince < 0f)
                    _pcLostSince = now;
                if (now - _pcLostSince <= LostWindowSeconds)
                    return 1;
                _pcState = 2;
            }
            if (_pcState == 2)
            {
                _pcState = 0;
                _pcLostSince = -1f;
                return 2;
            }
            if (!NzConfig.On || NzRun.State != RunState.Active || NzConfig.PokeCenter == PcRule.Any)
                return 0;
            if (label != "common_pc_kaihuku_comoon" || _whiteoutScript)
                return 0;
            int zone = (int)PlayerWork.zoneID;
            string text;
            if (NzConfig.PokeCenter == PcRule.None)
            {
                text = "Nuzlocke: no healing at Pokémon Centers. Your Pokémon were NOT healed.";
            }
            else
            {
                if (!NzRun.PcUsed.Contains(zone))
                {
                    NzRun.PcUsed.Add(zone);
                    NzRun.Say("Nuzlocke: that was your one heal at this Pokémon Center.");
                    return 0;
                }
                text = "Nuzlocke: you already used this Pokémon Center once. Your Pokémon were NOT healed.";
            }
            _pcState = 1;
            _pcLostSince = -1f;
            bool closed = false;
            _pcWindow = NzText.Show(text, () =>
            {
                if (closed)
                    return;
                closed = true;
                _pcState = 2;
            }, null, true);
            return 1;
        }

        public static bool IsGymZone(ZoneID z)
        {
            return z.ToString().Contains("GYM");
        }

        // city: the zone name's first 3 letters (C03 ...)
        public static bool HasBadgeOf(string city)
        {
            SYSFLAG_INDEX flag;
            if (!Enum.TryParse("BADGE_ID_" + city, out flag))
                return false;
            return FlagWork.GetSysFlag(flag);
        }

        // gym lock rule: leaving the gym before its leader is beaten asks first (EvDataManager.WarpHit / WarpListCheck)
        public static bool DoorLocked(ZoneID destination)
        {
            if (!NzRun.Active || !NzConfig.GymLock || _gymCity == null)
                return false;
            if (IsGymZone(PlayerWork.zoneID) && !HasBadgeOf(_gymCity))
            {
                if (IsGymZone(destination))
                    return false;
                if (_busy)
                    return true;
                Busy();
                Ask("Your rules keep you in this gym until you beat its leader. Leave anyway?", yes =>
                {
                    if (yes)
                        _gymCity = null;
                    Done();
                });
                return true;
            }
            _gymCity = null;
            return false;
        }

        // gym leaders, Elite Four, Champion (trainer type group 3..5)
        public static bool IsBossTrainer(TrainerID id)
        {
            if ((int)id <= 0)
                return false;
            var data = TrainerSystem.GetTrainerData(id);
            if (data == null)
                return false;
            var type = TrainerSystem.GetTrainerType(data.TypeID);
            if (type == null || type.Group <= 2)
                return false;
            return type.Group < 6;
        }

        // EvDataManager.BattleTrainer: the gym lock starts in the next leader's gym; before a boss, Pokemon over the level cap
        // (cap box rule) and over the team size limit go to a box
        public static void BeforeTrainerBattle(TrainerID id1, TrainerID id2)
        {
            try
            {
                if (!NzRun.Active)
                    return;
                if (NzConfig.GymLock && IsGymZone(PlayerWork.zoneID))
                {
                    int ace = 0, teamSize = 0;
                    int boss = NzRules.NextBoss(ref ace, ref teamSize);
                    int i = Array.IndexOf(NzRules.LeaderIds, boss);
                    if (i >= 0)
                    {
                        SYSFLAG_INDEX badge = NzRules.LeaderBadges[i];
                        string city = PlayerWork.zoneID.ToString().Substring(0, 3);
                        if (!HasBadgeOf(city) && badge.ToString() == "BADGE_ID_" + city)
                            _gymCity = city;
                    }
                }
                if (!IsBossTrainer(id1) && !IsBossTrainer(id2))
                    return;
                PokeParty party = PlayerWork.playerParty;
                int cap = 0;
                if (NzConfig.CapBoxOver)
                    cap = NzRules.Cap();
                for (int i = (int)party.GetMemberCount() - 1; i >= 0 && cap > 0; i--)
                {
                    PokemonParam pp = party.GetMemberPointer((uint)i);
                    if (!Living(pp) || pp.GetLevel() <= cap || LivingInParty(i) <= 0)
                        continue;
                    string nick = NzRules.SpeciesNick(pp);
                    uint level = pp.GetLevel();
                    string box = ToBox(i, false);
                    if (box != null)
                        NzRun.Say(nick + " (Lv " + level + ") is over the level cap and sits out this boss battle in \"" + box + "\".");
                }
                int limit = NzRules.PartyLimit();
                while (party.GetMemberCount() > limit)
                {
                    int last = (int)party.GetMemberCount() - 1;
                    if (LivingInParty(last) < 1)
                        return;
                    string nick = NzRules.SpeciesNick(party.GetMemberPointer((uint)last));
                    if (ToBox(last, false) == null)
                        return;
                    NzRun.Say("Team size rule: " + nick + " went to a box.");
                }
            }
            catch (Exception e)
            {
                NzConfig.Log("before the trainer battle: " + e);
            }
        }

        // starter by trainer ID rule (Demo_Gosanke): the ID's last digit picks the starter cursor (1-3, 4-6, 7-9; 0 = free)
        public static int StarterCursor(int cursor)
        {
            if (!NzConfig.On || !NzConfig.StarterByTid)
                return cursor;
            uint d = PlayerWork.playerStatus.id % 10;
            if (d != 0 && d < 4)
                return 0;
            if (d >= 4 && d < 7)
                return 2;
            return d < 7 ? cursor : 1;
        }
    }
}
#endif
