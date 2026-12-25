// PC platform layer: Luminescent-style balance for the species rows Luminescent does not have.
using System;
using System.Collections.Generic;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string,object>;

namespace PcConvert
{
    internal sealed partial class NatDexTables
    {
        /// <summary>The rows this import filled from an official title: species Luminescent only holds a placeholder for, species
        /// past its limit and forms it has no row for.</summary>
        internal readonly HashSet<(int species,int form)> Filled = new();

        // Stats that are the species' design get no buff: Ditto, Smeargle, Shedinja, Wobbuffet, Wynaut, Wishiwashi.
        static readonly HashSet<int> StatExempt = new() { 132, 235, 292, 202, 360, 746 };

        // Forms whose catch rate and total read as ordinary but that stand for something stronger (both are left
        // out"): Terapagos's Normal form is the legendary's own base form, and Palafin's Zero form is the base it transforms
        // from into Hero form in battle.
        static readonly HashSet<(int species,int form)> StatExemptForms = new() { (1024,0), (964,0) };

        /// <summary>Whether a row gets the stat buff: a final evolution, not exempt, not legendary (catch rate above 3, official
        /// total under 580).</summary>
        internal static bool GetsBuff(int s,int f,int rate,int total,bool? evolves) =>
            evolves == false && !StatExempt.Contains(s) && !StatExemptForms.Contains((s,f)) && rate > 3 && total < 580;

