// PC platform layer: adapt a packed model to the shared battle rig.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using static PcConvert.TrinityModel;

namespace PcConvert
{
    internal static class GfModel
    {
        internal static void SampleUV(float[] frames,byte[] raw,byte[] times,int width)
        {
            int count=raw.Length/4;
            if (count==0 || raw.Length%4!=0 || width is not (1 or 2) || times!=null && times.Length!=count*width)
                throw new InvalidDataException("Bad UV key count");
            int Time(int k) => times==null ? k : width==1 ? times[k] : BitConverter.ToUInt16(times,k*2);
            int index=0;
            for (int f=0;f<frames.Length;f++)
            {
                while (index+1<count && Time(index+1)<=f) index++;
                float value=BitConverter.ToSingle(raw,index*4);
                if (index+1<count && Time(index)<f)
                    value+=(BitConverter.ToSingle(raw,index*4+4)-value)*((f-Time(index))/(float)(Time(index+1)-Time(index)));
                frames[f]=value;
            }
        }

        internal static void ReadTranslations(TrinityTable root,TrinityMotion motion,TrinityModel model)
        {
            if (!root.Has(2)) return;
            if (motion.Frames>1<<20) throw new InvalidDataException("Oversized material motion");
            foreach (var material in root.Table(2).Children(0))
            {
                string name=material.Text(0);
                if (!model.Surfaces.TryGetValue(name,out var surface)) continue;
                float[] u=null,v=null,lu=null,lv=null,add0=null,add1=null;
                foreach (var channel in material.Children(2))
                {
                    string key=channel.Text(0);
                    if (key is "L1AddColor0Val" or "L1AddColor1Val")
                    {
                        if (!surface.Colors.ContainsKey("L1AddColor0")) continue;
                    }
                    else if (key is not ("ColorUVTranslateU" or "ColorUVTranslateV" or "Layer1UVTranslateU" or "Layer1UVTranslateV"
                        or "EmissionMaskVal" or "Layer1OverLerpValue" or "SphereMapColorVal") && !(key=="ConstantAlpha" && surface.Blend)) continue;
                    int type=channel.U8(1);
                    if (type<1 || type>4 || !channel.Has(2)) continue;
                    var values=channel.Table(2);
                    if (!values.Has(0)) continue;
                    var frames=new float[motion.Frames];
                    if (type==1) Array.Fill(frames,(float)values.Floats(0,1)[0]);
                    else
                    {
                        var raw=values.Elements(type==2 ? 0 : 1,4);
                        if (raw.Length==0) continue;
                        int width=type==3 ? 2 : 1;
                        SampleUV(frames,raw,type==2 ? null : values.Elements(0,width),width);
                    }
                    if (key=="ColorUVTranslateU") u=frames;
                    else if (key=="ColorUVTranslateV") v=frames;
                    else if (key=="Layer1UVTranslateU") lu=frames;
                    else if (key=="Layer1UVTranslateV") lv=frames;
                    else if (key=="L1AddColor0Val") add0=frames;
                    else if (key=="L1AddColor1Val") add1=frames;
                    else motion.Scalars[(name,key)]=frames;
                }
                // (the surfaces' offsets are the negated translations, see LayerUV)
                foreach (var track in new[]{u,v,lu,lv})
                    for (int i=0;track!=null && i<track.Length;i++) track[i]=0-track[i];
                if (add0!=null || add1!=null)
                {
                    if (add0==null || add1==null || !add0.SequenceEqual(add1))
                        throw new InvalidDataException("Independent Shield additive colour tracks");
                    motion.Scalars[(name,"L1AddColor0Val")]=add0;
                }
                if ((lu!=null || lv!=null) && surface.IrisSources is { Length:1 })
                {
                    string layer=surface.IrisSources[0];
                    var rest=model.Surfaces[layer].ColorTransform;
                    motion.ColorTranslation[layer]=(lu ?? Enumerable.Repeat(rest[3],motion.Frames).ToArray(),
                        lv ?? Enumerable.Repeat(rest[4],motion.Frames).ToArray());
                }
                if (surface.ColorTransform!=null && (u!=null || v!=null))
                    motion.ColorTranslation[name]=(u ?? Enumerable.Repeat(surface.ColorTransform[3],motion.Frames).ToArray(),
                        v ?? Enumerable.Repeat(surface.ColorTransform[4],motion.Frames).ToArray());
            }
        }

