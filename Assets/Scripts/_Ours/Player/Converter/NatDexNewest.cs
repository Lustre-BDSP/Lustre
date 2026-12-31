// PC platform layer: the newest official values for Luminescent's own species rows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string,object>;

namespace PcConvert
{
    // One species row of an older official title, in BDSP's orders (stats HP Atk Def SpA SpD Spe; types; three abilities;
    // level-up as (level, move)).
    internal sealed class OfficialRow
    {
        internal int[] Stats, Types, Abilities;
        internal List<(int level,int move)> LevelUp;
        // Sword/Shield only: the moves this row learns by TM or TR, and the game's whole TM/TR move list (null elsewhere).
        internal HashSet<int> Machines;
        internal int[] MachineMoves;
        // Sword/Shield only: height (cm) and weight (hg), BDSP's units.
        internal int Height, Weight;

        // Vanilla BDSP's Pml/personal_masterdatas (the folder holding AssetAssistant: the dump's romfs/Data/StreamingAssets or
        // the converted data root): every species and form it has.
        internal static Dictionary<(int species,int form),OfficialRow> Bdsp(string folder) => Bdsp(Tables(folder));

        // The lists of vanilla BDSP's Pml/personal_masterdatas by field name (Personal, WazaOboe, Waza, Evolve...); empty when absent.
        internal static Dictionary<string,List<object>> Tables(string folder)
        {
            var lists = new Dictionary<string,List<object>>();
            string path = folder==null ? null : Path.Combine(folder,"AssetAssistant","Pml","personal_masterdatas");
            if (path==null || !File.Exists(path)) return lists;
            var bundle = UnityFs.Read(File.ReadAllBytes(path));
            foreach (var e in bundle.Entries)
            {
                if (e.IsStream || !SerializedFile.LooksSerialized(e.Data)) continue;
                var file = SerializedFile.Read(e.Data,e.Name);
                foreach (var o in file.Objects.Values)
                {
                    if (o.ClassId!=114 || o.Type.Tree==null) continue;
                    foreach (var p in TypeValue.ReadObject(o))
                        if (p.Value is List<object> list && p.Key is "Personal" or "WazaOboe" or "Waza" or "WazaMachine" or "Evolve") lists[p.Key] = list;
                }
            }
            return lists;
        }

        internal static Dictionary<(int species,int form),OfficialRow> Bdsp(Dictionary<string,List<object>> lists)
        {
            var result = new Dictionary<(int,int),OfficialRow>();
            var personal = lists.GetValueOrDefault("Personal");
            var learn = lists.GetValueOrDefault("WazaOboe");
            if (personal==null) return result;
            var moves = learn?.Cast<Row>().ToDictionary(r=>NatDexTables.N(r,"id"),r=>((System.Collections.IList)r["ar"]).Cast<object>().Select(Convert.ToInt32).ToList());
            OfficialRow Make(Row r)
            {
                var ar = moves!=null && moves.TryGetValue(NatDexTables.N(r,"id"),out var a) ? a : new List<int>();
                return new OfficialRow {
                    Stats = NatDexTables.Stats.Select(k=>NatDexTables.N(r,k)).ToArray(),
                    Types = new[]{NatDexTables.N(r,"type1"),NatDexTables.N(r,"type2")},
                    Abilities = new[]{NatDexTables.N(r,"tokusei1"),NatDexTables.N(r,"tokusei2"),NatDexTables.N(r,"tokusei3")},
                    LevelUp = Enumerable.Range(0,ar.Count/2).Select(i=>(ar[2*i],ar[2*i+1])).ToList()
                };
            }
            foreach (Row r in personal)
            {
                int s = NatDexTables.N(r,"monsno");
                if (s<=0 || NatDexTables.N(r,"id")!=s) continue;
                result[(s,0)] = Make(r);
                for (int f=1; f<NatDexTables.N(r,"form_max"); f++)
                {
                    int i = NatDexTables.N(r,"form_index")+f-1;
                    if (i>0 && i<personal.Count && NatDexTables.N((Row)personal[i],"monsno")==s) result[(s,SourceForms.Own(s,f))] = Make((Row)personal[i]);
                }
            }
            return result;
        }

