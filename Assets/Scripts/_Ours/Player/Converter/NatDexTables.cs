// PC platform layer: build aligned Luminescent species and form tables.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal sealed partial class NatDexTables
    {
        readonly List<object>[] tables;
        internal readonly Dictionary<(int species,int form), TrinityTable> Violet;
        readonly Dictionary<(int species,int form), TrinityTable> za;
        readonly Dictionary<int,int> national = new(), machines = new();
        // (species, form) -> what it evolves from; a form no route names has its species' first ancestor
        readonly Dictionary<(int species,int form),(int species,int form)> parent = new();
        readonly Dictionary<int,(int species,int form)> ancestor = new();
        readonly Dictionary<int,int> items = new() {
            [1]=80, [2]=81, [3]=82, [4]=83, [5]=84, [6]=85, [7]=107, [8]=108, [93]=109, [9]=110
        };
        internal static readonly string[] Stats = { "basic_hp","basic_atk","basic_def","basic_spatk","basic_spdef","basic_agi" };
        readonly bool coins;
        readonly int original;
        internal readonly HashSet<int> OriginalSpecies = new();
        internal Dictionary<int,int> Numbers => national;
        internal List<object> Evolutions => tables[4];
        readonly HashSet<int> extended = new();
        internal readonly int Last;
        internal IEnumerable<int> NewSpecies => Enumerable.Range(original+1,Last-original);
        internal readonly HashSet<(int species,int form)> Enabled = new();

        internal static int N(Row r, string key) => Convert.ToInt32(r[key]);
        internal Row Personal(int i) => (Row)tables[0][i];
        internal int PersonalCount => tables[0].Count;
        internal int Index(int s, int f)
        {
            if (s < 1 || s > Last) return -1;
            if (f == 0) return s;
            var b = Personal(s);
            int start = N(b,"form_index");
            return start > 0 && f > 0 && f < N(b,"form_max") ? start + f - 1 : -1;
        }

        internal NatDexTables(Dictionary<string,Row> data, Dictionary<(int,int),TrinityTable> sv,
            Dictionary<(int,int),TrinityTable> legends, HashSet<int> gen9 = null, HashSet<int> gen9Abilities = null, NatDexItems extra = null)
        {
            newMoves = gen9;
            newAbilities = gen9Abilities;
            Violet = sv;
            za = legends;
            tables = MegaImport.Aligned.Select(t => (List<object>)data[t.table][t.rows]).ToArray();
            int count = tables[0].Count;
            if (tables.Any(t => t.Count != count)) throw new InvalidDataException("Unaligned personal tables");
            for (int i = 0; i < count; i++)
                if (N(Personal(i),"id") != i) throw new InvalidDataException("Wrong personal ID at " + i);
            while (original + 1 < count && N(Personal(original+1),"monsno") == original+1) original++;
            if (original < 493) throw new InvalidDataException("Missing Luminescent species block");
            Last = original;
            foreach (Row r in tables[0])
                if (N(r,"valid_flag")!=0 && N(r,"monsno")>=494) OriginalSpecies.Add(N(r,"monsno"));
            while (Last < 1025 && Violet.ContainsKey((Last+1,0))) Last++;
            foreach (var machine in ((List<object>)data["ItemTable"]["WazaMachine"]).Cast<Row>())
                if (N(machine,"machineNo") is >= 1 and <= 128)
                    machines.TryAdd(N(machine,"wazaNo"), N(machine,"machineNo") - 1);
            foreach (var p in Violet) national[p.Value.U16(0)] = p.Key.species;
            foreach (var p in Violet)
            foreach (var e in Routes(p.Value))
            {
                int s = p.Key.species;
                if (e.target != s && e.target > 0) { parent.TryAdd((e.target,e.form),p.Key); ancestor.TryAdd(e.target,p.Key); }
                if (s > original || p.Key.form != 0 || N(Personal(s),"gra_no") != s || !IsItem(e.method)) continue;
                var ar = (System.Collections.IList)((Row)tables[4][s])["ar"];
                for (int j=0; j+4<ar.Count; j+=5)
                    if (Convert.ToInt32(ar[j]) == e.method && Convert.ToInt32(ar[j+2]) == e.target &&
                        Convert.ToInt32(ar[j+3]) == e.form) items.TryAdd(e.arg,Convert.ToInt32(ar[j+1]));
            }
            extra?.Map(items);
            coins = extra?.Coins == true;
            InsertBases();
        }

        void InsertBases()
        {
            int delta = Last - original;
            if (delta == 0) return;
            // Personal indices, unlike species IDs, move with the entire suffix.
            foreach (var table in tables)
            {
                for (int i = original+1; i < table.Count; i++)
                {
                    var row = (Row)table[i];
                    if (!row.ContainsKey("id")) continue;
                    if (N(row,"id") != i) throw new InvalidDataException("Misaligned species ID");
                    row["id"] = i + delta;
                }
                for (int s = original+1; s <= Last; s++)
                {
                    var row = new Row((Row)table[original]);
                    if (table == tables[0])
                    {
                        row["valid_flag"] = row["form_index"] = row["chihou_zukan_no"] = row["egg_formno"] = 0;
                        row["form_max"] = 1;
                        row["monsno"] = row["id"] = row["gra_no"] = row["egg_monsno"] = s;
                    }
                    else if (table == tables[1]) { row["monsno"] = s; row["formno"] = 0; }
                    else if (table == tables[3]) { row["no"] = s; row["formNo"] = 0; row["wazaNo"] = new List<object>(); }
                    else { row["id"] = s; row["ar"] = new List<object>(); }
                    table.Insert(s,row);
                }
            }
            foreach (Row r in tables[0])
                if (N(r,"form_index") > original) r["form_index"] = N(r,"form_index") + delta;
        }

        void Extend(int s, int size)
        {
            var b = Personal(s);
            int start = tables[0].Count;
            var fresh = new List<(int form,TrinityTable row)>();
            extended.Add(s);
            for (int f = 1; f < size; f++)
            {
                int old = Index(s,f);
                if (old >= 0 && N(Personal(old),"monsno") != s) throw new InvalidDataException("Invalid form block " + s);
                foreach (var table in tables)
                {
                    // Changes to a nested array always replace it, including evolution edits.
                    var r = new Row((Row)table[old < 0 ? s : old]);
                    if (r.ContainsKey("id")) r["id"] = table.Count;
                    if (r.ContainsKey("formno")) r["formno"] = f;
                    if (r.ContainsKey("formNo")) r["formNo"] = f;
                    if (table == tables[0])
                    {
                        r["form_index"] = start;
                        r["form_max"] = size;
                        if (old < 0)
                        {
                            r["valid_flag"] = 0;
                            if (Violet.TryGetValue((s,f),out var sv)) { fresh.Add((f,sv)); Filled.Add((s,f)); }
                            else if (za.TryGetValue((s,f),out var z)) { SetStats(r,z,3); Filled.Add((s,f)); }
                        }
                        else Personal(old)["valid_flag"] = 0;
                    }
                    if (old < 0 && table == tables[4]) r["ar"] = new List<object>();
                    table.Add(r);
                }
            }
            b["form_index"] = start;
            b["form_max"] = size;
            // (their sex, machines, egg moves and level-up list too, now that the block has its index)
            foreach (var (form,row) in fresh) Fill(s,form,row);
        }

        internal bool CanUse(int s, int f) => s > 0 && s <= Last && f >= 0 && f < 64 &&
            (s <= original && N(Personal(s),"gra_no") == s || Violet.ContainsKey((s,0)));

        internal void Apply(IEnumerable<(int species,int form)> installed,Dictionary<(int species,int form),OfficialRow> shield = null)
        {
            var refill = new HashSet<int>();
            for (int s=1; s<=Last; s++)
                if ((s > original || N(Personal(s),"gra_no") != s) && Violet.ContainsKey((s,0)))
                {
                    refill.Add(s);
                    for (int f=0; f<Math.Max(1,N(Personal(s),"form_max")); f++)
                        if (Index(s,f) >= 0 && Violet.TryGetValue((s,f),out var v)) { Fill(s,f,v); Filled.Add((s,f)); }
                }
            foreach (var group in installed.Distinct().OrderBy(k=>k.species).GroupBy(k=>k.species))
            {
                int s = group.Key, max = group.Max(k=>k.form);
                if (!CanUse(s,max)) throw new InvalidDataException("Missing species data " + s);
                if (max > 0 && Index(s,max) < 0) Extend(s,max+1);
                foreach (var k in group)
                {
                    int i = Index(s,k.form);
                    if (i < 0 || N(Personal(i),"monsno") != s || N(Personal(i),"id") != i)
                        throw new InvalidDataException("Invalid personal record " + k);
                    // The dormant Power Construct row in Luminescent has
                    // mismatched ability slots. Resolve by form before Mega
                    // relocates the block, never by an absolute table index.
                    if (k == (718,3) && za.TryGetValue(k,out var source))
                        for (int slot=0; slot<3; slot++) Personal(i)["tokusei"+(slot+1)] = source.U16(5+slot);
                    // The form's own height and weight (weight decides Low Kick and Heavy Slam): Luminescent's rows for
                    // Origin Dialga, Zen Mode or Paldean Tauros keep the base form's.
                    var (height,weight) = za.TryGetValue(k,out var body) && body.U16(0,8)>0 ||
                        Violet.TryGetValue(k,out body) && body.U16(0,8)>0 ? (body.U16(0,8),body.U16(0,10)) :
                        shield!=null && shield.TryGetValue(k,out var row) ? (row.Height,row.Weight) : (0,0);
                    if (height>0 && weight>0)
                    {
                        Personal(i)["height"] = height;
                        Personal(i)["weight"] = weight;
                    }
                    // (Luminescent has both sexes for the Bloodmoon Ursaluna, who is a male)
                    if (k.form>0 && Violet.TryGetValue(k,out var own) && own.U8(12) is 1 or 2 or 3) Personal(i)["sex"] = Sex(own.U8(12),0);
                    Personal(i)["valid_flag"] = 1;
                    Enabled.Add(k);
                }
            }
            foreach (var p in Violet)
            {
                int i = Index(p.Key.species,p.Key.form);
                if (i >= 0) Evolve(i,p.Value,refill.Contains(p.Key.species) || Filled.Contains(p.Key));
            }
        }

        static int Sex(int kind,int rate) => kind switch {
            1 => 0, 2 => 254, 0 => rate switch { 12=>31,25=>63,50=>127,75=>191,88=>225,_=>(int)Math.Round(rate*2.54) },
            _ => 255
        };

        // The destination move and ability tables are Luminescent's until the
        // corresponding Gen 9 rows and messages have also been installed: these.
        readonly HashSet<int> newMoves, newAbilities;
        bool Learnable(int move) => move<NatDexMoves.First || newMoves!=null && newMoves.Contains(move);
        bool Available(int ability) => ability>0 && (ability<=267 || newAbilities!=null && newAbilities.Contains(ability));
        void SetStats(Row r, TrinityTable v, int type)
        {
            for (int j=0; j<6; j++) r[Stats[j]] = v.U8(type+17,j);
            r["type1"] = v.U8(type);
            r["type2"] = v.U8(type+1);
            var abilities = Enumerable.Range(type+2,3).Select(i=>v.U16(i)).ToArray();
            int fallback = abilities.FirstOrDefault(Available);
            if (fallback == 0) fallback = N(r,"tokusei1");
            for (int j=0; j<3; j++) r["tokusei"+(j+1)] = Available(abilities[j]) ? abilities[j] : fallback;
        }

        static IEnumerable<int> Words(TrinityTable v,int field,int stride = 2)
        {
            if (!v.Has(field)) yield break;
            var bytes = v.Elements(field,stride);
            for (int j=0; j<bytes.Length; j+=2) yield return BitConverter.ToUInt16(bytes,j);
        }

        void Fill(int s,int f,TrinityTable v)
        {
            int i = Index(s,f);
            var r = Personal(i);
            SetStats(r,v,5);
            r["color"] = v.U8(0,6);
            r["height"] = v.U16(0,8);
            r["weight"] = v.U16(0,10);
            r["grow"] = v.U8(10);
            r["get_rate"] = v.U8(11);
            r["sex"] = Sex(v.U8(12),v.U8(12,1));
            r["egg_group1"] = v.U8(13);
            r["egg_group2"] = v.U8(14);
            r["egg_birth"] = v.U8(16);
            r["initial_friendship"] = v.U8(17);
            r["rank"] = v.U8(19);
            int ev = 0, shift = 0;
            foreach (int j in new[]{0,1,2,5,3,4}) { ev |= (v.U8(21,j)&3)<<shift; shift+=2; }
            r["exp_value"] = ev;
            if (f == 0) r["gra_no"] = s;
            r["item1"] = r["item2"] = r["item3"] = 0;
            int total = Stats.Sum(k=>N(r,k));
            r["give_exp"] = Enumerable.Range(1,Math.Min(905,Last)).Where(x=>N(Personal(x),"gra_no")==x)
                .Select(Personal).Where(x=>N(x,"rank")==v.U8(19) && N(x,"give_exp")>0)
                .OrderBy(x=>Math.Abs(Stats.Sum(k=>N(x,k))-total)).Select(x=>N(x,"give_exp")).DefaultIfEmpty(64).First();
            var root = (species:s,form:f);
            var seen = new HashSet<(int,int)>();
            while (parent.TryGetValue(root,out var next) || ancestor.TryGetValue(root.species,out next))
            {
                if (!seen.Add(root)) throw new InvalidDataException("Cyclic evolution chain");
                root = next;
            }
            r["egg_monsno"] = root.species;
            r["egg_formno"] = root.form;
            var bits = new uint[4];
            foreach (int move in Words(v,24))
                if (Learnable(move) && machines.TryGetValue(move,out int bit)) bits[bit/32] |= 1u << (bit%32);
            for (int j=0; j<4; j++) r["machine"+(j+1)] = bits[j];
            r["hiden_machine"] = 0;
            var moves = new List<(int level,int move)>();
            var w = Words(v,27,4).ToArray();
            for (int j=0; j<w.Length; j+=2)
                if (Learnable(w[j])) moves.Add((w[j+1]>=250 ? 0 : w[j+1],w[j]));
            moves.Sort();
            ((Row)tables[2][i])["ar"] = moves.SelectMany(x=>new object[]{x.level,x.move}).ToList();
            ((Row)tables[3][i])["wazaNo"] = Words(v,25).Where(Learnable).Cast<object>().ToList();
        }

        static bool IsItem(int method) => method is 8 or 25 or 26 or 27;
        internal IEnumerable<(int method,int arg,int target,int form,int level)> Routes(TrinityTable v)
        {
            var w = Words(v,23,16).ToArray();
            for (int j=0; j<w.Length; j+=8)
                yield return (w[j+1]==51 ? 4 : w[j+1],w[j+2],national.GetValueOrDefault(w[j+6]),w[j+7],w[j]);
        }

        void Evolve(int i,TrinityTable v,bool replace)
        {
            var r = (Row)tables[4][i];
            var list = replace ? new List<object>() : ((System.Collections.IList)r["ar"]).Cast<object>().ToList();
            var usable = new List<(int method,int arg,int target,int form,int level)>();
            foreach (var (method,raw,target,form,level) in Routes(v))
            {
                int dest = Index(target,form);
                if (dest < 0 || N(Personal(dest),"valid_flag")==0 || method is 44 or 45 ||
                    (method>47 && method is not (50 or 52 or 53 or 57 or 58) && !(method==54 && coins)) || (method==21 && !Learnable(raw))) continue;
                // The National Dex coin option uses 100.
                int arg = method==54 ? 100 : raw;
                if (IsItem(method) && !items.TryGetValue(raw,out arg)) continue;
                if (!usable.Any(x=>x.target==target && x.form==form)) usable.Add((method,arg,target,form,level));
            }
            // A matching condition for a wrong form would shadow the new route
            // (e.g. Rockruff at night). Keep Luminescent's own trade alternatives.
            foreach (var (method,arg,target,form,level) in usable)
            {
                bool exists = false;
                int fix = -1;
                for (int j=0;j+4<list.Count;j+=5)
                {
                    if (Convert.ToInt32(list[j+2])!=target) continue;
                    int previous = Convert.ToInt32(list[j+3]);
                    if (previous==form) { exists=true; break; }
                    if (fix<0 && Convert.ToInt32(list[j])==method && Convert.ToInt32(list[j+1])==arg &&
                        !usable.Any(x=>x.method==method && x.arg==arg && x.target==target && x.form==previous))
                        fix = j+3;
                }
                if (exists) continue;
                if (fix>=0) list[fix]=form;
                else list.AddRange(new object[]{method,arg,target,form,level});
            }
            r["ar"] = list;
        }

        // Some Luminescent catalog rows have no matching prefab. The
        // imported rig needs the same host as a newly added species even
        // when its personal record already existed (e.g. Enamorus).
        internal static void RepairHosts(Row info,HashSet<(int species,int form)> installed,Func<string,bool> present)
        {
            var rows=((List<object>)info["Catalog"]).Cast<Row>().ToList();
            var hosts=rows.Where(r=>N(r,"MonsNo")==132 && N(r,"FormNo")==0)
                .ToDictionary(r=>N(r,"Rare"),r=>(string)r["AssetBundleName"]);
            foreach (var row in rows)
            {
                int species=N(row,"MonsNo");
                int form=N(row,"FormNo");
                if ((species<=493 && form==0) || !installed.Contains((species,form))) continue;
                string current=(string)row["AssetBundleName"];
                if (current.StartsWith($"pm{species:D4}_",StringComparison.Ordinal) && !present(current) &&
                    hosts.TryGetValue(N(row,"Rare"),out var host))
                    row["AssetBundleName"]=host;
            }
        }

        internal void Catalog(Row info, HashSet<string> bundles)
        {
            var c = (List<object>)info["Catalog"];
            var t = (List<object>)info["Trearuki"];
            if (c.Count != t.Count) throw new InvalidDataException("Unaligned catalog");
            var pairs = c.Cast<Row>().Select((r,i)=>(row:r,walk:t[i])).ToDictionary(p=>N(p.row,"UniqueID"));
            var template = c.Cast<Row>().Where(r=>N(r,"MonsNo")<=original && N(r,"FormNo")==0)
                .GroupBy(r=>N(r,"MonsNo")).OrderByDescending(g=>g.Key).First().GroupBy(r=>N(r,"Rare"))
                .ToDictionary(g=>g.Key,g=>pairs[N(g.Last(),"UniqueID")]);
            for (int s=original+1; s<=Last; s++)
            for (int rare=0; rare<2; rare++)
            {
                int gender = N(Personal(s),"sex");
                foreach (int sex in gender switch {0=>new[]{0},254=>new[]{1},255=>new[]{2},_=>new[]{0,1}})
                {
                    int id = s*10000+sex*10+rare;
                    var src = template[rare];
                    var r = new Row(src.row) { ["UniqueID"]=id, ["MonsNo"]=s, ["No"]=s, ["SinnohNo"]=0, ["Sex"]=sex };
                    pairs.TryAdd(id,(r,src.walk));
                }
            }
            foreach (var (s,f) in Enabled)
            for (int sex=0; sex<=2; sex++)
            for (int rare=0; rare<=1; rare++)
            {
                int basis = s*10000+sex*10+rare, uid = basis+f*100;
                if (!pairs.TryGetValue(uid,out var pair))
                {
                    if (!extended.Contains(s) || !pairs.TryGetValue(basis,out var src)) continue;
                    pair = (new Row(src.row) { ["UniqueID"]=uid, ["FormNo"]=f },src.walk);
                    pairs.Add(uid,pair);
                }
                // Native rigs attach to Lumi's existing prefab. A supplied pair of
                // converted Switch bundles instead owns its catalog paths directly.
                string name = $"pm{s:D4}_{(f==0 ? sex : 11+f):D2}_{rare:D2}";
                if (f==0 && !bundles.Contains(name)) name = $"pm{s:D4}_00_{rare:D2}";
                if (bundles.Contains(name)) pair.row["AssetBundleName"] = name;
            }
            var ordered = pairs.OrderBy(p=>p.Key).Select(p=>p.Value).ToArray();
            info["Catalog"] = ordered.Select(p=>(object)p.row).ToList();
            info["Trearuki"] = ordered.Select(p=>p.walk).ToList();
        }
    }
}
