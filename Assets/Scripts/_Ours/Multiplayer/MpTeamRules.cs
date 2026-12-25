#if !SWITCH
// Multiplayer: whether two games that were imported from different source games give the Pokemon of a battle the same rules - the
// part without the game's own types (sums, wire format, comparison; tools/tests).
//
// Two players' National Dex layers can come from different games, and their tables then differ in places (Legends: Z-A gives
// Medicham another Attack than Sword / Shield). Each side of a battle works everything out itself, so a difference in what the
// battle uses lets the two run apart. Not whole imports are compared but, for each Pokemon in the teams, a few short sums over what it
// brings into the battle (MpRuleRecords), and one sum over the rules every battle uses. Everybody sends the same list; what
// differs is found by both sides alike. A sum is no secret and proves nothing about an honest peer: a tampered game can send what
// it likes and only makes its own battle fail (the battle's own checks stay).
using System;
using System.Collections.Generic;

namespace Udpr.Multiplayer
{
    /// <summary>What differs about a Pokemon.</summary>
    [Flags]
    public enum MpRulePart { None = 0, Values = 1, Moves = 2, Item = 4, Change = 8, Lacks = 16 }

    /// <summary>An order-dependent 32-bit sum (FNV-1a over the numbers' bytes).</summary>
    public struct MpSum
    {
        ulong h;
        public MpSum Add(long v)
        {
            if (h == 0) h = 14695981039346656037UL;
            for (int i = 0; i < 8; i++) h = unchecked((h ^ (byte)(v >> (8 * i))) * 1099511628211UL);
            return this;
        }
        public ulong Long => h;
        public uint Value => (uint)(h ^ (h >> 32));
    }

    /// <summary>A Pokemon's sums: its values (stats, types, abilities, its battle forms), its moves, its item, what Mega Evolution and
    /// Z-Moves make of it.</summary>
    public struct MpPokeSums
    {
        public uint Values, Moves, Item, Change;
        public const int Bytes = 16;

        public MpRulePart Compare(in MpPokeSums o) =>
            (Values != o.Values ? MpRulePart.Values : 0) | (Moves != o.Moves ? MpRulePart.Moves : 0) | (Item != o.Item ? MpRulePart.Item : 0) | (Change != o.Change ? MpRulePart.Change : 0);

        public void Write(MpWriter w) => w.U32(Values).U32(Moves).U32(Item).U32(Change);
        public static bool Read(MpReader r, out MpPokeSums s)
        {
            s = default;
            return r.U32(out s.Values) && r.U32(out s.Moves) && r.U32(out s.Item) && r.U32(out s.Change);
        }
    }

    public static class MpTeamRules
    {
        public const int MaxStations = 4;                  // (a Multi Battle)
        public const int TeamSlots = 6;
        public const int MaxEntries = MaxStations * TeamSlots;
        /// <summary>The largest frame: kind, tag, general sum, count, the entries.</summary>
        public const int MaxFrame = 1 + 8 + 4 + 1 + MaxEntries * (2 + MpPokeSums.Bytes);
        const byte KSums = 1, KLacks = 2, KTrade = 3;
        /// <summary>The station and slot of a lack that is about the Union Room's trade.</summary>
        public const byte TradeStation = 255;

        public struct Entry { public byte Station, Slot; public MpPokeSums Sums; }

        /// <summary>A side's view of all teams. Tag names the teams it is about (a list for teams chosen anew since is not compared).</summary>
        public sealed class List
        {
            public ulong Tag;
            public uint General;
            public readonly List<Entry> Entries = new List<Entry>();
        }

        public struct Difference { public byte Station, Slot; public MpRulePart Part; }

        public static byte[] Write(List l)
        {
            if (l.Entries.Count > MaxEntries) throw new ArgumentException("too many Pokemon");
            var w = new MpWriter(MaxFrame).U8(KSums).Raw(BitConverter.GetBytes(l.Tag)).U32(l.General).U8(l.Entries.Count);
            foreach (var e in l.Entries) { w.U8(e.Station).U8(e.Slot); e.Sums.Write(w); }
            return w.ToArray();
        }