        // Each layer transforms the original UVs independently. Applying the
        // second transform to the eye atlas coordinates moves the pupil twice.
        // PokeDefaultShader subtracts the translation, on both axes, before the scale: an eye sheet's rows step down
        // with ColorUVTranslateV. tr is scale, translation and base, U and V each.
        internal static float[] LayerUV(float[] uv,float[] tr)
        {
            var mapped=new float[uv.Length];
            for (int i=0;i<uv.Length;i++)
            {
                int axis=i%2;
                float x=(uv[i]-tr[axis+2])*tr[axis]+tr[axis+4];
                mapped[i]=axis==0 ? x : 1-x;
            }
            return mapped;
        }

        // The host bump pass exposes a single additive layer colour. Shield
        // stores two endpoints. Share the channel only for an identical pair,
        // checking both the material here and the sampled motion above.
        internal static void AdditivePair(Surface surface,double[] first,double[] second,float a,float b)
        {
            if (first==null || second==null || first.Length!=3 || !first.SequenceEqual(second) ||
                a!=b || !float.IsFinite(a) || first.Any(c=>!double.IsFinite(c)))
                throw new InvalidDataException("Independent Shield additive colours");
            surface.Colors["L1AddColor0"]=first;
            surface.Scalars["L1AddColor0Val"]=a;
        }

        // A node's rest pose in model space.
        static Matrix4x4 Rest(List<Bone> bones,int node)
        {
            var pose=Matrix4x4.Identity;
            for (int i=node,depth=0;i>=0 && depth<=bones.Count;i=bones[i].Parent,depth++)
            {
                double[] t=bones[i].Translation, q=bones[i].Rotation, k=bones[i].Scale;
                pose*=Matrix4x4.CreateScale((float)k[0],(float)k[1],(float)k[2])*
                    Matrix4x4.CreateFromQuaternion(new Quaternion((float)q[0],(float)q[1],(float)q[2],(float)q[3]))*
                    Matrix4x4.CreateTranslation((float)t[0],(float)t[1],(float)t[2]);
            }
            return pose;
        }

