#if !SWITCH
// Multiplayer: the session's rules for the optional features (docs/MULTIPLAYER_SECURITY.md, "Session rules"). NOT shipped
// code.
//
// The host decides whether cheats and the other optional features are allowed. Every game
// option says what it is in multiplayer (PcGameOptions.Def.Mp): Personal (never checked), Cheat / Boost (a joiner with one on
// gets in only when the host allows cheats / boosts; a cheat used earlier in the run counts), Match (the shared world: the
// joiner's value must be the host's). A joiner sends its non-personal settings in the join request; the host's policy and its
// Match values go to joiners before they connect (info reply), so a joiner is told what to change instead of just "refused".
// A modified game can claim anything: this keeps ordinary players to the host's rules, it is not a security boundary (traded
// Pokémon are checked on their own, rule 5).
using System;
using System.Collections.Generic;
using PcPlatform;

namespace Udpr.Multiplayer
{
    public static class MpRules
    {
        public const int MaxValues = 32;
        public const string UsedCheats = "cheat.used";        // (a cheat on earlier in this run)

        /// <summary>What the host allows.</summary>
        public sealed class Policy
        {
            public bool Cheats;
            public bool Boosts = true;
            public byte Flags => (byte)((Cheats ? 1 : 0) | (Boosts ? 2 : 0));
            public static Policy Of(byte f) => new Policy { Cheats = (f & 1) != 0, Boosts = (f & 2) != 0 };
        }

        public struct Value { public string Key; public byte Index; }

        /// <summary>This player's settings that matter in multiplayer: every Cheat / Boost option not at its default, every
        /// Match option; usedCheats = a cheat was on in this run.</summary>
        public static List<Value> Mine(out bool usedCheats)
        {
            usedCheats = PcGameOptions.CheatsUsedThisRun;
            var r = new List<Value>();
            foreach (var d in PcGameOptions.Applicable(PcMods.Game))
            {
                if (d.Mp == PcGameOptions.MpRule.Personal) continue;
                int i = d.Key == global::NatDex.TeraWild.Key && !global::NatDex.TeraTypes.On ? Usual(d) : PcGameOptions.Index(PcMods.Game, d.Key);      // (its row is away then)
                if (d.Mp == PcGameOptions.MpRule.Match || i != Usual(d)) r.Add(new Value { Key = d.Key, Index = (byte)i });
            }
            return r;
        }

        static int Usual(PcGameOptions.Def d) => PcGameOptions.DefaultOf(PcMods.Game, d);

        // Rarer shiny Pokemon than the game's own are no boost; of every other option each value but its own is one.
        static bool Boosts(PcGameOptions.Def d, int index) => d.Key == global::Lumi.ShinyOdds.Key ? index > Usual(d) : index != Usual(d);

        /// <summary>The host's Match values (what a joiner must have).</summary>
        public static List<Value> HostMatch()
        {
            var r = new List<Value>();
            foreach (var v in Mine(out _))
                if (PcGameOptions.Find(v.Key)?.Mp == PcGameOptions.MpRule.Match) r.Add(v);
            return r;
        }

        /// <summary>What the joiner must change (option keys, or UsedCheats); empty = within the rules.</summary>
        public static List<string> Problems(Policy policy, List<Value> hostMatch, bool usedCheats, List<Value> joiner)
        {
            var r = new List<string>();
            var mine = new Dictionary<string, byte>();
            foreach (var v in joiner) mine[v.Key] = v.Index;
            foreach (var v in joiner)
            {
                var d = PcGameOptions.Find(v.Key);
                if (d == null) continue;
                if (d.Mp == PcGameOptions.MpRule.Cheat && !policy.Cheats && v.Index != Usual(d)) r.Add(v.Key);
                if (d.Mp == PcGameOptions.MpRule.Boost && !policy.Boosts && Boosts(d, v.Index)) r.Add(v.Key);
            }
            if (usedCheats && !policy.Cheats && !r.Exists(k => PcGameOptions.Find(k)?.Mp == PcGameOptions.MpRule.Cheat)) r.Add(UsedCheats);
            foreach (var h in hostMatch)
            {
                var d = PcGameOptions.Find(h.Key);
                if (d == null) continue;
                byte have = mine.TryGetValue(h.Key, out var x) ? x : (byte)Usual(d);
                if (have != h.Index) r.Add(h.Key);
            }
            return r;
        }

        /// <summary>A problem in words for the joiner ("Every ball catches: turn it off" / "Visible wild Pokémon: the host has
        /// Instead of random encounters").</summary>
        public static string Describe(string key, List<Value> hostMatch)
        {
            if (key == UsedCheats) return PcStartMenuWords.W("A cheat was on in this run: restart the game with cheats off");
            var d = PcGameOptions.Find(key);
            if (d == null) return key;
            if (d.Mp == PcGameOptions.MpRule.Match)
            {
                if (key == global::NatDex.TeraWild.Key && !global::NatDex.TeraTypes.On && PcGameOptions.Find(PcGameOptions.TeraKey) is { } tera)     // (what shows its row)
                    return PcStartMenuWords.W("{0}: the host has {1}", PcStartMenuWords.W(tera.Label), PcStartMenuWords.W("Each Pokémon's own"));
                var h = hostMatch.Find(v => v.Key == key);
                int i = h.Key != null ? h.Index : Usual(d);
                return PcStartMenuWords.W("{0}: the host has {1}", PcStartMenuWords.W(d.Label), PcStartMenuWords.W(d.Values[Math.Min(i, d.Values.Length - 1)].label));
            }
            return d.Mp == PcGameOptions.MpRule.Cheat ? PcStartMenuWords.W("{0}: the host does not allow cheats", PcStartMenuWords.W(d.Label))
                                                      : PcStartMenuWords.W("{0}: the host does not allow it", PcStartMenuWords.W(d.Label));
        }

        // ------------------------------------------------------------------ wire: u8 flags (1 = cheats used), u8 n, n x (key, u8 index)

        public static void Write(MpWriter w, bool usedCheats, List<Value> values)
        {
            if (values.Count > MaxValues) throw new ArgumentException("too many rule values");
            w.U8(usedCheats ? 1 : 0).U8(values.Count);
            foreach (var v in values) w.Utf8(v.Key, 32).U8(v.Index);
        }

        /// <summary>Each key once; a known option's value in its range. A key this game does not know (another build's
        /// option), or of an option personal here, is skipped.</summary>
        public static bool Read(MpReader r, out bool usedCheats, out List<Value> values) => Read(r, out usedCheats, out values, out _);

        /// <summary>As above; wire = every entry as it came (each key once, a known option's value in its range), unfiltered:
        /// what the sender signed (MpProtocol.SignedPart), including keys this build skips for policy.</summary>
        public static bool Read(MpReader r, out bool usedCheats, out List<Value> values, out List<Value> wire)
        {
            usedCheats = false; values = null; wire = null;
            if (!r.U8(out var flags) || flags > 1 || !r.U8(out var n) || n > MaxValues) return false;
            usedCheats = flags == 1;
            values = new List<Value>(n);
            wire = new List<Value>(n);
            var seen = new HashSet<string>();
            for (int i = 0; i < n; i++)
            {
                if (!r.Utf8(32, out var key) || !r.U8(out var index) || !seen.Add(key)) return false;
                wire.Add(new Value { Key = key, Index = index });
                var d = PcGameOptions.Find(key);
                if (d == null || d.Mp == PcGameOptions.MpRule.Personal) continue;
                if (index >= d.Values.Length) return false;
                values.Add(new Value { Key = key, Index = index });
            }
            return true;
        }
    }
}
#endif