        // Sword/Shield romfs/bin/pml/item/item.dat: u16 item count N at 0 and machine count at 6 (200: TM00-99, TR00-99); after a
        // 0x44-byte header and N u16 (the item order) the machines follow as (item, move) u16 pairs. Their moves in order; null
        // when the file is not laid out so.
        internal static int[] ShieldMachines(byte[] item)
        {
            if (item==null || item.Length<0x44) return null;
            int items = BitConverter.ToUInt16(item,0), count = BitConverter.ToUInt16(item,6), at = 0x44+2*items;
            if (count!=200 || at+4*count>item.Length) return null;
            var moves = Enumerable.Range(0,count).Select(k=>(int)BitConverter.ToUInt16(item,at+4*k+2)).ToArray();
            return moves.All(m=>m is >0 and <1000) && moves.Distinct().Count()==count ? moves : null;
        }

        // Sword/Shield romfs/bin/pml/personal/personal_total.bin (0xB0-byte records: stats HP Atk Def Spe SpA SpD, types 6-7,
        // abilities 0x18, form block 0x1E, form count 0x20, in the game: bit 6 of 0x21,
        // height 0x24, weight 0x26) and waza_oboe/wazaoboe_total.bin ((move,
        // level) s16 pairs to -1, one record per personal index). Species 1-898 and their forms.
        internal static Dictionary<(int species,int form),OfficialRow> Shield(string root)
        {
            var result = new Dictionary<(int,int),OfficialRow>();
            string pml = root==null ? null : Path.Combine(root,"romfs","bin","pml");
            if (pml==null || !File.Exists(Path.Combine(pml,"personal","personal_total.bin"))) return result;
            var p = File.ReadAllBytes(Path.Combine(pml,"personal","personal_total.bin"));
            var w = File.ReadAllBytes(Path.Combine(pml,"waza_oboe","wazaoboe_total.bin"));
            string itemFile = Path.Combine(pml,"item","item.dat");
            int[] machineMoves = File.Exists(itemFile) ? ShieldMachines(File.ReadAllBytes(itemFile)) : null;
            int count = p.Length/0xB0;
            if (count<811 || w.Length%count!=0) throw new InvalidDataException("Unexpected Sword/Shield personal data");
            int size = w.Length/count;
            OfficialRow Make(int i)
            {
                int at = i*0xB0;
                var levels = new List<(int,int)>();
                for (int k=i*size; k+3<(i+1)*size; k+=4)
                {
                    int move = BitConverter.ToInt16(w,k);
                    if (move==-1) break;
                    levels.Add((BitConverter.ToInt16(w,k+2),move));
                }
                return new OfficialRow {
                    Stats = new int[]{p[at],p[at+1],p[at+2],p[at+4],p[at+5],p[at+3]},
                    Types = new int[]{p[at+6],p[at+7]},
                    Abilities = new int[]{BitConverter.ToUInt16(p,at+0x18),BitConverter.ToUInt16(p,at+0x1A),BitConverter.ToUInt16(p,at+0x1C)},
                    LevelUp = levels,
                    Height = BitConverter.ToUInt16(p,at+0x24), Weight = BitConverter.ToUInt16(p,at+0x26),
                    MachineMoves = machineMoves,
                    // TM bits at 0x28 and TR bits at 0x3C, 100 each, in the order of the item data's machine list
                    Machines = machineMoves==null ? null : Enumerable.Range(0,machineMoves.Length)
                        .Where(k=>((p[at+(k<100 ? 0x28 : 0x3C)+(k%100>>3)]>>(k%100&7))&1)!=0).Select(k=>machineMoves[k]).ToHashSet()
                };
            }
            bool Present(int i) => ((p[i*0xB0+0x21]>>6)&1)!=0 && p[i*0xB0]!=0;
            // The rows of forms follow the last species. A game before the expansion can end before 898: its rows there are forms of others.
            int last = Math.Min(898,Enumerable.Range(1,898).Select(s=>(int)BitConverter.ToUInt16(p,s*0xB0+0x1E)).Where(i=>i>0).DefaultIfEmpty(count).Min()-1);
            for (int s=1; s<=last; s++)
            {
                if (Present(s)) result[(s,0)] = Make(s);
                int forms = p[s*0xB0+0x20], start = BitConverter.ToUInt16(p,s*0xB0+0x1E);
                if (forms>1 && start>0)
                    for (int f=1; f<forms && start+f-1<count; f++)
                        if (Present(start+f-1)) result[(s,SourceForms.Own(s,f))] = Make(start+f-1);
            }
            return result;
        }
    }