        /// <summary>"The Pokemon in that slot of that station's team is not in my game" (tag: MpRuleRecords.TagOf that Pokemon; what is
        /// missing, for the message only).</summary>
        public static byte[] WriteLacks(byte station, byte slot, ulong tag, byte what) =>
            new MpWriter(MaxFrame).U8(KLacks).U8(station).U8(slot).Raw(BitConverter.GetBytes(tag)).U8(what).ToArray();

        /// <summary>"My game does not have the Pokemon you offered" (a Union Room trade, which ends with it).</summary>
        public static byte[] WriteTradeLacks(byte what) => new MpWriter(MaxFrame).U8(KTrade).U8(what).ToArray();

        /// <summary>A frame from another player: exactly one of list and lacks, or false for anything outside the limits (count, station and
        /// slot numbers, a slot named twice, bytes left over).</summary>
        public static bool Read(byte[] d, out List list, out (byte station, byte slot, ulong tag, byte what)? lacks)
        {
            list = null; lacks = null;
            if (d == null || d.Length > MaxFrame) return false;
            var r = new MpReader(d);
            if (!r.U8(out var kind)) return false;
            if (kind == KLacks)
            {
                if (!r.U8(out var st) || !r.U8(out var sl) || !r.Bytes(8, 8, out var t) || !r.U8(out var what) || !r.End()) return false;
                if (st >= MpProtocol.MaxPlayers || sl >= TeamSlots || what == 0 || what > (byte)MpLack.Ball) return false;
                lacks = (st, sl, BitConverter.ToUInt64(t, 0), what);
                return true;
            }
            if (kind == KTrade)
            {
                if (!r.U8(out var what) || !r.End() || what == 0 || what > (byte)MpLack.Ball) return false;
                lacks = (TradeStation, 0, 0, what);
                return true;
            }
            if (kind != KSums) return false;
            var l = new List();
            if (!r.Bytes(8, 8, out var tag) || !r.U32(out l.General) || !r.U8(out var n) || n < 1 || n > MaxEntries) return false;
            l.Tag = BitConverter.ToUInt64(tag, 0);
            var seen = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                var e = new Entry();
                if (!r.U8(out e.Station) || !r.U8(out e.Slot) || !MpPokeSums.Read(r, out e.Sums)) return false;
                if (e.Station >= MpProtocol.MaxPlayers || e.Slot >= TeamSlots || !seen.Add(e.Station * TeamSlots + e.Slot)) return false;
                l.Entries.Add(e);
            }
            if (!r.End()) return false;
            list = l;
            return true;
        }

        /// <summary>What two sides see differently about the same teams, in the order of the teams: the same answer on both. Entries only one of
        /// them has cannot be (the tag covers which Pokemon there are) and count as different.</summary>
        public static List<Difference> Compare(List a, List b)
        {
            var r = new List<Difference>();
            var all = new SortedDictionary<int, (MpPokeSums? a, MpPokeSums? b)>();
            foreach (var e in a.Entries) all[e.Station * TeamSlots + e.Slot] = (e.Sums, null);
            foreach (var e in b.Entries) { int k = e.Station * TeamSlots + e.Slot; all[k] = (all.TryGetValue(k, out var x) ? x.a : null, e.Sums); }
            foreach (var kv in all)
            {
                var part = kv.Value.a is { } x && kv.Value.b is { } y ? x.Compare(y) : MpRulePart.Lacks;
                if (part != MpRulePart.None) r.Add(new Difference { Station = (byte)(kv.Key / TeamSlots), Slot = (byte)(kv.Key % TeamSlots), Part = part });
            }
            return r;
        }
    }

    /// <summary>What of a Pokemon a game does not have (MpPeerData).</summary>
    public enum MpLack : byte { None = 0, Species = 1, Form = 2, Ability = 3, Move = 4, Item = 5, Ball = 6 }
}
#endif
