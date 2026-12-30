// PC platform layer: animation donors are independent of the selected mesh.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static partial class NatDexImport
    {
        internal sealed partial class Source
        {
            static readonly string[] Battle={
                "ba10_waitA01","ba10_waitB01",null,"ba01_landA01","ba01_landB01","ba01_landC01",null,
                "ba02_roar01","ba20_buturi01","ba20_buturi02",null,null,"ba21_tokusyu01","ba21_tokusyu02",
                "ba21_tokusyu03",null,"ba30_damageS01","ba41_down01"
            };
            static readonly string[] Social={
                "kw01_wait01","kw10_respond01","kw11_turnA01",null,"kw20_drowseA01","kw20_drowseB01","kw20_drowseC01",
                "kw21_sleepA01","kw21_sleepB01","kw30_hate01",null,"kw32_happyA01","kw32_happyB01",
                "kw32_happyC01","kw33_moveA01",null,"kw33_moveC01",null,"kw34_lonely01",
                "kw35_playA01",null,"kw36_mad01","kw50_eatA01","kw50_eatB01","kw50_eatC01","kw60_touch01"
            };
            static readonly string[] FieldSlots={"ba10_waitB01",null,"fi20_walk01","fi21_run01"};
            static readonly string[] Packed=Battle.Concat(Social).Concat(FieldSlots).Append("kw11_turnB01").Append("kw33_moveB01").Where(s=>s!=null).Distinct().ToArray();
            static readonly (string file,string slot)[] Named={
                ("0001_battlewait01_loop",Battle[0]),("0000_defaultwait01_loop",Battle[1]),
                ("0012_battleidle02",Battle[0]),("0010_defaultidle01",Battle[0]),("0011_defaultidle02",Battle[0]),
                ("0030_walk01_loop",FieldSlots[2]),("0100_run01_loop",FieldSlots[3]),
                ("0152_jumpdown01_start",Battle[4]),("0155_land02",Battle[4]),
                ("0310_appeal01","extra.appeal"),("0320_refresh01","extra.refresh"),
                ("0330_lookaround01","extra.lookaround"),("0560_notice01","extra.notice"),
                ("0566_inquiringly01","extra.inquiry"),("0630_directionattack01",Battle[8]),
                ("0631_directionattack02",Battle[9]),("0283_sleepidle01","extra.sleepidle"),
                ("0300_roar01",Battle[7]),("0400_attack01",Battle[8]),("0410_attack02",Battle[9]),
                ("0450_rangeattack01",Battle[12]),("0500_damage01",Battle[16]),("0501_damage02",MotionVariants.SecondDamage),
                ("0520_down01_start",Battle[17]),("0550_glad01",Social[12]),("0563_hate01",Social[9])
            };

            // Keep components from a single stance and archive together. A loop
            // on its own can start prone or airborne, so never shuffle the pieces.
            static readonly (string slot,string[] keys)[] Sequences={
                ("extra.rest",new[]{"0270_rest01_start","0271_rest01_loop","0272_rest01_end"}),
                ("extra.sleep",new[]{"0280_sleep01_start","0281_sleep01_loop","0282_sleep01_end"}),
                ("extra.eat",new[]{"0290_eat01_start","0291_eat01_loop","0292_eat01_end"}),
                ("extra.eat",new[]{"0293_eat02_start","0294_eat02_loop","0295_eat02_end"}),
                ("extra.search",new[]{"0330_search01_start","0331_search01_loop","0332_search01_end"}),
                ("extra.attack",new[]{"0420_attack03_start","0421_attack03_loop","0422_attack03_end"}),
                ("extra.range",new[]{"0460_rangeattack02_start","0461_rangeattack02_loop","0462_rangeattack02_end"}),
                (Battle[16],MotionVariants.HisuiDamage),
                ("extra.stun",new[]{"0510_stun01_start","0511_stun01_loop","0512_stun01_end"}),
                ("extra.field",new[]{"0580_fieldaction01_start","0581_fieldaction01_loop","0582_fieldaction01_end"}),
                ("extra.lookback",new[]{"5001_lookback01_start","5002_lookback01_loop","5003_lookback01_end"}),
                ("extra.step",new[]{"0140_stepin01_start","0141_stepin01","0142_stepin01_end"}),
                (MotionVariants.StepOut,MotionVariants.HisuiStep),
                ("extra.jump",new[]{"0150_jumpup01_start","0151_jumpup01_loop","0152_jumpdown01_start","0153_jumpdown01_loop","0155_land02"})
            };

            internal void Collect(string folder,MotionVariants variants,Dictionary<TrinityMotion,TrinityModel> origins,
                Action<string> say)
            {
                TrinityModel rig=null;
                int idle=-1;
                void Keep(string slot,TrinityMotion clip,bool centimetres)
                {
                    if (centimetres)
                        foreach (var part in clip.Sections())
                        foreach (var tracks in part.Bones.Values) tracks[2]?.Translate(Vector3.Zero,100);
                    if (idle<0 && (slot is "ba10_waitA01" or "ba10_waitB01")) idle=MotionVariants.Posed(clip,rig).open;
                    var posed=MotionVariants.HasAction(slot) ? default : MotionVariants.Posed(clip,rig);
                    if (MotionVariants.TestClip(slot,clip.Frames,posed,idle)) variants.Rested.Add(slot+" from "+Name);
                    else if (variants.Add(slot,clip,origins)) origins.Add(clip,rig);
                }
                void Attempt(string name,Action read)
                {
                    try { read(); }
                    catch (Exception ex) when (Recoverable(ex))
                    {
                        if (SourceFiles.IsFile(ex)) SourceFiles.Left(say,"extra animations ("+Name+", "+folder+")",ex);
                        else SourceFiles.Skipped(say,$"Skipped animation {Name} {folder} {name}: {SourceFiles.Why(ex)}");
                    }
                }
                if (alola!=null)
                {
                    int id=int.Parse(folder);
                    byte[] mesh=alola.Parts(id)[0];
                    rig=alola.Gen6 ? AlolaModel.LoadBch(mesh) : AlolaModel.Load(mesh);
                    void Group(int offset,string[] slots)
                    {
                        var parts=alola.Parts(id+offset);
                        void Store(int index,TrinityMotion clip)
                        {
                            string action=slots.ElementAtOrDefault(index);
                            if (action!=null || MotionVariants.BodyAction(clip))
                                Keep(action ?? "extra.handheld",clip,true);
                        }
                        if (alola.Gen6)
                        {
                            // Several alternate forms share the ordinary model's clips. Their
                            // padded animation block has an explicit zero entry count.
                            if (parts.Length==0 || parts[0].Length<8 || BitConverter.ToInt32(parts[0],0)==0) return;
                            int count=BitConverter.ToInt32(parts[0],0);
                            if ((uint)count>512) throw new InvalidDataException("Bad animation count");
                            foreach (var pair in BchMotion.Read(parts[0],rig,Enumerable.Range(0,count-1).ToArray()))
                                Store(pair.Key,pair.Value);
                        }
                        else for (int i=0;i<parts.Length;i++)
                            if (parts[i].Length>=4 && BitConverter.ToInt32(parts[i],0)==0x60000)
                                Attempt($"pack {offset} clip {i}",()=>Store(i,AlolaMotion.Read(parts[i],rig)));
                    }
                    Attempt("battle",()=>Group(alola.Gen6 ? 5 : 4,Battle));
                    Attempt("social",()=>Group(alola.Gen6 ? 6 : 5,Social));
                    if (!alola.Gen6)
                    {
                        Attempt("field",()=>Group(6,FieldSlots));
                        Attempt("additional",()=>Group(7,Array.Empty<string>()));
                    }
                    return;
                }
                GfPack pack=null;
                if (Archive==null)
                {
                    string file=Path.Combine(packs,folder+".gfpak");
                    if (!File.Exists(file)) return;
                    pack=new GfPack(file,kraken);
                }
                string stem=pack?.Stem ?? Prefix+"pokemon/data/"+folder.Substring(0,6)+"/"+folder+"/"+folder;
                bool Has(string file)=>pack!=null ? pack.Has(file) : Archive.Has(file);
                byte[] Read(string file)=>pack!=null ? pack.Read(file) : Archive.Read(file);
                bool packed=pack!=null && !arceus;
                if (packed) rig=GfModel.Load(Read(stem+".gfbmdl"));
                else
                {
                    if (!Has(stem+".trskl")) return;
                    rig=new TrinityModel();
                    rig.Skeleton(new TrinityTable(Read(stem+".trskl")));
                }
                var consumed=new HashSet<ulong>();
                TrinityMotion Load(string file)
                {
                    consumed.Add(TrinityArchive.Hash(file));
                    byte[] bytes=Read(file);
                    var clip=new TrinityMotion(bytes);
                    string companion=Path.ChangeExtension(file,"tracm");
                    if (packed) TrinityBattleModel.ReadVisibility(new TrinityTable(bytes),clip,rig,true);
                    else if (Has(companion)) clip.VariantMaterial=Read(companion);
                    return clip;
                }
                void Take(string file,string slot)
                {
                    if (Has(file)) Attempt(file,()=>Keep(slot,Load(file),packed));
                }
                if (packed)
                {
                    foreach (string slot in Packed) Take(stem+"_"+slot+".gfbanm",slot);
                }
                else
                {
                    // A swimmer's stance may add a prop (Gholdengo's board).
                    // Keep alternate stances available in the viewer without
                    // switching locomotion modes between battle idle loops.
                    var stances=Enumerable.Range(0,3).ToArray();
                    int primary=Array.FindIndex(stances,i=>Has(stem+"_"+i+"0001_battlewait01_loop.tranm"));
                    if (primary<0) primary=Array.FindIndex(stances,i=>Has(stem+"_"+i+"0000_defaultwait01_loop.tranm"));
                    foreach (int stance in stances.OrderBy(i=>i==primary ? 0 : 1))
                    {
                        string FileFor(string key)=>stem+"_"+stance+key+".tranm";
                        string Slot(string slot)=>primary<0 || stance==primary ? slot : "extra.stance."+slot;
                        foreach (var pair in Named) Take(FileFor(pair.file),Slot(pair.slot));
                        foreach (var sequence in Sequences)
                        {
                            var keys=sequence.keys;
                            // PLA names the middle segment with a _loop suffix.
                            // Resolve only one complete step-out per stance. Its
                            // consumed hashes also exclude loose archive takes.
                            if (sequence.slot==MotionVariants.StepOut && !Has(FileFor(keys[1])))
                                keys=new[]{keys[0],"0146_stepout01",keys[2]};
                            if (!keys.All(k=>Has(FileFor(k)))) continue;
                            Attempt(sequence.slot,()=>{
                                var pieces=keys.Select(k=>Load(FileFor(k))).ToArray();
                                if (pieces.Any(p=>p.Frames<2 || p.Bones.Count==0)) return;
                                for (int i=1;i<pieces.Length;i++) pieces[i-1].Next=pieces[i];
                                Keep(Slot(sequence.slot),pieces[0],false);
                            });
                        }
                        Take(FileFor("0290_eat01_start"),Slot(Social[22]));
                    }
                    if (Archive!=null)
                        foreach (string name in Archive.MotionNames(stem))
                        {
                            string file=stem+"_"+name+".tranm";
                            if (consumed.Contains(TrinityArchive.Hash(file))) continue;
                            string action=MotionVariants.Extra(name.Substring(6));
                            if (action!=null) Take(file,action);
                        }
                }
                if (pack!=null)
                    foreach (var (raw,motion) in pack.OtherMotions(consumed,rig))
                    {
                        if (packed) Attempt("material",()=>TrinityBattleModel.ReadVisibility(new TrinityTable(raw),motion,rig,true));
                        Keep("extra.archive",motion,packed);
                    }
            }
        }

        internal static int PrepareVariants(Source[] sources,string dir,ISet<int> species,Action<string> say,Func<bool> cancelled,ImportSteps steps)
        {
            string path=Path.Combine(dir,"Variants");
            Directory.CreateDirectory(path);
            int forms=0,total=0;
            var rested=new SortedDictionary<string,int>(StringComparer.Ordinal);
            var keys=sources.SelectMany(s=>s.Folders.Keys).Distinct().OrderBy(k=>k).ToList();
            int at=0;
            foreach (var key in keys)
            {
                Progress?.Did("motions",at++,keys.Count);
                var (s,f)=key;
                if (s<1 || s>1025 || f>=2*SexLooks.Female || species!=null && !species.Contains(s)) continue;
                // (how many takes, then those that open in the rest pose)
                string[] made=steps.Do($"variants {s} {f}",()=>Takes(key)).Split('\t');
                foreach (string take in made.Skip(1)) rested[take]=rested.GetValueOrDefault(take)+1;
                int takes=made[0].Length==0 ? 0 : int.Parse(made[0]);
                if (takes==0) continue;
                total+=takes;
                if (++forms%50==0) say($"Collected {total} animation takes for {forms} forms…");
            }

            Progress?.Did("motions");

            string Takes((int species,int form) key)
            {
                var (s,f)=key;
                var variants=new MotionVariants();
                var origins=new Dictionary<TrinityMotion,TrinityModel>();
                foreach (var source in sources)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    if (!source.Folders.TryGetValue(key,out var folder)) continue;
                    try { source.Collect(folder,variants,origins,say); }
                    catch (Exception ex) when (Recoverable(ex))
                    {
                        if (SourceFiles.IsFile(ex)) SourceFiles.Left(say,"extra animations of "+SourceFiles.Mon(s,f),ex);
                        else SourceFiles.Skipped(say,$"Skipped animation donor {source.Name} {s}/{f}: {SourceFiles.Why(ex)}");
                    }
                }
                if (origins.Count>0)
                {
                    using var stream=File.Create(Path.Combine(path,$"{s}_{f}.lvariants"));
                    variants.Write(stream,origins);
                }
                return string.Join('\t',variants.Rested.Prepend(origins.Count.ToString()));
            }
            say($"Collected {total} distinct animation takes for {forms} forms before comparison with installed models.");
            if (rested.Count>0) say("Left out clips that open in the rest pose: "+string.Join(", ",rested.Select(r=>$"{r.Value} {r.Key}"))+".");
            return forms;
        }
    }
}