    internal sealed partial class NatDexTables
    {
        static IEnumerable<string> Copied => Stats.Concat(new[]{"type1","type2","tokusei1","tokusei2","tokusei3"});
        static bool Same(OfficialRow a,OfficialRow b) =>
            a.Stats.SequenceEqual(b.Stats) && a.Types.SequenceEqual(b.Types) && a.Abilities.SequenceEqual(b.Abilities);

        // The newest values win, and Luminescent's own changes stay. For each of Luminescent's own species rows
        // (not its placeholders, which Fill rewrites from Violet): the newest title's row is Z-A's where Z-A has it, else
        // Violet's (Violet's alone for the level-up list: Z-A has no turn-based movesets). Stats go per
        // stat: a stat Luminescent left at an older official value (vanilla BDSP, Sword/Shield, or Violet's under Z-A)
        // takes the newest; a stat it changed keeps its value. Types, abilities and the level-up list go per group: the group
        // equal to an older official title's takes the newest; otherwise it is Luminescent's change and stays. A group whose
        // newest value the game cannot run yet (a Gen 9 ability) stays as it is. Returns one line per change for the report.
        internal List<string> Newest(params Dictionary<(int species,int form),OfficialRow>[] older)
        {
            var log = new List<string>();
            // Luminescent's Basculin, before anything below changes it
            var basculin = original>=902 ? Copied.Select(k=>N(Personal(550),k)).ToArray() : null;
            for (int s=1; s<=original; s++)
            {
                if (N(Personal(s),"gra_no")!=s) continue;
                var own = Copied.Select(k=>N(Personal(s),k)).ToArray();       // Luminescent's base row, before it takes anything below
                for (int f=0; f<Math.Max(1,N(Personal(s),"form_max")); f++)
                {
                    int i = Index(s,f);
                    if (i<0 || N(Personal(i),"monsno")!=s) continue;
                    bool hasViolet = Violet.TryGetValue((s,f),out var v), hasZa = za.TryGetValue((s,f),out var z);
                    if (!hasViolet && !hasZa) continue;
                    var r = Personal(i);
                    if (s==902 && f==0 && hasViolet)
                    {
                        string slip = StillBasculin(r,basculin,Official(v,5));
                        if (slip!=null) log.Add($"#{s}/{f} {slip} still Basculin's in Luminescent, now Violet's");
                    }
                    var olds = older.Select(o=>o.GetValueOrDefault((s,f))).Where(o=>o!=null).ToList();
                    if (hasZa && hasViolet) olds.Add(Official(v,5));
                    if (olds.Count==0)
                    {
                        // A form no older title has (Paldean Tauros and Wooper, female Basculegion): Luminescent's row is a plain copy of
                        // the base's, never filled in, not a change of its own. Violet's row, moves and evolutions take its place.
                        if (f>0 && hasViolet && Violet.TryGetValue((s,0),out var first) && Copied.Select(k=>N(r,k)).SequenceEqual(own)
                            && !Same(Official(v,5),Official(first,5)))
                        {
                            int stage = N(r,"egg_monsno"), egg = N(r,"egg_formno");
                            Fill(s,f,v);
                            if (stage!=s) r["egg_formno"] = egg;        // (the form of its first stage: White-Striped Basculin)
                            Filled.Add((s,f));
                            log.Add($"#{s}/{f}: Luminescent's row copies the base form; filled from Violet");
                        }
                        continue;
                    }
                    var newest = hasZa ? Official(z,3) : Official(v,5);
                    string title = hasZa ? "Z-A" : "Violet";
                    var lumiStats = Stats.Select(k=>N(r,k)).ToArray();
                    var took = new List<string>();
                    for (int j=0; j<6; j++)
                        if (lumiStats[j]!=newest.Stats[j] && olds.Any(o=>o.Stats[j]==lumiStats[j]))
                        {
                            r[Stats[j]] = newest.Stats[j];
                            took.Add($"{Stats[j]} {lumiStats[j]}->{newest.Stats[j]}");
                        }
                    if (took.Count>0) log.Add($"#{s}/{f} stats: {string.Join(", ",took)} ({title})");
                    void Group(string name,string[] keys,int[] value,Func<OfficialRow,int[]> old,bool usable=true)
                    {
                        var lumi = keys.Select(k=>N(r,k)).ToArray();
                        if (lumi.SequenceEqual(value) || !olds.Any(o=>old(o).SequenceEqual(lumi))) return;
                        if (!usable) { log.Add($"#{s}/{f} {name}: kept {string.Join(" ",lumi)} ({title}'s {string.Join(" ",value)} needs abilities the game lacks)"); return; }
                        for (int k=0; k<keys.Length; k++) r[keys[k]] = value[k];
                        log.Add($"#{s}/{f} {name}: {string.Join(" ",lumi)} -> {string.Join(" ",value)} ({title})");
                    }
                    Group("types",new[]{"type1","type2"},newest.Types,o=>o.Types);
                    Group("abilities",new[]{"tokusei1","tokusei2","tokusei3"},newest.Abilities,o=>o.Abilities,newest.Abilities.All(Available));
                    if (!hasViolet) continue;
                    // The level-up list, as a set of (level, move): Violet's as Fill reads it (moves the game lacks left out).
                    var learn = (Row)tables[2][i];
                    var ar = ((System.Collections.IEnumerable)learn["ar"]).Cast<object>().Select(Convert.ToInt32).ToList();
                    var lumiMoves = Enumerable.Range(0,ar.Count/2).Select(k=>(ar[2*k],ar[2*k+1])).ToList();
                    var violetMoves = LevelUp(v);
                    if (violetMoves.Count>0 && !Same(lumiMoves,violetMoves) && olds.Any(o=>o.LevelUp!=null && Same(o.LevelUp,lumiMoves)))
                    {
                        learn["ar"] = violetMoves.SelectMany(x=>new object[]{x.level,x.move}).ToList();
                        log.Add($"#{s}/{f} level-up: {lumiMoves.Count} moves -> Violet's {violetMoves.Count}");
                    }
                }
                Cosmetic(s,older,log);
            }
            return log;
        }