        internal static TrinityModel Load(byte[] bytes,bool prop=false,bool liveAdditive=false)
        {
            var data = new TrinityTable(bytes);
            var result = new TrinityModel();
            var joints = new List<int>();
            foreach (var node in data.Children(9))
            {
                // A node with the rigid mark (field 10) has no palette entry. The kind of node (field 1) does not decide it: a
                // battler's groups all carry the mark, a prop's do not, and leaving those out moved each vertex of Jungle
                // Healing's vines three joints along the chain, the last ones onto the root.
                if (!node.Has(10)) joints.Add(result.Bones.Count);
                var bone = new Bone { Name=node.Text(0), Parent=node.Int(2,-1), Translation=node.Floats(7,3),
                    Rotation=Rotation(node.Floats(6,3)), Scale=node.Floats(5,3,1) };
                if (bone.Parent>=result.Bones.Count) throw new InvalidDataException("Unexpected bone order");
                result.Bones.Add(bone);
            }
            var transforms = new Dictionary<string,float[]>();
            // Galar's programs for meshes that carry a second UV set (kind 4)
            // sample LyCol0Tex with that set; the others use the first.
            var secondSet=new HashSet<string>();
            foreach (var group in data.Children(7))
            {
                var mesh=data.Child(8,group.Int(1));
                if (mesh.Children(1).Any(a=>a.Int(0)==4))
                    foreach (var range in mesh.Children(0)) secondSet.Add(data.Name(5,range.Int(0)));
            }
            foreach (var material in data.Children(6))
            {
                string name = material.Text(0);
                var surface = new Surface();
                // Preserve the actual Galar pass. The body, unlit overlays,
                // smoke and fire can reference the same colour atlas.
                if (!prop && material.Has(1)) surface.Shader=material.Text(1);
                result.Surfaces[name] = surface;
                // The blend state (field 6: 5 is source over) and the depth write (field 3). Morpeko's cheek light lies over its
                // eyes, a Solosis swims in its cell.
                surface.Blend=material.U8(6)==5;
                surface.NoDepth=material.U8(3)==0;
                var values = new Dictionary<string,float>();
                foreach (var value in material.Children(13)) values[value.Text(0)] = (float)value.Floats(1,1)[0];
                // Some rest at zero and only show in the clips that raise them (Alolan Raichu's glow, Flaaffy's tail).
                if (surface.Blend) surface.Scalars["ConstantAlpha"]=values.GetValueOrDefault("ConstantAlpha",1f);
                float Get(string key) => values.GetValueOrDefault("Color"+key);
                float Scale(string axis) { float x = Get("UVScale"+axis); return x==0 ? 1 : x; }
                // Let's Go's shader (its materials have a RimLimit) takes the base with the translation, before the scale;
                // Sword and Shield's adds it after.
                float Base(float value,float scale) => values.ContainsKey("RimLimit") ? 0-value*scale : value;
                Address Mode(string axis) => Math.Abs(Scale(axis)-2)<.001 ? Address.Mirror : Address.Repeat;
                transforms[name] = new[]{Scale("U"),Scale("V"),Get("UVTranslateU"),Get("UVTranslateV"),
                    Base(Get("BaseU"),Scale("U")),Base(Get("BaseV"),Scale("V"))};
                // Packed UVs have already been inverted below. Runtime motion
                // offsets need the opposite V sign to the handheld vertex path.
                surface.ColorTransform=new[]{Scale("U"),-Scale("V"),0f,0-Get("UVTranslateU"),0-Get("UVTranslateV")};
                var active=new HashSet<string>(material.Children(12).Where(v=>v.Has(0) && v.U8(1)!=0).Select(v=>v.Text(0)));
                foreach (var map in material.Children(11))
                {
                    string kind=map.Text(0) switch {
                        "NormalMapTex"=>"NormalMap", "AmbientTex"=>"Ambient",
                        "SphereMapTex" when active.Contains("SphereMapEnable")=>"SphereMap",
                        "EmissionMaskTex" when active.Contains("EmissionMaskUse")=>"EmissionMask",
                        _=>null
                    };
                    if (kind!=null)
                    {
                        string file=data.Name(2,map.Int(1));
                        if (file.IndexOf("dummy",StringComparison.OrdinalIgnoreCase)>=0) continue;
                        surface.Maps[kind]=(file,Mode("U"),Mode("V"));
                        if (kind=="NormalMap")
                        {
                            foreach (var axis in new[]{"U","V"})
                            {
                                float n=values.GetValueOrDefault("NormalMapUVScale"+axis);
                                float k=(n==0 ? 1 : n)/Scale(axis);
                                surface.Scalars["Normal"+axis]=k;
                                surface.Scalars[axis=="U" ? "NormalX" : "NormalY"]=
                                    (Get("UVTranslate"+axis)*Scale(axis)-Base(Get("Base"+axis),Scale(axis)))*k;
                            }
                        }
                        if (kind=="EmissionMask" || kind=="SphereMap")
                        {
                            string key=kind=="EmissionMask" ? "EmissionMaskVal" : "SphereMapColorVal";
                            surface.Scalars[key]=values.GetValueOrDefault(key,1f);
                        }
                    }
                    if (map.Text(0)=="LyCol0Tex")
                    {
                        string key="Layer1:"+name;
                        float Layer(string field) => values.GetValueOrDefault("Layer1"+field);
                        float x=Layer("UVScaleU"), y=Layer("UVScaleV");
                        if (x==0) x=1;
                        if (y==0) y=1;
                        var tr=new[]{x,y,Layer("UVTranslateU"),Layer("UVTranslateV"),Base(Layer("BaseU"),x),Base(Layer("BaseV"),y)};
                        string texture=data.Name(2,map.Int(1));
                        if (texture.IndexOf("dummy",StringComparison.OrdinalIgnoreCase)>=0) continue;
                        if (name.IndexOf("eye",StringComparison.OrdinalIgnoreCase)<0)
                        {
                            // Body overlays are composited only when both layers
                            // address the same image space. Eyes stay animated.
                            var raw=transforms[name];
                            if (!liveAdditive && active.Contains("Layer1Enable") && !secondSet.Contains(name) && raw[0]==1 && raw[1]==1 && raw[4]==0 && raw[5]==0
                                && x==1 && y==1 && tr.Skip(2).All(t=>t==0))
                            {
                                surface.Maps["BodyLayer"]=(texture,Address.Repeat,Address.Repeat);
                                surface.Scalars["SwitchPriority"]=active.Contains("SwitchPriority") ? 1 : 0;
                                continue;
                            }
                            // Otherwise the layer keeps its own UVs, drawn by the shader's Layer1 with the material's
                            // lerp and priority (Marshadow's BodyA_lyc: its second UV set rests on the grey half, and
                            // Layer1UVTranslateV scrolls the Zenith colours in).
                            if (!active.Contains("Layer1Enable")) continue;
                            if (liveAdditive)
                            {
                                double[] Colour(string key)=>material.Children(14).Where(c=>c.Text(0)==key && c.Has(1))
                                    .Select(c=>c.Floats(1,3)).FirstOrDefault();
                                AdditivePair(surface,Colour("L1AddColor0"),Colour("L1AddColor1"),
                                    values.GetValueOrDefault("L1AddColor0Val"),values.GetValueOrDefault("L1AddColor1Val"));
                            }
                        }
                        // An iris lies under its eye's sheet (SwitchPriority) at full strength. Inteleon's layer lies over it and rests
                        // at zero: the lid that Snipe Shot fades in while it aims.
                        if (active.Contains("Layer1Enable"))
                        {
                            surface.Scalars["Layer1OverLerpValue"]=values.GetValueOrDefault("Layer1OverLerpValue",1f);
                            surface.Scalars["SwitchPriority"]=active.Contains("SwitchPriority") ? 1 : 0;
                        }
                        // The layer's own sampler: wrap 2 mirrors. The second eye's UVs run below zero, where a repeated sheet shows its
                        // other half (Inteleon's is unused and plain red).
                        Address wrap=map.Has(2) && map.Table(2).Int(1)==2 ? Address.Mirror : Address.Repeat;
                        transforms.Add(key,tr);
                        var iris=new Surface { ColorTransform=new[]{x,-y,0f,0-tr[2],0-tr[3]} };
                        iris.Maps["BaseColorMap"]=(texture,wrap,Address.Repeat);
                        result.Surfaces.Add(key,iris);
                        surface.IrisSources=new[]{key};
                    }
                    if (map.Text(0)=="Col0Tex") surface.Maps["BaseColorMap"] = (data.Name(2,map.Int(1)),Mode("U"),Mode("V"));
                }
            }
            foreach (var group in data.Children(7))
            {
                int node = group.Int(0);
                var mesh = data.Child(8,group.Int(1));
                var layout = mesh.Children(1).Select(a=>(kind:a.Int(0),format:a.Int(1),count:a.Int(2))).ToList();
                static int Size(int format) => format switch {0=>4,1=>2,3 or 8=>1,_=>throw new InvalidDataException("Vertex type")};
                if (layout.Any(a=>a.count<1 || a.count>4)) throw new InvalidDataException("Vertex width");
                int stride = layout.Sum(a=>Size(a.format)*a.count);
                var buffer = mesh.Blob(2);
                if (stride<12 || buffer.Length%stride!=0) throw new InvalidDataException("Vertex stride");
                int n = buffer.Length/stride;
                var pos = new float[3*n];
                var normal = new float[3*n];
                var uv = new float[2*n];
                var tangent=prop && layout.Any(a=>a.kind==2) ? new float[4*n] : null;
                var second=layout.Any(a=>a.kind==4) ? new float[2*n] : null;
                var color=prop && layout.Any(a=>a.kind==7) ? new float[4*n] : null;
                var weights = new float[4*n];
                var bones = new int[4*n];
                int offset = 0;
                foreach (var (kind,format,count) in layout)
                {
                    int size = Size(format);
                    for (int i=0;i<n;i++)
                    for (int k=0;k<count;k++)
                    {
                        int p = i*stride+offset+k*size;
                        float x = format switch { 0=>BitConverter.ToSingle(buffer,p),1=>TrinityModel.Half(BitConverter.ToUInt16(buffer,p)),
                            8=>buffer[p]/255f,_=>buffer[p] };
                        switch (kind)
                        {
                            case 0 when k<3: pos[3*i+k]=x; break;
                            case 1 when k<3: normal[3*i+k]=x; break;
                            case 2 when prop: tangent[4*i+k]=x; break;
                            case 4 when k<2: second[2*i+k]=x; break;
                            case 7 when prop: color[4*i+k]=format==3 ? x/255f : x; break;
                            case 3 when k<2: uv[2*i+k]=x; break;
                            case 11: bones[4*i+k]=(uint)x<joints.Count ? joints[(int)x] : 0; break;
                            case 12: weights[4*i+k]=x; break;
                        }
                    }
                    offset += size*count;
                }
                var rest = prop ? Rest(result.Bones,node) : Matrix4x4.Identity;
                for (int i=0;i<weights.Length;i+=4)
                {
                    float sum = weights[i]+weights[i+1]+weights[i+2]+weights[i+3];
                    if (sum<=0)
                    {
                        bones[i]=node; weights[i]=1;
                        // A rigid part is stored in its node's own space (every rock of Jungle Healing's forest is the
                        // same mesh). Bring it into the model's, where the skinned draw expects its rest pose.
                        if (rest.IsIdentity) continue;
                        int v=i/4;
                        void Turn(float[] values,int at)
                        {
                            var d=Vector3.TransformNormal(new Vector3(values[at],values[at+1],values[at+2]),rest);
                            if (d.LengthSquared()>0) d=Vector3.Normalize(d);
                            (values[at],values[at+1],values[at+2])=(d.X,d.Y,d.Z);
                        }
                        var p=Vector3.Transform(new Vector3(pos[3*v],pos[3*v+1],pos[3*v+2]),rest);
                        (pos[3*v],pos[3*v+1],pos[3*v+2])=(p.X,p.Y,p.Z);
                        Turn(normal,3*v);
                        if (tangent!=null) Turn(tangent,4*v);
                    }
                    else for (int k=0;k<4;k++) weights[i+k]/=sum;
                }
                foreach (var range in mesh.Children(0))
                {
                    string name = data.Name(5,range.Int(0));
                    var raw = range.Elements(1,2);
                    var indices = new int[raw.Length/6*3];
                    for (int i=0;i<indices.Length;i++)
                    {
                        indices[i] = BitConverter.ToUInt16(raw,2*i);
                        if (indices[i]>=n) throw new InvalidDataException("Invalid model index");
                    }
                    var mapped=LayerUV(uv,transforms[name]);
                    var layers=result.Surfaces[name].IrisSources;
                    var irisUV=layers==null ? null : LayerUV(second ?? uv,transforms[layers[0]]);
                    result.Parts.Add(new Part { Material=name, Shape=result.Bones[node].Name, Position=pos,
                        Normal=normal, UV=mapped, IrisUV=irisUV, Tangent=tangent, DetailUV=prop ? second : null, VertexColors=color, Joints=bones, Weights=weights, Indices=indices });
                }
            }
            return result;
        }
    }
}
