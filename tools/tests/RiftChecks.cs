// TEST-ONLY: the distortion rifts' rules (RiftRules, RiftTable) outside the game.
using System;
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using PcPlatform;

static class RiftChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    public static string Run()
    {
        Table();
        Words();
        Raids();
        Scenes();
        Pool();
        Days();
        File();
        return "ok";
    }

    // Every text in every language: none missing, the same places for names, lines of a length the window takes.
    static void Words()
    {
        var all = RiftTable.Legends.SelectMany(l => l.Lines).Concat(RiftTable.ParadoxLines).Concat(RiftTable.StrongLines).Concat(RiftTable.GiverLines)
            .Concat(new[] { RiftTable.ItemName, RiftTable.ItemPlural, RiftTable.ItemInfo, RiftTable.Got, RiftTable.Open, RiftTable.Close, RiftTable.Enter, RiftTable.Leave,
                RiftTable.GoBack, RiftTable.Yes, RiftTable.No }).Distinct().ToList();
        Check(RiftWords.All.Count == all.Count, "texts nobody asks for: " + string.Join("; ", RiftWords.All.Keys.Except(all)));
        foreach (string text in all)
        {
            Check(RiftWords.All.TryGetValue(text, out var words) && words.Length == RiftWords.Languages && words.All(w => w.Trim().Length > 0), "no translations: " + text);
            for (int i = 0; i < words.Length; i++)
            {
                foreach (string name in new[] { "{giratina}", "{orb}", "{0}" }) Check(words[i].Contains(name) == text.Contains(name), name + " in " + words[i]);
                bool byHand = i < 2 || i > 5;
                Check(byHand || !words[i].Contains('\n'), "a line break in " + words[i]);
                Check(!words[i].Contains('\''), "a typewriter apostrophe in " + words[i]);
                if (byHand) foreach (string line in words[i].Split('\n')) Check(Wide(line.Replace("{giratina}", new string('〇', 6)).Replace("{orb}", new string('〇', 6))) <= 19.3, "too wide: " + line);
                Check(words[i].Split('\n').All(l => l.Length > 0 && !"、。，！？!?.,".Contains(l[0])), "a line begins with a mark: " + words[i]);
            }
        }
        Check(RiftWords.List(-1, new List<string> { "A", "B", "C" }) == "A, B and C" && RiftWords.List(4, new List<string> { "A", "B" }) == "A, B" && RiftWords.List(0, new List<string> { "A" }) == "A", "a list");
        Check(RiftWords.In(4, "?") == "?" && RiftWords.In(-1, RiftTable.Open) == RiftTable.Open && RiftWords.In(4, RiftTable.Open) != RiftTable.Open, "in a language");
        Check(Enumerable.Range(1, 10).Select(l => RiftWords.Index(l, false)).Where(i => i >= 0).Distinct().Count() == 8 && RiftWords.Index(1, true) == 1 && RiftWords.Index(2, false) == -1, "languages");
    }

    // The same for the texts of a raid. The battle's own window is as wide; the words on the screen's own panel must stay short.
    static void Raids()
    {
        var texts = typeof(RaidWords).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()).Distinct().ToList();
        Check(texts.Count > 25 && texts.Count == RaidWords.All.Count && texts.All(RaidWords.All.ContainsKey), "a raid's text without translations");
        foreach (var (text, words) in RaidWords.All)
        {
            Check(words.Length == RiftWords.Languages && words.All(w => w.Trim().Length > 0), "no translations: " + text);
            for (int i = 0; i < words.Length; i++)
            {
                Check(words[i].Contains("{0}") == text.Contains("{0}"), "{0} in " + words[i]);
                bool byHand = i < 2 || i > 5;
                Check(byHand || !words[i].Contains('\n'), "a line break in " + words[i]);
                Check(!words[i].Contains('\''), "a typewriter apostrophe in " + words[i]);
                if (byHand) foreach (string line in words[i].Split('\n')) Check(Wide(line.Replace("{0}", new string('〇', 6))) <= 19.3, "too wide: " + line);
            }
        }
        foreach (string text in new[] { RaidWords.Turns, RaidWords.Cheers, RaidWords.Tera, RaidWords.Focus, RaidWords.Ready, RaidWords.Full, RaidWords.InUse,
            RaidWords.Wait, RaidWords.Cheer, RaidWords.Attack, RaidWords.Hold, RaidWords.Heal })
            Check(text.Length <= 16 && RaidWords.All[text].All(w => Wide(w) <= 10), "long for the screen: " + text);
    }

    // Which pack belongs to which scene of a raid, and which of a scene's tracks play in ours.
    static void Scenes()
    {
        const string packs = "arc/effectbattle_ej";
        foreach (var (pack, scene) in new[] { ("ej_raid_powerchargeej_raid_powercharge.trtml", RaidScenes.ShieldUp), ("ej_raid_powerchargeej_raid_powercharge_loop_shield.ptcl", RaidScenes.ShieldUp),
            ("ej_raid_powercharge_successej_raid_powercharge_success.trtml", RaidScenes.ShieldDown), ("ej_raid_cheerej_raid_cheer_soft_TR01.ptcl", RaidScenes.CheerHeal),
            ("ej_raid_special03ej_raid_special03.trtml", RaidScenes.ResetPlayers), ("ej_raid_win01ej_raid_win01.trtml", -1), ("ej_transform_downej_transform_down.trtml", -1) })
            Check(RaidScenes.Pack(packs + pack) == scene, pack + ": " + RaidScenes.Pack(packs + pack));
        Check(RaidScenes.Pack("arc/demoejej_raid_cheer02ej_raid_cheer02.trtml") == RaidScenes.CheerDefence, "a cheer's timeline");
        var ids = Enumerable.Range(RaidScenes.First, RaidScenes.Last - RaidScenes.First + 1).ToList();
        Check(ids.Count == 10 && ids.All(RaidScenes.Is) && ids.Select(RaidScenes.Timeline).Distinct().Count() == 10 && !RaidScenes.Is(920) && RaidScenes.Timeline(920) == null, "the scenes");
        Check(ids.All(id => NatDexMoveMedia.TimelinePath(id, 0) == RaidScenes.Timeline(id) && NatDexMoveMedia.VioletMove(id, new HashSet<int>())), "scenes as moves");
        Check(ids.Count(id => RaidScenes.CheerBindings(id).Count == 6) == 3 && ids.Count(id => RaidScenes.CheerBindings(id).Count == 0) == 7, "the cheers' effects");
        Check(RaidScenes.Condition("TargetMulti", "DEF04") && RaidScenes.Condition("Mode", "Raid") && !RaidScenes.Condition("Mode", "NoRaid") && !RaidScenes.Condition("Rule", "Single"), "tracks of a raid");
        Check(!TrinityTimeline.MoveCondition("Rule", "Raid", true, false), "a move plays no track of a raid");
    }
    static double Wide(string line) => line.Sum(c => c == ' ' ? .3 : c < 0x2000 ? .55 : 1.0);

    static void Table()
    {
        Check(RiftTable.Legends.Length == 69, "legends " + RiftTable.Legends.Length);
        Check(RiftTable.Legends.Select(l => l.Species).Distinct().Count() == RiftTable.Legends.Length, "a species twice");
        var lines = RiftTable.Legends.SelectMany(l => l.Lines).Concat(RiftTable.ParadoxLines).Distinct().ToList();
        Check(RiftTable.Paradox.Length == 14 && RiftTable.Paradox.All(s => RiftRules.Legend(s) == null), "the Paradox Pokemon");
        Check(RiftTable.Legends.Count(l => l.Lines == RiftTable.ParadoxLines) == 8 && RiftTable.Legends.Count(l => l.Lines == RiftTable.BeastLines) == 10
            && lines.Count == 69 - 18 + 4 + 4, "own lines, and those of a kind " + lines.Count);
        foreach (string l in lines) Check(l.Length is > 25 and < 125 && l[^1] is '.' or '!' or '?' && !l.Contains('\''), "line: " + l);
        foreach (string l in RiftTable.ParadoxLines)
            foreach (string word in new[] { "future", " past", "ancient", "time" }) Check(!l.Contains(word), "a Paradox line says " + word);
        // The same tear, the same line; all four come up.
        var got = Enumerable.Range(0, 200).Select(i => RiftRules.Hint(new Rift { Zone = 350 + i % 60, X = i * 7, Y = i * 3, Species = 987, IVs = 5 })).ToList();
        Check(got.Distinct().Count() == 4 && got.GroupBy(l => l).All(g => g.Count() > 25), "all four lines");
        Check(RiftRules.Hint(new Rift { Zone = 365, X = 439, Y = 720, Species = 793 }) == RiftRules.Hint(new Rift { Zone = 365, X = 439, Y = 720, Species = 793, Open = true, IVs = 3, Legend = true }), "one line for one tear");
        Check(RiftTable.StrongLines.Length == RiftTable.StrongIVWeights.Length, "a line for each strength");
        Check(RiftTable.PerDay.Contains(RiftTable.PerDayDefault), "default per day");
        Check(RiftTable.KeyItem is > 2560 and < 3000, "the save holds 3000 items");
        Check(RiftSpots.All.Distinct().Count() == RiftSpots.All.Length, "a spot twice");
        Check(RiftSpots.All.Select(s => s.Zone).Distinct().Count() > 2 * RiftTable.PerDay.Max(), "zones enough for the biggest number");
    }

    static RiftSet.Pool Small() => new RiftSet.Pool
    {
        Legends = Enumerable.Range(1007, 30).Select(s => (s, 0)).ToList(),
        Strong = Enumerable.Range(1, 200).Select(s => (s, 0)).ToList(),
    };

    static List<RiftSpot> Spots()
    {
        var all = new List<RiftSpot>();
        for (int z = 0; z < 25; z++) for (int i = 0; i < 3; i++) all.Add(new RiftSpot(100 + z, z % 5 * 100 + i, z / 5 * 100 - 50));
        return all;
    }

    static void Pool()
    {
        var pool = RiftRules.Pool(1025, (s, f) => s != 494 && f < 2, s => s % 2 == 0, s => s == 151, (s, f) => s < 500 ? 480 : 479);
        Check(pool.Legends.Count == 68 && !pool.Legends.Contains((494, 0)), "only legends that exist");
        Check(pool.Strong.Contains((149, 0)) && !pool.Strong.Contains((148, 0)) && !pool.Strong.Contains((151, 0)) && !pool.Strong.Contains((501, 0)), "strong ones");
        Check(pool.Strong.Contains((26, 1)) && !pool.Strong.Contains((80, 2)) && !pool.Strong.Contains((26, 0)), "regional forms");
        Check(pool.Paradox.Count == 14 && RiftRules.Pool(1025, (s, f) => true, s => false, s => false, (s, f) => 600).Strong.All(p => !RiftRules.Paradox(p.species)), "Paradox Pokemon are a group of their own");
        Check(RiftRules.Pool(1025, (s, f) => s < 900, s => false, s => false, (s, f) => 600).Paradox.Count == 0, "none without them in the import");
    }

    static void Days()
    {
        var spots = Spots(); var pool = Small();
        int legends = 0, all = 0;
        var ivs = new int[7];
        double near = 0;
        for (int seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            var set = new RiftSet();
            Check(set.Update(1000, 6, spots, pool, random) && set.Rifts.Count == 6, "a first set");
            Check(!set.Update(1000, 6, spots, pool, random), "the same day changes nothing");
            Check(set.Rifts.Select(r => r.Zone).Distinct().Count() == 6 && set.Rifts.Select(r => r.Species).Distinct().Count() == 6, "one per zone, no Pokemon twice");
            near += set.Rifts.Min(a => set.Rifts.Where(b => b != a).Min(b => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2))));
            foreach (var r in set.Rifts)
            {
                all++;
                if (r.Legend) { legends++; Check(r.IVs == RiftTable.LegendIVs && r.Species >= 1000 && RiftRules.Level(r) == RiftTable.LegendLevel, "a legend"); }
                else { ivs[r.IVs]++; Check(RiftRules.Hint(r) == RiftTable.StrongLines[r.IVs - 4] && RiftRules.Level(r) == RiftTable.StrongLevel, "a strong one"); }
            }
            // An open tear stays over the day change and counts.
            var open = set.Rifts[seed % 6];
            open.Open = true;
            var closed = set.Rifts.Where(r => !r.Open).ToList();
            Check(set.Update(1001, 6, spots, pool, random) && set.Rifts.Count == 6 && set.Rifts.Contains(open) && !closed.Any(set.Rifts.Contains), "a new day");
            var kept = set.Rifts.ToList();
            set.Update(990, 6, spots, pool, random);
            Check(set.Rifts.SequenceEqual(kept) && set.Day == 990, "the clock put back");
            // Closing one opens another in another zone.
            var gone = set.Rifts[0];
            set.Replace(gone, 6, spots, pool, random);
            Check(set.Rifts.Count == 6 && !set.Rifts.Contains(gone) && set.Rifts[^1].Zone != gone.Zone, "one closes, one opens elsewhere");
            // The option: fewer now, more now; never closes an open one.
            foreach (var r in set.Rifts) r.Open = true;
            set.Update(990, 3, spots, pool, random);
            Check(set.Rifts.Count == 6, "open ones stay when the number goes down");
            foreach (var r in set.Rifts) r.Open = false;
            set.Update(990, 3, spots, pool, random);
            Check(set.Rifts.Count == 3, "three");
            set.Update(990, 12, spots, pool, random);
            Check(set.Rifts.Count == 12, "twelve");
            // Fewer zones than tears.
            var few = new RiftSet();
            few.Update(5, 12, spots.Take(9).ToList(), pool, random);
            Check(few.Rifts.Count == 3, "as many as there are zones");
        }
        // Uncaught ones first, while there are any.
        var first = Small();
        Check(first.UncaughtFirst, "those not caught yet first");
        first.Caught = m => m != 1007;
        int hits = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var set = new RiftSet();
            set.Update(1, 6, spots, first, new Random(seed));
            if (!set.Rifts.Exists(r => r.Legend)) continue;
            hits++;
            Check(set.Rifts.Exists(r => r.Species == 1007) && set.Rifts.Count(r => r.Species == 1007) == 1, "the missing one first, once");
        }
        Check(hits > 120, "sets with a legend");
        first.Caught = m => true;
        var again = new HashSet<int>();
        for (int seed = 0; seed < 300; seed++)
        {
            var set = new RiftSet();
            set.Update(1, 6, spots, first, new Random(seed));
            foreach (var r in set.Rifts) if (r.Legend) again.Add(r.Species);
        }
        Check(again.Count == 30, "all caught: the whole list again, " + again.Count);
        // Paradox Pokemon: one in five of the others, those not caught yet first, strong like the strong ones, their tears stay.
        var mixed = Small();
        mixed.Paradox = RiftTable.Paradox.Select(p => (p, 0)).ToList();
        mixed.Caught = m => m != 995;
        int count = 0, found = 0, legendary = 0;
        for (int seed = 0; seed < 600; seed++)
        {
            var set = new RiftSet();
            set.Update(1, 6, spots, mixed, new Random(seed));
            count += 6;
            legendary += set.Rifts.Count(r => r.Legend);
            var of = set.Rifts.Where(r => RiftRules.Paradox(r.Species)).ToList();
            found += of.Count;
            Check(of.All(r => !r.Legend && r.IVs is >= 4 and <= 6 && RiftRules.Stays(r) && RiftRules.Level(r) == RiftTable.StrongLevel && !RiftTable.StrongLines.Contains(RiftRules.Hint(r))), "a Paradox Pokemon");
            Check(of.Count == 0 || of.Exists(r => r.Species == 995), "the missing Paradox Pokemon first");
            Check(set.Rifts.Where(r => !r.Legend && !RiftRules.Paradox(r.Species)).All(r => !RiftRules.Stays(r)), "a strong one's tear closes");
        }
        Check(100.0 * found / count is > 13 and < 17 && 100.0 * legendary / count is > 22 and < 28, "shares " + found + " " + legendary + " of " + count);
        double share = 100.0 * legends / all;
        Check(share is > 21 and < 29, "share of legends " + share);
        Check(ivs[4] > ivs[5] && ivs[5] > ivs[6] && ivs[6] > 0, "strengths");
        Check(near / 400 > 100, "spread out " + near / 400);
    }

    static void File()
    {
        var set = new RiftSet();
        set.Update(739000, 9, Spots(), Small(), new Random(5));
        set.Rifts[2].Open = true;
        set.Rifts[3].X = -300;
        set.Given.Add(646); set.Given.Add(800);
        var body = new List<byte> { 1, 2, 3 };
        set.Write(body);
        body.AddRange(new byte[] { 9, 9 });
        var back = RiftSet.Read(body.ToArray(), 0, body.Count);
        Check(back.Day == set.Day && back.Rifts.Count == 9 && back.Given.SetEquals(set.Given), "read back");
        for (int i = 0; i < 9; i++) Check(back.Rifts[i].Same(set.Rifts[i]) && back.Rifts[i].Open == set.Rifts[i].Open, "tear " + i);
        for (int cut = 0; cut < body.Count - 2; cut++) Check(RiftSet.Read(body.ToArray(), 0, cut).Empty, "a cut file is no set: " + cut);
        Check(RiftSet.Read(new byte[500], 0, 500).Empty && RiftSet.Read(null, 0, 0).Empty, "no section");
        Check(back.Check(Spots(), (s, f) => s != back.Rifts[0].Species) && back.Rifts.Count == 7, "what cannot be shown goes");
    }
}