        // TMs 101-104. Luminescent 2.2F moved Work Up, Charge Beam, Bulldoze and Pluck from TMs
        // 10/57/83/88 to TMs 101-104 but gave none of its own species those bits. Each of its own species and forms takes each
        // such TM's bit from the newest title that has the species (that form, else any form only when no title has it) and
        // teaches the move by TM at all: Z-A (TM list, personal field 22), then Violet (field 24), then Sword/Shield (TMs and TRs:
        // the item data's machine list, personal TM/TR bits), then vanilla BDSP (its TM bits). Only TM
        // and TR lists count: Z-A and Violet have no move tutors, and Sword/Shield's tutors are not machines. A bit Luminescent
        // set stays. Returns one line per TM for the report, and one per species whose bit Sword/Shield decided otherwise than
        // the title after it would have.
        internal List<string> NewestMachines(Dictionary<string,List<object>> vanilla,Dictionary<(int species,int form),OfficialRow> shield = null)
        {
            shield ??= new();
            var shieldList = shield.Values.Select(o=>o.MachineMoves).FirstOrDefault(m=>m!=null);
            var log = new List<string>();
            if (shield.Count>0 && shieldList==null) log.Add("TMs: Sword/Shield's item data has no machine list in the expected layout; Sword/Shield not counted");
            var moves = machines.Where(p=>p.Value is >=100 and <=103).OrderBy(p=>p.Value).ToList();
            if (moves.Count==0) return log;
            // vanilla BDSP: move -> its TM bit, and each species and form's four TM words
            var oldBit = new Dictionary<int,int>();
            foreach (Row m in vanilla.GetValueOrDefault("WazaMachine") ?? new List<object>())
                if (N(m,"machineNo") is >= 1 and <= 128) oldBit.TryAdd(N(m,"wazaNo"),N(m,"machineNo")-1);
            var oldBits = new Dictionary<(int,int),uint[]>();
            var personal = vanilla.GetValueOrDefault("Personal");
            uint[] Bits(Row r) => Enumerable.Range(1,4).Select(j=>unchecked((uint)Convert.ToInt64(r["machine"+j]))).ToArray();
            if (personal!=null)
                foreach (Row r in personal)
                {
                    int sp = N(r,"monsno");
                    if (sp<=0 || N(r,"id")!=sp) continue;
                    oldBits[(sp,0)] = Bits(r);
                    for (int f=1; f<N(r,"form_max"); f++)
                    {
                        int i = N(r,"form_index")+f-1;
                        if (i>0 && i<personal.Count && N((Row)personal[i],"monsno")==sp) oldBits[(sp,f)] = Bits((Row)personal[i]);
                    }
                }
            static bool Lists(TrinityTable t,int field,int move) => Words(t,field).Contains(move);
            foreach (var (move,bit) in moves)
            {
                // (has the species and form, teaches the move by TM at all, the species learns it)
                bool zaTm = za.Values.Any(t=>Lists(t,22,move)), violetTm = Violet.Values.Any(t=>Lists(t,24,move)), oldTm = oldBit.ContainsKey(move);
                bool shieldTm = shieldList!=null && shieldList.Contains(move);
                IEnumerable<(bool,bool,bool)> Titles((int,int) key)
                {
                    bool inZa = za.TryGetValue(key,out var z), inViolet = Violet.TryGetValue(key,out var v), inOld = oldBits.TryGetValue(key,out var b);
                    bool inShield = shield.TryGetValue(key,out var g) && g.Machines!=null;
                    return new[]{
                        (inZa, zaTm, inZa && Lists(z,22,move)),
                        (inViolet, violetTm, inViolet && Lists(v,24,move)),
                        (inShield, shieldTm, inShield && g.Machines.Contains(move)),
                        (inOld, oldTm, inOld && oldTm && (b[oldBit[move]/32]>>(oldBit[move]%32)&1)!=0)};
                }
                int given = 0, kept = 0;
                var swayed = new List<string>();
                var from = new Dictionary<string,int>();
                for (int s=1; s<=original; s++)
                {
                    if (N(Personal(s),"gra_no")!=s) continue;
                    for (int f=0; f<Math.Max(1,N(Personal(s),"form_max")); f++)
                    {
                        int i = Index(s,f);
                        if (i<0 || N(Personal(i),"monsno")!=s || N(Personal(i),"valid_flag")==0) continue;
                        var r = Personal(i);
                        string key = "machine"+(bit/32+1);
                        uint word = unchecked((uint)Convert.ToInt64(r[key])), mask = 1u<<(bit%32);
                        if ((word&mask)!=0) { kept++; continue; }
                        var titles = Titles((s,f)).ToArray();
                        if (!titles.Any(t=>t.Item1)) titles = Titles((s,0)).ToArray();
                        int title = NewestTeacher(titles);
                        if (title==2)
                        {
                            int after = NewestTeacher(titles.Skip(3).ToArray());
                            bool otherwise = after>=0 && titles[3+after].Item3;
                            if (otherwise!=titles[2].Item3)
                                swayed.Add($"#{s}/{f} {(titles[2].Item3 ? "can" : "cannot")} (BDSP: {(otherwise ? "can" : "cannot")})");
                        }
                        if (title<0 || !titles[title].Item3) continue;
                        r[key] = word|mask;
                        given++;
                        string name = title==0 ? "Z-A" : title==1 ? "Violet" : title==2 ? "Sword/Shield" : "BDSP";
                        from[name] = from.GetValueOrDefault(name)+1;
                    }
                }
                log.Add($"TM{bit+1} (move {move}): {given} of Luminescent's own species and forms can learn it now ("+
                    string.Join(", ",from.OrderBy(p=>p.Key).Select(p=>$"{p.Key} {p.Value}"))+$"){(kept>0 ? $", {kept} had it" : "")}");
                if (swayed.Count>0) log.Add($"TM{bit+1} (move {move}) decided by Sword/Shield against BDSP: {string.Join(", ",swayed)}");
            }
            return log;
        }