        // Our own ability and second-type picks in Luminescent's style (abilities 1-3, types 1-2), for rows Luminescent does not
        // have. Only ids: our decisions, no game data.
        static readonly (int species,int form,int a1,int a2,int a3,int t1,int t2)[] Picks = {
            (59,2,22,18,69,9,5), (101,2,43,106,229,12,11), (414,1,110,68,175,6,2), (414,2,110,68,175,6,2), (493,18,121,121,121,0,0),
            (549,2,34,55,216,11,1), (664,1,19,14,219,6,6), (664,2,19,14,219,6,6), (664,3,19,14,219,6,6), (664,4,19,14,219,6,6),
            (664,5,19,14,219,6,6), (664,6,19,14,219,6,6), (664,7,19,14,219,6,6), (664,8,19,14,219,6,6), (664,9,19,14,219,6,6),
            (664,10,19,14,219,6,6), (664,11,19,14,219,6,6), (664,12,19,14,219,6,6), (664,13,19,14,219,6,6), (664,14,19,14,219,6,6),
            (664,15,19,14,219,6,6), (664,16,19,14,219,6,6), (664,17,19,14,219,6,6), (664,18,19,14,219,6,6), (664,19,19,14,219,6,6),
            (665,1,61,61,132,6,6), (665,2,61,61,132,6,6), (665,3,61,61,132,6,6), (665,4,61,61,132,6,6), (665,5,61,61,132,6,6),
            (665,6,61,61,132,6,6), (665,7,61,61,132,6,6), (665,8,61,61,132,6,6), (665,9,61,61,132,6,6), (665,10,61,61,132,6,6),
            (665,11,61,61,132,6,6), (665,12,61,61,132,6,6), (665,13,61,61,132,6,6), (665,14,61,61,132,6,6), (665,15,61,61,132,6,6),
            (665,16,61,61,132,6,6), (665,17,61,61,132,6,6), (665,18,61,61,132,6,6), (665,19,61,61,132,6,6), (713,2,173,115,5,14,5),
            (900,1,68,125,292,6,5), (901,1,300,300,300,4,0), (906,0,168,65,229,11,11), (907,0,168,65,229,11,11),
            (908,0,168,65,229,11,16), (909,0,109,66,70,9,9), (910,0,109,66,70,9,9), (911,0,109,66,70,9,7), (912,0,153,67,2,10,10),
            (913,0,153,67,2,10,10), (914,0,153,67,2,10,1), (915,0,165,82,47,0,0), (916,0,268,82,47,0,0), (916,1,165,82,47,0,0),
            (917,0,15,198,158,6,6), (918,0,15,198,158,6,6), (919,0,68,110,3,6,6), (920,0,68,110,3,6,16), (921,0,10,30,89,12,12),
            (922,0,10,30,89,12,1), (923,0,10,30,89,12,1), (924,0,101,53,20,0,0), (925,0,132,92,101,0,0), (925,1,132,92,101,0,0),
            (926,0,20,20,103,17,17), (927,0,273,273,165,17,17), (928,0,48,139,247,11,0), (929,0,48,139,247,11,0),
            (930,0,269,139,247,11,0), (931,0,22,55,62,0,2), (931,1,22,55,62,0,2), (931,2,22,55,125,0,2), (931,3,22,55,125,0,2),
            (932,0,272,5,29,5,5), (933,0,272,5,29,5,5), (934,0,272,5,29,5,5), (935,0,18,18,49,9,9), (936,0,18,133,98,9,13),
            (937,0,18,133,292,9,7), (938,0,20,9,11,12,12), (939,0,280,9,11,12,10), (940,0,277,10,172,12,2), (941,0,277,10,172,12,2),
            (942,0,22,50,173,16,16), (943,0,22,275,173,16,16), (944,0,84,124,158,3,0), (945,0,84,143,158,3,0),
            (946,0,274,151,146,11,7), (947,0,274,151,146,11,7), (948,0,298,27,144,4,11), (949,0,298,27,144,4,11),
            (950,0,271,181,144,5,5), (951,0,34,70,103,11,11), (952,0,34,70,141,11,9), (953,0,14,14,61,6,6), (954,0,28,140,98,6,13),
            (955,0,107,219,3,13,13), (956,0,290,219,3,13,2), (960,0,183,8,71,10,10), (961,0,183,8,71,10,10), (962,0,84,51,276,2,16),
            (963,0,41,41,41,10,10), (964,0,278,278,278,10,10), (964,1,278,278,278,10,10), (965,0,142,78,112,8,3),
            (966,0,142,78,111,8,3), (967,0,61,61,144,15,0), (968,0,297,8,159,8,4), (969,0,295,295,212,5,3), (970,0,295,295,212,5,3),
            (971,0,53,275,218,7,7), (972,0,146,275,218,7,7), (973,0,113,120,294,2,1), (974,0,47,202,125,14,14),
            (975,0,47,202,125,14,14), (976,0,104,105,292,10,13), (977,0,109,12,41,10,15), (978,0,279,279,114,15,10),
            (978,1,279,279,114,15,10), (978,2,279,279,114,15,10), (979,0,72,89,128,1,7), (980,0,38,11,109,3,4),
            (981,0,291,296,157,0,13), (982,0,32,155,61,0,0), (982,1,32,155,61,0,0), (983,0,128,293,292,16,8), (984,0,281,281,281,4,1),
            (985,0,281,281,281,17,13), (986,0,281,281,281,11,16), (987,0,281,281,281,7,17), (988,0,281,281,281,6,1),
            (989,0,281,281,281,12,4), (990,0,282,282,282,4,8), (991,0,282,282,282,14,10), (992,0,282,282,282,1,12),
            (993,0,282,282,282,16,2), (994,0,282,282,282,9,3), (995,0,282,282,282,5,12), (996,0,270,115,117,15,14),
            (997,0,270,115,117,15,14), (998,0,270,115,117,15,14), (999,0,155,155,155,7,7), (999,1,50,50,50,7,7),
            (1000,0,283,283,283,8,7), (1001,0,286,286,286,16,11), (1002,0,285,285,285,16,14), (1003,0,284,284,284,16,4),
            (1004,0,287,287,287,16,9), (1005,0,281,281,281,15,16), (1006,0,282,282,282,17,1), (1007,0,288,288,288,1,15),
            (1007,1,288,288,288,1,15), (1007,2,288,288,288,1,15), (1007,3,288,288,288,1,15), (1007,4,288,288,288,1,15),
            (1008,0,289,289,289,12,15), (1008,1,289,289,289,12,15), (1008,2,289,289,289,12,15), (1008,3,289,289,289,12,15),
            (1008,4,289,289,289,12,15), (1009,0,281,281,281,10,15), (1010,0,282,282,282,11,13), (1011,0,306,144,60,11,15),
            (1012,0,299,205,85,11,7), (1012,1,299,205,85,11,7), (1013,0,299,205,85,11,7), (1013,1,299,205,85,11,7),
            (1014,0,305,305,275,3,1), (1015,0,305,305,119,3,13), (1016,0,305,305,101,3,17), (1017,0,128,128,128,11,11),
            (1017,1,11,11,11,11,10), (1017,2,104,104,104,11,9), (1017,3,5,5,5,11,5), (1017,4,301,301,301,11,11),
            (1017,5,303,303,303,11,10), (1017,6,302,302,302,11,9), (1017,7,304,304,304,11,5), (1018,0,192,5,242,8,15),
            (1019,0,306,144,60,11,15), (1020,0,281,281,281,9,15), (1021,0,281,281,281,12,15), (1022,0,282,282,282,5,13),
            (1023,0,282,282,282,8,13), (1024,0,307,307,307,0,0), (1024,1,308,308,308,0,0), (1024,2,309,309,309,0,0),
            (1025,0,310,310,310,3,7),
        };

