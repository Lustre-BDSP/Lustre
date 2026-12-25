// The comparison of two games' rules before a link battle (MpTeamRules): both sides find the same differences, and nothing outside the
// limits is taken from the network.
using System;
using System.Linq;
using Udpr.Multiplayer;

namespace Udpr.Multiplayer { static class MpProtocol { internal const int MaxPlayers = 16; } }

static class MpRuleChecks
{
    internal static void Run()
    {
        void Expect(bool ok, string what) { if (!ok) throw new Exception("Link rules: " + what); }
        MpPokeSums Sums(uint k) => new() { Values = k, Moves = k + 1, Item = k + 2, Change = k + 3 };
        MpTeamRules.List Teams()
        {
            var l = new MpTeamRules.List { Tag = 0x1122334455667788, General = 7 };
            for (int s = 0; s < 4; s++) for (int i = 0; i < 6; i++) l.Entries.Add(new() { Station = (byte)s, Slot = (byte)i, Sums = Sums((uint)(s * 100 + i)) });
            return l;
        }
        var mine = Teams();
        var bytes = MpTeamRules.Write(mine);
        Expect(bytes.Length == MpTeamRules.MaxFrame && MpTeamRules.Read(bytes, out var back, out var none) && none == null && back.Tag == mine.Tag && back.General == 7
            && back.Entries.Count == 24 && MpTeamRules.Compare(mine, back).Count == 0, "four full teams, there and back");
        var other = Teams();
        void Change(int k, Func<MpPokeSums, MpPokeSums> f) { var e = other.Entries[k]; e.Sums = f(e.Sums); other.Entries[k] = e; }
        Change(3, x => { x.Values++; return x; });
        Change(9, x => { x.Moves++; x.Change++; return x; });
        var here = MpTeamRules.Compare(mine, other); var there = MpTeamRules.Compare(other, mine);
        Expect(here.Count == 2 && here[0].Slot == 3 && here[0].Part == MpRulePart.Values && here[1].Station == 1 && here[1].Slot == 3 && here[1].Part == (MpRulePart.Moves | MpRulePart.Change)
            && here.SequenceEqual(there), "the same differences on both sides");
        other.Entries.Reverse();
        Expect(MpTeamRules.Compare(mine, other).SequenceEqual(here), "whatever the order");
        other.Entries.RemoveAt(0);
        Expect(MpTeamRules.Compare(mine, other).Any(d => d.Part == MpRulePart.Lacks), "a Pokemon only one of them names");

        // the wire: every shorter frame, one byte more, numbers outside the limits, a slot twice, junk
        for (int n = 0; n < bytes.Length; n++) Expect(!MpTeamRules.Read(bytes.Take(n).ToArray(), out _, out _), n + " bytes taken");
        Expect(!MpTeamRules.Read(bytes.Append((byte)0).ToArray(), out _, out _) && !MpTeamRules.Read(null, out _, out _), "a byte too many");
        byte[] With(int at, byte v) { var x = (byte[])bytes.Clone(); x[at] = v; return x; }
        const int first = 1 + 8 + 4 + 1;
        Expect(!MpTeamRules.Read(With(0, 9), out _, out _) && !MpTeamRules.Read(With(first - 1, 0), out _, out _) && !MpTeamRules.Read(With(first - 1, 25), out _, out _), "kind and count");
        Expect(!MpTeamRules.Read(With(first, 16), out _, out _) && !MpTeamRules.Read(With(first + 1, 6), out _, out _) && !MpTeamRules.Read(With(first + 1, 1), out _, out _), "station, slot, a slot twice");
        var lacks = MpTeamRules.WriteLacks(2, 5, 0xABCDEF0123456789, (byte)MpLack.Move);
        Expect(MpTeamRules.Read(lacks, out var no, out var l) && no == null && l.Value == (2, 5, 0xABCDEF0123456789, (byte)4), "what a game lacks");
        foreach (var (at, v) in new (int, byte)[] { (1, 16), (2, 6), (11, 0), (11, 7) }) { var x = (byte[])lacks.Clone(); x[at] = v; Expect(!MpTeamRules.Read(x, out _, out _), "lacks, byte " + at + " = " + v); }
        var trade = MpTeamRules.WriteTradeLacks((byte)MpLack.Species);
        Expect(MpTeamRules.Read(trade, out no, out l) && no == null && l.Value.station == MpTeamRules.TradeStation && l.Value.what == 1 && !MpTeamRules.Read(new byte[] { 3, 7 }, out _, out _)
            && !MpTeamRules.Read(new byte[] { 3 }, out _, out _) && !MpTeamRules.Read(new byte[] { 3, 1, 0 }, out _, out _), "a trade's lack");
        var rnd = new Random(5);
        for (int k = 0; k < 20000; k++) { var junk = new byte[rnd.Next(0, 600)]; rnd.NextBytes(junk); if (junk.Length > 0) junk[0] = (byte)(1 + k % 3); MpTeamRules.Read(junk, out _, out _); }
        Expect(new MpSum().Add(1).Add(2).Value != new MpSum().Add(2).Add(1).Value && new MpSum().Add(-1).Value != new MpSum().Add(0).Value, "sums see order and sign");
    }
}