        // The title a TM's compatibility comes from: the first (newest) that has the species and teaches the move by TM at all;
        // -1 when none does.
        internal static int NewestTeacher(IList<(bool hasSpecies,bool teachesByTm,bool learns)> titles)
        {
            for (int j=0; j<titles.Count; j++)
                if (titles[j].hasSpecies && titles[j].teachesByTm) return j;
            return -1;
        }

        // A Violet (type field 5) or Z-A (3) personal row's stats (BDSP's order), types and abilities; no level-up list.
        static OfficialRow Official(TrinityTable t,int type) => new OfficialRow {
            Stats = Enumerable.Range(0,6).Select(j=>(int)t.U8(type+17,j)).ToArray(),
            Types = new int[]{t.U8(type),t.U8(type+1)},
            Abilities = Enumerable.Range(type+2,3).Select(j=>(int)t.U16(j)).ToArray()
        };

        // Male Basculegion: Luminescent gave it its own type, size, held items, machines and level-up moves, but left all six stats and the
        // abilities at Basculin's, so evolving gained nothing: a slip, not a rebalance. Each of the two groups takes Violet's values only
        // while it still equals Luminescent's Basculin (basculin: that row in Copied's order); a corrected or changed row stays.
        internal static string StillBasculin(Row r,int[] basculin,OfficialRow violet)
        {
            var took = new List<string>();
            void Group(string name,string[] keys,int[] before,int[] value)
            {
                if (!keys.Select(k=>N(r,k)).SequenceEqual(before) || before.SequenceEqual(value)) return;
                for (int k=0; k<keys.Length; k++) r[keys[k]] = value[k];
                took.Add(name);
            }
            Group("stats",Stats,basculin.Take(6).ToArray(),violet.Stats);
            Group("abilities",new[]{"tokusei1","tokusei2","tokusei3"},basculin.Skip(8).ToArray(),violet.Abilities);
            return took.Count==0 ? null : string.Join(" and ",took);
        }

