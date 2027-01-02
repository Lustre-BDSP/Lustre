// PC platform layer: optional National Dex overlay from local dumps.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Role = PcConvert.TrinityBattleModel.Role;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static partial class NatDexImport
    {
        internal const string Assets = "romfs/Data/StreamingAssets";
        const string Personal = "Pml/personal_masterdatas";
        internal const string Catalog = "Dpr/masterdatas";

        internal sealed partial class Source : IDisposable
        {
            internal readonly TrinityArchive Archive;
            internal readonly Dictionary<(int species,int form),TrinityTable> Rows = new();
            internal readonly Dictionary<(int,int),string> Folders;
            internal readonly string Prefix, Name;

            readonly AlolaArchive alola;
            readonly string packs;
            readonly IKrakenDecoder kraken;
            readonly bool arceus;

            internal Source(string root,string game,IKrakenDecoder decoder)
            {
                Name = game;
                if (game is "Sun/Moon" or "Ultra Sun/Moon" or "X/Y" or "Omega Ruby/Alpha Sapphire")
                {
                    alola=new AlolaArchive(root,game=="Ultra Sun/Moon",game switch { "X/Y"=>4,"Omega Ruby/Alpha Sapphire"=>3,_=>0 });
                    Folders=alola.Models;
                    // Ultra Necrozma has a battle-only mesh. Target keeps it out of
                    // the ordinary species table, but it can still supply its own takes.
                    if (alola.UltraModel!=0) Folders=new(alola.Models) { [(800,3)]=alola.UltraModel.ToString() };
                    return;
                }
                arceus = game=="Legends Arceus";
                kraken = decoder;
                string bin = Path.Combine(root,"romfs/bin");
                packs = Path.Combine(bin,"archive/pokemon");
                if (!Directory.Exists(packs)) throw new DirectoryNotFoundException(packs);
                Folders = new();
                if (game=="Let's Go")
                {
                    foreach (int s in new[]{19,20,26,27,28,37,38,50,51,52,53,74,75,76,88,89,103,105})
                        Folders[(s,1)] = $"pm{s:D4}_61";
                    // The two late additions have internal pack names unrelated
                    // to their national numbers. Resolve the original catalog
                    // instead of requiring a renamed copy of either pack.
                    string index=Path.Combine(bin,"pokemon/table/poke_resource_table.gfbpmcatalog");
                    if (File.Exists(index))
                        foreach (var row in new TrinityTable(File.ReadAllBytes(index)).Children(0))
                        {
                            int species=row.U16(0);
                            if (species is <1 or >809 || row.U16(1)!=0 || !row.Has(6)) continue;
                            var match=Regex.Match(row.Text(6),@"^bin/archive/pokemon/(pm[0-9]{4}_[0-9]{2})\.gfpak$");
                            if (match.Success && match.Groups[1].Value!="pm0000_00")
                                SexLooks.Add(Folders,species,0,row.U8(2),match.Groups[1].Value);
                        }
                    return;
                }
                string file = "poke_resource_table."+(arceus ? "trpmcatalog" : "gfbpmcatalog");
                var catalog = new TrinityTable(File.ReadAllBytes(Path.Combine(bin,"pokemon/table",file)));
                var pattern = new Regex(arceus ? @"/(pm[0-9]{4}_[0-9]{2}_[0-9]{2})/(?:mdl/)?[^/]*$"
                    : @"(?:^|/)(pm[0-9]{4}_[0-9]{2}(?:_[0-9]{2})?)(?:\.gfpak)?$");
                foreach (var entry in catalog.Children(1))
                {
                    if (!entry.Has(0)) continue;
                    var key = entry.Table(0);
                    var match = pattern.Match(entry.Text(arceus ? 1 : 3));
                    if (match.Success) SexLooks.Add(Folders,key.U16(0),key.U16(1),key.U8(2),match.Groups[1].Value);
                }
            }

            internal Source(string root, bool violet, IKrakenDecoder decoder)
            {
                Prefix = violet ? "" : "ik_";
                Name = violet ? "Scarlet/Violet" : "Legends Z-A";
                Archive = new TrinityArchive(Path.Combine(root,"romfs/arc"),decoder);
                try
                {
                    var data = new TrinityTable(Archive.Read("avalon/data/personal_array.bin"));
                    foreach (var row in data.Children(0))
                    {
                        int s = row.U16(0,4), f = SourceForms.Own(s,row.U16(0,2));
                        if (s is > 0 and <= 1025 && f < 64 && row.U8(1) != 0) Rows.TryAdd((s,f),row);
                    }
                    if (!violet)
                        foreach (var r in MegaSources.FromZA(Archive)) Rows.Remove((r.Species,r.To));
                    Folders = TrinityModel.Catalog(Archive,Prefix);
                }
                catch { Dispose(); throw; }
            }

            public void Dispose() { Archive?.Dispose(); alola?.Dispose(); }

            // Keep field loops separate so battle loading and older imports stay
            // compatible. Alola pack 6 slots 2 and 3 have looping forward travel.
            byte[][] FieldLoops(string folder,GfPack pack,byte[][] materials)
            {
                var clips=new byte[3][];
                if (alola!=null)
                {
                    if (alola.Gen6) return clips;
                    var parts=alola.Parts(int.Parse(folder)+6);
                    for (int i=0;i<3;i++) clips[i]=parts.ElementAtOrDefault(i==0 ? 0 : i+1);
                }
                else
                {
                    string stem=pack?.Stem ?? Prefix+"pokemon/data/"+folder.Substring(0,6)+"/"+folder+"/"+folder;
                    bool packed=pack!=null && !arceus;
                    string[] suffixes=packed
                        ? new[]{"ba10_waitB01.gfbanm","fi20_walk01.gfbanm","fi21_run01.gfbanm"}
                        : new[]{"0000_defaultwait01_loop.tranm","0030_walk01_loop.tranm","0100_run01_loop.tranm"};
                    // Some species only have swimming or airborne animations.
                    // Keep the three clips together in the first moving stance.
                    bool Has(string file) => pack!=null ? pack.Has(file) : Archive.Has(file);
                    void Read(int index,string file)
                    {
                        clips[index]=pack!=null ? pack.Read(file) : Archive.Read(file);
                        string companion=Path.ChangeExtension(file,"tracm");
                        if (!packed && Has(companion))
                            materials[index]=pack!=null ? pack.Read(companion) : Archive.Read(companion);
                    }
                    string idle=null;
                    for (int stance=0;stance<(packed ? 1 : 3);stance++)
                    {
                        string prefix=stem+"_"+(packed ? "" : stance.ToString());
                        if (idle==null && Has(prefix+suffixes[0])) idle=prefix+suffixes[0];
                        if (!Has(prefix+suffixes[1]) && !Has(prefix+suffixes[2])) continue;
                        for (int i=0;i<3;i++)
                        {
                            string file=prefix+suffixes[i];
                            if (Has(file)) Read(i,file);
                        }
                        break;
                    }
                    if (clips[0]==null && idle!=null) Read(0,idle);
                }
                return clips;
            }

            void Field(string path,string folder,int species,int look,GfPack pack,TrinityModel model,Action<string> say)
            {
                byte[][] clips;
                try
                {
                    var materials=new byte[3][];
                    clips=FieldLoops(folder,pack,materials);
                    if (Folders.TryGetValue((species,Host(look)),out string basis) && basis!=folder &&
                        clips.Any(c=>c==null || c.Length==0))
                    {
                        var donor=packs==null ? null : new GfPack(Path.Combine(packs,basis+".gfpak"),kraken);
                        var companions=new byte[3][];
                        var fallback=FieldLoops(basis,donor,companions);
                        for (int i=0;i<3;i++) if (clips[i]==null || clips[i].Length==0)
                        {
                            clips[i]=fallback[i];
                            materials[i]=companions[i];
                        }
                    }
                    // Minior's Meteor forms have empty field packs. Alola stores
                    // each colour’s motion on its matching Core form.
                    if (species==774 && look<7 && alola!=null && !alola.Gen6 && clips.All(c=>c==null || c.Length==0)
                        && Folders.TryGetValue((species,look+7),out string core))
                    {
                        var other=AlolaModel.Load(alola.Parts(int.Parse(core))[0]);
                        // Root and visibility nodes carry form indices in their
                        // names. Require the same hierarchy and joint names.
                        static (string,int) Joint(TrinityModel.Bone bone) =>
                            (Regex.Replace(bone.Name, @"^(pm[0-9]+_|VriVis)[0-9]+", "$1"),bone.Parent);
                        if (model.Bones.Select(Joint).SequenceEqual(other.Bones.Select(Joint)))
                            clips=FieldLoops(core,null,materials);
                    }
                    if (!clips.Any(c=>c!=null && c.Length>0)) return;
                    using var output=new MemoryStream();
                    TrinityBattleModel.WriteField(output,clips,alola!=null,materials,pack!=null && !arceus);
                    output.Position=0;
                    var field=TrinityBattleModel.ReadField(output,model);
                    if (field.Any(c=>c!=null)) File.WriteAllBytes(Path.ChangeExtension(path,".lfield"),output.ToArray());
                }
                catch (Exception e) when (Recoverable(e))
                {
                    say($"Field motion unavailable for {species} ({SourceFiles.Why(e)}). Using its idle.");
                }
            }

            internal string Game => Name switch
            {
                "Legends Z-A" => "za", "Scarlet/Violet" => "sv", "Legends Arceus" => "la",
                "Sword/Shield" => "swsh", "Let's Go" => "lgpe", "Ultra Sun/Moon" => "usum",
                "Sun/Moon" => "sm", "X/Y" => "xy", "Omega Ruby/Alpha Sapphire" => "oras",
                _ => throw new InvalidDataException("Unknown source " + Name)
            };

            void MissingMotions(string path,int species,int form,TrinityBattleModel view,Source[] donors,Action<string> say)
            {
                var found=new HashSet<Role>(view.Motions.Keys);
                var entries=new List<(Role role,byte[] rig,byte[] clip,byte[] material)>();
                foreach (int variant in new[]{form,SexLooks.Form(form),0}.Distinct())
                foreach (var donor in donors)
                {
                    if (donor==null || donor==this || donor.Archive==null ||
                        !donor.Folders.TryGetValue((species,variant),out var folder)) continue;
                    string stem=donor.Prefix+"pokemon/data/"+folder.Substring(0,6)+"/"+folder+"/"+folder;
                    byte[] rig=null;
                    TrinityModel source=null;
                    try
                    {
                        for (int k=0;k<TrinityBattleModel.Clips.Length;k++)
                        {
                            var role=(Role)k;
                            if (found.Contains(role)) continue;
                            for (int mode=0;mode<3;mode++)
                            {
                                string file=stem+"_"+mode+TrinityBattleModel.Clips[k]+".tranm";
                                if (!donor.Archive.Has(file)) continue;
                                if (rig==null)
                                {
                                    rig=donor.Archive.Read(stem+".trskl");
                                    source=new TrinityModel();
                                    source.Skeleton(new TrinityTable(rig));
                                }
                                byte[] bytes=donor.Archive.Read(file);
                                var motion=new TrinityMotion(bytes);
                                motion.Retarget(source,view.Model,view.MotionScale);
                                if (motion.Bones.Count==0 || role==Role.Eyes &&
                                    !motion.Bones.Keys.Any(n=>n.IndexOf("eyelid",StringComparison.OrdinalIgnoreCase)>=0)) continue;
                                string paired=Path.ChangeExtension(file,"tracm");
                                entries.Add((role,rig,bytes,donor.Archive.Has(paired) ? donor.Archive.Read(paired) : Array.Empty<byte>()));
                                found.Add(role);
                                break;
                            }
                        }
                    }
                    catch (Exception e) when (Recoverable(e)) { say($"{donor.Name} motion fallback skipped ({SourceFiles.Why(e)})"); }
                }
                if (entries.Count==0) return;
                using var stream=new MemoryStream();
                TrinityBattleModel.WriteMotions(stream,entries);
                stream.Position=0;
                view.AddMotions(stream);
                File.WriteAllBytes(Path.ChangeExtension(path,".lmotion"),stream.ToArray());
            }

            // The look whose files fill in for what a look does not have: the first form's, or for a female its own form's.
            static int Host(int look) => look<SexLooks.Female ? 0 : SexLooks.Form(look);

            internal bool Prepare(int species,int form,string models,Action<string> say,Source[] donors)
            {
                int look = (species,form) switch {
                    // Power Construct Zygarde: 10% (form 2) looks like form 1, 50% (form 3) like form 0.
                    (664 or 665, >=1 and <=19) or (414,1 or 2) or (658 or 744,1) or (718,3) => 0,
                    (718,2) => 1,
                    // Violet catalogs only the four body rigs. The Tera masks
                    // have separate locator sets and effects, not new meshes.
                    (1017,>=4 and <=7) => form-4, _ => form
                };
                if (!Folders.TryGetValue((species,look),out string folder)) return false;
                // A source folder number is not globally unique across generations.
                string key = $"pm{species:D4}_{look:D2}_00";
                var grade = (Game,species,look);
                string path = Path.Combine(models,key+".lmodel");
                if (!File.Exists(path))
                {
                    using var bytes = new MemoryStream();
                    GfPack pack=null;
                    TrinityModel rig=null;
                    TrinityBattleModel standard=null;
                    try
                    {
                        if (alola!=null) TrinityBattleModel.Prepare(alola,int.Parse(folder),bytes,int.Parse(Folders[(species,Host(look))]),grade,
                            species==658 && (look==0 || look==2) ? (model,normal,shiny)=>Upgrade(donors,model,normal,shiny,say,look) : null);
                        else if (packs!=null)
                        {
                            pack = new GfPack(Path.Combine(packs,folder+".gfpak"),kraken);
                            GfPack basis=null;
                            if (look!=0 && Folders.TryGetValue((species,Host(look)),out string other) && other!=folder &&
                                File.Exists(Path.Combine(packs,other+".gfpak")))
                                basis=new GfPack(Path.Combine(packs,other+".gfpak"),kraken);
                            TrinityBattleModel.Prepare(pack,arceus,bytes,grade,basis);
                        }
                        else TrinityBattleModel.Prepare(Archive,folder,bytes,grade,Prefix,Folders.GetValueOrDefault((species,Host(look))) ?? folder);
                        // Validate both render variants before advertising this form.
                        foreach (bool rare in new[]{false,true})
                        {
                            bytes.Position = 0;
                            var view = new TrinityBattleModel(bytes,rare,0);
                            if (!rare) standard=view;
                            rig=view.Model;
                            if (view.Model.Parts.Count == 0 || view.Colors.Count == 0)
                                throw new InvalidDataException("No textured parts");
                        }
                    }
                    catch (Exception e) when (Recoverable(e))
                    {
                        if (SourceFiles.IsFile(e)) SourceFiles.Left(say,$"{Name}'s model of {SourceFiles.Mon(species,form)}",e);
                        else SourceFiles.Skipped(say,$"{Name} {species}/{form} skipped ({SourceFiles.Why(e)})");
                        return false;
                    }
                    if (Archive!=null)
                    {
                        string stem=Prefix+"pokemon/data/"+folder.Substring(0,6)+"/"+folder+"/"+folder;
                        try { TrinityFace.Select(standard,Archive,stem,Path.ChangeExtension(path,".lface"),say); }
                        catch (Exception e) when (Recoverable(e)) { SourceFiles.Skipped(say,$"{Name} {species}/{form} kept its idle jaw ({SourceFiles.Why(e)})"); }
                    }
                    try { MissingMotions(path,species,look,standard,donors,say); }
                    catch (Exception e) when (Recoverable(e))
                    {
                        SourceFiles.Skipped(say,$"{Name} {species}/{form} retained its own motions ({SourceFiles.Why(e)})");
                    }
                    Field(path,folder,species,look,pack,rig,say);
                    using var file = File.Create(path);
                    bytes.Position = 0;
                    bytes.CopyTo(file);
                }
                File.WriteAllText(Path.Combine(models,$"{species}_{form}.ref"),key);
                return true;
            }
        }

        static void Upgrade(Source[] donors,TrinityModel model,Dictionary<string,TrinityTexture> normal,
            Dictionary<string,TrinityTexture> shiny,Action<string> say,int look)
        {
            string label=look==2 ? "Ash-Greninja" : "Greninja";
            foreach (var source in donors)
            {
                if (source==null || !source.Folders.TryGetValue((658,0),out string folder)) continue;
                try
                {
                    using var bytes=new MemoryStream();
                    TrinityBattleModel.Prepare(source.Archive,folder,bytes,(source.Game,658,0),source.Prefix,folder,donor:true);
                    int Transfer(bool rare,Dictionary<string,TrinityTexture> textures)
                    {
                        bytes.Position=0;
                        var donor=new TrinityBattleModel(bytes,rare,0);
                        return new NatDexSurface(donor.Model,donor.Colors,donor.Effects).Upgrade(model,textures);
                    }
                    var a=new Dictionary<string,TrinityTexture>(normal);
                    var b=new Dictionary<string,TrinityTexture>(shiny);
                    int standard=Transfer(false,a), rare=Transfer(true,b);
                    if (standard==0 || rare==0) continue;
                    foreach (var pair in a) normal[pair.Key]=pair.Value;
                    foreach (var pair in b) shiny[pair.Key]=pair.Value;
                    say($"{label} texture detail from {source.Name} ({standard} normal, {rare} shiny samples).");
                    return;
                }
                catch (Exception e) when (Recoverable(e)) { SourceFiles.Skipped(say,$"{source.Name} texture upgrade skipped ({SourceFiles.Why(e)})"); }
            }
            say($"{label} uses the original Alola textures.");
        }

        // (a full drive, a game's drive that was taken out, a missing helper, a cancelled import: never "this one is left out")
        static bool Recoverable(Exception e) => !SourceFiles.Stops(e) && (e is IOException or InvalidDataException or ArgumentException
            or OverflowException or IndexOutOfRangeException or KeyNotFoundException or NotSupportedException or TimeoutException or ConvertException);

        // required: an automatic update has no one to see that a game's Pokemon went missing; it stops, and the installed layer stays.
        static Source Open(string root,string game,IKrakenDecoder decoder,Action<string> say,bool required)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            try { return game is "sv" or "za" ? new Source(root,game=="sv",decoder) : new Source(root,game,decoder); }
            catch (Exception e) when (Recoverable(e) || SourceFiles.IsFile(e))
            {
                string name=game=="sv" ? "Scarlet/Violet" : game=="za" ? "Legends Z-A" : game;
                if (required) throw new InvalidDataException($"The {name} dump could not be opened ({SourceFiles.Why(e)})",e);
                SourceFiles.Left(say,"the whole of "+name,e);
                return null;
            }
        }

        static IEnumerable<(int species,int form)> Candidates(IEnumerable<Source> sources,ISet<int> species) =>
            sources.SelectMany(g=>g.Archive==null ? (IEnumerable<(int species,int form)>)g.Folders.Keys : g.Rows.Keys).Distinct()
                .Where(k=>Target(k.species,k.form) && (species==null || species.Contains(k.species)));

        /// <summary>Which of these Pokemon neither Luminescent nor an import of these games has (paths in the order of the import's list; without
        /// games: which are there only through the import). Forms that exist in a battle only are never named. Reads the games' lists and tables, no model.</summary>
        internal static HashSet<(int species,int form)> Absent(IEnumerable<(int species,int form)> asked,string[] paths,IKrakenDecoder decoder,ISet<int> species)
        {
            var absent = asked.Where(k=>Target(k.species,k.form)).ToHashSet();
            if (absent.Count==0) return absent;
            var own = new Dictionary<int,Dictionary<string,object>>();
            int at = 0;
            if (OfficialRow.Tables(paths[0]==null ? null : Path.Combine(paths[0],Assets)).TryGetValue("Personal",out var rows))
                foreach (Dictionary<string,object> row in rows) own[at++] = row;
            // (as NatDexTables: a species of its own has its number's row, a form lies in the rows its species points to)
            int Of(int i,string field) => own.TryGetValue(i,out var row) ? Convert.ToInt32(row[field]) : 0;
            bool There(int i,int s) => Of(i,"monsno")==s && Of(i,"valid_flag")!=0;
            absent.RemoveWhere(k=>k.form==0 ? There(k.species,k.species)
                : k.form<Of(k.species,"form_max") && Of(k.species,"form_index")>0 && There(Of(k.species,"form_index")+k.form-1,k.species));
            if (absent.Count==0) return absent;
            string[] games = { null,"sv","Sword/Shield","Legends Arceus","za","Let's Go","Ultra Sun/Moon","Sun/Moon","X/Y","Omega Ruby/Alpha Sapphire" };
            var open = new List<Source>();
            try
            {
                Source violet = null;
                for (int i=1;i<games.Length && i<paths.Length;i++)
                {
                    // (one that cannot be opened: the import says so)
                    var g = Open(paths[i],games[i],decoder,_=>{},false);
                    if (g==null) continue;
                    open.Add(g);
                    if (i==1) violet = g;
                }
                var there = Candidates(open,species).ToHashSet();
                bool Usable(int s) => Of(s,"monsno")==s && Of(s,"gra_no")==s || violet!=null && violet.Rows.ContainsKey((s,0));
                there.RemoveWhere(k=>!Usable(k.species));
                there.RemoveWhere(k=>k.species>493 && k.form!=0 && !there.Contains((k.species,0)));
                absent.ExceptWith(there);
            }
            finally { foreach (var g in open) g.Dispose(); }
            return absent;
        }

        internal static bool Target(int s,int f)
        {
            if (s<1 || s>1025 || f<0 || f>63) return false;
            if (f == 0) return s > 493;
            if (s <= 493) return (s,f) switch {
                (19 or 20 or 26 or 27 or 28 or 37 or 38 or 50 or 51 or 52 or 53 or 58 or 59 or 74 or 75 or 76
                    or 77 or 78 or 79 or 83 or 88 or 89 or 100 or 101 or 103 or 105 or 110 or 122 or 144 or 145
                    or 146 or 157 or 194 or 199 or 211 or 215 or 222 or 263 or 264,1) => true,
                (25,>=7 and <=14) or (483 or 484,1) or (52 or 80,2) or (128,<=3) or (414,1 or 2) or (493,18) => true, _ => false
            };
            return (s,f) is not ((549 or 713,2) or (900,1) or (1007 or 1008,_) or (1017,>=8) or (800,3));
        }

        static IEnumerable<(int species,int form,string source)> Regional()
        {
            foreach (int s in new[]{19,20,26,27,28,37,38,50,51,52,53,74,75,76,88,89,103,105})
                yield return (s,1,"Let's Go or Sun/Moon");
            foreach (int s in new[]{77,78,79,83,110,122,144,145,146,199,222,263,264,562,618,554,52,80,555})
                yield return (s,s is 52 or 80 or 555 ? 2 : 1,"Sword/Shield");
            foreach (int s in new[]{58,59,100,101,157,211,215,503,549,570,571,628,705,706,713,724})
                yield return (s,1,"Legends Arceus or Scarlet/Violet");
            for (int f=1; f<=3; f++) yield return (128,f,"Scarlet/Violet");
            yield return (194,1,"Scarlet/Violet");
        }

        /// <summary>The National Dex layer's output version, written into NatDex/natdex.json as "output". BUMP IT whenever what
        /// the import writes into the layer changes (new or changed files, table rows, texts, or files it no longer writes), and
        /// add the change to OutputChanges under the new number: on start, a layer stamped older is imported again from the
        /// remembered dump folders (PcNatDexSources, PcNatDexJob.Plan), or the user is told what is out of date. Changes made at
        /// prepare time (MoveBundleUpgrade.ConverterVersion for the shader bundles) do not count here. 1 = a layer from before
        /// the stamp (natdex.json without "output").</summary>
        internal const int OutputVersion = 58;

        /// <summary>What each output version changed, in the words the start notice uses ("... are from an older version").</summary>
        internal static readonly (int version, string what)[] OutputChanges =
        {
            (2, "Legends Arceus ranged-attack clips"),
            (2, "Mega and Z-Move table rows"),
            (2, "Shed Tail texts"),
            (2, "Legends Z-A FXAA programs"),
            (2, "Mega Evolution finish effects"),
            (2, "Dynamax leftovers"),
            (3, "Terastal crystal placement table"),
            (4, "Curl-noise particle table"),
            (5, "battle rim light record"),
            (5, "Z-Move sound tracks"),
            (5, "TMs 101-104 for Luminescent's own species"),
            (7, "battle model sources"),
            (7, "Legends Z-A move attachment points"),
            // The Terapagos rows came in while OutputVersion was 7 (59ba787 filed them under 6), so layers stamped 7
            // can lack them: 8 is the first version that guarantees them.
            (8, "Terapagos abilities"),
            (8, "Tera Shell texts"),
            (8, "Terapagos' Stellar crown"),
            (8, "Scarlet/Violet layer colours on SSS surfaces"),
            (9, "layer colour weights on every shader"),
            (9, "per-form layer colours (Ogerpon's masks, Squawkabilly, Minior's cores)"),
            (10, "colour fits for Minior's cores and forms the HOME comparison had misaligned"),
            (11, "Light That Burns the Sky sound effects"),
            // The battle's arena probe now supplies reflections. Drop the unused default probe pair.
            (12, "Scarlet/Violet effect lighting files"),
            (13, "HOME colour fits for imported shiny Pokémon"),
            (14, "battle animation variants, Tera stance assets and particle programs"),
            (15, "Scarlet/Violet Terastal faint timelines"),
            (16, "Terastal faint flash, sparks and star filters"),
            (17, "Terastal faint sparks and mask and Stellar effect placement"),
            (18, "Scarlet/Violet faint animations"),
            (19, "Ogerpon’s Terastal forms and mask attachment points"),
            (20, "Ogerpon’s animated crystal masks and material programs"),
            (21, "Ogerpon’s mask reveal, body visibility and activation audio"),
            (22, "Terapagos’s activation scene and Nihil Light’s projectile range"),
            (23, "Scarlet and Violet’s type-specific Terastal hit effects and audio"),
            (24, "Nihil Light’s target height correction"),
            (25, "Light That Burns the Sky’s shake and sound timing"),
            (26, "Terastal crown sockets, per-form placement and camera focus"),
            (27, "Legends Z-A lens flare and vignette colours"),
            (28, "Sword and Shield move sounds from shared and species-specific banks"),
            (29, "Galar move alternatives from earlier Scarlet and Violet releases"),
            (30, "Scarlet and Violet’s Terastal faint camera effects and overhead particles"),
            (31, "Scarlet and Violet’s trainer transition from Terastal recall to battle idle"),
            (32, "Legends Arceus step-out animation sequences"),
            (33, "Order Up’s Tatsugiri materials and eye animations"),
            (34, "Sword and Shield move scaling and crowned Zacian and Zamazenta signature materials"),
            (35, "Sword and Shield move camera placement and lens settings"),
            (36, "Sword and Shield move attachment points and battle model sizes"),
            (37, "Sword and Shield glare profiles and shaders and Legends Z-A’s Nihil Light camera"),
            (38, "Sword and Shield models for Snipe Shot and other signature moves"),
            (39, "Sword and Shield battle positions for Teatime"),
            (40, "Legends Arceus move lighting, effect sockets and sounds played by a Pokémon"),
            (41, "HOME colours for normal and shiny Pokémon and Megas, and fifth-layer colours of Legends Z-A and Scarlet/Violet models"),
            (42, "the flames and other self-lit parts of Scarlet/Violet and Legends Z-A models"),
            (43, "Sword and Shield battle lines for Meteor Beam, Poltergeist and Thunder Cage"),
            (44, "Scarlet and Violet’s battle line for Revival Blessing"),
            (45, "real sizes for effects, followers and the Pokédex size comparison, and Pokédex entries, heights and weights of No. 906 and later"),
            (46, "battle lines from newer games for moves, abilities and items"),
            (HandheldSurfaces, "eyes, flames and see-through surfaces of Sun/Moon and Ultra Sun/Moon models"),
            (48, "Commander, Cud Chew and Poison Puppeteer, and the own data of Paldean Tauros, Paldean Wooper and female Basculegion"),
            (49, "the sounds of an Alpha Pokémon's appearance"),
            (50, "everyday motions for followers and visible wild Pokémon"),
            (51, "the Egg of a Clodsire (a Paldean Wooper) and the own data of Ogerpon's mask forms and male Basculegion, and the trade " +
                "evolutions of Kadabra, Machoke, Onix and Clamperl"),
            (FemaleLooks, "the females of Unfezant, Frillish, Jellicent, Pyroar and Hisuian Sneasel, which looked like the males, the female Mega Meowstic, " +
                "cosplay Pikachu, which wore the caps of cap Pikachu, and extra animations that only showed a Pokémon in its rest pose"),
            (53, "the items that fuse Pokémon or change their form, the Pokédex names, sizes and entries of Mega and other forms, form names in " +
                "your language, the icons of Alcremie, Maushold and Gimmighoul, Oricorio's Nectars in Floaroma Town and Furfrou's trims at home"),
            (54, "lists of wild Pokémon that still hold the Paradox Pokémon (they now come only through the distortion rifts)"),
            (BagItems, "the Mega Stones, Z-Crystals and Z-Power Ring for the Bag, with their pictures and the names of their pockets, and the symbols of Mega Evolution, " +
                "Z-Power, Ultra Burst and Terastallization for the move list"),
            (EyeShapes, "the eyes of Froakie, Frogadier, Greninja, Falinks, Yamask, Tadbulb, Bellibolt, Nymble and some others, which looked black or had no shape"),
            (57, "some sounds of moves, which were only noise"),
            (RaidScenesAdded, "the scenes of Scarlet/Violet that raids at rifts need (the shield, the cheers, the end of a raid), and the Tera Shards"),
        };

        /// <summary>The output version that only changed battle models made from Sun/Moon or Ultra Sun/Moon.</summary>
        internal const int HandheldSurfaces = 47;

        /// <summary>The output version that only changed looks by sex (SexLooks) and Pikachu's (SourceForms). The rest poses it leaves
        /// out are left out of an older layer's files as well.</summary>
        internal const int FemaleLooks = 52;

        /// <summary>The output version that only changed the items of Mega Evolution and Z-Moves (MegaItems) and added the symbols of these and
        /// Terastallization (GimmickIcons).</summary>
        internal const int BagItems = 55;

        /// <summary>The output version that only gave eyes of Scarlet/Violet's and Legends Z-A's models their lid pictures (TrinityTexture.Lid).</summary>
        internal const int EyeShapes = 56;

        /// <summary>The output version that only added the scenes of a raid (RaidScenes) and the Tera Shards (TeraShards), which come from Scarlet/Violet.</summary>
        internal const int RaidScenesAdded = 58;

        // Pokemon with such an eye that Sword/Shield lacks. Each of those games has at least one of them.
        static readonly int[] ShapedEyes = { 656, 657, 658, 911, 919, 938, 939, 956 };

        static bool HasShapedEyes(string modDir)
        {
            string models = modDir == null ? null : Path.Combine(modDir, "NatDex", "Models");
            if (models == null || !Directory.Exists(models)) return false;
            var starts = ShapedEyes.Select(species => $"pm{species:0000}_").ToArray();
            foreach (string file in Directory.EnumerateFiles(models, "*.lmodel"))            // (inside a data file only by the ending)
            {
                string name = Path.GetFileName(file);
                if (!starts.Any(s => name.StartsWith(s, StringComparison.Ordinal))) continue;
                try
                {
                    using var input = File.OpenRead(file);
                    if (!TrinityBattleModel.FromHandheld(input)) return true;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
            }
            return false;
        }

        /// <summary>Whether a version's changes concern a layer: the five above only one with such models, items or games.</summary>
        static bool Concerns(int version, string modDir) => version switch
        {
            HandheldSurfaces => HasHandheldModels(modDir),
            FemaleLooks => SexLooks.HasMales(modDir),
            EyeShapes => HasShapedEyes(modDir),
            RaidScenesAdded => Gen9(modDir),
            BagItems => modDir != null && (File.Exists(Path.Combine(modDir, "Mega", "mega_table.tsv")) || Gen9(modDir)),
            _ => true
        };

        // The versions that only added files of Scarlet/Violet, which Add makes alone.
        static readonly int[] Additions = { RaidScenesAdded };

        /// <summary>Whether all that a layer lacks is new files of Scarlet/Violet: they are put into it (Add), and nothing is imported again.</summary>
        internal static bool OnlyAdds(string modDir, int installed)
        {
            if (installed <= 0 || installed >= OutputVersion) return false;
            var lacking = OutputChanges.Where(c => c.version > installed && Concerns(c.version, modDir)).Select(c => c.version).ToList();
            return lacking.Count > 0 && lacking.All(v => Array.IndexOf(Additions, v) >= 0);
        }

        /// <summary>Makes what an OnlyAdds layer lacks, into an empty working folder; Lay puts it into the layer. template: the game's shader bundles.</summary>
        internal static void Add(string sv, string work, string template, IKrakenDecoder decoder, Action<string> say, Func<bool> cancelled)
        {
            SourceFiles.Use((sv, "Scarlet/Violet"));
            using var violet = Open(sv, "sv", decoder, say, true) ?? throw new InvalidDataException("Scarlet/Violet's files are needed for this");
            SourceFiles.Check(say);
            NatDexMoveMedia.Write(violet.Archive, sv, Path.Combine(work, "NatDex"), template, say, cancelled, new HashSet<int>(), new ImportSteps(null, null), RaidScenes.Is);
            TeraShards.Write(violet.Archive, Path.Combine(work, "NatDex"), say);
            // (nothing half: a layer that says it has this version is not looked at again)
            var losses = SourceFiles.Losses(3);
            if (losses.Count > 0) throw new InvalidDataException(string.Join("; ", losses));
            if (!Directory.Exists(Path.Combine(work, "NatDex", "Moves", RaidScenes.First.ToString(CultureInfo.InvariantCulture))))
                throw new InvalidDataException("These files of Scarlet/Violet have no raid scenes");
        }

        /// <summary>Puts a working folder's files into an installed layer (its data file, or a folder) and gives it this version. All of it counts at once in
        /// a data file; ended before that, the layer is of the older version still.</summary>
        internal static void Lay(string work, string layer)
        {
            bool single = File.Split(layer, out string file, out _);
            if (single) File.MountForWriting(file);
            try
            {
                string stamp = Path.Combine(layer, "NatDex", "natdex.json"), old = File.ReadAllText(stamp);
                string now = System.Text.RegularExpressions.Regex.Replace(old, "\"output\":[0-9]+", "\"output\":" + OutputVersion.ToString(CultureInfo.InvariantCulture));
                if (now == old) throw new InvalidDataException("NatDex/natdex.json has no version");
                foreach (string from in Directory.GetFiles(work, "*", SearchOption.AllDirectories))
                {
                    string to = Path.Combine(layer, Path.GetRelativePath(work, from));
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.WriteAllBytes(to, File.ReadAllBytes(from));
                }
                File.WriteAllText(stamp, now);
                if (single) File.Mount(file).Commit();
            }
            finally { if (single) File.Close(file); }
        }

        /// <summary>A working folder that cannot be laid while the game is on: kept as it is for the next start, with the stamp of the layer it was made for.</summary>
        internal static void KeepToLay(string work, string kept, string layer)
        {
            if (Directory.Exists(kept)) Directory.Delete(kept, true);
            Directory.CreateDirectory(kept);
            Directory.Move(work, Path.Combine(kept, "files"));
            File.WriteAllText(Path.Combine(kept, "for.txt"), For(layer));               // (last: without it the folder counts for nothing)
        }

        /// <summary>Lays what KeepToLay kept; only into the layer it was made for. The folder is gone afterwards.</summary>
        internal static bool LayKept(string kept, string layer)
        {
            try
            {
                string note = Path.Combine(kept, "for.txt");
                if (layer == null || !File.Exists(note) || File.ReadAllText(note) != For(layer)) return false;
                Lay(Path.Combine(kept, "files"), layer);
                return true;
            }
            finally { Directory.Delete(kept, true); }
        }

        static string For(string layer) => OutputVersion.ToString(CultureInfo.InvariantCulture) + "\n" + File.ReadAllText(Path.Combine(layer, "NatDex", "natdex.json"));

        /// <summary>The version a layer counts as: one that lacks only changes that do not concern it is current, so nobody has to
        /// import again for nothing.</summary>
        internal static int CountedVersion(string modDir, int installed) =>
            installed > 0 && installed < OutputVersion &&
            OutputChanges.Where(c => c.version > installed).Select(c => c.version).Distinct().All(v => !Concerns(v, modDir))
                ? OutputVersion : installed;

        internal static bool HasHandheldModels(string modDir)
        {
            string models = modDir == null ? null : Path.Combine(modDir, "NatDex", "Models");
            if (models == null || !Directory.Exists(models)) return false;
            foreach (string file in Directory.EnumerateFiles(models, "*.lmodel"))
                try
                {
                    using var input = File.OpenRead(file);
                    if (TrinityBattleModel.FromHandheld(input)) return true;
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
            return false;
        }

        /// <summary>The output version that added NatDex/Effects/curl_noise.bin (CurlTable.Import).</summary>
        internal const int CurlTableSince = 4;

        /// <summary>A layer of `installed` whose Scarlet/Violet effects need the curl-noise table it does not have yet: stamped
        /// before CurlTableSince and built with Scarlet/Violet ("gen9" in natdex.json). Its update needs that dump
        /// (PcNatDexSources.Assess, curlFromDump).</summary>
        internal static bool NeedsCurlTable(string modDir, int installed)
        {
            if (modDir == null || installed <= 0 || installed >= CurlTableSince) return false;
            return MissingGen9Curl(modDir);
        }

        static bool MissingGen9Curl(string modDir)
        {
            return !File.Exists(Path.Combine(modDir, "NatDex", "Effects", "curl_noise.bin")) && Gen9(modDir);
        }

        // Built with Scarlet/Violet.
        static bool Gen9(string modDir)
        {
            try
            {
                return Json.Parse(File.ReadAllText(Path.Combine(modDir, "NatDex", "natdex.json"))) is Dictionary<string, object> j &&
                       j.TryGetValue("gen9", out var v) && v is bool gen9 && gen9;
            }
            catch (Exception) { return false; }     // (unreadable: the stale notice still asks for the import)
        }

        /// <summary>In the layer: what its import left out, one line each (SourceFiles.Gone). Not there when that is nothing.</summary>
        internal const string LeftFile = "left.txt";

        /// <summary>Throws when the new layer must not take the installed one's place. An automatic update has no one to see that something of a
        /// game could not be read: it stops when it would lose what the installed layer has.</summary>
        internal static void ValidateReplacement(string previous, string output, bool automatic = false)
        {
            if (automatic && previous != null)
            {
                static string[] Left(string layer)
                {
                    string file = Path.Combine(layer, "NatDex", LeftFile);
                    return File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>();
                }
                var lost = Left(Path.Combine(output, Assets)).Except(Left(previous)).ToList();
                if (lost.Count > 0)
                    throw new InvalidDataException("The update would leave out what the installed National Dex has: " + string.Join("; ", lost.Take(3)) +
                        (lost.Count > 3 ? $"; and {lost.Count - 3} more" : "") + ". To go on without it, import the National Dex from the start menu");
            }
            // The mod importer flattens StreamingAssets only when installing the generated source.
            // An explicit replacement without Gen 9 effects does not need the old layer's curl table.
            if (!NeedsCurlTable(previous, LayerVersion(previous))) return;
            string generated = Path.Combine(output, Assets);
            if (MissingGen9Curl(generated))
                throw new InvalidDataException("Cannot update without the curl-noise table. Check exefs/main in Scarlet, Violet or Legends Z-A.");
        }

        /// <summary>The installed layer's output version: 0 no National Dex layer in modDir, 1 a layer from before the stamp.</summary>
        internal static int LayerVersion(string modDir)
        {
            string file = modDir == null ? null : Path.Combine(modDir, "NatDex", "natdex.json");
            if (file == null || !File.Exists(file)) return 0;
            try
            {
                if (Json.Parse(File.ReadAllText(file)) is Dictionary<string, object> j && j.TryGetValue("output", out var v) && v is long n)
                    return (int)Math.Max(1, Math.Min(n, int.MaxValue));
            }
            catch (Exception) { }               // (unreadable: as old as it gets)
            return 1;
        }

        /// <summary>The changes a layer of `installed` lacks, as one phrase ("A, B and C"); null when it is current. Without the layer's
        /// folder, every change counts.</summary>
        internal static List<string> ChangesSince(int installed, string modDir = null) =>
            OutputChanges.Where(c => c.version > installed && (modDir == null || Concerns(c.version, modDir))).Select(c => c.what).Distinct().ToList();

        internal static string StaleSince(int installed, string modDir = null)
        {
            var what = ChangesSince(installed, modDir);
            if (what.Count == 0) return null;
            return what.Count == 1 ? what[0] : string.Join(", ", what.Take(what.Count - 1)) + " and " + what[what.Count - 1];
        }

        /// <summary>Told the name of each part of Build as it begins (PcPlatform.PcStageLog: the memory it takes).</summary>
        internal static Action<string> Stage;

        /// <summary>Counts how far Build is, or null.</summary>
        internal static NatDexProgress Progress;

        // Only publish a complete layer. Missing optional archives leave the installed mod untouched.
        internal static int Build(string lumi,string sv,string za,string output,IKrakenDecoder decoder,
            Action<string> say, ISet<int> species = null,string swsh = null,string la = null,string lg = null,string bdsp = null,
            string sm = null,string usum = null,string xy = null,string oras = null,Func<bool> cancelled = null,
            string homeBlueprints = null,string vanilla = null,bool complete = false,string from = null)
        {
            // The folder holding vanilla BDSP's AssetAssistant: the converted data root, else the dump's.
            vanilla ??= bdsp==null ? null : Path.Combine(bdsp,Assets);
            bool single = File.Split(output,out _,out _);
            if (from==null ? Directory.Exists(output) : !single) throw new IOException("Expected a fresh National Dex output directory");
            SourceFiles.Use((lumi,"Luminescent"),(sv,"Scarlet/Violet"),(za,"Legends Z-A"),(swsh,"Sword/Shield"),(la,"Legends Arceus"),(lg,"Let's Go"),
                (bdsp,"Brilliant Diamond"),(sm,"Sun/Moon"),(usum,"Ultra Sun/Moon"),(xy,"X/Y"),(oras,"Omega Ruby/Alpha Sapphire"));
            var report = new List<string>();
            var progress = say;
            ImportSteps steps = null;
            say = message => { report.Add(message); steps?.Told(message); progress(message); };
            // A part that is not needed for the rest: what cannot be read of it is left out, and the import goes on.
            bool Part(string what,Action make)
            {
                Stage?.Invoke(what);
                try { make(); return true; }
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e)) { SourceFiles.Left(say,what,e); return false; }
                finally { Stage?.Invoke("tables and texts"); }
            }
            Stage?.Invoke("opening the games");
            using var violet = Open(sv,"sv",decoder,say,complete);
            using var legends = Open(za,"za",decoder,say,complete);
            if (violet == null) say("Scarlet/Violet absent. No new species beyond Luminescent's limit.");
            if (legends == null) say("Legends Z-A absent. Its exclusive models are unavailable.");
            // (a copy without its update: only what it really lacks is left out; said on the import's pages as well)
            foreach (var older in NatDexContents.Of(new[]{null,sv,swsh,null,za},decoder))
                say(string.Format(NatDexContents.Said,older.Slot switch { 1 => "Scarlet/Violet", 2 => "Sword/Shield", _ => "Legends Z-A" },older.English)+" "+NatDexContents.Later);
            using var galar = Open(swsh,"Sword/Shield",decoder,say,complete);
            using var hisui = Open(la,"Legends Arceus",decoder,say,complete);
            using var kanto = Open(lg,"Let's Go",decoder,say,complete);
            using var ultra=Open(usum,"Ultra Sun/Moon",decoder,say,complete);
            using var sun=Open(sm,"Sun/Moon",decoder,say,complete);
            if (ultra==null && sun==null) say("Sun/Moon or Ultra Sun/Moon adds Ash-Greninja and older species models.");
            using var hoenn=Open(oras,"Omega Ruby/Alpha Sapphire",decoder,say,complete);
            using var kalos=Open(xy,"X/Y",decoder,say,complete);
            var donors = new[]{legends,violet};
            // Battle models: the newest game that has the (species, look) wins, by
            // release date: Z-A, Scarlet/Violet, Legends Arceus, Sword/Shield, Let's Go, Ultra Sun/Moon, Sun/Moon, ORAS, X/Y.
            // Animation variants (PrepareVariants) list their takes in the same order.
            var sources = new[]{legends,violet,hisui,galar,kanto,ultra,sun,hoenn,kalos}.Where(g=>g!=null).ToArray();
            if (sources.Length==0) return 0;
            SourceFiles.Check(say);
            // (a data file is written where it is asked for: nobody takes it for finished before it is installed)
            PackFile pack = null;
            if (single)
            {
                pack=File.MountForWriting(output);
                pack.KeepRoomForSounds(64L << 20);                            // (NatDexVoice comes after many GB of models)
            }
            steps = new ImportSteps(from==null ? null : pack,from) { Again = report.Add, Passed = name => Progress?.Step(name) };
            if (steps.Kept>0) progress($"Going on with the import that was stopped: {steps.Kept} finished steps are kept.");
            string stage = single ? output : output+"-"+Guid.NewGuid().ToString("N");
            string dir = Path.Combine(stage,Assets,"NatDex"), models = Path.Combine(dir,"Models");
            Directory.CreateDirectory(models);
            bool built = false;
            try
            {
                NatDexTables tables = null;
                var items = new NatDexItems();

                var candidates = Candidates(sources,species).OrderBy(k=>k.species).ThenBy(k=>k.form).ToList();
                var done = new HashSet<(int species,int form)>();
                // (counted for the newest game that has it, as the models are taken)
                var bySlot = new Dictionary<Source,int>();
                foreach (var (game,slot) in new[]{(violet,1),(galar,2),(hisui,3),(legends,4),(kanto,5),(ultra,6),(sun,7),(kalos,8),(hoenn,9)}) if (game!=null) bySlot[game]=slot;
                int From((int species,int form) k) => bySlot[sources.First(g=>g.Archive==null ? g.Folders.ContainsKey(k) : g.Rows.ContainsKey(k))];
                var asked = new int[10];
                foreach (var k in candidates) asked[From(k)]++;
                Progress?.Plan(Enumerable.Range(0,10).Select(bySlot.ContainsValue).ToArray(),asked,species==null || species.Count==0);
                var newMoves = NatDexMoves.Present(violet?.Archive);
                bool gen9 = newMoves.Count>0;
                var newAbilities = gen9 ? NatDexMoves.Abilities(violet.Archive) : null;
                // Moves 827-850 come from Violet only (off without a Violet dump): Legends Arceus is not turn-based,
                // so its numbers do not count.
                if (!gen9) say(violet==null ? "Gen 9 moves, abilities and items off. They come from Scarlet/Violet." : "Gen 9 moves, abilities and items off. Supply an updated copy of Scarlet/Violet.");
                else if (Enumerable.Range(NatDexMoves.First,NatDexMoves.Last-NatDexMoves.First+1).Where(id=>!newMoves.Contains(id)).ToList() is { Count: >0 } no)
                    say("This copy of Scarlet/Violet has no moves "+string.Join(",",no)+".");
                if (galar==null) say("Sword/Shield adds Galar models and fossil digging.");
                if (hisui==null) say("Legends Arceus adds Hisuian and Origin forms.");
                if (kanto==null) say("Let's Go adds Alolan models and Meltan/Melmetal.");
                var names = MegaImport.Aligned.Select(t=>t.table).Append("ItemTable").Append("UgItemTable");
                var older = OfficialRow.Tables(vanilla);
                MegaImport.Rewrite(lumi,stage,Personal,violet!=null ? names.Append("WazaTable") : names,data=>{
                    items.Apply(data["ItemTable"],gen9 ? violet.Archive : null,legends?.Archive,hisui==null ? null : la,galar==null ? null : swsh,dir,say);
                    tables = new NatDexTables(data,violet?.Rows ?? new(),legends?.Rows ?? new(),newMoves,newAbilities,items);
                    // Luminescent's rows that are an older title's values take Violet's (its own changes stay).
                    var shield = new Dictionary<(int species,int form),OfficialRow>();
                    Part("Sword/Shield's values and move lists",()=>shield=OfficialRow.Shield(galar==null ? null : swsh));
                    foreach (string line in tables.Newest(OfficialRow.Bdsp(older),shield)
                        .Concat(NatDexTables.NewestMoves(data.GetValueOrDefault("WazaTable"),older.GetValueOrDefault("Waza"),violet?.Archive))
                        .Concat(tables.NewestMachines(older,shield)))
                        report.Add("Newest values: "+line);
                    if (gen9) NatDexMoves.Apply(lumi,stage,violet.Archive,data["WazaTable"],items,newMoves,newAbilities);
                    if (violet!=null || legends!=null) Part("swirling particles",()=>CurlTable.Import(new[]{violet==null ? null : sv,legends==null ? null : za},dir,say));
                    Stage?.Invoke("models");
                    var tried = new int[10];
                    int last = 0;
                    foreach (var (s,f) in candidates)
                    {
                        if (last>0) Progress?.Did("models "+last,++tried[last],asked[last]);
                        last = From((s,f));
                        if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                        if (s==1017 && f>=4 && (!gen9 || !done.Contains((s,f-4)))) continue;
                        if (!tables.CanUse(s,f) || (s>493 && f!=0 && !done.Contains((s,0)))) continue;
                        if (steps.Do($"model {s} {f}",()=>Model(s,f) ? "1" : "").Length==0) continue;
                        done.Add((s,f));
                        if (done.Count%25==0) say($"Prepared {done.Count} National Dex models and variants.");
                    }
                    for (int i=1;i<10;i++) Progress?.Did("models "+i);
                    bool Model(int s,int f)
                    {
                        foreach (var g in sources)
                        {
                            if (!g.Prepare(s,f,models,say,donors)) continue;
                            if (g==violet && TrinityBattleModel.HasPanels(s))
                            {
                                string key=$"pm{s:D4}_{f:D2}";
                                string reference=Path.Combine(homeBlueprints ?? Path.Combine(sv,"home_blueprints"),key+".json");
                                using var panel=new MemoryStream();
                                if (File.Exists(reference) && TrinityBattleModel.PanelLoop.Prepare(File.ReadAllText(reference),panel))
                                    File.WriteAllBytes(Path.Combine(models,key+"_00.lpanel"),panel.ToArray());
                                else say($"No HOME panel loop for {s}/{f}. Retained the Violet material.");
                            }
                            // The female where she looks different, from the newest game that has her.
                            sources.FirstOrDefault(h=>h.Prepare(s,f+SexLooks.Female,models,say,donors));
                            return true;
                        }
                        return false;
                    }
                    Stage?.Invoke("tables and texts");
                    tables.Apply(done,shield);
                    // Luminescent's balance, as rules and our picks, for the rows Luminescent does not have.
                    foreach (string line in tables.Balance(data.GetValueOrDefault("WazaTable"))) report.Add("Luminescent-style balance: "+line);
                    new NatDexEvolution().Write(dir,tables,data["ItemTable"],vanilla,galar==null ? null : swsh);
                    NatDexFossilImport.Apply(lumi,stage,dir,galar==null ? null : swsh,tables,data["UgItemTable"],say);
                });
                if (violet!=null && done.Any(k=>TrinityBattleModel.HasPanels(k.Item1)))
                    steps.Do("panels",()=>{ TrinityPresentation.CompilePanels?.Invoke(Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders"),models); return null; });
                int bases = done.Count(k=>k.form==0), forms = done.Count-bases;
                say($"National Dex added {bases} species and {forms} forms. {candidates.Count-done.Count} candidates skipped.");
                var missing = Enumerable.Range(494,532).Where(s=>(species==null || species.Contains(s))
                    && !done.Contains((s,0)) && !tables.OriginalSpecies.Contains(s)).ToList();
                if (missing.Count>0) say("Unavailable national numbers within selection: "+string.Join(",",missing));
                foreach (var group in Regional().Where(k=>(species==null || species.Contains(k.species)) &&
                    !done.Contains((k.species,k.form))).GroupBy(k=>k.source))
                    say("Missing regional models from "+group.Key+": "+string.Join(",",group.Select(k=>$"{k.species}/{k.form}")));
                var skipped = candidates.Except(done).Select(k=>$"{k.species}/{k.form}").ToList();
                if (skipped.Count>0) say("Unavailable source rows: "+string.Join(",",skipped));
                int animated=0;
                Part("extra battle animations",()=>animated=PrepareVariants(sources,dir,species,say,cancelled,steps));
                Part("everyday motions",()=>PrepareLively(sources,dir,species,say,cancelled,steps));
                if (done.Count==0 && kanto==null && animated==0) return 0;
                MegaImport.Rewrite(lumi,stage,Catalog,new[]{"PokemonInfo","ShopTable"},data=>{
                    tables.Catalog(data["PokemonInfo"],new());
                    string baseBattle=vanilla==null ? null : Path.Combine(vanilla,"AssetAssistant","Pokemon Database","pokemons","battle");
                    NatDexTables.RepairHosts(data["PokemonInfo"],tables.Enabled,name=>
                        File.Exists(LumiOriginals.Look(lumi,"AssetAssistant/Pokemon Database/pokemons/battle/"+name)) || (baseBattle!=null && File.Exists(Path.Combine(baseBattle,name))));
                    items.Shops(data["ShopTable"],tables.Enabled.Contains((741,0)));
                });
                NatDexLabels.Apply(lumi,stage,tables,violet?.Archive);
                // (newest game first, as for the models)
                var battle = new List<NatDexLabels.BattleText>();
                if (legends!=null) battle.Add(NatDexLabels.Packed(legends.Archive,"ik_message"));
                if (violet!=null) battle.Add(NatDexLabels.Packed(violet.Archive,"message"));
                foreach (string root in new[]{hisui==null ? null : la,galar==null ? null : swsh})
                    if (root!=null) battle.Add(NatDexLabels.Loose(root));
                if (battle.Count>0)
                {
                    Part("battle lines of newer games",()=>NatDexLabels.ApplyBattle(lumi,stage,battle,say));
                    Part("form names in other languages",()=>NatDexLabels.FormNames(lumi,stage,battle,say));
                }
                Part("names of the Origin items",()=>items.LooseMessages(lumi,stage,la));
                NatDexScripts.Apply(lumi,stage,items.Gives);
                NatDexFormPeople.Apply(lumi,stage,items.SellsNectar,Enumerable.Range(1,9).All(f=>tables.Enabled.Contains((676,f))));
                Part("cries",()=>NatDexVoice.Write(lumi,stage,violet==null ? null : sv,tables,say));
                Part("sounds of Alpha Pokémon",()=>AlphaSounds.Write(legends==null ? null : za,hisui==null ? null : la,dir,say));
                string moveShaders=Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders");
                // A pre-DLC dump can supply scenes for moves already in the Galar
                // tables. Keep the Gen 9 rules gate separate. Import Violet first
                // so a broken optional pack can be discarded in this fresh stage
                // without touching the other games' move files.
                if (violet!=null)
                {
                    Stage?.Invoke("move scenes of Scarlet/Violet");
                    try { NatDexMoveMedia.Write(violet.Archive,sv,dir,moveShaders,say,cancelled,newMoves,steps); }
                    catch (Exception e) when (!gen9 && e is (InvalidDataException or EndOfStreamException or ArgumentException or OverflowException or KeyNotFoundException))
                    {
                        string partial=Path.Combine(dir,"Moves");
                        if (Directory.Exists(partial)) Directory.Delete(partial,true);
                        SourceFiles.Skipped(say,$"Incomplete Scarlet/Violet move alternatives: {SourceFiles.Why(e)}");
                    }
                    // (a scene without all its files is not played: the move then runs without one)
                    catch (Exception e) when (gen9 && (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e))) { SourceFiles.Left(say,"move scenes of Scarlet/Violet",e); }
                }
                Part("move scenes of other games",()=>NatDexMoveMedia.ReportSequences(galar==null ? null : swsh,hisui==null ? null : la,legends?.Archive,say,dir,decoder,cancelled,za,steps));
                Stage?.Invoke("shaders of the move scenes");
                NatDexMoveMedia.CompileSources(dir,moveShaders,say,cancelled,steps);
                if (legends!=null)
                    Part("Legends Z-A's attack motions",()=>say("Z-A battle locator skeletons for forms Scarlet/Violet lacks: "+
                        steps.Do("Z-A locators",()=>NatDexMoveMedia.WriteLocators(legends.Archive,Path.Combine(dir,"Moves"),cancelled,"ik_",true,say).ToString())));
                if (gen9 && !Part("Terastal scenes",()=>
                {
                    string[] tera = steps.Do("Terastal scenes",()=>
                    {
                        int jewels = TeraMedia.Write(violet.Archive,dir,cancelled);
                        say(jewels == 0 ? "Tera resources incomplete, skipping jewel set" :
                            $"Imported {jewels} Tera jewel resources");
                        int scenes = jewels==0 ? 0 : TeraScene.Write(violet.Archive,Path.Combine(dir,"TeraScene"),cancelled);
                        if (scenes!=0)
                        {
                            say($"Imported {scenes} Tera activation resources");
                            try
                            {
                                int sounds=TeraScene.WriteAudio(violet.Archive,sv,Path.Combine(dir,"TeraScene"),cancelled,message=>say(message));
                                say($"Imported {sounds} Tera activation and faint sounds");
                            }
                            catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is InvalidDataException or FileNotFoundException))
                            {
                                SourceFiles.Skipped(say,"Incomplete Tera activation audio: "+SourceFiles.Why(ex));
                            }
                            int trainerFiles=TeraScene.WriteTrainer(violet.Archive,Path.Combine(dir,"TeraScene"),cancelled);
                            if (trainerFiles>0)
                            {
                                int props=TeraFaintBall.Write(violet.Archive,Path.Combine(dir,"TeraScene"),cancelled);
                                say($"Imported {props} Terastal recall ball resources");
                            }
                            say(trainerFiles==0 ? "Tera trainer unavailable, retaining the short sequence" :
                                $"Imported {trainerFiles} trainer and orb resources");
                        }
                        return jewels+" "+scenes;
                    }).Split(' ');
                    int jewels = int.Parse(tera[0]), scenes = int.Parse(tera[1]);
                    if (jewels > 0 && TrinityPresentation.CompileMove != null)
                    {
                        if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                        say("Compiling Tera jewel shaders");
                        Compile("Tera");
                        if (scenes!=0)
                        {
                            if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                            say("Compiling Tera activation shaders");
                            Compile("TeraScene");
                        }
                        void Compile(string part) => steps.Do("shaders "+part,()=>{ MoveBundleUpgrade.CompileMove(moveShaders,Path.Combine(dir,part)); return null; });
                    }
                }))
                    // (half a set would be played: none is, and the change happens without a scene)
                    foreach (string part in new[]{"Tera","TeraScene"})
                        if (Directory.Exists(Path.Combine(dir,part))) Directory.Delete(Path.Combine(dir,part),true);
                new NatDexEncounters().Write(lumi,dir,tables,violet?.Archive,galar==null ? null : swsh,decoder,say);
                File.WriteAllText(Path.Combine(dir,"natdex.json"),
                    $"{{\"format\":1,\"output\":{OutputVersion},\"mod\":\"National Dex\",\"species\":{bases},\"forms\":{forms},\"gen9\":{(gen9 ? "true" : "false")}}}");
                // Personal, messages and catalog must all come from one
                // snapshot. Only publish once both passes have succeeded.
                // Mega forms and their lines come from whichever of Let's Go, Ultra Sun/Moon and Z-A are supplied.
                if (kanto != null || ultra != null || legends != null)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    say("Preparing Mega forms…");
                    Stage?.Invoke("Mega forms");
                    string weather = usum;
                    if (weather != null && ((Directory.Exists(weather) && !File.Exists(Path.Combine(weather,"a/0/8/7"))) ||
                        (ultra != null && File.Exists(weather) && UltraEffects.IsArchive(weather))))
                        weather = null; // A model-only GARC contains no effect banks.
                    int rules = MegaImport.Build(lumi,legends==null ? null : za,kanto==null ? null : lg,stage,decoder,stage,weather,cancelled,say,galar==null ? null : swsh,steps);
                    say($"Prepared {rules} transformation rules.");
                    string table=Path.Combine(stage,Assets,"Mega","mega_table.tsv");
                    if (File.Exists(table))
                        foreach (string line in File.ReadLines(table).Where(l=>l.StartsWith("# "+MegaImport.ZLog,StringComparison.Ordinal)))
                            say(line.Substring(2));
                }
                Progress?.Built();
                Stage?.Invoke("pictures and sizes");
                if (violet!=null) TeraShards.Write(violet.Archive,Path.Combine(stage,Assets,"NatDex"),say);
                GimmickIcons.Import(legends?.Archive,violet?.Archive,ultra==null ? null : usum,kanto==null ? null : Path.Combine(lg,"romfs/bin"),
                    Path.Combine(stage,Assets,"NatDex","icons"),say);
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                say($"Size columns for {TrueSize.Apply(lumi,stage,say,cancelled)} rows of imported Pokémon.");
                SourceFiles.StillThere();
                var gone=SourceFiles.Gone();
                if (gone.Count>0) File.WriteAllLines(Path.Combine(dir,LeftFile),gone);
                var losses=SourceFiles.Losses();
                if (losses.Count>0) { report.Add("Files that could not be read:"); report.AddRange(losses); }
                if (TrinityPresentation.CompileMove==null) say("Shader converter absent: no move, Mega or Tera program was converted.");
                else foreach (string line in TrinityPresentation.CoverageReport(stage)) say(line);
                report.Insert(0,"Sources used with Luminescent: "+string.Join(", ",sources.Select(g=>g.Name)));
                File.WriteAllLines(Path.Combine(dir,"report.txt"),report);
                steps.Finish();
                built=true;
                if (!single) Directory.Move(stage,output);
                return Math.Max(1,done.Count);
            }
            finally
            {
                if (single) { if (!built) { steps.Stop(); if (from==null) File.Delete(output); } }
                else if (Directory.Exists(stage)) Directory.Delete(stage,true);
            }
        }
    }
}
