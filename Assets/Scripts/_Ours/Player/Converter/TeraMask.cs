// PC platform layer: Violet's Ogerpon crown accessory graph.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class TeraMask
    {
        internal readonly TrinityModel Rig;
        internal readonly string Directory,Socket,OffShape;
        internal readonly List<(string material,string shader,int index)> Programs=new();
        readonly TrinityMotion battle,hidden,damage;

        internal TeraMask(int type,Func<string,byte[]> read)
        {
            string id=TeraMedia.Suffix(type);
            var scene=read(TeraMedia.MaskObject(type));
            TeraMedia.MaskMount(type,scene);
            TrinityTable Node(TrinityTable parent,int field,string name) =>
                parent.Children(field).Only(n=>n.Text(0)=="trinity_SceneObject" &&
                    new TrinityTable(n.Blob(1)).Text(0)==name);
            var root=Node(new TrinityTable(scene),4,"ej_"+id+"_mask");
            var crown=Node(root,2,"crown"+id);
            Socket=new TrinityTable(Node(crown,2,"mask"+id).Blob(1)).Text(4);
            // Component labels still say 11 on the other masks. Only the file links change.
            string Source(string kind) => new TrinityTable(crown.Children(2)
                .Only(c=>c.Text(0)==kind).Blob(1)).Text(0);
            string model=Source("trinity_ModelComponent"),graph=Source("trinity_AnimationComponent");
            Directory=model.Substring(0,model.LastIndexOf('/')+1);
            if (!Directory.StartsWith("pokemon/data/pm1120/",StringComparison.Ordinal) ||
                !graph.StartsWith(Directory,StringComparison.Ordinal))
                throw new InvalidDataException("Unresolved Ogerpon accessory");

            OffShape=PartsOff(Path.GetFileNameWithoutExtension(model),read);
            var descriptor=new TrinityTable(read(model));
            string mesh=descriptor.Children(1).Only().Text(0);
            string material=descriptor.Count(3)==1 ? descriptor.Name(3,0) :
                throw new InvalidDataException("Invalid mask material list");
            byte[] geometry=read(Directory+mesh),surfaces=read(Directory+material);
            byte[] vertices=read(Directory+new TrinityTable(geometry).Text(2));
            Rig=TrinityModel.Load(ext=>ext switch {
                "trskl"=>read(Directory+descriptor.Table(2).Text(0)),
                "trmtr"=>surfaces,
                "trmsh"=>geometry,
                "trmbf"=>vertices,
                _=>throw new InvalidDataException("Unknown mask component "+ext)
            },true);
            Displacement(new TrinityTable(geometry),new TrinityTable(vertices));
            if (Rig.Parts.Count==0 || !Rig.Bones.Any(b=>b.Name==Socket))
                throw new InvalidDataException("Missing mask geometry or feeler");
            foreach (var file in Rig.Surfaces.Values.SelectMany(s=>s.Maps.Values).Select(m=>m.File).Distinct())
                read(Directory+file);
            foreach (var surface in new TrinityTable(surfaces).Children(1))
            {
                // These map selectors are integer attributes, including -1 for an unused layer.
                var parameters=Rig.Surfaces[surface.Text(0)].Scalars;
                foreach (var flag in surface.Children(9))
                    if (flag.Text(0).StartsWith("UVIndex",StringComparison.Ordinal))
                        parameters[flag.Text(0)]=flag.Int(1);
                foreach (var pass in surface.Children(1))
                {
                    string shader=pass.Text(0) switch {
                        "FresnelEffect"=>"fresnel_effect", "Standard"=>"standard",
                        _=>throw new InvalidDataException("Unknown mask pass "+pass.Text(0))
                    };
                    string program="system_resource/gfx2/shader/NX64/env_titan/material/"+shader;
                    int index=TeraScene.Trainer.Program(new TrinityTable(read(program+".trsha")),pass,read(program+".bnsh"));
                    Programs.Add((surface.Text(0),program+".bnsh",index));
                }
            }

            var files=new TrinityTable(read(graph)).Children(0)
                .ToDictionary(r=>r.Text(0),r=>new TrinityTable(read(Directory+r.Text(1))));
            const string branch="Top/pm1120_parts_state";
            var states=files["state"].Table(0).Children(0).Only(s=>s.Text(0)=="Base").Table(1)
                .Children(5).Only(s=>s.Text(0)==branch).Children(5).ToDictionary(s=>s.Text(0));
            var clips=files["resource"].Table(0).Children(0).ToDictionary(c=>c.Text(0),c=>c.Table(3));
            string Loop(bool hide) => states[branch+"/Entry"].Children(4).Only(link=>link.Children(6)
                .Any(c=>c.Text(0)=="rearparts_hide_enabled" && (c.Table(3).U8(0)!=0)==hide)).Text(0);
            string normal=Loop(false),rear=Loop(true);
            string hit=states[normal].Children(4).Only(link=>link.Children(6)
                .Any(c=>c.Text(0)=="damage_trigger")).Text(0);
            var exit=states[hit].Children(4).Only();
            if (exit.Text(0)!=normal || exit.Floats(2,1)[0]!=1 || !states[rear].Children(4).Any(l=>l.Text(0)==normal))
                throw new InvalidDataException("Unknown mask damage exit");

            TrinityMotion Decode(string name)
            {
                var clip=clips[states[name].Table(3).Table(0).Text(0)];
                var motion=new TrinityMotion(read(Directory+clip.Table(0).Text(0)));
                if (motion.Frames<2 || motion.Fps!=60 || !Rig.Bones.Any(b=>motion.Bones.ContainsKey(b.Name)))
                    throw new InvalidDataException("Invalid mask clip "+name);
                if (clip.Has(1))
                {
                    byte[] bytes=read(Directory+clip.Table(1).Text(0));
                    var data=new TrinityTable(bytes);
                    motion.VariantLighting=new TrinityBattleModel.MaterialClip(bytes);
                    TrinityBattleModel.ReadVisibility(data,motion,Rig);
                    ReadOffset(data,motion);
                }
                return motion;
            }
            battle=Decode(normal);
            hidden=Decode(rear);
            damage=Decode(hit);
        }

        // takara_form_enabled switches a *layer* of the original battler. Its
        // parts_off state is held at rate zero, so only the first visibility
        // sample of the layer's mask shape applies, including during the roar.
        static string PartsOff(string accessory,Func<string,byte[]> read)
        {
            if (!accessory.EndsWith("_99",StringComparison.Ordinal))
                throw new InvalidDataException("Unknown accessory model");
            string name=accessory.Substring(0,accessory.Length-2)+"00";
            string dir="pokemon/data/pm1120/"+name+"/";
            TrinityTable File(string ext)=>new TrinityTable(read(dir+name+"_base."+ext));
            var layer=File("tracl").Table(0).Children(0).Only(t=>t.Text(1)=="battle_loop01");
            var shape=layer.Table(2).Table(1).Children(1).Select(s=>s.Text(0))
                .Only(s=>s.EndsWith("_mesh_shape",StringComparison.Ordinal));
            var branch=File("tracs").Table(0).Children(0).Only(t=>t.Text(0)=="battle_loop01").Table(1);
            foreach (string part in new[]{"battle_loop01_pm1120","battle_loop01_1120","takara_form","parts_off"})
                branch=branch.Children(5).Only(t=>t.Text(0).EndsWith("/"+part,StringComparison.Ordinal));
            var state=branch.Table(3);
            var resource=File("tracr").Table(0).Children(0)
                .Only(r=>r.Text(0)==state.Table(0).Text(0)).Table(3);
            var clip=new TrinityTable(read(dir+resource.Table(1).Text(0)));
            var track=clip.Children(1).Only(s=>s.Text(0)==shape).Table(5).Table(2);
            if (state.Int(1)!=0 || track.U8(0)!=2 || (track.Table(1).Blob(0).Foremost()&1)!=0)
                throw new InvalidDataException("Invalid mask parts_off track");
            return shape.Substring(0,shape.Length-"_shape".Length);
        }

        // The Standard vertex program scales its displacement by the red channel.
        // Some masks store negative float weights which Color32 would clip to zero.
        void Displacement(TrinityTable mesh,TrinityTable buffers)
        {
            for (int i=0;i<mesh.Count(1);i++)
            {
                var shape=mesh.Child(1,i);
                var layout=shape.Child(3,0);
                foreach (var attr in layout.Children(0).Where(a=>a.Int(1)==5 && a.Int(2)==0))
                {
                    int stride=layout.Child(1,0).Int(0),offset=attr.Int(4);
                    int width=attr.Int(3) switch {
                        20=>1, 54=>4,
                        _=>throw new InvalidDataException("Unknown mask displacement format")
                    };
                    byte[] raw=buffers.Child(1,i).Child(1,0).Blob(0);
                    if (stride<=0 || offset<0 || offset>stride-width*4 || raw.Length%stride!=0)
                        throw new InvalidDataException("Invalid mask displacement buffer");
                    var color=new float[checked(raw.Length/stride*4)];
                    for (int j=0;j<color.Length;j++)
                    {
                        int at=(j/4)*stride+offset+(j%4)*width;
                        color[j]=width==1 ? raw[at]/255f : BitConverter.ToSingle(raw,at);
                        if (!float.IsFinite(color[j])) throw new InvalidDataException("Invalid mask displacement");
                    }
                    foreach (var part in Rig.Parts.Where(p=>p.Shape==shape.Text(12))) part.VertexColors=color;
                }
            }
        }

        // Body C scrolls layer 3 independently of the model's base UVs. Wellspring's
        // hidden loop holds it still. The other masks wrap at an authored one-frame seam.
        static void ReadOffset(TrinityTable data,TrinityMotion motion)
        {
            float[] Axis(TrinityTable curve)
            {
                var keys=curve.Children(0).ToArray();
                var times=keys.Select(k=>BitConverter.Int32BitsToSingle(k.Int(0))).ToArray();
                var values=keys.Select(k=>BitConverter.Int32BitsToSingle(k.Int(1))).ToArray();
                if (times.Length==0 || times.Any(t=>!(t>=0 && t<motion.Frames && t==(int)t)) ||
                    !times.SequenceEqual(times.OrderBy(t=>t).Distinct()) || values.Any(v=>!float.IsFinite(v)))
                    throw new InvalidDataException("Invalid mask UV curve");
                var track=new TrinityMotion.Track(values,1,times.Select(t=>(int)t).ToArray());
                var result=new float[motion.Frames];
                for (int i=0;i<result.Length;i++) track.Sample(i,result.AsSpan(i,1));
                return result;
            }
            var uv=data.Children(1).Where(s=>s.Has(4)).SelectMany(s=>s.Table(4).Children(2))
                .Where(m=>m.Text(0)=="body_c").SelectMany(m=>m.Children(2))
                .Foremost(v=>v.Text(0)=="UVScaleOffset3").Table(1);
            motion.LayerTranslation[("body_c",3)]=(Axis(uv.Table(2)),Axis(uv.Table(3)));
        }

        internal static (float u,float v) Offset(TrinityMotion motion,float frame)
        {
            if (!motion.LayerTranslation.TryGetValue(("body_c",3),out var uv)) return default;
            int i=Math.Clamp((int)frame,0,motion.Frames-1),j=Math.Min(i+1,motion.Frames-1);
            float Sample(float[] data)=>data[i]+(data[j]-data[i])*(frame-i);
            return (Sample(uv.u),Sample(uv.v));
        }

        // Only the normal battle loop takes damage_trigger. Its one-shot returns
        // at normalized time 1, with no fade or entry offset.
        internal (TrinityMotion motion,float frame,TrinityBattleModel.MaterialClip material)
            Pose(float seconds,bool rearHidden,float damageSeconds=-1)
        {
            var motion=rearHidden ? hidden : battle;
            double elapsed=seconds;
            if (!rearHidden && damageSeconds>=0)
            {
                if (damageSeconds<damage.Duration) { motion=damage; elapsed=damageSeconds; }
                else elapsed=damageSeconds-damage.Duration;
            }
            motion.Section(Math.Max(0,elapsed)%motion.Duration,out float frame);
            return (motion,frame,motion.VariantLighting);
        }
    }
}
