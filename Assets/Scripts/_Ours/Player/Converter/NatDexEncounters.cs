// PC platform layer: build a separate encounter pool for the National Dex option.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Row = System.Collections.Generic.Dictionary<string,object>;
using static PcConvert.NatDexTables;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class NatDexEncounters
    {
        sealed class Habitat
        {
            internal readonly Dictionary<string,int> Tags = new();
            internal bool Night = true;
            internal int Base = 100, Dlc = 100;
            internal int Minimum => Base<100 ? Base : Dlc;
            internal void Add(string tag,int weight) => Tags[tag] = Tags.GetValueOrDefault(tag)+weight;
        }

        sealed class Place
        {
            internal string Name;
            internal int[] Zones;
            internal string[] Tags;
            internal bool Water;
            internal int Level, Load;
        }

        readonly List<Place> places = new();
        readonly HashSet<int> given = new();
        readonly Dictionary<int,int> levels = new();
        readonly Dictionary<(int,int),Habitat> habitat = new();
        readonly Dictionary<(int zone,bool water),List<string>> pools = new();

        // Authored mapping from Sinnoh encounter areas to habitat tags (natdex_wild.py / wild_placement.py LOCATIONS and
        // WATER, same order and names: a tie between two places goes to the name first in order, as there). Adjacent
        // floors share a pool, and surfing has a separate set of candidates.
        void Locations()
        {
            void Add(string name,string tags,params int[] zones)
            {
                int level = zones.Where(levels.ContainsKey).Select(z=>levels[z]).DefaultIfEmpty(0).Min();
                if (level>0) places.Add(new Place { Name=name,Tags=tags.Split(' '),Zones=zones,Water=tags.StartsWith("~ "),Level=level });
            }
            static int[] Range(int first,int last) => Enumerable.Range(first,last-first+1).ToArray();
            Add("Route 201","GRASS TOWN",354);
            Add("Route 202","GRASS TOWN",355);
            Add("Route 203","GRASS TOWN ROCKY",356);
            Add("Route 204 (south)","GRASS FLOWER LAKE",357);
            Add("Route 204 (north)","GRASS FOREST",358);
            Add("Lake Verity","LAKE GRASS",323,324);
            Add("Oreburgh Gate","CAVE ROCKY",255,256);
            Add("Ravaged Path","CAVE RIVER",252);
            Add("Oreburgh Mine","MINE CAVE",195,196);
            Add("Valley Windworks","GRASS RIVER DENKI_ISHI",197);
            Add("Route 205 (south)","GRASS FLOWER RIVER OLIVE",359);
            Add("Route 205 (north)","FOREST LAKE",361);
            Add("Eterna Forest","FOREST",200);
            Add("Old Chateau","GHOST RUINS",Range(306,314));
            Add("Route 211 (west)","MOUNTAIN ROCKY",377);
            Add("Route 211 (east)","MOUNTAIN ROCKY",378);
            Add("Mt. Coronet (lower)","CAVE MOUNTAIN",203,212,213,214,215);
            Add("Route 207","ROCKY MOUNTAIN",364);
            Add("Route 206","ROCKY MOUNTAIN GRASS",362);
            Add("Wayward Cave","CAVE",292,293);
            Add("Route 208","GRASS RIVER MOUNTAIN",365);
            Add("Route 209","GRASS LAKE TOWN",367);
            Add("Trophy Garden","TOWN FLOWER GRASS",297);
            Add("Route 212 (north)","GRASS FOREST RIVER",379);
            Add("Solaceon Ruins","RUINS",225,227,228,229,230,231,232,233,234,235,236,237,238,239,240,241,242,243);
            Add("Lost Tower","GHOST RUINS",Range(368,372));
            Add("Route 210 (south)","GRASS BAMBOO",373);
            Add("Route 210 (north)","FOREST MOUNTAIN RIVER BAMBOO",375);
            Add("Route 215","GRASS RIVER FOREST",394);
            Add("Route 214","ROCKY DESERT MOUNTAIN",392);
            Add("Maniac Tunnel","DESERT UNDERGROUND CAVE",294,295,296);
            Add("Valor Lakefront","GRASS LAKE TOWN",347);
            Add("Route 213","BEACH OSEAN",385);
            Add("Route 212 (south)","SWAMP GRASS",383);
            Add("Great Marsh","SWAMP",Range(219,224));
            Add("Route 218","BEACH OSEAN GRASS",400);
            Add("Fuego Ironworks","DENKI_ISHI MINE GRASS TOWN",201);
            Add("Route 221","GRASS FOREST BEACH",404);
            Add("Iron Island","MINE CAVE",Range(299,304));
            Add("Route 216","SNOW MOUNTAIN",395);
            Add("Route 217","SNOW",397);
            Add("Acuity Lakefront","SNOW LAKE",351);
            Add("Lake Acuity","SNOW LAKE",330);
            Add("Snowpoint Temple","SNOW CAVE RUINS",Range(286,291));
            Add("Mt. Coronet (upper)","CAVE MOUNTAIN",204,205,208,209,210,211);
            Add("Mt. Coronet (snowy peak)","SNOW MOUNTAIN",206,207);
            Add("Lake Valor","LAKE",327);
            Add("Sendoff Spring","LAKE MOUNTAIN",263);
            Add("Route 222","BEACH GRASS",407);
            Add("Victory Road","CAVE MOUNTAIN",Range(244,249));
            Add("Route 224","GRASS BEACH FLOWER",411);
            Add("Route 225","MOUNTAIN ROCKY GRASS",412);
            Add("Route 226","BEACH GRASS OSEAN",487);
            Add("Route 227","VOLCANO ROCKY WASTELAND",414);
            Add("Stark Mountain","VOLCANO CAVE",259,260,261);
            Add("Route 228","DESERT WASTELAND",416);
            Add("Route 229","GRASS FOREST",420);
            Add("Route 230","OSEAN BEACH GRASS",489);
            Add("Lake Verity","~ LAKE",323,324);
            Add("Twinleaf Town","~ LAKE",422);
            Add("Route 203","~ RIVER",356);
            Add("Route 204 (south)","~ LAKE",357);
            Add("Route 205 (south)","~ RIVER",359);
            Add("Valley Windworks","~ RIVER",197);
            Add("Eterna City","~ LAKE",54);
            Add("Route 208","~ RIVER",365);
            Add("Route 209","~ LAKE",367);
            Add("Celestic Town","~ LAKE",456);
            Add("Route 210 (north)","~ RIVER",375);
            Add("Route 212 (north)","~ RIVER",379);
            Add("Route 212 (south)","~ SWAMP",383);
            Add("Pastoria City","~ SWAMP LAKE",110);
            Add("Great Marsh","~ SWAMP",Range(219,222));
            Add("Route 213","~ OSEAN BEACH",385);
            Add("Route 214","~ RIVER",392);
            Add("Route 218","~ OSEAN",400);
            Add("Canalave City","~ OSEAN",24);
            Add("Iron Island","~ OSEAN",298);
            Add("Route 219","~ OSEAN BEACH",403);
            Add("Route 220","~ OSEAN",485);
            Add("Route 221","~ OSEAN",404);
            Add("Route 222","~ OSEAN BEACH",407);
            Add("Sunyshore City","~ OSEAN",142);
            Add("Route 223","~ OSEAN",486);
            Add("Pokemon League","~ OSEAN",167);
            Add("Route 224","~ OSEAN",411);
            Add("Lake Valor","~ LAKE",327);
            Add("Lake Acuity","~ LAKE SNOW",330);
            Add("Sendoff Spring","~ LAKE",263);
            Add("Route 225","~ RIVER",412);
            Add("Route 226","~ OSEAN",487);
            Add("Route 227","~ LAKE",414);
            Add("Route 228","~ LAKE",416);
            Add("Route 230","~ OSEAN",489);
            Add("Resort Area","~ OSEAN",473);
        }

        internal static IEnumerable<Row> Read(string lumi,string path)
        {
            var bundle = UnityFs.Read(File.ReadAllBytes(Path.Combine(lumi,NatDexImport.Assets,"AssetAssistant",path)));
            foreach (var e in bundle.Entries)
            {
                if (e.IsStream || !SerializedFile.LooksSerialized(e.Data)) continue;
                var file = SerializedFile.Read(e.Data,e.Name);
                foreach (var o in file.Objects.Values)
                    if (o.ClassId==114 && o.Type.Tree!=null) yield return TypeValue.ReadObject(o);
            }
        }

        void Collect(object value)
        {
            if (value is Row row)
                foreach (var p in row)
                {
                    if (p.Key is "monsno" or "MonsNo" or "monsNo") given.Add(Convert.ToInt32(p.Value)&65535);
                    else if (!p.Key.StartsWith("m_") && p.Key!="legendpoke") Collect(p.Value);
                }
            else if (value is List<object> list)
                foreach (var child in list) Collect(child);
        }

        void Existing(string lumi)
        {
            foreach (var row in Read(lumi,"Dpr/scriptableobjects/gamesettings"))
            {
                if (row["m_Name"] is not ("FieldEncountTable_d" or "FieldEncountTable_p")) continue;
                Collect(row);
                if ((string)row["m_Name"]!="FieldEncountTable_d") continue;
                foreach (Row area in (List<object>)row["table"])
                foreach (string key in new[]{"ground_mons","water_mons"})
                {
                    var slots = ((List<object>)area[key]).Cast<Row>().ToList();
                    if (slots.Any(r=>N(r,"monsNo")!=0)) levels.TryAdd(N(area,"zoneID"),slots.Max(r=>N(r,"maxlv")));
                }
            }
            foreach (var row in Read(lumi,"UnderGround/data/ugdata"))
                if (row["m_Name"] is string name && (name.StartsWith("UgEncount_") || name=="UgSpecialPokemon")) Collect(row);
            foreach (var row in Read(lumi,"Dpr/ev_script"))
            {
                if (!row.TryGetValue("Scripts",out var scripts)) continue;
                foreach (Row script in (List<object>)scripts)
                foreach (Row command in (List<object>)script["Commands"])
                {
                    var args = (List<object>)command["Arg"];
                    if (args.Count>1 && N((Row)args[0],"data") is 218 or 219 or 401 or 402 && N((Row)args[1],"argType")==1)
                        given.Add((int)BitConverter.Int32BitsToSingle(N((Row)args[1],"data")));
                }
            }
        }

        void Paldea(TrinityArchive archive,Dictionary<int,int> numbers)
        {
            foreach (string tag in new[]{"","_su1","_su2"})
            {
                string stem = $"world/data/encount/pokedata/pokedata{tag}/pokedata{tag}_array";
                if (!archive.Has(stem+".bin") || !archive.Has(stem+".bfbs")) continue;
                var schema = new TrinityTable(archive.Read(stem+".bfbs"));
                var fields = schema.Children(0).Foremost(o=>o.Text(0)=="EncountPokeData").Children(1);
                int index = fields.Foremost(r=>r.Text(0)=="biome1").Table(1).Int(2);
                var names = schema.Child(1,index).Children(1).ToDictionary(x=>(int)x.U64(1),x=>x.Text(0));
                foreach (var r in new TrinityTable(archive.Read(stem+".bin")).Children(0))
                {
                    if (!numbers.TryGetValue(r.U16(0),out int species)) continue;
                    var key = (species,r.U8(2));
                    if (!habitat.TryGetValue(key,out var h)) habitat.Add(key,h=new Habitat());
                    for (int i=6;i<=12;i+=2)
                        if (r.Has(i) && names.TryGetValue(r.U16(i),out string biome)) h.Add(biome,Math.Max(1,(int)(short)r.U16(i+1)));
                    int minimum = r.U16(3);
                    if (tag=="") h.Base = Math.Min(h.Base,minimum);
                    else h.Dlc = Math.Min(h.Dlc,Math.Max(tag=="_su1" ? 20 : 35,minimum));
                    if (!r.Has(19) || Enumerable.Range(0,3).Any(i=>r.Table(19).U8(i)!=0)) h.Night=false;
                }
            }
        }

        sealed class GalarHabitat
        {
            internal readonly Dictionary<string,double> Biomes = new();
            internal int Minimum = 100, Lot;
        }

        // Sword/Shield's encounter tables (data_table.gfpak, natdex_wild.py export_swsh): zones {u64 hash, 9 weather
        // tables {LevelMin, LevelMax, slots {probability u8, species u32, form u8}}}. A zone's kind of land, per weather, is
        // read off its residents: the Violet biomes of those wild in Paldea, weighted by their odds. A Pokemon gets the
        // biomes of the Galar zones it lives in, its lowest level there and the sum of its odds.
        Dictionary<(int,int),GalarHabitat> Galar(string swsh,IKrakenDecoder decoder)
        {
            var result = new Dictionary<(int,int),GalarHabitat>();
            string path = swsh==null ? null : Path.Combine(swsh,"romfs/bin/archive/field/resident/data_table.gfpak");
            if (path==null || !File.Exists(path)) return result;
            var pack = new GfPack(path,decoder);
            var zones = new Dictionary<(ulong,int),Dictionary<(int,int),(int weight,int minimum)>>();
            for (int k=0; k<pack.Count; k++)
            {
                List<(ulong zone,List<(int min,List<(int prob,int species,int form)> slots)> subs)> tables;
                try { tables = EncounterTables(pack.ReadAt(k)); }
                catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException
                    or OverflowException) { continue; }
                if (tables.Count==0 || !tables.Take(5).All(t=>t.subs.Count==9)) continue;
                foreach (var (zone,subs) in tables)
                for (int w=0; w<subs.Count; w++)
                {
                    if (!zones.TryGetValue((zone,w),out var e)) zones.Add((zone,w),e=new());
                    foreach (var (prob,species,form) in subs[w].slots)
                    {
                        if (species==0 || prob==0) continue;
                        var (weight,minimum) = e.TryGetValue((species,form),out var v) ? v : (0,100);
                        e[(species,form)] = (weight+prob,Math.Min(minimum,subs[w].min==0 ? 100 : subs[w].min));
                    }
                }
            }
            var land = new Dictionary<(ulong,int),Dictionary<string,double>>();
            foreach (var (z,e) in zones)
            {
                var bio = new Dictionary<string,double>();
                foreach (var ((species,form),(weight,_)) in e)
                {
                    if (!habitat.TryGetValue((species,form),out var h) && !habitat.TryGetValue((species,0),out h)) continue;
                    double total = h.Tags.Values.Sum() is var t && t>0 ? t : 1;
                    foreach (var p in h.Tags) bio[p.Key] = bio.GetValueOrDefault(p.Key)+weight*p.Value/total;
                }
                land[z] = bio;
            }
            foreach (var (z,e) in zones)
            foreach (var ((species,form),(weight,minimum)) in e)
            {
                if (!result.TryGetValue((species,form),out var h)) result.Add((species,form),h=new GalarHabitat());
                double total = land[z].Values.Sum() is var t && t>0 ? t : 1;
                foreach (var p in land[z]) h.Biomes[p.Key] = h.Biomes.GetValueOrDefault(p.Key)+100.0*weight*p.Value/total;
                h.Minimum = Math.Min(h.Minimum,minimum);
                h.Lot += weight;
            }
            foreach (var h in result.Values)
                foreach (var key in h.Biomes.Keys.ToList())
                    if (h.Biomes[key]<1) h.Biomes.Remove(key);
                    else h.Biomes[key] = Math.Round(h.Biomes[key],MidpointRounding.ToEven);
            return result;
        }

        // A FlatBuffers read of one encounter archive (natdex_wild.py _fb_parse); a file of another layout throws.
        static List<(ulong zone,List<(int min,List<(int prob,int species,int form)> slots)> subs)> EncounterTables(byte[] b)
        {
            uint U32(int o) => BitConverter.ToUInt32(b,o);
            int[] Vt(int o)
            {
                int v = checked(o-BitConverter.ToInt32(b,o));
                int n = BitConverter.ToUInt16(b,v);
                return Enumerable.Range(0,n/2).Select(i=>(int)BitConverter.ToUInt16(b,v+2*i)).ToArray();
            }
            List<int> Vec(int o)
            {
                int v = checked(o+(int)U32(o));
                long n = U32(v);
                if (n>(b.Length-v)/4) throw new InvalidDataException("vector past the end");
                return Enumerable.Range(0,(int)n).Select(i=>checked(v+4+4*i+(int)U32(v+4+4*i))).ToList();
            }
            int F(int[] f,int i) => 2+i<f.Length ? f[2+i] : 0;
            int root = (int)U32(0);
            var tables = new List<(ulong,List<(int,List<(int,int,int)>)>)>();
            foreach (int t in Vec(root+F(Vt(root),1)))
            {
                var ft = Vt(t);
                ulong zone = BitConverter.ToUInt64(b,t+F(ft,0));
                var subs = new List<(int,List<(int,int,int)>)>();
                foreach (int sb in Vec(t+F(ft,1)))
                {
                    var fs = Vt(sb);
                    int min = F(fs,0)!=0 ? b[sb+F(fs,0)] : 0;
                    var slots = new List<(int,int,int)>();
                    if (F(fs,2)!=0)
                        foreach (int sl in Vec(sb+F(fs,2)))
                        {
                            var fl = Vt(sl);
                            slots.Add((F(fl,0)!=0 ? b[sl+F(fl,0)] : 0,F(fl,1)!=0 ? (int)U32(sl+F(fl,1)) : 0,
                                F(fl,2)!=0 ? b[sl+F(fl,2)] : 0));
                        }
                    subs.Add((min,slots));
                }
                tables.Add((zone,subs));
            }
            return tables;
        }

        static bool Legendary(int s) => s is 494 or (>=638 and <=649) or (>=716 and <=721) or 772 or 773
            or (>=785 and <=809) or (>=888 and <=898) or 905 or (>=1001 and <=1004) or (>=1007 and <=1010)
            or (>=1014 and <=1017) or (>=1020 and <=1025);

        static readonly string[] Biomes = { "GRASS TOWN","MOUNTAIN ROCKY","GRASS MOUNTAIN","SWAMP CAVE","DESERT ROCKY",
            "ROCKY CAVE MOUNTAIN","FOREST GRASS","GHOST RUINS","MINE CAVE","VOLCANO ROCKY","LAKE RIVER",
            "GRASS FOREST FLOWER","DENKI_ISHI GRASS","RUINS FOREST","SNOW","MOUNTAIN CAVE","FOREST CAVE","FLOWER FOREST" };

        static string Alias(string name) => name switch {
            "UNDERGROUND" or "CAVE_WATER" or "MINE"=>"CAVE", "CAVE" or "DENKI_ISHI"=>"MINE", "BAMBOO"=>"FOREST",
            "RIVER"=>"SWAMP LAKE", "LAKE"=>"RIVER SWAMP", "SWAMP"=>"RIVER LAKE", "OLIVE"=>"FLOWER GRASS",
            "WASTELAND"=>"DESERT ROCKY", "VOLCANO"=>"ROCKY", "TOWN"=>"GRASS", _=>""
        };

        // Not in the wild: they come through the distortion rifts, and Turnback Cave keeps Luminescent's own table.
        static bool Paradox(int s) => s is >=984 and <=995 or 1005 or 1006;

        // Places taken near and under the cap, far, and over the cap (the report line); species with no matching place.
        readonly int[] stages = new int[3];
        int unplaced;

        // total: the habitat's sum before a Ghost type's GHOST tag (natdex_wild.py plan computes it first).
        void PlaceGroup(int s,int[] forms,int floor,Dictionary<string,double> tags,double total,bool water,bool night,int lot)
        {
            double Match(Place place)
            {
                if (s==999) return place.Zones[0] is 225 or 368 ? 1 : 0;
                double direct = tags.Where(p=>place.Tags.Contains(p.Key)).Sum(p=>p.Value);
                if (direct>0) return direct/total;
                return .5*tags.Where(p=>Alias(p.Key).Split(' ').Any(place.Tags.Contains)).Sum(p=>p.Value)/total;
            }
            var options = places.Where(p=>p.Water==water && p.Level>=floor)
                .Select(p=>(place:p,score:Match(p))).Where(x=>x.score>0).ToList();
            if (options.Count==0) { unplaced++; return; }
            double best = options.Max(x=>x.score);
            // natdex_wild.py's order and stages: by habitat score (less a level penalty), then "far" (a place far above the
            // floor, kept only while a near one matches about as well). Stage 0 takes near places under the cap; far places
            // (stage 1) only when no near one was free, and a full place (stage 2) only when nothing else was.
            var choices = options.Where(x=>x.score>=best*.5)
                .Select(x=>(x.place,far:x.place.Level-floor>25 && x.score<best*.6,key:x.score-(x.place.Level-floor)/40d))
                .OrderByDescending(x=>x.key).ThenBy(x=>x.far)
                .ThenBy(x=>x.place.Name,StringComparer.Ordinal).ToList();
            int limit = 14, take = lot>=300 ? 3 : 2;
            var picked = new List<Place>();
            for (int stage=0; stage<3 && picked.Count<take && (stage==0 || picked.Count==0); stage++)
            foreach (var c in choices)
            {
                if (picked.Count>=take) break;
                if (picked.Contains(c.place) || stage==0 && c.far || stage<2 && c.place.Load>=limit) continue;
                picked.Add(c.place);
                stages[stage]++;
            }
            foreach (var place in picked)
            {
                place.Load++;
                foreach (int zone in place.Zones)
                {
                    var key = (zone,water);
                    if (!pools.TryGetValue(key,out var pool)) pools.Add(key,pool=new List<string>());
                    int weight = Math.Max(1,Math.Clamp(lot,10,300)/forms.Length);
                    foreach (int form in forms) pool.Add($"[{s|(form<<16)},{weight},{(night && !water ? 2 : 0)}]");
                }
            }
        }

        internal void Write(string lumi,string dir,NatDexTables tables,TrinityArchive sv,string swsh,IKrakenDecoder decoder,
            Action<string> say)
        {
            Existing(lumi);
            Locations();
            given.UnionWith(tables.OriginalSpecies);
            if (sv!=null) Paldea(sv,tables.Numbers);
            var galar = Galar(swsh,decoder);
            if (galar.Count>0) say($"National Dex wild habitats from Sword/Shield for {galar.Count} Pokemon and forms.");
            // natdex_wild.py candidates: pre (evolved species) with the highest level an evolution into it needs, from
            // every personal row's evolutions (forms too, a row's own species left out), and each species' stage.
            var evo = new Dictionary<int,int>();
            var from = new Dictionary<int,HashSet<int>>();
            var ghost = new HashSet<int>();
            for (int i=0;i<tables.PersonalCount;i++)
            {
                var row = tables.Personal(i);
                int self = N(row,"monsno");
                if (N(row,"type1")==7 || N(row,"type2")==7) ghost.Add(self);
                if (i>=tables.Evolutions.Count) continue;
                var ar = (IList)((Row)tables.Evolutions[i])["ar"];
                for (int j=0;j+4<ar.Count;j+=5)
                {
                    int target = Convert.ToInt32(ar[j+2]);
                    if (target==0 || target==self) continue;
                    evo[target] = Math.Max(evo.GetValueOrDefault(target),Convert.ToInt32(ar[j+4]));
                    if (!from.TryGetValue(target,out var set)) from.Add(target,set=new HashSet<int>());
                    set.Add(self);
                }
            }
            int Stage(int s,int depth) => 1+(depth<3 && from.TryGetValue(s,out var set) ? set.Max(f=>Stage(f,depth+1)) : 0);
            var tasks = new List<(int order,int floor,int lot,int source,Action apply)>();
            foreach (var group in tables.Enabled.OrderBy(k=>k).GroupBy(k=>k.species))
            {
                int s = group.Key;
                // (Luminescent has the ordinary Tauros and Wooper in the wild; only their Paldean forms are new here)
                bool paldean = s is 128 or 194;
                if (given.Contains(s) && !paldean || Legendary(s) || Paradox(s) || (s<=493 && !paldean)) continue;
                var r = tables.Personal(s);
                var forms = group.Where(habitat.ContainsKey).Select(x=>x.form).ToArray();
                var types = new[]{N(r,"type1"),N(r,"type2")}.Distinct().ToArray();
                var tags = new Dictionary<string,double>();
                bool water = s is 963 or 976 or 977 or 978, night = s==979;
                int floor,lot;
                if (s==999)
                {
                    forms = new[]{0};
                    tags.Add("RUINS",30);
                    floor=15;
                    lot=30;
                }
                else if (forms.Length>0)
                {
                    var habitats = forms.Select(f=>habitat[(s,f)]).ToList();
                    foreach (var h in habitats)
                    foreach (var p in h.Tags) tags[p.Key] = tags.GetValueOrDefault(p.Key)+p.Value;
                    floor = habitats.Min(h=>h.Minimum);
                    if (evo.TryGetValue(s,out int level)) floor = Math.Max(floor,level>0 ? level : Stage(s,0)==2 ? 20 : 30);
                    lot = (int)tags.Values.Sum();
                    if (lot==0) lot=100;
                    night |= habitats.All(h=>h.Night);
                }
                else
                {
                    if (s<494 || evo.ContainsKey(s) || s is (>=495 and <=503) or (>=564 and <=567) or (>=650 and <=658)
                        or (>=696 and <=699) or (>=722 and <=730) or (>=810 and <=818) or (>=880 and <=883) or (>=906 and <=914)) continue;
                    forms = new[]{0};
                    water = types.Contains(10) && new[]{N(r,"egg_group1"),N(r,"egg_group2")}.All(g=>g is 9 or 12 or 14);
                    if (galar.TryGetValue((s,0),out var shield))
                    {
                        // natdex_wild.py: the biomes of its Galar zones, a nudge from its types (Galar's zones mix kinds
                        // of land), snow for Ice types (Galar's are met in snowy weather anywhere), the lowest level met
                        foreach (var p in shield.Biomes) tags[p.Key]=p.Value;
                        double sum = tags.Values.Sum() is var t && t>0 ? t : 1;
                        foreach (int type in types)
                        foreach (string tag in Biomes[type].Split(' ')) tags[tag]=tags.GetValueOrDefault(tag)+.3*sum/types.Length;
                        if (types.Contains(14)) tags["SNOW"]=tags.GetValueOrDefault("SNOW")+2*sum;
                        floor = shield.Minimum;
                        lot = Math.Clamp(shield.Lot/9 is var l && l>0 ? l : 100,10,300);
                    }
                    else
                    {
                        foreach (int type in types)
                        foreach (string tag in Biomes[type].Split(' ')) tags[tag]=tags.GetValueOrDefault(tag)+50;
                        floor = Math.Clamp((NatDexTables.Stats.Sum(k=>N(r,k))-200)/5,5,40);
                        lot=100;
                    }
                }
                // natdex_wild.py: a species with a Ghost-type row (any form) gets GHOST at its habitat's total, which stays
                // the divisor; ties in the order go Paldea's groups first, then the forced ones, then the rest (its
                // candidates' order).
                double total = tags.Values.Sum() is var all && all>0 ? all : 1;
                if (ghost.Contains(s)) tags["GHOST"]=total;
                if (floor<=7) floor=5;
                int source = s==999 ? 1 : forms.Length>0 && habitat.ContainsKey((s,forms[0])) ? 0 : 2;
                tasks.Add((s==999 ? 0 : 1,floor,lot,source,
                    ()=>PlaceGroup(s,forms,floor,tags,total,water,night,lot)));
            }
            foreach (var task in tasks.OrderBy(t=>t.order).ThenBy(t=>t.floor).ThenByDescending(t=>t.lot).ThenBy(t=>t.source)) task.apply();
            var zones = pools.GroupBy(p=>p.Key.zone).OrderBy(g=>g.Key).Select(g=>
                "\""+g.Key+"\":{"+string.Join(",",g.Select(p=>(p.Key.water ? "\"w\":[" : "\"g\":[")+string.Join(",",p.Value)+"]"))+"}");
            File.WriteAllText(Path.Combine(dir,"wild_extra.json"),"{\"format\":1,\"share\":30,\"zones\":{"+string.Join(",",zones)+"}}");
            say($"National Dex encounter pools in {pools.Keys.Select(k=>k.zone).Distinct().Count()} zones: places taken near "+
                $"{stages[0]}, far {stages[1]}, over the cap {stages[2]}; {unplaced} groups without a matching place.");
        }
    }
}
