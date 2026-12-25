// PC platform layer: extend Luminescent UI and localized national labels.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal static class NatDexLabels
    {
        static readonly (string destination,string file,string stem,bool forms)[] Messages = {
            ("ss_monsname","monsname","MONSNAME",false), ("dlp_whitelist_monsname","monsname","MONSNAME",false),
            ("ss_zkn_type","zkn_type","ZKN_TYPE",false), ("ss_zkn_form","zkn_form","ZKN_FORM",true),
            ("ss_zkn_height","zkn_height","ZKN_HEIGHT",true), ("ss_zkn_weight","zkn_weight","ZKN_WEIGHT",true),
            ("dp_pokedex_diamond","zukan_comment_A","DP_pokedex_diamond",true),
            ("dp_pokedex_pearl","zukan_comment_B","DP_pokedex_pearl",true)
        };

        /// <summary>The numbered lines of a table, by the number in their label (and the form after it). byLine: by their place in the file.
        /// Violet's ability tables need that: the place is the ability's id, but the labels skip 307 (line 307, Tera Shift, is
        /// TOKUSEI_308). Its move descriptions are the other way round: an extra line of Tera Blast's shifts the places, the labels hold.</summary>
        internal static Dictionary<(int,int),ushort[]> Lines(TrinityArchive archive,string path,Dictionary<int,int> numbers,bool byLine=false)
        {
            if (!archive.Has(path+".dat") || !archive.Has(path+".tbl")) return new Dictionary<(int,int),ushort[]>();
            return Lines(archive.Read(path+".tbl"),archive.Read(path+".dat"),numbers,byLine);
        }

        internal static Dictionary<(int,int),ushort[]> Lines(BattleText game,string language,string file) =>
            game(language,file) is { } text ? Lines(text.labels,text.lines,null,false) : new Dictionary<(int,int),ushort[]>();

        static Dictionary<(int,int),ushort[]> Lines(byte[] table,byte[] bytes,Dictionary<int,int> numbers,bool byLine)
        {
            using var input = new BinaryReader(new MemoryStream(table));
            input.ReadUInt32();
            var labels = new List<string>();
            for (int i=Math.Min(input.ReadInt32(),BitConverter.ToUInt16(bytes,2)); i>0; i--)
            {
                input.ReadUInt64();
                labels.Add(Encoding.UTF8.GetString(input.ReadBytes(input.ReadUInt16())).TrimEnd('\0'));
            }
            return Numbered(labels,numbers,byLine).ToDictionary(p=>p.Key,p=>MegaMessages.Decode(bytes,p.Value));
        }

        /// <summary>The line of each number and form.</summary>
        internal static Dictionary<(int number,int form),int> Numbered(IReadOnlyList<string> labels,Dictionary<int,int> numbers,bool byLine)
        {
            var result = new Dictionary<(int,int),int>();
            var pattern = new Regex(@"^[A-Za-z_]+?_(\d+)(?:_(\d+))?$");
            for (int i=0; i<labels.Count; i++)
            {
                var match = pattern.Match(labels[i]);
                if (!match.Success) continue;
                int s = byLine ? i : int.Parse(match.Groups[1].Value);
                if (numbers!=null && !numbers.TryGetValue(s,out s)) continue;
                result[(s,match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : -1)] = i;
            }
            return result;
        }

        internal static void Apply(string lumi,string output,NatDexTables tables,TrinityArchive sv)
        {
            var sprites = SpriteNames(lumi);
            MegaImport.Rewrite(lumi,output,"UIs/masterdatas/uimasterdatas",new[]{"UIDatabase"},
                data=>Ui(data["UIDatabase"],tables,sprites));
            if (sv==null) return;
            var numbers = sv.NationalNumbers();
            var names = from l in MegaMessages.Languages from m in Messages select l.destination+"_"+m.destination;
            MegaImport.Rewrite(lumi,output,"Message/common_msbt",names,data=>{
                var other = new HashSet<int>();
                foreach (var lang in MegaMessages.Languages.OrderByDescending(l=>l.source=="English"))
                foreach (var m in Messages)
                {
                    var rows = (List<object>)data[lang.destination+"_"+m.destination]["labelDataArray"];
                    var have = rows.Cast<Row>().Select(r=>(string)r["labelName"]).ToHashSet();
                    var text = Lines(sv,"message/dat/"+lang.source+"/common/"+m.file,numbers)
                        .ToDictionary(l=>(l.Key.Item1,SourceForms.Own(l.Key.Item1,l.Key.Item2)),l=>l.Value);
                    double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                    if (m.file=="zkn_form")
                    {
                        var ours = rows.Cast<Row>().GroupBy(r=>(string)r["labelName"]).ToDictionary(g=>g.Key,g=>Plain(g.First()));
                        string Ours(int s,int f) => ours.GetValueOrDefault(m.stem+"_"+s.ToString("D3")+"_"+f.ToString("D3"),"");
                        var forms = tables.Enabled.Where(k=>k.species>493).ToList();
                        if (lang.source=="English")
                            foreach (var group in forms.GroupBy(k=>k.species))
                                if (OtherNumbers(group.ToDictionary(k=>k.form,k=>Ours(k.species,k.form)),
                                    group.ToDictionary(k=>k.form,k=>text.TryGetValue(k,out var line) ? Plain(line) : ""))) other.Add(group.Key);
                        Replace(rows,m.stem,true,text,forms.Where(k=>other.Contains(k.species) || Ours(k.species,k.form).Length==0),width,lang.source=="JPN");
                    }
                    else if (m.file!="monsname")
                        Replace(rows,m.stem,m.forms,text,m.file is "zkn_height" or "zkn_weight" ? tables.Enabled.Where(k=>k.species>493 || k.form>0).Append((29,0)).Append((32,0))
                            : tables.Enabled.Where(k=>k.species>905),width,lang.source=="JPN");
                    var keys = m.forms ? tables.Enabled.Where(k=>k.form!=0).Concat(tables.NewSpecies.Select(s=>(s,0)))
                        : tables.NewSpecies.Select(s=>(s,-1));
                    foreach (var (s,f) in keys.OrderBy(x=>x))
                    {
                        string label = m.stem+"_"+s.ToString("D3")+(f<0 ? "" : "_"+f.ToString("D3"));
                        if (!have.Add(label)) continue;
                        if (!text.TryGetValue((s,f),out var line) && f>0 && m.file!="zkn_form")
                            text.TryGetValue((s,0),out line);
                        if (line==null && m.file=="monsname") throw new InvalidDataException("Missing "+lang.source+" "+label);
                        rows.Add(MegaMessages.ConvertLine(line ?? Array.Empty<ushort>(),label,rows.Count,(Row)rows[^1],width,plain:true,kana:lang.source=="JPN"));
                    }
                }
            });
        }

        static string Plain(IEnumerable<ushort> line) => new string(line.Where(c=>c>32 && c<0xe000 && c!=0xbdff).Select(c=>char.ToLowerInvariant((char)c)).ToArray());
        static string Plain(Row row) => Plain(((List<object>)row["wordDataArray"]).Cast<Row>()
            .SelectMany(w=>Convert.ToString(w.GetValueOrDefault("str"))).Select(c=>(ushort)c));

        /// <summary>Whether Luminescent names a species' forms by other numbers than the games its models come from: one of its names is
        /// another form's, which goes by a third one (Vivillon's first form is Meadow there and Icy Snow in the games; Alcremie counts each cream seven times).
        /// Names by form, lower case without spaces.</summary>
        internal static bool OtherNumbers(IReadOnlyDictionary<int,string> ours,IReadOnlyDictionary<int,string> theirs) =>
            ours.Any(o=>o.Value.Length>0 && theirs.GetValueOrDefault(o.Key,"") is { Length: >0 } own && !o.Value.Contains(own)
                && theirs.Any(t=>t.Key!=o.Key && t.Value.Length>0 && o.Value.Contains(t.Value) && !ours.GetValueOrDefault(t.Key,"").Contains(t.Value)));

        // Luminescent fills the category, height, weight and Pokedex entry of No. 906 to 1010 with the lines of other species
        // (all 5'07", mostly Empoleon's entry), gives several forms their base form's height, and Zacian and Zamazenta their crowned
        // form's weight. Violet's lines replace those. (And the two Nidoran's, whose height and weight texts are each other's.)
        internal static int Replace(List<object> rows,string stem,bool forms,Dictionary<(int,int),ushort[]> text,
            IEnumerable<(int species,int form)> imported,double width,bool kana=false)
        {
            var at = new Dictionary<string,int>();
            for (int i=0; i<rows.Count; i++) at[(string)((Row)rows[i])["labelName"]] = i;
            int count = 0;
            foreach (var (s,f) in imported)
            {
                if (!forms && f!=0) continue;
                string label = stem+"_"+s.ToString("D3")+(forms ? "_"+f.ToString("D3") : "");
                if (!at.TryGetValue(label,out int i) || !text.TryGetValue((s,forms ? f : -1),out var line) || line.Length==0) continue;
                var old = (Row)rows[i];
                rows[i] = MegaMessages.ConvertLine(line,label,NatDexTables.N(old,"labelIndex"),old,width,plain:true,kana:kana);
                ((Row)rows[i])["arrayIndex"] = old["arrayIndex"];
                count++;
            }
            return count;
        }

        // Battle lines BDSP's tables lack, by family: every line one of our moves, abilities or items can ask for. The first group of each
        // table has its label in BDSP's own list (the game's code asks for it, BTL_STRID_SET / _STD.LABEL) but no row; the second is
        // not in that list, and NatDex.BattleText makes it by its label. A family's variants (user / target, wild, opposing, a
        // partner's trainer) come along by their endings. Lines of what Lustre does not have (raids, Battle Royal, Dynamax, triple
        // battles, the Wonder Launcher, story battles) stay out.
        static readonly string[] SetFamilies = (
            "Miira TeraVoltage TurboBraze Kamaitati YokodoriReady YokodoriExe TrickGuard FreezeBolt ColdFlare HajikeruHonoo_Side GiftPass "+
            "FreeFall FreeFall_End FreeFallFail Telekinesis Telekinesis_End CombiWazaReady CombiWazaStart BurningDamage Hikkurikaesu "+
            "FlowerVeil MentalVeil SweetVeil TatamiGaeshi Souden DarkAura FairyAura AuraBreak Funjin GeoCtrl CorePunisher SpotLight "+
            "TrapShell_Start TrapShell_Failed Saihai BougoPat ShadowSteal Haisuinozin TarShot WazaFail_TargetIsG CourtChange Torabasami "+
            "Takogatame StealthRockDamage_Hagane DassyutuPack Libero "+
            "Meteoburasuta Porutagaisuto Fushokugasu Fushokugasu_T FushokugasuMiss Sandapurizun_Start QuickDraw Sosei Shiozuke ShippoKiri "+
            "DeochiGag DenkouSougeki TorenaiNioi KazeUkeHatsuden MightyChange TaiyoNoChikara_Start2 TaiyoNoChikara_End MiraiEngine_Start2 "+
            "MiraiEngine_End WazawaiNoUtsuwa WazawaiNoTsurugi WazawaiNoOfuda WazawaiNoTama SouDaisho HihiironoKodo "+
            "HihiironoKodo2 HydroEngine HydroEngine2 up_attack up_deffence up_spattack up_spdeffence up_speed MotenashiNoKokoro "+
            "KamenNoShinkaMidori KamenNoShinkakamado KamenNoShinkaishizue KamenNoShinkaido MitsuMamire kanronamitu TyoudenkiHou KimaguLaser "+
            "terasushell Zinbaittai").Split(' ');
        static readonly string[] StdFamilies = (
            "Magnitude1 Magnitude2 Magnitude3 Magnitude4 Magnitude5 Magnitude6 Magnitude7 Mizuasobi MizuasobiOff Doroasobi DoroasobiOff "+
            "Omajinai OmajinaiOff Rainbow RainbowOff Burning BurningOff Moor MoorOff CombiWazaExe FreeFallBind TrickGuard TatamiGaeshi "+
            "HappyTime PlasmaShower FairyLock Congratulations DayStart DayEnd DayFail DayFail_Weather TurbulenceStart TurbulenceEnd "+
            "TurbulenceFail TurbulenceFail_Weather IjigemRushFail_Foopa LimitShieldOn LimitShieldOff Kuraituku Ochakai Ochakai_Failed "+
            "HorobiNoSango Hoobaru_Failed StealthRock_Hagane StealthRockOff_Hagane "+
            "Okatazuke GigaHammerWarn").Split(' ');
        static readonly string[] Endings = {"","_Y","_E","_T","_2Y","_2E","_2T","_Y2Y","_E2E","_T2T","_00","_01","_02","_03"};

        /// <summary>One game's battle text: a file of a language ("English", "btl_set") as its label table and its lines, null when the
        /// game has none.</summary>
        internal delegate (byte[] labels,byte[] lines)? BattleText(string language,string file);

        internal static BattleText Loose(string root) => (language,file)=>{
            string stem = Path.Combine(root,"romfs","bin","message",language,"common",file);
            return File.Exists(stem+".tbl") && File.Exists(stem+".dat") ? (File.ReadAllBytes(stem+".tbl"),File.ReadAllBytes(stem+".dat")) : null;
        };
        internal static BattleText Packed(TrinityArchive archive,string folder) => (language,file)=>{
            string stem = folder+"/dat/"+language+"/common/"+file;
            return archive.Has(stem+".tbl") && archive.Has(stem+".dat") ? (archive.Read(stem+".tbl"),archive.Read(stem+".dat")) : null;
        };

        // A label's line, decoded; null for a label the game kept without a text (its line is the marker 0xBDFF alone).
        static Dictionary<string,ushort[]> Battle(BattleText game,string language,string file)
        {
            var found = new Dictionary<string,ushort[]>();
            if (game(language,file) is not { } text) return found;
            using var input = new BinaryReader(new MemoryStream(text.labels));
            if (Encoding.ASCII.GetString(input.ReadBytes(4))!="AHTB")
                throw new InvalidDataException("Unexpected battle labels for "+language);
            int count = Math.Min(input.ReadInt32(),BitConverter.ToUInt16(text.lines,2));
            for (int i=0; i<count; i++)
            {
                input.ReadUInt64();
                string label = Encoding.UTF8.GetString(input.ReadBytes(input.ReadUInt16())).TrimEnd('\0');
                var line = MegaMessages.Decode(text.lines,i);
                if (line.Length>0 && line[0]!=0 && !(line.Length>2 && line[0]==16 && line[2]==0xbdff)) found.TryAdd(label,line);
            }
            return found;
        }

        /// <summary>Luminescent has the names of the later games' forms (Summer Form, Heart Trim) in English in every language. Each of
        /// them gets its own language's name from the newest of `games` whose English name for that form is the same.</summary>
        internal static void FormNames(string lumi,string output,IReadOnlyList<BattleText> games,Action<string> say)
        {
            const string bundle = "Message/common_msbt", file = "zkn_form", stem = "ZKN_FORM_", table = "_ss_zkn_form";
            string from = File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",bundle)) ? output : lumi;
            static string Words(Row row) => string.Concat(((List<object>)row["wordDataArray"]).Cast<Row>().Select(w=>(string)w["str"]));
            static string Plain(ushort[] line) => new string(line.TakeWhile(c=>c!=0).Select(c=>(char)c).ToArray());
            int count = 0;
            MegaImport.Rewrite(from,output,bundle,MegaMessages.Languages.Select(l=>l.destination+table),data=>{
                List<object> Rows(string language) => (List<object>)data[language+table]["labelDataArray"];
                var english = Rows("english").Cast<Row>().GroupBy(r=>(string)r["labelName"]).ToDictionary(g=>g.Key,g=>Words(g.First()));
                foreach (var lang in MegaMessages.Languages.Where(l=>l.destination!="english"))
                {
                    var rows = Rows(lang.destination);
                    double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                    var texts = games.Select(g=>(own:Lines(g,lang.source,file),english:Lines(g,"English",file))).ToArray();
                    for (int i=0; i<rows.Count; i++)
                    {
                        var row = (Row)rows[i];
                        var id = ((string)row["labelName"]).StartsWith(stem,StringComparison.Ordinal) ? ((string)row["labelName"])[stem.Length..].Split('_') : Array.Empty<string>();
                        // (from No. 906 on the games number their labels their own way; those names come from Violet already)
                        if (id.Length!=2 || !int.TryParse(id[0],out int s) || !int.TryParse(id[1],out int f) || s>905) continue;
                        string name = Words(row);
                        // (Pikachu's caps have other numbers in the games)
                        var key = (s,SourceForms.Source(s,f));
                        if (name.Length==0 || !english.TryGetValue((string)row["labelName"],out var same) || same!=name) continue;
                        var line = texts.Where(t=>t.english.TryGetValue(key,out var e) && Plain(e)==name && t.own.TryGetValue(key,out var o) && Plain(o).Length>0)
                            .Select(t=>t.own[key]).FirstOrDefault();
                        if (line==null) continue;
                        rows[i] = MegaMessages.ConvertLine(line,(string)row["labelName"],NatDexTables.N(row,"labelIndex"),row,width,plain:true,kana:lang.source=="JPN");
                        ((Row)rows[i])["arrayIndex"] = row["arrayIndex"];
                        count++;
                    }
                }
            });
            say($"Form names in their own language: {count}.");
        }

        /// <summary>Adds the battle lines BDSP lacks to every language's btl_set and btl_std, each from the first of `games` that has it
        /// (newest first). A line no game has is left out: the battle then shows its closest line, or none.</summary>
        internal static void ApplyBattle(string lumi,string output,IReadOnlyList<BattleText> games,Action<string> say)
        {
            var absent = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var lang in MegaMessages.Languages)
            {
                string prefix = lang.destination+"_ss_", path = "Message/"+lang.destination;
                // The move and fossil passes write this bundle to the stage first: build on their copy.
                string source = File.Exists(Path.Combine(output,NatDexImport.Assets,"AssetAssistant",path)) ? output : lumi;
                var names = MegaMessages.NameWidths(lang.destination,output,lumi);
                MegaImport.Rewrite(source,output,path,new[]{prefix+"btl_set",prefix+"btl_std"},tables=>{
                    foreach (var (file,stem,families) in new[]{("btl_set","BTL_STRID_SET_",SetFamilies),("btl_std","BTL_STRID_STD_",StdFamilies)})
                    {
                        var lines = games.Select(g=>Battle(g,lang.source,file)).ToList();
                        var rows = (List<object>)tables[prefix+file]["labelDataArray"];
                        var have = rows.Cast<Row>().Select(r=>(string)r["labelName"]).ToHashSet();
                        var template = rows.Cast<Row>().First(r=>(string)r["labelName"]==stem+(file=="btl_set" ? "Hatakiotosu" : "WazaFail"));
                        double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                        var soft = new HashSet<string>();        // the lines whose breaks the newer game joins again
                        foreach (string family in families)
                        foreach (string ending in Endings)
                        {
                            string label = stem+family+ending;
                            var line = lines.Select(l=>l.GetValueOrDefault(label)).FirstOrDefault(l=>l!=null);
                            if (line==null)
                            {
                                if (ending.Length==0 && !have.Contains(label)) absent.Add(family);
                                continue;
                            }
                            // Each name variable's operand is the argument the battle passes (a Pokemon, a move, an item, an ability;
                            // 10 and 11 = the trainer of Pokemon 0 and 1).
                            if (!have.Add(label)) continue;
                            var row = MegaMessages.ConvertLine(line,label,rows.Count,template,width,argument:(code,operand)=>
                                code>>8==1 ? operand : -1,grammar:MegaMessages.GrammarGroup(lang.source),kana:lang.source=="JPN");
                            if (Convert.ToInt32(((Row)row["styleInfo"])["controlID"])==1) soft.Add(label);
                            rows.Add(row);
                        }
                        // (also the lines an earlier import left with more than two rows)
                        MegaMessages.FitRows(rows,lang.source,names,soft);
                    }
                });
            }
            absent.Remove("Fushokugasu_T");      // (only its four numbered endings, and only in Sword/Shield)
            if (absent.Count>0) say($"{absent.Count} battle messages of moves and abilities stay out. Scarlet/Violet or Legends Z-A has them.");
        }

        static HashSet<string> SpriteNames(string lumi)
        {
            var names = new HashSet<string>();
            string path = LumiOriginals.Look(lumi,"AssetAssistant/UIs/textures_mass/texturemass");
            var bundle = UnityFs.Read(File.ReadAllBytes(path));
            foreach (var e in bundle.Entries)
            {
                if (e.IsStream || !SerializedFile.LooksSerialized(e.Data)) continue;
                var file = SerializedFile.Read(e.Data,e.Name);
                foreach (var o in file.Objects.Values)
                    if (o.ClassId==213) names.Add(new BinReader(o.Data,file.BigEndianData).AlignedString());
            }
            return names;
        }

        /// <summary>The form number Luminescent keeps a form's icon under. Alcremie's count each cream seven times, once per sweet;
        /// Maushold's family of four and the Gimmighoul without its chest come first. The forms and models are the games'.</summary>
        internal static int IconForm(int species,int form) => species switch { 869 => 7*form, 925 or 999 when form<2 => 1-form, _ => form };

        static void Ui(Row db,NatDexTables tables,HashSet<string> sprites)
        {
            int Id(Row r) => NatDexTables.N(r,"UniqueID");
            var sheets = new[]{"PokemonIcon","AshiatoIcon","PokemonVoice","ZukanDisplay","ZukanCompareHeight"};
            var by = sheets.ToDictionary(k=>k,k=>((List<object>)db[k]).Cast<Row>().GroupBy(Id).ToDictionary(g=>g.Key,g=>g.Last()));
            var drawn = by["PokemonIcon"].ToDictionary(r=>r.Key,r=>new Row(r.Value));
            foreach (var (s,f) in tables.Enabled.Where(k=>IconForm(k.species,k.form)!=k.form))
                for (int look=0;look<30;look++)
                    if (by["PokemonIcon"].TryGetValue(s*10000+f*100+look,out var icon) && drawn.TryGetValue(s*10000+IconForm(s,f)*100+look,out var art0))
                        foreach (var (key,value) in art0) if (key!="UniqueID") icon[key]=value;
            var art = sprites.Where(n=>n.Length>=10 && n.Substring(6,4)=="_11_").Select(n=>n.Substring(0,6)).ToHashSet();
            foreach (var (s,f) in tables.Enabled)
            {
                int group = s*10000+f*100;
                if (Enumerable.Range(0,3).Any(x=>by["PokemonIcon"].ContainsKey(group+x*10))) continue;
                for (int sex=0;sex<3;sex++)
                for (int rare=0;rare<2;rare++)
                foreach (string sheet in sheets)
                {
                    int id = group+sex*10+rare;
                    var index = by[sheet];
                    if (index.ContainsKey(id)) continue;
                    var template = new[]{s*10000+sex*10+rare,s*10000+rare,s*10000+20+rare,10100020+rare}
                        .Select(x=>index.GetValueOrDefault(x)).First(x=>x!=null);
                    var row = new Row(template) { ["UniqueID"]=id };
                    if (sheet=="PokemonIcon" && s is not (664 or 665) && !(s==493 && f>=18))
                    {
                        string prefix = $"pm{s:D4}";
                        int number = art.Contains(prefix) ? 11+f : 0;
                        string name = new[]{Math.Min(sex,1),0,1}.Select(x=>$"{prefix}_{number:D2}_{x}{rare}_00")
                            .FirstOrDefault(sprites.Contains);
                        if (name!=null)
                        {
                            row["AssetName"] = name;
                            row["AssetBundleName"] = "textures_mass/pokemon/"+name;
                            string stem = $"{prefix}_{(f==0 ? 0 : number):D2}_00_00";
                            row["AssetNameLarge"] = stem+"_l";
                            row["AssetBundleNameLarge"] = "textures_mass/pokemon_l/"+stem+"_l";
                            row["AssetNameDP"] = stem+"_dp";
                            row["AssetBundleNameDP"] = "textures_mass/pokemon_dp/"+stem+"_dp";
                        }
                    }
                    if (sheet=="PokemonVoice" && Id(template)==10100020+rare) row["WwiseEvent"] = $"PLAY_PV_{s}_00_00";
                    index.Add(id,row);
                    ((List<object>)db[sheet]).Add(row);
                }
            }
            foreach (string sheet in sheets)
                db[sheet] = ((List<object>)db[sheet]).OrderBy(x=>Id((Row)x)).ToList();
        }
    }
}
