// PC platform layer: Battle Bond water cut-in from the local Ultra Sun import.
#if !SWITCH
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        // Both handheld transformations use SESD camera and emitter tracks.
        // Ultra Burst is authored in centimetres around the standing actor.
        UltraEffects.BondScene bondScene;
        float SceneUnit => bondScene?.Burst==true ? .01f : radius/(50*(bondScene?.Scale[4329] ?? 1.5f));
        internal sealed class Water
        {
            public Transform Node;
            public Material Surface;
            public int Pack, Start, End, Length;
            public UltraEffects.ZCue Attack;
            public bool Loop;
            public Quaternion SampledRotation;
            public byte[] Visible;
            public float[] U, V;
            public float[][] Tint, Light;
            public Color[] SceneColors;
            public int SceneSlot;
            public Vector4[][] Stages, Flow;
            public System.Action<int> ScaleUV;
            public UltraEffects.ZCue[] Overrides;
            public int[] Slots;
            // SESD material writes use the scene clock, even when the
            // skeleton or texture tracks are repeating a shorter animation.
            Vector4 Override(Vector4 initial,int slot,int tick)
            {
                foreach (var key in Overrides)
                {
                    if (tick<key.Start || slot>=0 && slot!=key.Args[8]) continue;
                    var value=new Vector4(key.Number(9),key.Number(10),key.Number(11),key.Number(12));
                    float t=key.Start==key.End ? 1 : Mathf.InverseLerp(key.Start,key.End,tick);
                    initial=Vector4.Lerp(initial,value,t);
                }
                return initial;
            }
            public float TitleOpacity(int age,int tick)
            {
                float alpha=Tint==null ? 1 : Tint[3][Mathf.Min(age,Tint[3].Length-1)];
                return Overrides==null ? alpha : Override(new Vector4(0,0,0,alpha),-1,tick).w;
            }
            public void SampleMaterial(int age,int tick=0)
            {
                ScaleUV?.Invoke(age);
                for (int i=0;i<6;i++)
                {
                    var color=Stages[i][age];
                    if (Overrides!=null) color=Override(color,Slots[i],tick);
                    Surface.SetVector(stageProperties[i],color);
                }
                Surface.SetVector("_Flow01",Flow[0][age]);
                Surface.SetVector("_Flow2",Flow[1][age]);
            }
            // The mesh vertices are in model bind space. Move them into
            // joint space once, then sample the whole chain. A rigid child
            // can have no animation keys while its parent drives the blast.
            readonly List<(Transform node,TrinityMotion.Track[] tracks)> chain=new();
            // GF billboards are joint flags. One bank can contain both a
            // vertically anchored column and a fully camera-facing disc.
            List<(Transform node,byte mode,Quaternion rest,TrinityMotion.Track spin)> billboards;
            public bool JointFacing;
            public void FaceShot(Transform view)
            {
                if (billboards==null) return;
                System.Span<float> q=stackalloc float[4];
                foreach (var (node,mode,rest,spin) in billboards)
                {
                    var aim=-view.forward;
                    var up=view.up;
                    if (mode==1)
                    {
                        up=Vector3.up;
                        aim=Vector3.ProjectOnPlane(aim,up);
                        if (aim.sqrMagnitude<1e-8f) continue;
                    }
                    var roll=rest;
                    if (spin!=null)
                    {
                        spin.Sample(shotAge,q);
                        roll=new Quaternion(q[0],-q[1],-q[2],q[3]);
                    }
                    node.rotation=Quaternion.LookRotation(aim,up)*roll;
                }
            }
            Transform BindJoint(Transform parent,TrinityModel.Bone bone,TrinityMotion clip)
            {
                var jointNode=new GameObject(bone.Name).transform;
                jointNode.SetParent(parent,false);
                var p=bone.Translation;
                var q=bone.Rotation;
                var s=bone.Scale;
                jointNode.SetLocalPositionAndRotation(new Vector3(-(float)p[0],(float)p[1],(float)p[2]),
                    new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]));
                jointNode.localScale=new Vector3((float)s[0],(float)s[1],(float)s[2]);
                if (clip.Bones.TryGetValue(bone.Name,out var tracks)) chain.Add((jointNode,tracks));
                if (JointFacing && bone.Billboard is 1 or 2)
                    (billboards??=new()).Add((jointNode,bone.Billboard,jointNode.localRotation,tracks?[1]));
                return jointNode;
            }

            // A single shape can span an entire animated hand, wing or
            // ribbon. In that case its first palette entry is not a root.
            public void BindSkin(TrinityModel model,TrinityMotion clip,TrinityModel.Part part,Mesh mesh,SkinnedMeshRenderer skin)
            {
                var nodes=new Transform[model.Bones.Count];
                var bind=new Matrix4x4[nodes.Length];
                for (int i=0;i<nodes.Length;i++)
                {
                    var bone=model.Bones[i];
                    nodes[i]=BindJoint(bone.Parent<0 ? Node : nodes[bone.Parent],bone,clip);
                    bind[i]=nodes[i].worldToLocalMatrix*Node.localToWorldMatrix;
                }
                var weights=new BoneWeight[mesh.vertexCount];
                for (int i=0;i<weights.Length;i++)
                {
                    int j=4*i;
                    weights[i]=new BoneWeight {
                        boneIndex0=part.Joints[j],weight0=part.Weights[j],
                        boneIndex1=part.Joints[j+1],weight1=part.Weights[j+1],
                        boneIndex2=part.Joints[j+2],weight2=part.Weights[j+2],
                        boneIndex3=part.Joints[j+3],weight3=part.Weights[j+3]
                    };
                }
                mesh.bindposes=bind;
                mesh.boneWeights=weights;
                skin.bones=nodes;
                skin.rootBone=Node;
                skin.quality=SkinQuality.Bone4;
                skin.sharedMesh=mesh;
                skin.updateWhenOffscreen=true;
                Motion=null;
            }

            public void BindChain(TrinityModel model,TrinityMotion clip,int joint,Mesh mesh)
            {
                var path=new Stack<TrinityModel.Bone>();
                bool inherited=false;
                for (int i=joint;i>=0;i=model.Bones[i].Parent)
                {
                    var bone=model.Bones[i];
                    path.Push(bone);
                    if (i!=joint && clip.Bones.ContainsKey(bone.Name) ||
                        JointFacing && bone.Billboard is 1 or 2) inherited=true;
                }
                if (!inherited) return;
                var surface=Node;
                Node=new GameObject("Effect motion").transform;
                Node.SetParent(surface.parent,false);
                var parent=Node;
                foreach (var bone in path)
                {
                    parent=BindJoint(parent,bone,clip);
                }
                var bind=parent.worldToLocalMatrix*Node.localToWorldMatrix;
                var points=mesh.vertices;
                for (int i=0;i<points.Length;i++) points[i]=bind.MultiplyPoint3x4(points[i]);
                mesh.vertices=points;
                if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal))
                {
                    var normalMatrix=bind.inverse.transpose;
                    var normals=mesh.normals;
                    for (int i=0;i<normals.Length;i++) normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
                    mesh.normals=normals;
                }
                mesh.RecalculateBounds();
                surface.SetParent(parent,false);
            }

            public TrinityMotion.Track[] Motion;
            public Vector3 RestScale, RestPosition;
            public Bounds Bounds;
            public Quaternion RestRotation;

            int shotAge;
            public void Pose(int age, float unit)
            {
                shotAge=age;
                // Each water part is rigid. Vertices are already in bind
                // space, so apply only the change from the rest transform.
                System.Span<float> v=stackalloc float[4];
                foreach (var (node,tracks) in chain)
                {
                    if (tracks[0]!=null) { tracks[0].Sample(age,v); node.localScale=new Vector3(v[0],v[1],v[2]); }
                    if (tracks[1]!=null) { tracks[1].Sample(age,v); node.localRotation=new Quaternion(v[0],-v[1],-v[2],v[3]); }
                    if (tracks[2]!=null) { tracks[2].Sample(age,v); node.localPosition=new Vector3(-v[0],v[1],v[2]); }
                }
                if (chain.Count>0 || Motion==null) return;
                if (Motion[0]!=null)
                {
                    Motion[0].Sample(age,v);
                    Node.localScale=Vector3.Scale(Node.localScale,
                        new Vector3(v[0]/RestScale.x,v[1]/RestScale.y,v[2]/RestScale.z));
                }
                if (Motion[1]!=null)
                {
                    Motion[1].Sample(age,v);
                    Node.localRotation*=new Quaternion(v[0],-v[1],-v[2],v[3])*Quaternion.Inverse(RestRotation);
                }
                if (Motion[2]!=null)
                {
                    Motion[2].Sample(age,v);
                    Node.localPosition+=Node.localRotation*((new Vector3(-v[0],v[1],v[2])-RestPosition)*unit);
                }
            }
        }
        readonly List<Water> water = new();

        static readonly int[] stageProperties=Enumerable.Range(0,6).Select(i=>Shader.PropertyToID("_Stage"+i)).ToArray();

        // Shared with the field weather (PcPrimalWeather): own keeps the textures for disposal, typeFlow marks the
        // elemental cut-ins whose second flow vector carries the linear-space flag.
        // The PICA samples row h-1-t for texel row t (Citra's rasterizer), so a GF texture's first stored row is
        // the top of V; the battle models get the same through their 1-v UVs. These effect meshes keep the source
        // UVs and texture matrices, so the rows are reversed instead.
        internal static byte[] Upright(UltraWeather.Image image)
        {
            int row=image.Width*4;
            var pixels=new byte[image.Rgba.Length];
            for (int y=0;y<image.Height;y++)
                System.Buffer.BlockCopy(image.Rgba,y*row,pixels,(image.Height-1-y)*row,row);
            return pixels;
        }

        // The move-name archive (UltraEffects.PrepareZNames), null for an import that predates it.
        string zNames;
        // Light That Burns the Sky (the Ultra Burst gesture path, no type cut) draws its code-91 card: no caption then.
        bool zCard;
        public static System.Func<int> GameLanguage;

        void BindName(Water item,UltraEffects.ZCue key,UltraWeather.WaterProgram program,System.Func<Texture2D,Texture2D> own)
        {
            int slot=key.Args[9];
            if ((uint)slot>2 || !program.Maps.TryGetValue(slot,out var map) || map.image==null)
                throw new InvalidDataException("Move name without its texture slot "+key.Socket);
            int index=UltraEffects.ZNameIndex(key.Args[0],elementalMove<=657 ? (elementalMove-622)/2 : -1);
            int language=GameLanguage?.Invoke() ?? 2;
            var file=UltraEffects.ZName(zNames,index,language) ?? throw new InvalidDataException("Missing move name "+index);
            var image=UltraWeather.Texture(file,0);
            var tex=own(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,false,true));
            tex.LoadRawTextureData(Upright(image));
            TextureWrapMode Wrap(int mode) => mode switch { 2=>TextureWrapMode.Repeat,3=>TextureWrapMode.Mirror,_=>TextureWrapMode.Clamp };
            tex.wrapModeU=Wrap(map.wrapU);
            tex.wrapModeV=Wrap(map.wrapV);
            tex.Apply(false,true);
            item.Surface.SetTexture("_Water"+slot,tex);
            Debug.Log($"[Z name] {key.Socket} slot {slot}: entry {index}, language {language}, {image.Width}x{image.Height}");
        }

        internal static void BindWater(Water item,Mesh mesh,TrinityModel.Part part,UltraWeather.WaterProgram program,
            Dictionary<string,UltraWeather.Image> images,Dictionary<(string,int),(float[] u,float[] v)> layers,
            Dictionary<(string material,int slot),float[][]> colors,Dictionary<(string,int),(float[] u,float[] v)> scales,
            Dictionary<(string,int),float[]> rotations,System.Func<Texture2D,Texture2D> own,bool typeFlow)
        {
            string name=part.Material;
            if (program.SceneReflection)
            {
                var lut=own(new Texture2D(256,1,TextureFormat.RGBA32,false,true) { wrapMode=TextureWrapMode.Clamp });
                lut.LoadRawTextureData(program.Reflection);
                lut.Apply(false,true);
                item.Surface.SetTexture("_Reflection",lut);
                var sun=RenderSettings.sun;
                Vector3 light=sun ? -sun.transform.forward : (Vector3)Shader.GetGlobalVector("_MainLightPosition");
                item.Surface.SetVector("_Light",light.normalized);
            }
            // Rate changes can sample past the duration of the cue. Material
            // arrays are indexed by clip time, just like the skeletal tracks.
            int length=item.Attack==null ? item.End-item.Start : item.Length;
            item.Stages=new Vector4[6][];
            for (int i=0;i<6;i++)
            {
                int slot=program.Slots[i];
                colors.TryGetValue((name,slot),out var keys);
                var track=item.Stages[i]=new Vector4[length];
                for (int f=0;f<length;f++)
                {
                    var rgba=program.StageColor(i,f,keys);
                    track[f]=new Vector4(rgba.r,rgba.g,rgba.b,rgba.a);
                    if (item.SceneColors!=null && slot==item.SceneSlot) track[f]=item.SceneColors[f];
                }
            }
            item.Flow=new[]{new Vector4[length],new Vector4[length]};
            if (typeFlow && QualitySettings.activeColorSpace==ColorSpace.Linear)
                for (int f=0;f<length;f++) item.Flow[1][f].w=1;
            var primary=new Color[mesh.vertexCount];
            var col=part.VertexColors;
            for (int i=0;i<primary.Length;i++)
                primary[i]=col==null ? Color.white : new Color(col[4*i],col[4*i+1],col[4*i+2],col[4*i+3]);
            mesh.colors=primary;
            for (int i=0;i<3;i++)
            {
                var coords=new Vector2[mesh.vertexCount];
                if (program.Maps.TryGetValue(i,out var map))
                {
                    var image=images[map.image];
                    var tex=own(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,false,true));
                    // Preserve the original encoded texels. The 723 sky
                    // material blends both maps and applies its vertex
                    // and constant colours in the PICA combiner.
                    tex.LoadRawTextureData(Upright(image));
                    TextureWrapMode Wrap(int mode) => mode switch {
                        2=>TextureWrapMode.Repeat,3=>TextureWrapMode.Mirror,_=>TextureWrapMode.Clamp
                    };
                    tex.wrapModeU=Wrap(map.wrapU);
                    tex.wrapModeV=Wrap(map.wrapV);
                    tex.Apply(false,true);
                    item.Surface.SetTexture("_Water"+i,tex);
                    var sine=Mathf.Sin(map.angle);
                    var cosine=Mathf.Cos(map.angle);
                    Vector2 TransformUV(float x,float y) => new Vector2(map.u*(x*cosine-y*sine),map.v*(x*sine+y*cosine));
                    for (int j=0;j<coords.Length;j++)
                        coords[j]=TransformUV(part.DetailUV[2*j],part.DetailUV[2*j+1]);
                    bool animated=layers.TryGetValue((name,i),out var uv);
                    scales.TryGetValue((name,i),out var zoom);
                    rotations.TryGetValue((name,i),out var angle);
                    Vector2 SampleUV(float x,float y,int f)
                    {
                        float theta=angle==null ? map.angle : angle[Mathf.Min(f,angle.Length-1)];
                        float sx=zoom.u==null ? map.u : zoom.u[Mathf.Min(f,zoom.u.Length-1)];
                        float sy=zoom.v==null ? map.v : zoom.v[Mathf.Min(f,zoom.v.Length-1)];
                        float cos=Mathf.Cos(theta),sin=Mathf.Sin(theta);
                        return new Vector2(sx*(x*cos-y*sin),sy*(x*sin+y*cos));
                    }
                    if (zoom.u!=null || angle!=null)
                    {
                        // Translate in the same scaled space as the mesh UVs.
                        int channel=i;
                        var scaled=new Vector2[coords.Length];
                        item.ScaleUV+=age=>{
                            for (int j=0;j<coords.Length;j++)
                                scaled[j]=SampleUV(part.DetailUV[2*j],part.DetailUV[2*j+1],age);
                            mesh.SetUVs(channel,scaled);
                        };
                    }
                    for (int f=0;f<length;f++)
                    {
                        // Attack meshes carry unbaked coordinates, including
                        // strips above V=1 with negative offsets into a clamped
                        // mask. Apply the same translation as AlolaModel.Vertices.
                        float dx=animated ? uv.u[Mathf.Min(f,uv.u.Length-1)] : map.x;
                        float dy=animated ? uv.v[Mathf.Min(f,uv.v.Length-1)] : map.y;
                        bool forward=item.Attack!=null ? item.Pack is not (5901 or 5903 or 5906 or 5907) : item.Pack is 5894 or 6606;
                        var value=forward ? SampleUV(dx,dy,f) : SampleUV(-dx,-dy,f);
                        item.Flow[i/2][f][(i%2)*2]=value.x;
                        item.Flow[i/2][f][(i%2)*2+1]=value.y;
                    }
                }
                mesh.SetUVs(i,coords);
            }
        }

        // primalJewel: the species of Ultra Sun's Primal Reversion scene (its jewel model and motion).
        static (TrinityModel model,Dictionary<string,UltraWeather.Image> images,
            Dictionary<string,UltraWeather.WaterProgram> programs,int[] ranks) DecodeWaterModel(byte[] pack,bool scene)
        {
            var (model,images)=UltraWeather.WaterMesh(pack);
            var programs=UltraWeather.WaterPrograms(pack,scene);
            // The pack orders parts by material layer and priority, not mesh order.
            return (model,images,programs,UltraDrawOrder.Ranks(pack,model.Parts.Select(p=>p.Material).ToArray()));
        }

        void LoadWater(int layer,UltraEffects.ZScene scene=null,int primalJewel=0)
        {
            byte[] Read(int id) => scene?.Bank(id) ?? File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/" + id + ".bin"));
            if (PcMods.ModFilePath("Mega/Weather/water.bundle") is string path)
                particleShaders=PcSharedBundle.Acquire(path);
            var models=zGesture ? new[]{(6860,0,500),(5896,360,489),(5894,75,190),(5895,83,200),(6603,130,186),(6606,184,235)}
                : primalJewel!=0 ? new[]{(UltraWeather.PrimalEmblems[primalJewel==382 ? 0 : 1],30,154)}
                : bondScene?.Models.ToArray() ?? new[] { (4332,25,54), (4331,42,71), (4330,60,142), (4329,60,160) };
            // Every Ultra Sun scene draws through its converted programs (audit U14: the Bond reveal's backdrop took its
            // colour from hand-graded texels and a .43 opacity only when this bundle was missing). A missing bundle is a
            // converter fault, not a cue for a substitute look.
            if (!particleShaders) throw new InvalidDataException("Missing the converted Ultra Sun programs (Mega/Weather/water.bundle)");
            zNames=zGesture ? PcMods.ModFilePath("Mega/Weather/znames.bin") : null;
            if (zGesture && zNames==null) Debug.Log("[Z name] no Mega/Weather/znames.bin (an older import): caption instead");
            var jobs=new List<(int id,int start,int end,UltraEffects.ZCue cue,UltraEffects.ZCue clip)>();
            if (gestureModels!=null)
            {
                foreach (var cue in gestureModels.Values)
                    jobs.Add((cue.Args[0],cue.Start,cue.End,null,cue.Keys.Single(k=>k.Code==88)));
            }
            else if (typeCut==null) foreach (var (id,start,end) in models) jobs.Add((id,start,end,null,null));
            if (zGesture)
                foreach (var cue in zEvents.Where(k=>k.Code==69 && k.Args[0]!=5909))
                {
                    var clips=cue.Keys.Where(k=>k.Code==88).ToArray();
                    if (typeCut!=null && clips.Length==0) jobs.Add((cue.Args[0],cue.Start,cue.End,cue,null));
                    for (int j=0;j<clips.Length;j++)
                    {
                        int until=j+1<clips.Length ? clips[j+1].Start : cue.End;
                        if (until>clips[j].Start) jobs.Add((cue.Args[0],zOffset+clips[j].Start,zOffset+until,cue,clips[j]));
                    }
                }
            foreach (var (id,start,end,attack,track) in jobs)
            {
                // Binding can reverse triangle winding. Never share a mutable
                // mesh with a later instance of the same model.
                var (model,images,programs,drawRank)=zPrepared!=null && zPrepared.Models.Remove(id,out var prepared)
                    ? prepared : DecodeWaterModel(Read(id),typeCut!=null);
                var layers=new Dictionary<(string,int),(float[] u,float[] v)>();
                int motionId=id switch {6860=>6866,5896=>5936,5894=>5934,5895=>5935,6603=>6619,6606=>6622,
                    4308 or 4320=>UltraWeather.PrimalEmblemMotion(id),_=>bondScene?.Motions[id] ?? id+4};
                var bytes=track==null && typeCut!=null ? null : Read(track==null ? motionId : track.Args[0]);
                var scales=new Dictionary<(string,int),(float[] u,float[] v)>();
                var rotations=new Dictionary<(string,int),float[]>();
                var motion=bytes==null ? new Dictionary<string,(float[] u,float[] v)>() : UltraWeather.WaterMotion(bytes,layers,scales,rotations);
                var animation=bytes==null ? new TrinityMotion(1) : AlolaMotion.Read(bytes,model);
                if (typeCut!=null) BindTypeLocators(attack,model,animation,start,end,track!=null && track.Args[1]!=0);
                var colors=bytes==null ? new Dictionary<(string,int),float[][]>() : UltraWeather.WaterColors(bytes,animation.Frames);
                int drawBase=water.Count;
                for (int partIndex=0;partIndex<model.Parts.Count;partIndex++)
                {
                    var part=model.Parts[partIndex];
                    string name = part.Material;
                    colors.TryGetValue((name,0),out var tint);
                    colors.TryGetValue((name,1),out var secondary);
                    colors.TryGetValue((name,5),out var light);
                    if (tint==null) tint=secondary;
                    else light=secondary;
                    bool weighted=typeCut!=null && part.Joints.Where((joint,i)=>part.Weights[i]>0).Any(j=>j!=part.Joints[0]);
                    var node=new GameObject(name) { layer=layer };
                    node.transform.SetParent(stage.transform,false);
                    var mesh = Own(new Mesh());
                    int n = part.Position.Length/3;
                    var vertices = new Vector3[n];
                    var uv = new Vector2[n];
                    for (int i=0; i<n; i++)
                    {
                        vertices[i] = new Vector3(-part.Position[3*i], part.Position[3*i+1], part.Position[3*i+2]);
                        uv[i] = new Vector2(part.UV[2*i],part.UV[2*i+1]);
                    }
                    mesh.vertices = vertices;
                    if (programs[name].SceneReflection)
                    {
                        var normals=new Vector3[n];
                        for (int i=0;i<n;i++) normals[i]=new Vector3(-part.Normal[i*3],part.Normal[i*3+1],part.Normal[i*3+2]);
                        mesh.normals=normals;
                    }
                    mesh.uv = uv;
                    // Reflection across X reverses the front face. Match
                    // the winding used by the imported battler's mesh.
                    if (programs[name].Cull!=0)
                        for (int t=0;t<part.Indices.Length;t+=3)
                            (part.Indices[t],part.Indices[t+2])=(part.Indices[t+2],part.Indices[t]);
                    mesh.triangles = part.Indices;
                    if (!weighted) node.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var program=programs[name];
                    var shader=particleShaders.LoadAsset<Shader>("water_"+id+"_"+program.Index);
                    if (!shader || !shader.isSupported) throw new InvalidDataException("Missing water material "+name);
                    var material=Own(new Material(shader) { renderQueue=(id is 6860 or 6861 or 5788 or 5891 or 5892 ? 1900 : id==4331 ? 3150 : id==4330 ? 3070 : 3100)+drawBase+drawRank[partIndex] });
                    // Depth-writing cutouts must precede the transparent glow banks.
                    // Never move one later: the Z dance stage starts at 1900, and
                    // at 2450 its dome covered its own floor, mist and light lines.
                    // They keep the pack's draw order below that line: one shared queue sorts them front to back, so Stoked
                    // Sparksurfer's cloud wrote its depth before the sky behind it and blended its edges over black.
                    if (attack!=null && (program.Depth&0x1000)!=0 && (typeCut!=null || id is 5903 or 5905 or 5906 or 5907))
                        material.renderQueue=Mathf.Min(material.renderQueue,2450-(model.Parts.Count-1-drawRank[partIndex]));
                    Renderer renderer=weighted ? node.AddComponent<SkinnedMeshRenderer>() : node.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    motion.TryGetValue(name,out var curves);
                    var bone=model.Bones[part.Joints[0]];
                    animation.Bones.TryGetValue(bone.Name,out var tracks);
                    var item=new Water { Node=node.transform, Attack=attack,Length=animation.Frames,Loop=track!=null && track.Args[1]!=0, Surface=material, Pack=id, Start=start, End=end,
                        // Lustre fit (audit U7): the render queues by resource id above are not source data.
                        U=curves.u, V=curves.v,
                        Motion=tracks, Tint=tint, Light=light, Bounds=mesh.bounds };
                    item.JointFacing=typeCut!=null;
                    if (weighted) item.BindSkin(model,animation,part,mesh,(SkinnedMeshRenderer)renderer);
                    else if (attack!=null || id is 5894 or 5895 or 6603 or 6606) item.BindChain(model,animation,part.Joints[0],mesh);
                    if (attack!=null && part.Shape!=null) animation.Visibility.TryGetValue(part.Shape,out item.Visible);
                    if (tracks!=null)
                    {
                        var a=bone.Scale;
                        var t=bone.Translation;
                        var q=bone.Rotation;
                        item.RestScale=new Vector3((float)a[0],(float)a[1],(float)a[2]);
                        item.RestPosition=new Vector3(-(float)t[0],(float)t[1],(float)t[2]);
                        item.RestRotation=new Quaternion((float)q[0],-(float)q[1],-(float)q[2],(float)q[3]);
                    }
                    if (bondScene!=null)
                    {
                        foreach (var key in bondScene.Colors.Where(k=>k.name==name))
                        {
                            item.SceneSlot=key.slot;
                            item.SceneColors??=Enumerable.Repeat(Color.white,end-start).ToArray();
                            int from=Mathf.Max(0,key.start-start);
                            if (from>=item.SceneColors.Length) continue;
                            var previous=item.SceneColors[from];
                            var next=new Color(key.r,key.g,key.b,key.a);
                            for (int k=from;k<item.SceneColors.Length;k++)
                                item.SceneColors[k]=Color.Lerp(previous,next,key.start==key.end ? 1 :
                                    (start+k-key.start)/(float)(key.end-key.start));
                        }
                    }
                    BindWater(item,mesh,part,program,images,layers,colors,scales,rotations,Own,typeCut!=null);
                    if (typeCut!=null)
                    {
                        var keys=attack.Keys.Where(k=>k.Code==86 && k.Socket==name).ToArray();
                        if (keys.Length>0) { item.Overrides=keys; item.Slots=program.Slots; }
                    }
                    if (attack!=null)
                    {
                        // Code 91 puts the localised move name, a/0/8/7 entry Args[0] in the
                        // game's language (UltraEffects.ZName), into texture slot Args[9] of this material; the pack's own
                        // texture there is a small placeholder.
                        var titles=attack.Keys.Where(k=>k.Code==91 && k.Socket==name).ToArray();
                        if (titles.Length>0 && zNames!=null)
                        {
                            foreach (var key in titles) BindName(item,key,program,Own);
                            zCard|=typeCut==null;
                        }
                        else if (titles.Length>0 && typeCut==null) renderer.forceRenderingOff=true;
                        else if (titles.Length>0 && attack.Keys.First(k=>k.Code==91).Socket==name)
                        {
                            // An import from before the names were kept: the placeholder drew a black card behind the
                            // battler, so the caption (MoveCaption) stands in on this part's alpha envelope.
                            typeCutTitle=item;
                            renderer.forceRenderingOff=true;
                        }
                    }
                    // A screen-placed part (the move-name card) is drawn by the screen layer pass, not with the world.
                    if (attack!=null && attack.Args[2]==ScreenPlacement && !weighted && item!=typeCutTitle && !renderer.forceRenderingOff)
                    {
                        renderer.forceRenderingOff=true;
                        screenParts.Add(((MeshRenderer)renderer,node.GetComponent<MeshFilter>()));
                    }
                    water.Add(item);
                }
            }
        }

        // Ultra Sun's Primal jewel faces the camera in front of the battler, at the Battle Bond scenes' model scale.
        void DrawPrimalJewel(Quaternion view)
        {
            int f=reversion.Frame;
            foreach (var w in water)
            {
                bool active=f>=w.Start && f<w.End;
                w.Node.gameObject.SetActive(active);
                if (!active) continue;
                int age=f-w.Start;
                float scale=1.5f*SceneUnit;
                w.Node.localRotation=view;
                w.Node.localPosition=view*Vector3.forward*(radius*.92f);
                w.Node.localScale=Vector3.one*scale;
                w.Pose(age,scale);
                if (w.Stages==null) throw new InvalidDataException("Primal jewel without its converted program");
                w.SampleMaterial(age);
            }
        }

        // The battle assembly is grafted after the player is compiled.
        // Resolve only actor components belonging to this battle scene.
        readonly List<(Renderer renderer,int restore)> bondHidden=new();
        bool trainersHidden, opponentsHidden;

        void BondVisibility(int frame)
        {
            for (int i=bondHidden.Count-1;i>=0;i--)
            {
                var entry=bondHidden[i];
                if (entry.restore>frame) continue;
                if (entry.renderer) entry.renderer.forceRenderingOff=false;
                bondHidden.RemoveAt(i);
            }
            if (bondScene==null || (brief && !bondScene.Burst) || frame>=bondScene.Duration) return;
            bool trainers=!trainersHidden && bondScene.HideTrainers>=0 &&
                frame>=bondScene.HideTrainers && frame<bondScene.RestoreTrainers;
            bool others=!opponentsHidden && bondScene.HideOthers>=0 &&
                frame>=bondScene.HideOthers && frame<bondScene.RestoreOthers;
            if (!trainers && !others) return;
            trainersHidden|=trainers;
            opponentsHidden|=others;
            var actor=GetComponent("BOPokemon");
            if (!actor) return;
            var type=actor.GetType().BaseType;
            if (type?.Name!="BattleViewCharacter") return;
            foreach (var obj in Object.FindObjectsByType(type))
            {
                if (!(obj is Component other) || other==actor || other.gameObject.scene!=gameObject.scene) continue;
                bool trainer=other.GetType().Name=="BOTrainer";
                if (trainer ? !trainers : !others || other.GetType()!=actor.GetType()) continue;
                foreach (var r in other.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r.forceRenderingOff) continue;
                    bondHidden.Add((r,trainer ? bondScene.RestoreTrainers : bondScene.RestoreOthers));
                    r.forceRenderingOff=true;
                }
            }
        }

        // The source background fade applies to the arena alone. A camera
        // overlay would also tint the Pokémon and the foreground water.
        readonly List<(Renderer renderer,int slot,MaterialPropertyBlock saved,MaterialPropertyBlock active,
            (int id,Color color)[] values)> bondArena=new();
        static readonly string[] arenaTints={"_Color","_LayerColor","_UpperColor","_LowerColor",
            "_SceneryColor","_CloudColor","_ShadowColor"};

        void BondBackground(int frame)
        {
            if (bondScene==null || bondScene.Background.Count==0) return;
            Color tint=Color.clear;
            foreach (var key in bondScene.Background)
            {
                if (frame<key.start) break;
                tint=Color.Lerp(tint,new Color(key.r,key.g,key.b,key.a),
                    key.start==key.end ? 1 : (frame-key.start)/(float)(key.end-key.start));
            }
            if (tint.a<=0 || frame>=bondScene.Duration)
            {
                foreach (var item in bondArena)
                    if (item.renderer) item.renderer.SetPropertyBlock(item.saved.isEmpty ? null : item.saved,item.slot);
                bondArena.Clear();
                return;
            }
            if (bondArena.Count==0)
            {
                foreach (var r in Object.FindObjectsByType<MeshRenderer>())
                {
                    if (r.gameObject.layer!=21 || !r.enabled) continue;
                    var materials=r.sharedMaterials;
                    for (int i=0;i<materials.Length;i++)
                    {
                        var m=materials[i];
                        if (!m || !m.shader.name.StartsWith("Delphis/Map/",System.StringComparison.Ordinal)) continue;
                        var savedBlock=new MaterialPropertyBlock();
                        var block=new MaterialPropertyBlock();
                        r.GetPropertyBlock(savedBlock,i);
                        r.GetPropertyBlock(block,i);
                        if (block.isEmpty) r.GetPropertyBlock(block);
                        var values=arenaTints.Where(k=>m.HasColor(k)).Select(k=>
                            (Shader.PropertyToID(k),block.HasColor(k) ? block.GetColor(k) : m.GetColor(k))).ToArray();
                        if (values.Length!=0) bondArena.Add((r,i,savedBlock,block,values));
                    }
                }
            }
            // The opaque underwater backdrop replaces the arena. Tinted
            // terrain would still write depth and slice off the bubbles.
            var backdrop=water.Find(w=>w.Pack==4330);
            bool submerged=tint.a>=1 && backdrop!=null && frame>=backdrop.Start && frame<backdrop.End;
            foreach (var item in bondArena)
            {
                if (!item.renderer) continue;
                if (submerged && !item.renderer.forceRenderingOff)
                {
                    int restore=bondScene.Background.FirstOrDefault(k=>k.start>frame && k.a<1).start;
                    bondHidden.Add((item.renderer,restore>frame ? Mathf.Min(restore,backdrop.End) : backdrop.End));
                    item.renderer.forceRenderingOff=true;
                }
                foreach (var pair in item.values)
                    item.active.SetColor(pair.id,Color.Lerp(pair.color,new Color(tint.r,tint.g,tint.b,pair.color.a),tint.a));
                item.renderer.SetPropertyBlock(item.active,item.slot);
            }
        }

        // The two screen fades straddle the cut back to the field camera.
        // Keep the overlay independent of the world and depth camera passes.
        UnityEngine.UI.Image burstFade;
        void DrawBurstFade(int frame)
        {
            if (bondScene?.Burst!=true) return;
            SetCutFade(bondScene.FadeColor,bondScene.FadeOpacity(frame));
        }

        void SetCutFade((float r,float g,float b) rgb,float opacity)
        {
            if (!burstFade)
            {
                if (opacity<=0) return;
                var canvas=new GameObject("Burst transition",typeof(Canvas)).GetComponent<Canvas>();
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder=short.MaxValue;
                burstFade=new GameObject("Fade",typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
                burstFade.raycastTarget=false;
                var rect=burstFade.rectTransform;
                rect.SetParent(canvas.transform,false);
                rect.anchorMin=rect.offsetMin=rect.offsetMax=Vector2.zero;
                rect.anchorMax=Vector2.one;
                rect.sizeDelta=rect.anchoredPosition=Vector2.zero;
            }
            burstFade.color=new Color(rgb.r,rgb.g,rgb.b,opacity);
        }

        void DrawBond()
        {
            // Short compresses the entire cut, including the reveal pose.
            float fps=brief ? 125 : 30;
            shotFrame=elapsed*fps;
            int f = reversion.Frame = (int)shotFrame;
            elapsed += Time.deltaTime;
            if (f >= (bondScene?.Duration ?? 199)) { Finish(); return; }
            DrawBurstFade(f);
            BondVisibility(f);
            BondBackground(f);
            // The replacement creates its renderers in Start, after the swap.
            if (f >= (bondScene?.Exchange ?? 54) && swap != null) ApplyChange();
            if (f >= (bondScene?.Hide ?? 54) && f < (bondScene?.Reveal ?? 130))
            {
                foreach (var r in GetComponentsInChildren<Renderer>())
                    if (r.enabled && !r.forceRenderingOff)
                    {
                        r.forceRenderingOff = true;
                        hidden.Add(r);
                    }
            }
            if (f >= (bondScene?.Reveal ?? 130) && hidden.Count>0) ShowActor();
            if (f >= (bondScene?.Appeal ?? 130) && !reversion.Appealed)
            {
                GetComponents<PcBattleModel>().FirstOrDefault(m => m.enabled)?.PlayAppeal(rate:fps/30,slot:bondScene?.AppealSlot ?? 7);
                reversion.Appealed = true;
            }
            // The water shell (913, cmd 73) and its sprites (cmd 54)
            // share point 15 with no Y offset across the swap.
            center=anchor;
            stage.transform.position = center;
            var eye = PrimalEye(out var aim,out float lens);
            if (((brief && bondScene?.Burst!=true) || (bondScene!=null && f<bondScene.Camera[0].start)) && battleCamera)
            {
                eye=battleCamera.transform.position;
                aim=eye+battleCamera.transform.forward;
                lens=battleCamera.fieldOfView;
            }
            var view = Quaternion.LookRotation(eye-center);
            foreach (var w in water)
            {
                bool active = f >= w.Start && f < w.End;
                w.Node.gameObject.SetActive(active);
                if (!active) continue;
                int age = f-w.Start;
                float unit=SceneUnit/radius;
                float scale = (bondScene?.ModelScale(w.Pack,shotFrame) ?? 1.5f)*unit;
                w.Node.localPosition=Vector3.zero;
                w.Node.localRotation = view;
                switch (w.Pack)
                {
                    case 4350:
                    case 4648:
                        w.Node.localRotation=Quaternion.LookRotation(direction);
                        break;
                    case 4332:
                        // The two winding surfaces already have opposing
                        // orientations and animated UVs in the source.
                        w.Node.localPosition=Vector3.down*(center.y-floor);
                        w.Node.localRotation=Quaternion.identity;
                        break;
                    case 4331:
                        // Keep the source plane in front of the ground even
                        // when the field camera looks down at the battler.
                        float depth=bondScene?.WipeDepth ?? 5;
                        float distance=Mathf.Max(depth*unit*radius,battleCamera.nearClipPlane*2);
                        scale=distance*(bondScene?.Scale[4331] ?? .25f)/(depth*radius);
                        var forward=(aim-eye).normalized;
                        float height=2*distance*Mathf.Tan(lens*Mathf.Deg2Rad*.5f);
                        scale=Mathf.Max(scale,height/radius*Mathf.Max(1/w.Bounds.size.y,
                            battleCamera.aspect/w.Bounds.size.x));
                        w.Node.rotation=Quaternion.LookRotation(-forward,Vector3.up);
                        w.Node.position=eye+forward*distance-w.Node.rotation*(w.Bounds.center*(scale*radius));
                        break;
                    case 4330:
                        // The backdrop is the only model the cut places in mode 3 (cmd 69's third word; 4329 and 4332
                        // use 4, the wipe plane 2). Its geometry is built around its Y axis: bg_MT a cyan ramp tube
                        // of +-5000 units, bg_up_MT the flowing streak disc 1000 units up it. Upright (audit U14) the
                        // disc hung 5.7 m above a level reveal camera and the tube showed as flat blue; along the
                        // view, away from the camera, the streaks fill the frame behind the ball as in the cut.
                        w.Node.localPosition=Vector3.down*(center.y-floor);
                        var away=(center-eye).normalized;
                        w.Node.localRotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.up,away),away);
                        if (bondScene==null) scale=.00058f;
                        break;
                }
                w.Node.localScale = Vector3.one*(radius*scale);
                w.Pose(age,radius*scale);
                w.SampleMaterial(age);
            }
            DrawReversion(view,eye,(aim-eye).normalized);
        }
    }

    // Lustre extension (audit U9): no USUM resource. Two overlapping
    // ripples at the foot of the stationary encounter; PcRoaming also
    // scales that field model by 1.4 by hand.
    public sealed class PcBondRipple : MonoBehaviour
    {
        readonly LineRenderer[] waves = new LineRenderer[2];
        Material foam;

        public static void Attach(GameObject actor)
        {
            var root = new GameObject("Sea ripple");
            root.transform.SetParent(actor.transform,false);
            var point = actor.transform.position;
            point.y = .55f;
            root.transform.position = point;
            root.AddComponent<PcBondRipple>();
        }

        void Start()
        {
            var shader = Shader.Find("UI/Default");
            if (!shader) return;
            foam = new Material(shader);
            for (int i=0; i<waves.Length; i++)
            {
                var node = new GameObject("Ring");
                node.transform.SetParent(transform,false);
                var line = waves[i] = node.AddComponent<LineRenderer>();
                line.sharedMaterial = foam;
                line.loop = true;
                line.useWorldSpace = true;
                line.positionCount = 48;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
        }

        void Update()
        {
            if (!foam) return;
            for (int i=0; i<waves.Length; i++)
            {
                var line = waves[i];
                float t = Mathf.Repeat(Time.time*.54f + i*.5f,1);
                float alpha = Mathf.Sin(t*Mathf.PI);
                line.widthMultiplier = .045f+.04f*alpha;
                line.startColor = line.endColor = new Color(.6f,.94f,1,.65f*alpha);
                for (int j=0; j<line.positionCount; j++)
                {
                    float a = 2*Mathf.PI*j/line.positionCount;
                    line.SetPosition(j,transform.position + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(.85f+t*.85f));
                }
            }
        }

        void OnDestroy() { if (foam) Destroy(foam); }
    }
}
#endif