        // Luminescent's balance, as rules, for the rows it does not have (Luminescent's own
        // rows keep its values). Stats: a final evolution that is not legendary (catch rate above 3, official total under 580)
        // gains 0.7 x (470 - total), in 5s, 45 % to its better attacking stat (a tie splits it), 30 % Speed, 10 % HP, 7.5 % each
        // defence, each stat at most 255; pre-evolutions, legendaries and the exempt species keep the official stats. A form
        // with no evolution record of its own follows its base form's. Abilities and types: our picks, where the game has the
        // ability (else the slot keeps its value). Returns one line per change for the report.
        internal List<string> Balance(Row moves = null)
        {
            var log = new List<string>();
            var waza = moves==null ? null : ((List<object>)moves["Waza"]).Cast<Row>()
                .Where(w=>N(w,"isValid")!=0).GroupBy(w=>N(w,"wazaNo")).ToDictionary(g=>g.Key,g=>g.Last());
            var picks = Picks.ToDictionary(p=>(p.species,p.form));
            foreach (var (s,f) in Filled.OrderBy(k=>k.species).ThenBy(k=>k.form))
            {
                int i = Index(s,f);
                if (i < 0 || N(Personal(i),"monsno") != s) continue;
                var r = Personal(i);
                var official = Stats.Select(k=>N(r,k)).ToArray();
                int total = official.Sum();
                bool? evolves = Evolves(s,f);
                if (StatExemptForms.Contains((s,f)) && evolves == false)
                    log.Add($"#{s}/{f} stats: kept (left out: a legendary's base form or a transformation's base)");
                if (GetsBuff(s,f,N(r,"get_rate"),total,evolves))
                {
                    var buffed = Buff(official);
                    if (!buffed.SequenceEqual(official))
                    {
                        for (int j=0; j<6; j++) r[Stats[j]] = buffed[j];
                        log.Add($"#{s}/{f} stats: {string.Join(" ",official)} -> {string.Join(" ",buffed)} (final evolution, total {total})");
                    }
                }
                if (waza != null) Additions(s,f,i,r,waza,log);
                if (!picks.TryGetValue((s,f),out var p)) continue;
                var keys = new[]{"tokusei1","tokusei2","tokusei3","type1","type2"};
                var want = new[]{p.a1,p.a2,p.a3,p.t1,p.t2};
                var before = keys.Select(k=>N(r,k)).ToArray();
                for (int j=0; j<5; j++)
                    if (j >= 3 || Available(want[j])) r[keys[j]] = want[j];
                var after = keys.Select(k=>N(r,k)).ToArray();
                if (!after.SequenceEqual(before))
                    log.Add($"#{s}/{f} picks: abilities {string.Join(" ",before.Take(3))} -> {string.Join(" ",after.Take(3))}, types "
                        + $"{string.Join(" ",before.Skip(3))} -> {string.Join(" ",after.Skip(3))}"
                        + (want.Take(3).Any(a=>!Available(a)) ? " (an ability the game lacks kept its slot)" : ""));
            }
            return log;
        }

        // Setup moves by side: physical, special, then side-neutral; never the other side's boost.
        static readonly int[] PhysicalSetup = { 14, 339, 349, 489, 508 }, SpecialSetup = { 417, 347, 483 }, NeutralSetup = { 97, 504, 334, 133 };

