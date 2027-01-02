#if !SWITCH
// Multiplayer team battles in the field: an encounter is held back while the team is asked, the others answer, and a battle for one
// becomes a battle for the team. Backported from uDPRE's Team Up (PcWorldTeam); joining is made easier here - one press, with
// more time for it, and nothing opens over the game.
//
// The encounter is complete when it is held (FieldManager.EncountStart, m260): the battle's setup is filled in, only the transition has
// not begun. "Battle alone" is therefore always the very battle the player would have had: EncountStart goes on where it was held.
using System;
using System.Collections.Generic;
using Dpr.Battle.Logic;
using Dpr.EvScript;
using Dpr.Trainer;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTeamField
    {
        const float BusyWait = 60f;                    // for a member in a menu or a battle close by
        const float BusyWaitShared = 25f;              // ... when the others see the wild Pokemon stand there: the host keeps it for this player for a minute in all
        const float BusyRetry = 2.5f;
        const float Settle = 0.6f;                     // an A pressed for something else just now does not join a battle

        sealed class Held
        {
            public MpTeam.FightKind Kind;
            public Action Go;                          // the battle for one: EncountStart as it was called
            public readonly List<(ushort, byte)> Foes = new List<(ushort, byte)>();
            public ushort Trainer1, Trainer2;
            public PokeParty Second;                   // (wild) the second foe
            public bool WaitingForBusy;
            public float Since, RetryAt, KeepAt;
            public ushort Shared;                      // a visible one everybody sees (MpWild): its number; 0: this player's own encounter
            public float Patience => Shared != 0 ? BusyWaitShared : BusyWait;
            public bool Lost => Shared != 0 && MpWild.Now?.Id != Shared;       // (the host has given it back to the field)
        }

        static Held held;                              // this player leads and waits
        static MpTeam.Fight asked;                     // this player is asked
        static bool joining, releasing, locked;
        static float askedAt;

        static void Log(string s) { UnityEngine.Debug.Log("[MpTeam] " + s); }
        static string W(string key, params object[] args) => PcPlatform.PcStartMenuWords.W(key, args);
        static string Name(byte slot) => MpText.Plain(MpWorld.NameOf(slot) ?? "?");

        internal static void Install()
        {
            SmartPoint.AssetAssistant.Sequencer.update -= Update;
            SmartPoint.AssetAssistant.Sequencer.update += Update;
        }

        static void Lock() { locked = true; PlayerWork.isPlayerInputActive = false; }
        static void Unlock() { if (locked) { locked = false; PlayerWork.isPlayerInputActive = true; } }

        // ------------------------------------------------------------------ what can be shared

        /// <summary>An ordinary Trainer: no rival, Gym Leader, Elite Four or Champion.</summary>
        public static bool Shareable(ushort trainer)
        {
            var table = GameData.DataManager.TrainerTable;
            if (trainer == 0 || table == null || trainer >= table.TrainerData.Length) return false;
            var data = TrainerSystem.GetTrainerData((TrainerID)trainer);
            if (data == null || data.TypeID == TrainerType.INVALID || (int)data.TypeID < 0 || (int)data.TypeID >= table.TrainerType.Length) return false;
            var type = TrainerSystem.GetTrainerType(data.TypeID);
            return type != null && type.Group == (int)TrainerTypeGroup.NORA;
        }

        const uint NotShared = (uint)(BTL_STATUS_FLAG.BTL_STATUS_FLAG_LEGEND | BTL_STATUS_FLAG.BTL_STATUS_FLAG_MOVEPOKE | BTL_STATUS_FLAG.BTL_STATUS_FLAG_MITU
            | BTL_STATUS_FLAG.BTL_STATUS_FLAG_SCENARIO_LEGEND | BTL_STATUS_FLAG.BTL_STATUS_FLAG_CANT_USE_BALL);

        static bool SomebodyNear()
        {
            var me = EntityManager.activeFieldPlayer;
            if (me == null) return false;
            foreach (byte slot in MpTeam.Members)
            {
                if (slot == MpTeam.Me || !MpWorld.Peers.TryGetValue(slot, out var p) || !p.HasState || p.Last.Zone != (ushort)PlayerWork.zoneID) continue;
                if (p.Last.Is(MpWorld.Flag.Battle)) return true;                // (their field is away: the host knows where they stood)
                float dx = p.Last.Pos.x - me.worldPosition.x, dz = p.Last.Pos.z - me.worldPosition.z;
                if (dx * dx + dz * dz <= MpTeam.Reach * MpTeam.Reach) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the leader

        /// <summary>FieldManager.EncountStart: true = the encounter waits for the team's answer (it goes on from here later).</summary>
        public static bool Hold(FieldManager field, FieldManager.EncountFadeType type, TrainerID trainer1, TrainerID trainer2)
        {
            if (releasing) return false;
            if (MpRaidLobby.Catch()) { Stand(); return true; }
            if (!MpTeam.InTeam) return false;
            try
            {
                var h = Take(type, trainer1, trainer2);
                if (h == null) return false;
                h.Go = () => field.EncountStart(type, trainer1, trainer2);
                h.Since = Time.realtimeSinceStartup;
                h.Shared = MpWild.Now?.Id ?? 0;
                held = h;
                if (!Offer()) { held = null; return false; }
                Lock();
                Stand();
                return true;
            }
            catch (Exception e) { Log("hold: " + e.GetType().Name + " " + e.Message); held = null; return false; }
        }

        static void Stand()
        {
            var player = EntityManager.activeFieldPlayer;
            player.EvEntityCmd.ScritpStopState();
            player.PlayIdle(0.2f);
            player.StopBicycleDecelerate();
        }

        static Held Take(FieldManager.EncountFadeType type, TrainerID trainer1, TrainerID trainer2)
        {
            if (held != null || MpTeam.Current != null || MpTeamBattle.Active || MpTrade.Now != MpTrade.Step.None || MpBattle.Now != MpBattle.Step.None) return null;
            var bsp = PlayerWork.battleSetupParam;
            var foes = bsp.party[1];
            if (foes == null || foes.GetMemberCount() == 0 || (bsp.btl_status_flag & NotShared) != 0) return null;
            if (bsp.rule != BtlRule.BTL_RULE_SINGLE && bsp.rule != BtlRule.BTL_RULE_DOUBLE) return null;
            if (FlagWork.GetSysFlag(EvWork.SYSFLAG_INDEX.SYS_FLAG_PAIR) || !SomebodyNear()) return null;
            var h = new Held();
            if (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_WILD)
            {
                // (a wild Pokemon of the story - a script waits for the outcome - stays a battle for one)
                if (type != FieldManager.EncountFadeType.Normal || bsp.rule != BtlRule.BTL_RULE_SINGLE || foes.GetMemberCount() != 1) return null;
                if (EvDataManager.Instanse.IsRunningEvent() || EvDataManager.Instanse._battleReturnData.EventListIndex >= 0) return null;
                h.Kind = MpTeam.FightKind.Wild;
                h.Second = SecondWild(bsp, foes);
                if (h.Second == null) return null;
                Note(h, foes); Note(h, h.Second);
            }
            else if (bsp.competitor == BtlCompetitor.BTL_COMPETITOR_TRAINER)
            {
                if (trainer1 == TrainerID.NONE || !Shareable((ushort)trainer1) || (trainer2 != TrainerID.NONE && !Shareable((ushort)trainer2))) return null;
                if (trainer2 == TrainerID.NONE && foes.GetMemberCount() < 2) return null;
                h.Kind = MpTeam.FightKind.Trainer;
                h.Trainer1 = (ushort)trainer1;
                h.Trainer2 = (ushort)(trainer2 == TrainerID.NONE ? trainer1 : trainer2);
                Note(h, foes);
                if (trainer2 != TrainerID.NONE)
                {
                    if (bsp.party[3] == null || bsp.party[3].GetMemberCount() == 0) return null;
                    Note(h, bsp.party[3]);
                }
            }
            else return null;
            return OwnLacks() ? null : h;
        }

        static bool lackSaid;
        /// <summary>A Pokemon of this player's party is not in their National Dex import: no battle together, as with a link battle. Said once for a team.</summary>
        static bool OwnLacks()
        {
            if (!NatDex.Missing.InParty()) { lackSaid = false; return false; }
            if (!lackSaid) MpChat.Notice(NatDex.Missing.LinkRefusal);
            return lackSaid = true;
        }

        static void Note(Held h, PokeParty party)
        {
            for (uint i = 0; i < party.GetMemberCount(); i++)
            {
                var p = party.GetMemberPointerConst(i);
                h.Foes.Add(((ushort)p.GetMonsNo(), (byte)p.GetLevel()));
            }
        }

        // The second wild Pokemon: another roll of the same place. While fishing or in a rift the place's table is not the one the first came
        // from: there it is another one of the same kind.
        static PokeParty SecondWild(BATTLE_SETUP_PARAM bsp, PokeParty first)
        {
            var kind = first.GetMemberPointerConst(0);
            Dpr.Field.EncountResult roll = null;
            if ((bsp.btl_status_flag & (uint)BTL_STATUS_FLAG.BTL_STATUS_FLAG_FISHING) == 0 && !NatDex.RiftRoom.Visiting)
                roll = Dpr.Field.FieldEncount.PcRollSymbol(PlayerWork.IsFormSwim());
            if (roll != null && roll.Type == Dpr.Field.EncountResult.BtlType.Single)
            {
                var party = FieldManager.Instance.PcSymbolParty(roll);
                if (party != null && party.GetMemberCount() > 0) return One(party);
            }
            var again = new PokeParty();
            again.AddMember(new PokemonParam(kind.GetMonsNo(), (ushort)kind.GetLevel(), 0));
            return again;
        }

        static PokeParty One(PokeParty party)
        {
            if (party.GetMemberCount() == 1) return party;
            var one = new PokeParty();
            one.AddMember(party.GetMemberPointer(0));
            return one;
        }

        static bool Offer()
        {
            held.WaitingForBusy = false;
            return MpTeam.Offer(held.Kind, held.Foes, held.Trainer1, held.Trainer2);
        }

        /// <summary>The team's battle from the leader's own one: the foes dealt out, the place as it is. (A difficulty option would belong
        /// here: the others get the finished foes.)</summary>
        static MpTeamSpec Convert(Held h)
        {
            var bsp = PlayerWork.battleSetupParam;
            var bg = bsp.fieldSituation.bgComponent;
            var s = new MpTeamSpec
            {
                Kind = h.Kind, Trainer1 = h.Trainer1, Trainer2 = h.Trainer2,
                Arena = (byte)GameManager.arenaInfo.ArenaData[bg.arenaIndex].ArenaID, Weather = bsp.fieldSituation.fieldWeather,
                Effect = Opening(h.Kind, EffectRow(bsp)), EffectBattle = (short)bsp.btlEffComponent.effectBattleID,
                StatusFlags = bsp.btl_status_flag & MpTeamData.FlagsKept, WildAi = h.Kind == MpTeam.FightKind.Wild ? bsp.wildPokeAiBitFlag & 0xFFFF : 0,
            };
            var first = bsp.party[1];
            if (h.Kind == MpTeam.FightKind.Wild)
            {
                s.Foes[0].Add(first.GetMemberPointer(0));
                s.Foes[1].Add(h.Second.GetMemberPointer(0));
            }
            else
            {
                bool dealt = h.Trainer1 == h.Trainer2;
                for (uint i = 0; i < first.GetMemberCount(); i++) s.Foes[dealt ? i % 2 : 0].Add(first.GetMemberPointer(i));
                if (!dealt) for (uint i = 0; i < bsp.party[3].GetMemberCount(); i++) s.Foes[1].Add(bsp.party[3].GetMemberPointer(i));
            }
            return s;
        }

        /// <summary>How a battle opens, as a number both machines know.</summary>
        internal static ushort EffectRow(BATTLE_SETUP_PARAM bsp) =>
            (ushort)Math.Max(0, Array.IndexOf(BattleDataTableManager.Instance.BattleDataTable.BattleSetupEffectData, bsp.btlEffComponent.data));

        // An ordinary wild Pokemon's opening shows and greets one; the game has another for two (its own double wild battles use it).
        static ushort Opening(MpTeam.FightKind kind, ushort row)
        {
            var one = BattleDataTableManager.GetRuleEff(BattleSetupEffectLot.WILD_SINGLE); var two = BattleDataTableManager.GetRuleEff(BattleSetupEffectLot.WILD_MULTI);
            return kind == MpTeam.FightKind.Wild && one != null && two != null && row == (int)one.BattleID ? (ushort)two.BattleID : row;
        }

        static bool teraSaid;

        static void Alone()
        {
            var h = held;
            held = null;
            if (h == null) return;
            Unlock();
            if (h.Lost)
            {
                Log("the shared wild Pokemon is not this player's any more: no battle");
                PcPlatform.PcRoaming.CallOff();
                MpChat.Notice(W("The battle could not be shared."));
                return;
            }
            Log("the leader battles alone");
            releasing = true;
            try { h.Go(); }
            finally { releasing = false; }
        }

        // ------------------------------------------------------------------ what the network half tells

        internal static void OnTeam(MpTeam.Change change, byte who, List<byte> before)
        {
            string text = null;
            teraSaid = false;
            if (change == MpTeam.Change.Formed)
            {
                byte other = who;
                if (who == MpTeam.Me) foreach (byte m in MpTeam.Members) if (m != MpTeam.Me) other = m;
                text = W("You teamed up with {0}.", Name(other));
            }
            else if (who == MpTeam.Me) text = W("You left the team.");
            else if (before.Contains(who)) text = W(change == MpTeam.Change.Gone ? "{0} is gone. Your team was split up." : "{0} left the team.", Name(who));
            if (text != null) MpChat.Notice(text);
            if (change == MpTeam.Change.Formed) { lackSaid = false; OwnLacks(); }
        }

        internal static void OnAsked(MpTeam.Fight f)
        {
            if (held != null || PlayerWork.isBattling || MpTeamBattle.Active) { MpTeam.Reply(f, MpTeam.Answer.Busy); return; }
            if (f.Kind == MpTeam.FightKind.Raid && !MpRaidLobby.Asked(f)) return;
            if (f.Kind != MpTeam.FightKind.Raid && OwnLacks()) { MpTeam.Reply(f, MpTeam.Answer.No); return; }
            asked = f;
            joining = false;
            askedAt = Time.realtimeSinceStartup;
            Audio.AudioManager.Instance?.PlaySe(AK.EVENTS.UI_COMMON_DONE, null);      // (a small row of text is easy to miss)
        }

        /// <summary>(leader) Nobody was asked: nobody close enough, or the member is busy - then wait a little for them.</summary>
        internal static void OnNobody(MpTeam.Fight f, bool busy)
        {
            if (held == null) return;
            if (!busy || Time.realtimeSinceStartup - held.Since > held.Patience) { Alone(); return; }
            held.WaitingForBusy = true;
            held.RetryAt = Time.realtimeSinceStartup + BusyRetry;
        }

        internal static void OnStart(MpTeam.Fight f)
        {
            // (a raid: the starter is still in front of the tear, the foes come when they are through it)
            if (f.Kind == MpTeam.FightKind.Raid) { MpTeamBattle.Start(f); return; }
            if (f.Leader)
            {
                if (held == null) { MpTeam.Stop(MpTeam.Why.Cancelled); return; }
                f.Spec = Convert(held);
                MpTeam.SendSpec(f, f.Spec);
                if (MpTeam.Current != f) return;               // (the session's host is this player and said no at once: OnStopped went on)
            }
            else asked = null;
            Lock();
            MpTeamBattle.Start(f);
        }

        internal static void OnStopped(MpTeam.Fight f, MpTeam.Why why)
        {
            bool started = f.Code != null && !MpTeamBattle.Battling(f);        // (a battle that is on tells its own end: LinkLost, Gone)
            MpTeamBattle.Abort(f);
            if (f.Kind == MpTeam.FightKind.Raid)
            {
                bool told = f.Leader ? started : started || joining || why == MpTeam.Why.NoScenes;
                if (asked == f) { asked = null; joining = false; }
                if (told && MpRaidLobby.Text(f, why) is { } line) MpChat.Notice(line);
                return;
            }
            if (f.Leader)
            {
                if (started) MpChat.Notice(Text(why));
                Alone();
                return;
            }
            bool said = joining;
            asked = null; joining = false;
            Unlock();
            if (said || started) MpChat.Notice(Text(why));
        }

        /// <summary>The battle ended because the link was lost (MpTeamBattle.AfterBattle).</summary>
        internal static void LinkLost() => MpChat.Notice(W(MpTeamBattle.IsRaid ? "The connection was lost during the raid. Your Pokémon are as they were before it."
            : "The connection was lost during the team battle. Your Pokémon are as they were before it; what you caught is yours."));

        /// <summary>Somebody went out of a raid that goes on (MpRaidLeave).</summary>
        internal static void Gone(string name) => MpChat.Notice(W("{0} left the raid. The computer goes on in their place.", name));

        /// <summary>The battle begins on every machine (MpTeamBattle): the held encounter is this one now.</summary>
        internal static void Begin(MpTeam.Fight f)
        {
            held = null; asked = null; joining = false;
            Unlock();
            var spec = f.Spec;
            if (!f.Leader) PlayerWork.MovePokemonIndex = -1;       // (a roaming Pokemon is the leader's)
            int lacking = MpTeamBattle.TeraLacking;
            if (lacking >= 0 && !teraSaid)
            {
                teraSaid = true;      // (once for a team)
                MpChat.Notice(W("No Terastallization in this battle: {0}'s game lacks its files.", f.Sides[lacking].Name));
            }
            releasing = true;
            try
            {
                if (spec.Kind == MpTeam.FightKind.Trainer)
                {
                    var ev = EvDataManager.Instanse;
                    ev.Btl_TrainerType1 = TrainerSystem.GetTrainerData((TrainerID)spec.Trainer1).TypeID;
                    ev.Btl_TrainerType2 = spec.Trainer2 == spec.Trainer1 ? TrainerType.INVALID : TrainerSystem.GetTrainerData((TrainerID)spec.Trainer2).TypeID;
                    FieldManager.Instance.EncountStart(FieldManager.EncountFadeType.Trainer, (TrainerID)spec.Trainer1,
                        spec.Trainer2 == spec.Trainer1 ? TrainerID.NONE : (TrainerID)spec.Trainer2);
                }
                else FieldManager.Instance.EncountStart(FieldManager.EncountFadeType.Normal, TrainerID.NONE, TrainerID.NONE);
            }
            finally { releasing = false; }
        }

        internal static string Text(MpTeam.Why why)
        {
            switch (why)
            {
                case MpTeam.Why.Lacks: return W("The battle cannot be shared: one of your games lacks a Pokémon or move of it.");
                case MpTeam.Why.Different: return W("The battle cannot be shared: your games have different rules for a Pokémon in it.");
                default: return W("The battle could not be shared.");
            }
        }

        // ------------------------------------------------------------------ every frame

        static void Update(float dt)
        {
            try { Step(); }
            catch (Exception e) { Log("field: " + e.GetType().Name + " " + e.Message); }
        }

        static void Step()
        {
            float now = Time.realtimeSinceStartup;
            if (held != null && held.Shared != 0)
            {
                if (held.Lost) { DeclineWaiting(); return; }
                if (now >= held.KeepAt) { held.KeepAt = now + 3f; MpWild.KeepHeld(); }      // (until the battle's first moment; MpWild sees to it from there)
            }
            if (held != null && !MpTeamBattle.Active)
            {
                if (now - held.Since > Settle && Dpr.SubContents.Utils.PushB) { DeclineWaiting(); return; }
                if (!held.WaitingForBusy) return;
                if (now - held.Since > held.Patience || !MpTeam.InTeam) { Alone(); return; }
                if (now >= held.RetryAt && MpTeam.Current == null && !Offer()) Alone();
            }
            if (asked != null && !joining && now - askedAt > ShownFor(asked)) { var f = asked; asked = null; MpTeam.Reply(f, MpTeam.Answer.No); }
        }

        static void DeclineWaiting()
        {
            if (MpTeam.Current != null) MpTeam.Stop(MpTeam.Why.Cancelled);
            Alone();
        }

        /// <summary>FieldManager.postLateUpdate while the field is idle (before the talk key is looked at): true when the press was for this.</summary>
        public static bool Tick()
        {
            if (asked == null || joining || Time.realtimeSinceStartup - askedAt < Settle || !Dpr.SubContents.Utils.PushA) return false;
            Join();
            return true;
        }

        static float ShownFor(MpTeam.Fight f) => f.Kind == MpTeam.FightKind.Raid ? MpTeam.RaidWait - 2f : MpTeam.AskShown;

        /// <summary>(a raid) This player does not come along after all.</summary>
        internal static void NotAsked(MpTeam.Fight f) { if (asked == f) { asked = null; joining = false; } }

        static void Join()
        {
            if (asked.Kind == MpTeam.FightKind.Raid) { joining = true; NatDex.Rifts.Run(MpRaidLobby.Join(asked)); return; }
            if (OwnLacks()) { var f = asked; asked = null; MpTeam.Reply(f, MpTeam.Answer.No); return; }      // (the party was changed in the meantime)
            joining = true;
            Lock();
            MpTeam.Reply(asked, MpTeam.Answer.Yes);
        }

        /// <summary>The pinned row (MpChatBox), or null.</summary>
        public static string Pinned()
        {
            if (TestPin >= 0) return TestTexts()[TestPin];
            float now = Time.realtimeSinceStartup;
            if (MpTeamBattle.Active) return MpTeamBattle.InBattle ? null : W("Getting the battle ready...");
            if (held != null)
            {
                if (held.WaitingForBusy) return W("Your partner is busy, waiting - B: battle alone");
                int left = Mathf.Max(0, Mathf.CeilToInt(MpTeam.AskWait - (now - (MpTeam.Current?.At ?? now))));
                return W("Waiting for your partner to join, {0} s - B: battle alone", left);
            }
            if (MpRaidLobby.Pinned() is { } raid) return raid;
            if (asked == null) return null;
            if (asked.Kind == MpTeam.FightKind.Raid) return MpRaidLobby.Pinned(asked, joining);
            if (joining) return W("Getting the battle ready...");
            int s = Mathf.Max(0, Mathf.CeilToInt(MpTeam.AskShown - (now - askedAt)));
            return asked.Kind == MpTeam.FightKind.Trainer ? W("{0} is about to battle a Trainer! {1} s - A: join", Name(asked.LeaderSlot), s)
                : W("{0} ran into wild Pokémon! {1} s - A: join", Name(asked.LeaderSlot), s);
        }

        // ------------------------------------------------------------------ PcTest

        /// <summary>The pinned rows (the first PinnedTexts) and the notices, with a long name.</summary>
        internal static int TestPin = -1;
        internal const int PinnedTexts = 8;
        internal static string[] TestTexts()
        {
            const string name = "WWWWWWWWWWWW";
            var texts = new List<string> { W("Getting the battle ready..."), W("Your partner is busy, waiting - B: battle alone"), W("Waiting for your partner to join, {0} s - B: battle alone", 12),
                W("{0} is about to battle a Trainer! {1} s - A: join", name, 10), W("{0} ran into wild Pokémon! {1} s - A: join", name, 10) };
            texts.AddRange(MpRaidLobby.TestRows(name));
            texts.AddRange(new[] {
                W("You teamed up with {0}.", name), W("You left the team."), W("{0} left the team.", name), W("{0} is gone. Your team was split up.", name),
                Text(MpTeam.Why.Lacks), Text(MpTeam.Why.Different), Text(MpTeam.Why.Cancelled),
                W("The connection was lost during the team battle. Your Pokémon are as they were before it; what you caught is yours."),
                W("No Terastallization in this battle: {0}'s game lacks its files.", name) });
            texts.AddRange(MpRaidLobby.TestNotices(name));
            return texts.ToArray();
        }

        public static bool TestJoin() { if (asked == null || joining) return false; Join(); return true; }
        public static bool TestAlone() { if (held == null || MpTeamBattle.Active) return false; DeclineWaiting(); return true; }
        public static bool Asked => asked != null;
        public static bool Holding => held != null;
        public static string Describe() => (held != null ? "holding" + (held.WaitingForBusy ? " (busy)" : "") : "") + (asked != null ? " asked" : "") + (joining ? " joining" : "");
    }
}
#endif
