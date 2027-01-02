#if !SWITCH
// Multiplayer raids: who comes along. The starter asks at the tear (their team, or everybody near), the others see one row and join with A and one Pokemon; the
// starter may begin sooner or call it off. Then the starter goes through the tear, their game makes the raid from the Pokemon that waits there, and the
// battle starts on every machine at once (MpTeamBattle). Whoever joined comes from their place in the field and is back there afterwards.
// Computer partners take the places left - all three when nobody came, or when the others' games could not agree: a raid that was started is always played.
// Our own; docs/MULTIPLAYER_SECURITY.md "Raids". (MpTeam: the messages.)
using System;
using System.Collections;
using Dpr.Battle.Logic;
using NatDex;
using PcPlatform;
using Pml;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpRaidLobby
    {
        const float Settle = 0.6f;                     // an A pressed for something else just now does not begin a raid

        static void Log(string s) { UnityEngine.Debug.Log("[MpRaid] " + s); }
        static string W(string key, params object[] args) => PcStartMenuWords.W(key, args);
        static string Name(byte slot) => MpText.Plain(MpWorld.NameOf(slot) ?? "?");

        // ------------------------------------------------------------------ the starter

        /// <summary>In front of the tear, after how strong and with which Pokemon: with whom? go[0] false: the player went back. plan.Fight is set when
        /// others come along.</summary>
        internal static IEnumerator Ask(Rift rift, RaidPlan plan, bool[] go)
        {
            var chosen = new int[1];
            while (MpSession.InSession)
            {
                bool team = MpTeam.InTeam;
                string computer = RaidText.Word(RaidWords.Alone), mine = RaidText.Word(RaidWords.MyTeam), all = RaidText.Word(RaidWords.Everybody), back = RaidText.Word(RaidWords.Back);
                yield return Rifts.Ask(RaidText.Word(RaidWords.WithWhom), team ? new[] { computer, mine, all, back } : new[] { computer, all, back }, chosen);
                if (chosen[0] == 0) yield break;
                if (chosen[0] == (team ? 3 : 2)) { go[0] = false; yield break; }
                lacked = false;
                var own = plan.Own();
                if (own == null || !MpTeam.OfferRaid((ushort)rift.Species, (byte)rift.Form, plan.Difficulty, !team || chosen[0] == 2, own, out var f))
                {
                    yield return Rifts.Say(RaidText.Word(RaidWords.NobodyNear));
                    continue;
                }
                bool off = false;
                float at = Time.realtimeSinceStartup;
                while (MpTeam.Current == f && f.Code == null)
                {
                    if (f.Id != 0 && Time.realtimeSinceStartup - at > Settle)
                    {
                        if (Dpr.SubContents.Utils.PushB) { off = true; MpTeam.Stop(MpTeam.Why.Cancelled); break; }
                        if (Dpr.SubContents.Utils.PushA) MpTeam.Begin(f);
                    }
                    yield return null;
                }
                if (f.Code != null) { plan.Fight = f; yield break; }
                if (off) continue;
                if (f.Nobody >= 0)
                {
                    yield return Rifts.Say(RaidText.Word(f.Nobody == 2 ? RaidWords.TooSoon : f.Nobody == 1 ? RaidWords.AllBusy : RaidWords.NobodyNear));
                    continue;
                }
                if (lacked && f.Joined <= 1) continue;          // (the only ones who could be asked lack the scenes; the notice says who: whether to go on alone is the starter's choice)
                MpChat.Notice(W("Nobody joined the raid. Computer partners take the empty places."));
                yield break;
            }
        }

        static bool lacked;                            // (the starter) somebody asked has no raid scenes

        /// <summary>(the starter) Somebody joined, cannot, or stepped back.</summary>
        internal static void OnLobby(MpTeam.Lobby what, byte slot)
        {
            if (what == MpTeam.Lobby.NoScenes) lacked = true;
            Log("#" + slot + " " + what);
            MpChat.Notice(what switch
            {
                MpTeam.Lobby.Joined => W("{0} joins the raid.", Name(slot)),
                MpTeam.Lobby.NoScenes => W("{0} cannot join: their National Dex lacks the raid scenes of Scarlet or Violet.", Name(slot)),
                _ => W("{0} does not come along after all.", Name(slot))
            });
        }

        static bool catching;
        /// <summary>FieldManager.EncountStart (MpTeamField.Hold): the encounter of a raid with others. Its place, weather and music are wanted; it begins with the
        /// others.</summary>
        internal static bool Catch() { bool was = catching; catching = false; return was; }

        /// <summary>Behind the tear, the starter in front of the Pokemon: the raid is made, sent, and starts when everybody has it. began[0] false: it cannot be shared,
        /// computer partners take the places.</summary>
        internal static IEnumerator Together(RaidPlan plan, PokemonParam waiting, bool[] began)
        {
            var f = plan.Fight;
            bool Waits() => MpTeam.Current == f && !f.Began;
            while (Waits() && Array.Exists(f.Sides, s => s == null)) yield return null;
            if (Waits())
            {
                var spec = Make(f, plan, waiting);
                if (Waits() && spec == null) { MpTeam.Stop(MpTeam.Why.Cancelled); MpTeamField.OnStopped(f, MpTeam.Why.Cancelled); }
                else if (Waits()) { f.Spec = spec; MpTeam.SendSpec(f, spec); }
            }
            while (Waits()) yield return null;
            began[0] = f.Began;
        }

        static MpTeamSpec Make(MpTeam.Fight f, RaidPlan plan, PokemonParam waiting)
        {
            var enemy = new PokeParty();
            enemy.AddMember(waiting);
            PlayerWork.MovePokemonIndex = -1;                   // (no roaming Pokemon of the game is meant)
            catching = true;
            try { FieldManager.Instance.EventWildBattle(enemy, false, true, false, true); }
            finally { catching = false; }
            var bsp = PlayerWork.battleSetupParam;
            // (as the game made it: with the item a wild one may hold)
            var raid = RaidSpec.Make(bsp.party[1].GetMemberPointer(0), plan.Difficulty, f.People.Count, MpTeamData.TeraFor(f.Sides), new System.Random(), NatDex.RaidBattle.AnyPartners);
            if (raid == null) { Log("no raid can be made of it"); return null; }
            if (raid.Fault() is { } fault) { Log("the others would refuse " + fault); return null; }
            return MpRaidData.Of(raid, (byte)GameManager.arenaInfo.ArenaData[bsp.fieldSituation.bgComponent.arenaIndex].ArenaID, bsp.fieldSituation.fieldWeather,
                MpTeamField.EffectRow(bsp), (short)bsp.btlEffComponent.effectBattleID);
        }

        /// <summary>(the starter) They left the room behind the tear before it began.</summary>
        internal static void Left(MpTeam.Fight f)
        {
            if (f == null || MpTeam.Current != f || f.Began) return;
            MpTeam.Stop(MpTeam.Why.Cancelled);
            MpTeamField.OnStopped(f, MpTeam.Why.Cancelled);
        }

        // ------------------------------------------------------------------ whoever is asked

        /// <summary>Somebody starts a raid. False: this player cannot join and has been told why.</summary>
        internal static bool Asked(MpTeam.Fight f)
        {
            if (!PcRaidFiles.Ready)
            {
                MpChat.Notice(W("{0} is starting a raid. To join, add Pokémon Scarlet or Violet to your National Dex.", Name(f.LeaderSlot)));
                MpTeam.Reply(f, MpTeam.Answer.NoScenes);
                return false;
            }
            if (Pml.Personal.PersonalSystem.CheckPokeExist((MonsNo)f.Foes[0].species, f.Trainer1) && !NatDex.Missing.Is(f.Foes[0].species, f.Trainer1)) return true;
            MpChat.Notice(MpTeamField.Text(MpTeam.Why.Lacks));
            MpTeam.Reply(f, MpTeam.Answer.No);
            return false;
        }

        /// <summary>This player pressed A: which Pokemon? After that they wait with the others (B: step back).</summary>
        internal static IEnumerator Join(MpTeam.Fight f)
        {
            bool Open() => MpTeam.Current == f && f.Code == null;
            string no = RaidTear.No(f.Foes[0].species, f.Trainer1);
            if (no == null)
            {
                var able = RaidTear.Able();
                var names = able.ConvertAll(TeraTypes.Named);
                names.Add(RaidText.Word(RaidWords.Back));
                var chosen = new int[1];
                yield return Rifts.Ask(RaidText.Word(RaidWords.Who), names.ToArray(), chosen);
                if (chosen[0] < able.Count) f.Own = able[chosen[0]];
            }
            else yield return Rifts.Say(no);
            if (!Open()) yield break;                           // (too late: MpTeamField.OnStopped has said so)
            if (f.Own == null) { MpTeam.Reply(f, MpTeam.Answer.No); MpTeamField.NotAsked(f); yield break; }
            MpTeam.Reply(f, MpTeam.Answer.Yes);
            float at = Time.realtimeSinceStartup;
            while (MpTeam.Current == f && !f.Began)
            {
                if (f.Code == null && Time.realtimeSinceStartup - at > Settle && Dpr.SubContents.Utils.PushB)
                {
                    MpTeam.Stop(MpTeam.Why.Cancelled);
                    MpTeamField.NotAsked(f);
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ the row on the screen, the notices

        static string How(RaidTable.Difficulty how) => RaidText.Word(how == RaidTable.Difficulty.Hard ? RaidWords.Hard : RaidWords.Normal);
        static string Seconds(float at, float wait) => Mathf.Max(0, Mathf.CeilToInt(wait - (Time.realtimeSinceStartup - at))).ToString();

        /// <summary>For the starter while others are asked; null: nothing to show.</summary>
        internal static string Pinned()
        {
            var f = MpTeam.Current;
            if (f == null || f.Kind != MpTeam.FightKind.Raid || !f.Leader || f.Code != null) return null;
            return Waiting(f.Joined, Seconds(f.At, MpTeam.RaidWait));
        }
        static string Waiting(int joined, string seconds) => W("Raid: {0} of {1} are in, {2} s - A: begin, B: call it off", joined, MpTeam.MaxPeople, seconds);

        /// <summary>For whoever is asked.</summary>
        internal static string Pinned(MpTeam.Fight f, bool joining) => f.Own != null && joining ? W("You are in {0}'s raid, waiting for the others - B: step back", Name(f.LeaderSlot))
            : joining ? null : Asks(Name(f.LeaderSlot), Nuzlocke.NzRules.SpeciesName(f.Foes[0].species), How(f.Difficulty), Seconds(f.At, MpTeam.RaidWait));
        static string Asks(string who, string boss, string how, string seconds) => W("{0} is starting a raid: {1}, {2}! {3} s - A: join", who, boss, how, seconds);

        /// <summary>What is said when a raid that others had joined does not come about, to everybody in it. Null: nothing.</summary>
        internal static string Text(MpTeam.Fight f, MpTeam.Why why)
        {
            switch (why)
            {
                case MpTeam.Why.Full: return W("The raid is full.");
                case MpTeam.Why.NoScenes: return W("You cannot join: the raid scenes of Scarlet or Violet are missing from your National Dex.");
                case MpTeam.Why.Cancelled when !f.Leader: return W("The raid was called off.");
                case MpTeam.Why.Timeout when f.Code == null: return W("The raid is on its way without you.");
                case MpTeam.Why.Lacks: case MpTeam.Why.Different: return MpTeamField.Text(why) + (f.Leader ? " " + W("Computer partners take the empty places.") : "");
                default: return f.Leader ? W("The others could not join. Computer partners take the empty places.") : MpTeamField.Text(why);
            }
        }

        /// <summary>(tests) The rows, then the notices, with long names.</summary>
        internal static string[] TestRows(string name) => new[] { Waiting(4, "30"), Asks(name, Nuzlocke.NzRules.SpeciesName(892), How(RaidTable.Difficulty.Hard), "30"),
            W("You are in {0}'s raid, waiting for the others - B: step back", name) };
        internal static string[] TestNotices(string name) => new[] { W("Nobody joined the raid. Computer partners take the empty places."), W("{0} joins the raid.", name),
            W("{0} cannot join: their National Dex lacks the raid scenes of Scarlet or Violet.", name), W("{0} does not come along after all.", name),
            W("{0} is starting a raid. To join, add Pokémon Scarlet or Violet to your National Dex.", name), W("The raid is on its way without you."), W("The raid is full."),
            W("You cannot join: the raid scenes of Scarlet or Violet are missing from your National Dex."), W("The raid was called off."), W("Computer partners take the empty places."),
            W("The others could not join. Computer partners take the empty places."), W("{0} left the raid. The computer goes on in their place.", name),
            W("The connection was lost during the raid. Your Pokémon are as they were before it.") };
    }
}
#endif