        // Luminescent-style level-up additions: from the species' own TM list (Violet's for the
        // form, else its base form's), moves the game has: the 2 strongest same-type attacks of its better attacking side
        // (power up to 120), 2 coverage attacks of other types (60-120, one per type), 1 setup move of its side (else a
        // side-neutral one), spread across the list's levels. Same type means the official types (before the picks).
        // Every move of the list is a candidate by these rules alone; Shed Tail (880, in Sceptile's, Cyclizar's and Orthworm's
        // lists) is no longer left out now that it works (Gen9Moves.ShedTail), and as a status move outside the setup lists
        // it is never picked.
        void Additions(int s,int f,int i,Row r,Dictionary<int,Row> waza,List<string> log)
        {
            if (!Violet.TryGetValue((s,f),out var v) && !Violet.TryGetValue((s,0),out v)) return;
            var learn = (Row)tables[2][i];
            var ar = ((System.Collections.IEnumerable)learn["ar"]).Cast<object>().Select(Convert.ToInt32).ToList();
            var list = Enumerable.Range(0,ar.Count/2).Select(k=>(level:ar[2*k],move:ar[2*k+1])).ToList();
            var have = list.Select(x=>x.move).ToHashSet();
            var types = new HashSet<int>{ N(r,"type1"), N(r,"type2") };
            int side = N(r,"basic_atk") >= N(r,"basic_spatk") ? 1 : 2;
            var tm = Words(v,24).Select(m=>(int)m).Where(m=>m > 0 && m <= maxMove && !have.Contains(m) && waza.ContainsKey(m))
                .Distinct().ToList();
            int Type(int m) => N(waza[m],"type");
            int Power(int m) => N(waza[m],"power");
            bool Side(int m) => N(waza[m],"damageType") == side;
            var adds = tm.Where(m=>Side(m) && types.Contains(Type(m)) && Power(m) <= 120).OrderByDescending(Power).Take(2).ToList();
            var seen = new HashSet<int>(types);
            int coverage = 0;
            foreach (int m in tm.Where(m=>Side(m) && !types.Contains(Type(m)) && Power(m) is >= 60 and <= 120).OrderByDescending(Power))
                if (coverage < 2 && seen.Add(Type(m))) { adds.Add(m); coverage++; }
            var setup = tm.Where(m=>(side == 1 ? PhysicalSetup : SpecialSetup).Contains(m)).ToList();
            if (setup.Count == 0) setup = tm.Where(m=>NeutralSetup.Contains(m)).ToList();
            if (setup.Count > 0) adds.Add(setup[0]);
            if (adds.Count == 0) return;
            int top = list.Select(x=>x.level).DefaultIfEmpty(0).Append(30).Max();
            for (int k=0; k<adds.Count; k++)
                list.Add((Math.Max(1,(int)Math.Round(top * (k+1) / (double)(adds.Count+1), MidpointRounding.ToEven)),adds[k]));
            list = list.OrderBy(x=>x.level).ThenBy(x=>x.move).ToList();
            learn["ar"] = list.SelectMany(x=>new object[]{x.level,x.move}).ToList();
            log.Add($"#{s}/{f} level-up additions: {string.Join(" ",adds)}");
        }

        // Whether a species form evolves, from Violet's own record; a form without one follows its base form; null: unknown.
        bool? Evolves(int s,int f)
        {
            if (Violet.TryGetValue((s,f),out var v)) return Routes(v).Any();
            if (f > 0) return Evolves(s,0);
            return null;
        }

        internal static int[] Buff(int[] stats)
        {
            int delta = (int)Math.Round(Math.Max(0.0, 0.7 * (470 - stats.Sum())) / 5, MidpointRounding.ToEven) * 5;
            if (delta == 0) return stats;
            const int hp = 0, atk = 1, def = 2, spa = 3, spd = 4, spe = 5;
            var w = new double[6];
            if (stats[atk] == stats[spa]) w[atk] = w[spa] = .225;
            else w[stats[atk] > stats[spa] ? atk : spa] = .45;
            w[spe] = .30; w[hp] = .10; w[def] = .075; w[spd] = .075;
            var add = w.Select(x=>(int)Math.Round(delta * x / 5, MidpointRounding.ToEven) * 5).ToArray();
            int most = Enumerable.Range(0,6).OrderByDescending(j=>w[j]).ThenBy(j=>j).First();
            add[most] += delta - add.Sum();
            return Enumerable.Range(0,6).Select(j=>Math.Min(255, stats[j] + add[j])).ToArray();
        }
    }
}
