// PC platform layer: real sizes of imported battle models and the table columns that follow them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    /// <summary>Luminescent draws every Pokemon at its model's own size, in metres, and an imported model is in metres too, so no
    /// scale is involved. Three PokemonInfo columns still describe the body: how large effects and camera offsets are around it, how
    /// far a follower keeps away and its size class. Luminescent leaves defaults there for species it only lists. The Pokedex size
    /// comparison shrinks both silhouettes by one factor, which lives in two tables.</summary>
    internal static class TrueSize
    {
        internal readonly struct Extent
        {
            internal readonly float Width, Height, Depth, Low;
            internal Extent(Vector3 low,Vector3 high) { Width=high.X-low.X; Height=high.Y-low.Y; Depth=high.Z-low.Z; Low=low.Y; }
            internal float Length => Math.Max(Width,Depth);
        }

        static float Safe(float x)=>MathF.Abs(x)<.0001f ? x<0 ? -.0001f : .0001f : x;

        static Matrix4x4[] Pose(TrinityModel model,TrinityMotion clip,float unit)
        {
            var world=new Matrix4x4[model.Bones.Count];
            var scales=new Vector3[world.Length];
            var ready=new bool[world.Length];
            var value=new float[4];
            void Place(int i)
            {
                if (ready[i]) return;
                ready[i]=true;
                var bone=model.Bones[i];
                if (bone.Parent>=0) Place(bone.Parent);
                var scale=new Vector3((float)bone.Scale[0],(float)bone.Scale[1],(float)bone.Scale[2]);
                var turn=new Quaternion((float)bone.Rotation[0],(float)bone.Rotation[1],(float)bone.Rotation[2],(float)bone.Rotation[3]);
                var at=new Vector3((float)bone.Translation[0],(float)bone.Translation[1],(float)bone.Translation[2])*.01f;
                if (clip!=null && clip.Bones.TryGetValue(bone.Name,out var tracks))
                {
                    if (tracks[0]!=null) { tracks[0].Sample(0,value); scale=new Vector3(value[0],value[1],value[2]); }
                    if (tracks[1]!=null) { tracks[1].Sample(0,value); turn=new Quaternion(value[0],value[1],value[2],value[3]); }
                    if (tracks[2]!=null) { tracks[2].Sample(0,value); at=new Vector3(value[0],value[1],value[2])*unit; }
                }
                scales[i]=new Vector3(Safe(scale.X),Safe(scale.Y),Safe(scale.Z));
                var local=Matrix4x4.CreateScale(scales[i])*Matrix4x4.CreateFromQuaternion(turn);
                // As in PcBattleModel's rig, the parent's scale moves the joint but does not reach the child.
                if (bone.Parent>=0) local*=Matrix4x4.CreateScale(Vector3.One/scales[bone.Parent]);
                local*=Matrix4x4.CreateTranslation(at);
                world[i]=bone.Parent>=0 ? local*world[bone.Parent] : local;
            }
            for (int i=0;i<world.Length;i++) Place(i);
            return world;
        }

        /// <summary>The drawn body in the first frame of a clip (null: the rest pose), in metres. Parts the clip hides and vertices
        /// collapsed into a point do not count.</summary>
        internal static Extent Measure(TrinityModel model,TrinityMotion clip,float unit)
        {
            var rest=Pose(model,null,unit);
            var pose=Pose(model,clip,unit);
            for (int i=0;i<pose.Length;i++)
                pose[i]=(Matrix4x4.Invert(rest[i],out var inverse) ? inverse : Matrix4x4.Identity)*pose[i];
            var low=new Vector3(float.PositiveInfinity);
            var high=new Vector3(float.NegativeInfinity);
            foreach (var part in model.Parts)
            {
                if (clip!=null && part.Shape!=null && clip.Visibility.TryGetValue(part.Shape,out var bits) &&
                    bits.Length>0 && (bits[0]&1)==0) continue;
                foreach (int v in part.Indices.Distinct())
                {
                    var skin=new Matrix4x4();
                    for (int k=0;k<4;k++) skin+=pose[part.Joints[4*v+k]]*part.Weights[4*v+k];
                    float volume=Vector3.Dot(new Vector3(skin.M11,skin.M12,skin.M13),
                        Vector3.Cross(new Vector3(skin.M21,skin.M22,skin.M23),new Vector3(skin.M31,skin.M32,skin.M33)));
                    if (MathF.Abs(volume)<=.008f) continue;
                    var point=Vector3.Transform(new Vector3(part.Position[3*v],part.Position[3*v+1],part.Position[3*v+2])*.01f,skin);
                    low=Vector3.Min(low,point);
                    high=Vector3.Max(high,point);
                }
            }
            if (!(low.X<=high.X)) throw new InvalidDataException("The model draws nothing");
            return new Extent(low,high);
        }

        static Extent Measure(string file)
        {
            using var input=File.OpenRead(file);
            var model=new TrinityBattleModel(input,false,0);
            string extra=Path.ChangeExtension(file,".lmotion");
            if (File.Exists(extra))
            {
                using var motions=File.OpenRead(extra);
                model.AddMotions(motions);
            }
            return Measure(model.Model,model.Motions.GetValueOrDefault(TrinityBattleModel.Role.Wait),model.MotionScale);
        }

        /// <summary>BattleAjustHeight: the size of effects and camera offsets around the battler. The classes and their bounds are
        /// those of Luminescent's own finished rows against the idle height of their models (about 650 forms).</summary>
        internal static int AdjustHeight(float height) => height<.65f ? 75 : height<1 ? 100 : height<1.55f ? 125 : height<2.25f ? 150 :
            height<2.8f ? 175 : height<4 ? 250 : height<6 ? 275 : height<8 ? 375 : 470;

        /// <summary>BodySize: the distance a follower keeps, half its length and a little more, within Luminescent's own range.</summary>
        internal static float BodySize(float length) => Math.Clamp(MathF.Round(.1f+.5f*length,2),.3f,1.5f);

        /// <summary>ContestSize: small, medium or large.</summary>
        internal static int SizeClass(float height) => height<1.15f ? 1 : height<2.3f ? 2 : 3;

        /// <summary>The factor of both silhouettes in the Pokedex size comparison. Brilliant Diamond and Shining Pearl draw whatever
        /// is taller than 1.9 m at 1.9 m, and the player smaller by the same factor.</summary>
        internal static float CompareFactor(Extent size) => Math.Min(1,Math.Min(1.9f/size.Height,4.2f/size.Length));

        /// <summary>Fills the size columns of every form drawn from an imported model.</summary>
        internal static int Apply(string lumi,string stage,Action<string> say,Func<bool> cancelled)
        {
            string assets=Path.Combine(stage,NatDexImport.Assets);
            var files=new Dictionary<(int species,int form),(string file,bool mega)>();
            foreach (var (layer,mega) in new[]{("Mega",true),("NatDex",false)})
            {
                string models=Path.Combine(assets,layer,"Models");
                if (!Directory.Exists(models)) continue;
                foreach (string index in Directory.GetFiles(models,"*.ref"))
                {
                    var name=Path.GetFileNameWithoutExtension(index).Split('_');
                    files[(int.Parse(name[0]),int.Parse(name[1]))]=(Path.Combine(models,File.ReadAllText(index)+".lmodel"),mega);
                }
            }
            var sizes=new System.Collections.Concurrent.ConcurrentDictionary<string,Extent>();
            try { Parallel.ForEach(files.Values.Select(f=>f.file).Distinct(),new ParallelOptions{MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,4)},file=>
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                try { sizes[file]=Measure(file); }
                catch (InvalidDataException e) { say($"No size for {Path.GetFileName(file)}: {SourceFiles.Why(e)}"); }
            }); }
            // (one error as itself: a cancelled import, a full drive)
            catch (AggregateException all)
            {
                var errors=all.Flatten().InnerExceptions;
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors.FirstOrDefault(e=>e is OperationCanceledException) ?? errors[0]).Throw();
            }
            var known=new HashSet<int>();
            foreach (var table in NatDexEncounters.Read(lumi,"Dpr/masterdatas"))
                if (table.TryGetValue("Catalog",out var rows) && table.ContainsKey("Trearuki"))
                    foreach (Row row in (List<object>)rows) known.Add(NatDexTables.N(row,"UniqueID"));
            var factors=new Dictionary<int,float>();
            int count=0;
            const string ui="UIs/masterdatas/uimasterdatas";
            string uiSource=File.Exists(Path.Combine(assets,"AssetAssistant",ui)) ? stage : lumi;
            var native=new Dictionary<int,float>();
            foreach (var table in NatDexEncounters.Read(uiSource,ui))
                if (table.TryGetValue("ZukanCompareHeight",out var rows))
                    foreach (Row row in (List<object>)rows) native[NatDexTables.N(row,"UniqueID")]=Convert.ToSingle(row["PlayerScaleFactor"]);
            MegaImport.Rewrite(stage,stage,"Dpr/masterdatas",new[]{"PokemonInfo"},data=>
                count=Fill(data["PokemonInfo"],files.Where(f=>sizes.ContainsKey(f.Value.file)).ToDictionary(f=>f.Key,f=>(sizes[f.Value.file],f.Value.mega)),known,native,factors));
            MegaImport.Rewrite(uiSource,stage,ui,new[]{"UIDatabase"},data=>
            {
                data["UIDatabase"]["ZukanCompareHeight"]=Compare((List<object>)data["UIDatabase"]["ZukanCompareHeight"],factors);
            });
            return count;
        }

        /// <summary>The player's side of the size comparison. A form without a row (Luminescent has none for Ursaluna's Bloodmoon form)
        /// gets its species' one.</summary>
        internal static List<object> Compare(List<object> rows,Dictionary<int,float> factors)
        {
            var index=rows.Cast<Row>().GroupBy(r=>NatDexTables.N(r,"UniqueID")).ToDictionary(g=>g.Key,g=>g.Last());
            foreach (var (id,factor) in factors.OrderBy(f=>f.Key))
            {
                if (!index.TryGetValue(id,out var row))
                {
                    var species=index.GetValueOrDefault(id/10000*10000+id%100) ??
                        index.Where(r=>r.Key/10000==id/10000).OrderBy(r=>r.Key).Select(r=>r.Value).FirstOrDefault();
                    if (species==null) continue;
                    index.Add(id,row=new Row(species){["UniqueID"]=id});
                    rows.Add(row);
                }
                row["PlayerScaleFactor"]=factor;
            }
            return rows.OrderBy(r=>NatDexTables.N((Row)r,"UniqueID")).ToList();
        }

        internal static int Fill(Row info,Dictionary<(int species,int form),(Extent size,bool mega)> models,HashSet<int> known,
            Dictionary<int,float> native,Dictionary<int,float> factors)
        {
            int count=0;
            foreach (Row row in (List<object>)info["Catalog"])
            {
                int id=NatDexTables.N(row,"UniqueID"), species=NatDexTables.N(row,"MonsNo");
                int form=NatDexTables.N(row,"FormNo");
                if (!(NatDexTables.N(row,"Sex")==1 && models.TryGetValue((species,form+SexLooks.Female),out var model)) &&
                    !models.TryGetValue((species,form),out model))
                {
                    // Luminescent's rows shrink only the player next to its largest Pokemon, not the Pokemon itself.
                    if (native.TryGetValue(id,out float small) && small>0 && small<1 && Convert.ToSingle(row["CompareScale"])==1)
                        row["CompareScale"]=small;
                    continue;
                }
                // Luminescent has finished rows for the forms of older species it lists.
                if (species>493 || !known.Contains(id))
                {
                    row["BattleAjustHeight"]=AdjustHeight(model.size.Height);
                    row["BodySize"]=BodySize(model.size.Length);
                    row["ContestSize"]=SizeClass(model.size.Height);
                    count++;
                }
                if (model.mega) continue;
                float factor=CompareFactor(model.size);
                row["CompareScale"]=factor;
                factors[id]=factor;
            }
            return count;
        }
    }
}