        // A cosmetic form - one whose official stats, types and abilities all equal its base form's in Violet (else Shield),
        // never judged by name - follows its base form after the step above, Luminescent's edits to the base included
        // - per group (stats, types, abilities, level-up list) the base's values, where the form's own are still an
        // official title's (Luminescent left them alone). An edit Luminescent made on the form itself stays (Sunshine Cherrim's
        // Fire type). Forms that differ officially (Deoxys, Origin, Sky) keep the rule above.
        void Cosmetic(int s,Dictionary<(int species,int form),OfficialRow>[] older,List<string> log)
        {
            var basis = Personal(s);
            var shield = older.Length>1 ? older[1] : null;
            for (int f=1; f<N(basis,"form_max"); f++)
            {
                int i = Index(s,f);
                if (i<0 || N(Personal(i),"monsno")!=s || !IsCosmetic(s,f,shield)) continue;
                var r = Personal(i);
                var olds = older.Select(o=>o.GetValueOrDefault((s,f))).Where(o=>o!=null).ToList();
                bool has = Violet.TryGetValue((s,f),out var v);
                var changed = new List<string>();
                void Follow(string name,string[] keys,Func<OfficialRow,int[]> old,int[] newest)
                {
                    var mine = keys.Select(k=>N(r,k)).ToArray();
                    if (mine.SequenceEqual(keys.Select(k=>N(basis,k)))) return;
                    if (!olds.Any(o=>old(o).SequenceEqual(mine)) && (newest==null || !newest.SequenceEqual(mine))) return;
                    foreach (var k in keys) r[k] = basis[k];
                    changed.Add(name);
                }
                // stats per stat, as above: each stat the form still has at an official value follows the base's
                var official = olds.Select(o=>o.Stats).Concat(has ? new[]{Official(v,5).Stats} : Array.Empty<int[]>())
                    .Concat(za.TryGetValue((s,f),out var zf) ? new[]{Official(zf,3).Stats} : Array.Empty<int[]>()).ToList();
                var stats = new List<string>();
                for (int j=0; j<6; j++)
                    if (N(r,Stats[j])!=N(basis,Stats[j]) && official.Any(o=>o[j]==N(r,Stats[j]))) { r[Stats[j]] = basis[Stats[j]]; stats.Add(Stats[j]); }
                if (stats.Count>0) changed.Add(string.Join(" ",stats));
                Follow("types",new[]{"type1","type2"},o=>o.Types,!has ? null : new int[]{v.U8(5),v.U8(6)});
                Follow("abilities",new[]{"tokusei1","tokusei2","tokusei3"},o=>o.Abilities,
                    !has ? null : Enumerable.Range(7,3).Select(j=>(int)v.U16(j)).ToArray());
                List<(int level,int move)> Moves(int index)
                {
                    var ar = ((System.Collections.IEnumerable)((Row)tables[2][index])["ar"]).Cast<object>().Select(Convert.ToInt32).ToList();
                    return Enumerable.Range(0,ar.Count/2).Select(k=>(ar[2*k],ar[2*k+1])).ToList();
                }
                var own = Moves(i);
                if (!Same(own,Moves(s)) && (olds.Any(o=>Same(o.LevelUp,own)) || has && Same(LevelUp(v),own)))
                {
                    ((Row)tables[2][i])["ar"] = ((System.Collections.IEnumerable)((Row)tables[2][s])["ar"]).Cast<object>().ToList();
                    changed.Add("level-up");
                }
                if (changed.Count>0) log.Add($"#{s}/{f} cosmetic form follows #{s}/0: {string.Join(" ",changed)}");
            }
        }

