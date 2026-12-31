#if !SWITCH
// Multiplayer: the rule check before a link battle (MpTeamRules says what is compared and why).
// docs/MULTIPLAYER_SECURITY.md "Different games in one battle".
//
// Every link battle - overworld, Union Room, Colosseum - goes through the game's team choice, where each player sends the whole team.
// When all teams are in, the game's "ready" is held back (Hold, edit layer m232): each side sends its sums for all teams to the room and
// waits for the others'. All equal: the "ready" goes out. Different: every side sees the same differences, says which Pokemon and
// why, and returns to the team choice. A Pokemon this game does not have never enters the team list: its owner is told and
// chooses again. Nothing in time: this player leaves the room, as when a link drops.
using System;
using System.Collections.Generic;
using Dpr.BattleMatching;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTeamCheck
    {
        const float Wait = 20f;
        static MpTeamRules.List mine;
        static readonly Dictionary<int, MpTeamRules.List> theirs = new Dictionary<int, MpTeamRules.List>();
        static Action go;                    // the held "ready"
        static float since, toldAt = -10f;
        static bool passed;
        /// <summary>(tests) how the last check ended: "same", "different", "lacks", "timeout".</summary>
        public static string Last { get; private set; } = "";
        public static string LastText { get; private set; } = "";

        /// <summary>(edit layer m232) Back to this player's team choice, after the text; true: only this player chooses again, the others are told
        /// so. False: this player is not waiting with a team.</summary>
        public static Func<string, bool, bool> BackToTeams;
        /// <summary>(edit layer m232) This player's own team stays; the choice waits for the others' again.</summary>
        public static Action WaitAgain;

        static void Log(string s) => UnityEngine.Debug.Log("[MpTeamCheck] " + s);
        static string W(string s, params object[] a) => PcPlatform.PcStartMenuWords.W(s, a);

        /// <summary>The game wants to say it is ready with the teams. True: not yet - `ready` is called when the games agree.</summary>
        public static bool Hold(Action ready)
        {
            if (passed) { passed = false; return false; }
            if (!MpRooms.InRoom || BattleMatchingWork.playerDataList == null) return false;
            // (this player's own import may lack one, with its owner's team chosen all the same)
            foreach (var p in BattleMatchingWork.pokemonParams ?? Array.Empty<PokemonParam>())
                if (NatDex.Missing.Keeps(p))
                {
                    Log("this player's own team has a Pokemon this game lacks");
                    End("lacks");
                    Say(NatDex.Missing.LinkRefusal, true);
                    return true;
                }
            var l = Build();
            if (l == null) return false;
            mine = l; go = ready; since = Time.realtimeSinceStartup;
            MpRooms.RulesReceived -= OnRules; MpRooms.RulesReceived += OnRules;
            SmartPoint.AssetAssistant.Sequencer.update -= Tick; SmartPoint.AssetAssistant.Sequencer.update += Tick;
            if (!MpRooms.SendRules(MpTeamRules.Write(l))) Log("the sums could not be sent");
            Log("comparing " + l.Entries.Count + " Pokemon with " + (BattleMatchingWork.playerDataList.Length - 1) + " other game(s)");
            return true;
        }

        /// <summary>(MpRooms) In a room: lists that arrive before this side is ready are kept.</summary>
        internal static void Entered()
        {
            Reset();
            MpRooms.RulesReceived -= OnRules; MpRooms.RulesReceived += OnRules;
        }

        internal static void Reset()
        {
            mine = null; go = null; passed = false;
            theirs.Clear();
            SmartPoint.AssetAssistant.Sequencer.update -= Tick;
        }

        static MpTeamRules.List Build()
        {
            var l = new MpTeamRules.List { General = MpRuleRecords.General() };
            var tag = new MpSum();
            var players = new List<BattleMatchingPlayerData>();
            foreach (var p in BattleMatchingWork.playerDataList) if (p != null) players.Add(p);
            players.Sort((a, b) => a.stationIndex.CompareTo(b.stationIndex));      // (the same order on every side)
            foreach (var p in players)
                for (int i = 0; p.battleTeam != null && i < p.battleTeam.Length && i < MpTeamRules.TeamSlots; i++)
                {
                    var m = p.battleTeam[i];
                    if (m == null) continue;
                    if (l.Entries.Count >= MpTeamRules.MaxEntries) return null;
                    l.Entries.Add(new MpTeamRules.Entry { Station = (byte)p.stationIndex, Slot = (byte)i, Sums = MpRuleRecords.Of(m) });
                    tag = tag.Add(p.stationIndex).Add(i).Add((long)MpRuleRecords.TagOf(m));
                }
            l.Tag = tag.Long;
            return l.Entries.Count > 0 ? l : null;
        }

        static void OnRules(int station, byte[] d)
        {
            if (!MpTeamRules.Read(d, out var list, out var lacks)) { Log("a broken rule frame from station " + station + ": ignored"); return; }
            if (list != null) { theirs[station] = list; return; }      // (one per station: a room has at most MaxPlayers)
            var x = lacks.Value;
            if (x.station == MpTeamRules.TradeStation)
            {
                LastText = W("{0}'s game does not have your Pokémon, or something it has. The trade was cancelled.", NameOf(station));
                MpChat.Notice(LastText);
                return;
            }
            if (x.station != BattleMatchingWork.stationIndex) return;
            var p = Mine(x.slot);
            if (p == null || MpRuleRecords.TagOf(p) != x.tag) return;      // (about a team chosen before)
            End("lacks");
            Say(W("{0}'s game does not have {1}. Choose another Pokémon.", NameOf(station), Described(p, (MpLack)x.what)), true);
        }

        static PokemonParam Mine(int slot)
        {
            var team = BattleMatchingWork.pokemonParams;
            return team != null && slot < team.Length ? team[slot] : null;
        }

        /// <summary>(BattleMatchingManager.ReceiveSelectPokemonData) Another player's Pokemon is not in this game: its owner is told, this
        /// player reads it too.</summary>
        public static void Lacking(int station, int slot, PokemonParam p, MpLack what)
        {
            foreach (var d in BattleMatchingWork.playerDataList) if (d != null && d.stationIndex == station) { d.battleTeam = null; d.battleTeamNum = 0; }
            MpRooms.SendRules(MpTeamRules.WriteLacks((byte)station, (byte)slot, MpRuleRecords.TagOf(p), (byte)what));
            Log("station " + station + "'s slot " + slot + " is not in this game (" + what + ")");
            End("lacks");
            string text = W("Your game does not have one of {0}'s Pokémon. {0} is choosing again.", NameOf(station));
            bool again = text == LastText && Time.realtimeSinceStartup - toldAt < 3f;      // (several of one team)
            LastText = text; toldAt = Time.realtimeSinceStartup;
            if (!again) MpChat.Notice(text);      // (this player's own team stays chosen)
        }

        /// <summary>(UnionRoomManager.RecivePokeData) The Pokemon offered in the Union Room is not in this game: both read it, the exchange ends.</summary>
        public static void LackingTrade(MpLack what)
        {
            int other = -1;
            foreach (var s in MpRooms.Stations) if (s.Index != MpRooms.Me?.Index) other = s.Index;
            LastText = W("Your game does not have {0}'s Pokémon, or something it has. The trade was cancelled.", NameOf(other));
            Log("the offered Pokemon is not in this game (" + what + ")");
            MpRooms.SendRules(MpTeamRules.WriteTradeLacks((byte)what));
            MpChat.Notice(LastText);
            MpRooms.Leave();
        }

        static void Tick(float dt)
        {
            if (go == null) { SmartPoint.AssetAssistant.Sequencer.update -= Tick; return; }
            if (!MpRooms.InRoom) { Reset(); return; }
            if (!BattleMatchingWork.GetReadyAllBattleTeams())
            {
                // (with more than two players: one of them is choosing again because another game lacks their Pokemon)
                Log("a team was taken back: waiting for it");
                End("waiting");
                WaitAgain?.Invoke();
                return;
            }
            bool all = true;
            var seen = new SortedDictionary<int, MpRulePart>();
            bool general = false;
            foreach (var p in BattleMatchingWork.playerDataList)
            {
                if (p == null || p.stationIndex == BattleMatchingWork.stationIndex) continue;
                if (!theirs.TryGetValue(p.stationIndex, out var other) || other.Tag != mine.Tag) { all = false; continue; }
                general |= other.General != mine.General;
                foreach (var d in MpTeamRules.Compare(mine, other))
                {
                    int k = d.Station * MpTeamRules.TeamSlots + d.Slot;
                    seen[k] = (seen.TryGetValue(k, out var had) ? had : 0) | d.Part;
                }
            }
            if (!all)
            {
                if (Time.realtimeSinceStartup - since < Wait) return;
                Log("no answer in time: leaving the room");
                End("timeout");
                MpChat.Notice(W("The games could not be compared. The battle was cancelled."));
                MpRooms.Leave();
                return;
            }
            if (!general && seen.Count == 0)
            {
                var ready = go;
                End("same");
                Log("the games agree");
                passed = true;
                ready();
                passed = false;
                return;
            }
            string text = general ? W("Your games have different rules for Mega Evolution. Turn it off for the session, or import from the same games.") : Text(seen);
            Log("the games differ: " + (general ? "general rules" : string.Join(", ", Describe(seen))));
            End("different");
            Say(text, false);
        }

        static void End(string how)
        {
            Last = how;
            mine = null; go = null; theirs.Clear();
            SmartPoint.AssetAssistant.Sequencer.update -= Tick;
        }

        static void Say(string text, bool onlyMe)
        {
            LastText = text;
            if (BackToTeams == null || !BackToTeams(text, onlyMe)) MpChat.Notice(text);
        }

        static IEnumerable<string> Describe(SortedDictionary<int, MpRulePart> seen)
        {
            foreach (var kv in seen) yield return "station " + kv.Key / MpTeamRules.TeamSlots + " slot " + kv.Key % MpTeamRules.TeamSlots + " " + kv.Value;
        }

        // The first two by name and reason, the rest by number: a message box is short.
        static string Text(SortedDictionary<int, MpRulePart> seen)
        {
            var lines = new List<string>();
            var names = new HashSet<string>();
            foreach (var kv in seen)
            {
                PokemonParam p = null;
                foreach (var d in BattleMatchingWork.playerDataList)
                    if (d != null && d.stationIndex == kv.Key / MpTeamRules.TeamSlots && d.battleTeam != null) p = d.battleTeam[kv.Key % MpTeamRules.TeamSlots];
                if (p == null) continue;
                string line = Different(p, kv.Value);
                if (names.Add(line) && lines.Count < 2) lines.Add(line);
            }
            if (names.Count > lines.Count) lines.Add(W("... and {0} more.", names.Count - lines.Count));
            lines.Add(W("Import from the same games, or choose another Pokémon."));
            return string.Join(" ", lines);
        }

        /// <summary>One sentence: this Pokemon and what the games see differently about it.</summary>
        internal static string Different(PokemonParam p, MpRulePart part)
        {
            string name = Species(p);
            if ((part & MpRulePart.Values) != 0) return W("Your games give {0} different values.", name);
            if ((part & MpRulePart.Moves) != 0) return W("Your games have different data for {0}'s moves.", name);
            if ((part & MpRulePart.Item) != 0) return W("Your games have different data for {0}'s item.", name);
            return W("Your games have different rules for {0}'s Mega Evolution or Z-Moves.", name);
        }

        internal static string Species(PokemonParam p) => Pml.Personal.PersonalSystem.GetMonsName(p.GetMonsNo());

        /// <summary>One of this player's own Pokemon and what of it the other game lacks, in this game's words.</summary>
        internal static string Described(PokemonParam p, MpLack what)
        {
            string name = Species(p), detail = null;
            var mm = Dpr.Message.MessageManager.Instance;
            switch (what)
            {
                case MpLack.Form: detail = Lumi.SaveDex.DexLabel("ss_zkn_form", (int)p.GetMonsNo(), p.GetFormNo()) is { } l ? mm.GetSimpleMessage("ss_zkn_form", l) : null; break;
                case MpLack.Ability: detail = mm.GetSimpleMessage("ss_tokusei", (int)p.GetTokuseiNo()); break;
                case MpLack.Item: detail = mm.GetSimpleMessage("ss_itemname", p.GetItem()); break;
                case MpLack.Move: detail = W("one of its moves"); break;
                case MpLack.Ball: detail = W("its Ball"); break;
            }
            return !NatDex.Missing.Named(detail) || detail == name ? name : name + " (" + detail + ")";
        }

        static string NameOf(int station)
        {
            foreach (var s in MpRooms.Stations) if (s.Index == station) return MpText.Plain(s.Name);
            return "?";
        }
    }
}
#endif