        bool IsCosmetic(int s,int f,Dictionary<(int species,int form),OfficialRow> shield)
        {
            if (Violet.TryGetValue((s,f),out var v) && Violet.TryGetValue((s,0),out var b))
            {
                int[] Of(TrinityTable t) => Enumerable.Range(0,6).Select(j=>(int)t.U8(22,j))
                    .Concat(new int[]{t.U8(5),t.U8(6)}).Concat(Enumerable.Range(7,3).Select(j=>(int)t.U16(j))).ToArray();
                return Of(v).SequenceEqual(Of(b));
            }
            if (shield!=null && shield.TryGetValue((s,f),out var o) && shield.TryGetValue((s,0),out var ob))
                return o.Stats.SequenceEqual(ob.Stats) && o.Types.SequenceEqual(ob.Types) && o.Abilities.SequenceEqual(ob.Abilities);
            return false;
        }

        // Moves 1-826 under the same rule: where Luminescent's power, accuracy or PP equals vanilla BDSP's and Violet's (a move
        // Violet still has) differs, Violet's replaces it. Only these plain numbers: the effect fields (status, stat changes,
        // flags) are coded differently between the games, and on the user's dumps every difference there is coding, not
        // balance. Accuracy only as a percentage (101 = never misses is coding too).
        internal static List<string> NewestMoves(Row table,List<object> vanilla,TrinityArchive sv)
        {
            var log = new List<string>();
            if (table==null || sv==null || vanilla==null || !sv.Has("avalon/data/waza_array.bin")) return log;
            var moves = (List<object>)table["Waza"];
            var violet = new TrinityTable(sv.Read("avalon/data/waza_array.bin")).Children(0)
                .Where(v=>v.U16(0) is >0 and <NatDexMoves.First && v.U8(1)!=0).ToDictionary(v=>(int)v.U16(0),NatDexMoves.Read);
            for (int id=1; id<NatDexMoves.First && id<moves.Count && id<vanilla.Count; id++)
            {
                if (!violet.TryGetValue(id,out var v)) continue;
                Row r = (Row)moves[id], old = (Row)vanilla[id];
                if (N(r,"wazaNo")!=id || N(old,"wazaNo")!=id) continue;
                foreach (var (key,name) in new[]{("power","power"),("hitPer","accuracy"),("basePP","PP")})
                {
                    int lumi = N(r,key), newest = N(v,key);
                    if (lumi==newest || lumi!=N(old,key) || key=="hitPer" && (newest is <1 or >100 || lumi>100)) continue;
                    r[key] = newest;
                    log.Add($"move {id} {name}: {lumi} -> {newest} (Violet)");
                }
            }
            return log;
        }

        static bool Same(List<(int level,int move)> a,List<(int level,int move)> b) =>
            a.Count==b.Count && a.OrderBy(x=>x).SequenceEqual(b.OrderBy(x=>x));

        // Violet's level-up list in BDSP's form (as Fill writes it): evolution moves at level 0, sorted, moves past the game's last
        // one left out.
        List<(int level,int move)> LevelUp(TrinityTable v)
        {
            var moves = new List<(int level,int move)>();
            var w = Words(v,27,4).ToArray();
            for (int j=0; j+1<w.Length; j+=2)
                if (Learnable(w[j])) moves.Add((w[j+1]>=250 ? 0 : w[j+1],w[j]));
            moves.Sort();
            return moves;
        }
    }
}
