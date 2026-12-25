// PC platform layer: Team Star's Starmobile on Revavroom for the Torque moves (Violet's scenes 896-900).
//
// The vehicle is twenty mounted objects from fourteen assets. Reading and baking them took 1.2 to 2.7 seconds of the frame the
// move began in. Now each asset is read once on a worker, the move waits in its binding steps (BindSome) without holding a
// frame, and the textures and objects are made over the next frames.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PcConvert;
using UnityEngine;
using Cue = PcConvert.TrinityTimeline.Cue;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        readonly List<Renderer> starHidden=new();
        readonly List<Action<int>> starTracks=new();
        Renderer[] starRenderers;
        int starEnd;
        bool starShown;

        // Team Star's Torque actors consist of separate animated objects.
        // The normal Revavroom has none of their joints. Until NPC battles
        // select them explicitly, allow only the isolated input fixture.
        static bool StarFixture(int id,PcBattleModel owner)=>
            id is >=896 and <=900 && Environment.GetEnvironmentVariable("LUSTRE_TEST_STARMOBILE")==id.ToString() &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-pcinput")>=0 && owner is { StarChassisCandidate:true };

        // One asset as a worker reads it: no Unity object, shared by every
        // part that mounts it (four rings, two speakers, two side flags).
        sealed class StarAsset
        {
            internal sealed class Image { internal int Width,Height; internal byte[] Pixels; internal Texture2D Texture; }
            internal readonly TrinityModel Model;
            internal readonly Dictionary<string,Image> Colors=new(),Glows=new();
            internal readonly List<(string file,TrinityMotion motion)> Clips=new();
            internal readonly Dictionary<TrinityMotion,TrinityBattleModel.MaterialClip> Lighting=new();

            // Unity reads rows bottom up.
            static Image Flip(TrinityTexture image)
            {
                var pixels=new byte[image.Pixels.Length];
                int row=4*image.Width;
                for (int y=0;y<image.Height;y++)
                    Buffer.BlockCopy(image.Pixels,row*y,pixels,row*(image.Height-1-y),row);
                return new Image {Width=image.Width,Height=image.Height,Pixels=pixels};
            }

            internal StarAsset(string path,string paint)
            {
                Model=TrinityModel.Load(ext=>File.ReadAllBytes(Path.Combine(path,
                    ext=="trmtr" && File.Exists(Path.Combine(path,ext+paint)) ? ext+paint : ext)));
                var maps=new Dictionary<string,TrinityTexture>();
                TrinityTexture Resolve(string file)
                {
                    if (!maps.TryGetValue(file,out var image))
                        maps[file]=image=new TrinityTexture(File.ReadAllBytes(Path.Combine(path,
                            TrinityArchive.Hash(file).ToString("x16")+".bntx")));
                    return image;
                }
                foreach (string file in Directory.GetFiles(path,"*.tranm"))
                {
                    var motion=new TrinityMotion(File.ReadAllBytes(file),true);
                    Clips.Add((Path.GetFileNameWithoutExtension(file),motion));
                }
                foreach (var (name,motion) in Clips)
                {
                    // "idle_l" for the side flags, "idle" for the others.
                    string file=Path.Combine(path,Track(name)+".tracm");
                    if (!File.Exists(file)) continue;
                    var data=File.ReadAllBytes(file);
                    Lighting.Add(motion,new TrinityBattleModel.MaterialClip(data));
                    TrinityBattleModel.ReadVisibility(new TrinityTable(data),motion,Model);
                }
                foreach (string key in Model.Parts.Select(p=>p.Material).Distinct())
                {
                    var surface=Model.Surfaces[key];
                    var color=TrinityTexture.Bake(surface,Resolve,surface.Transparent);
                    if (color!=null) Colors.Add(key,Flip(color));
                    if (surface.Maps.TryGetValue("EmissionColorMap",out var map) &&
                        (surface.Scalars.GetValueOrDefault("EmissionIntensity")>0 || Lighting.Values.Any(c=>c.Has(key,"EmissionIntensity"))))
                        Glows.Add(key,Flip(Resolve(map.File)));
                }
            }

            static string Track(string clip)
            {
                string name=clip.Split('_')[0];
                return clip.EndsWith("_l",StringComparison.Ordinal) || clip.EndsWith("_r",StringComparison.Ordinal) ? name+clip[^2..] : name;
            }

            internal IEnumerable<Image> Images=>Colors.Values.Concat(Glows.Values);
            internal Dictionary<string,TrinityMotion> Suffixed(string suffix)=>
                Clips.Where(c=>c.file.EndsWith(suffix,StringComparison.Ordinal)).ToDictionary(c=>c.file.Split('_')[0],c=>c.motion);
        }

        // Runs prepare (the ordinary move setup) once the vehicle stands, so
        // its scene finds the mounted parts by name.
        IEnumerable<int> StarSteps(string folder,int id,SkinnedMeshRenderer skin,Action prepare)
        {
            string media=Path.Combine(Path.GetDirectoryName(folder),"Starmobile");
            var team=NatDexMoveMedia.StarTeam(id);
            var parts=new List<(string name,string asset,string socket)>
            {
                ("StarBoss",team.rider,"char"),("StarFrame","ob0017_dframe","back_frame"),("StarFlag","ob0011_dflagl","back_flag")
            };
            foreach (string side in new[]{"left","right"})
            {
                bool left=side=="left";
                parts.Add(("StarFlag_"+side,"ob0010_dflags",side+"_flag"));
                parts.Add(("ATK_Speaker_"+side,"ob0012_speaker",side+"_speaker"));
                parts.Add(("ATK_Woofer_"+side,left ? "ob0018_dwooferl" : "ob0019_dwooferr",side+"_woofer"));
                parts.Add(("ATK_Ougi_"+side,left ? "ob0014_dougil" : "ob0015_dougir",side+"_ougi"));
                parts.Add(("ATK_MirrorBall_"+side,"ob0016_dmirror",side+"_mirror"));
                parts.Add(("StarBall_"+side,left ? "ob0020_dball" : "ob0021_dbalr",side+"_shaft"));
                foreach (string index in new[]{"00","01"})
                    parts.Add(("ATK_Hadou_"+side+"_"+index,"ob0013_dhadou",side+"_hadou_"+index));
            }
            const string chassis="ob0009_dbase";
            string paint=team.paint;
            var assets=parts.Select(p=>p.asset).Append(chassis).Distinct()
                .ToDictionary(a=>a,a=>Task.Run(()=>new StarAsset(Path.Combine(media,a),paint)));
            while (!assets.Values.All(t=>t.IsCompleted)) yield return ParseWait;
            foreach (var task in assets.Values)
                foreach (var image in task.GetAwaiter().GetResult().Images)     // (the asset's own exception)
                {
                    image.Texture=Own(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,true));
                    image.Texture.SetPixelData(image.Pixels,0);
                    image.Texture.Apply(true,true);
                    image.Pixels=null;
                    yield return 0;
                }
            if (!particleShaders) particleShaders=PcBundles.Load(Path.Combine(folder,"particles.bundle"));
            if (!particleShaders) throw new InvalidDataException("Missing move shaders");
            var emission=particleShaders.LoadAsset<Shader>("star_emission");
            if (!emission || !emission.isSupported)
            {
                Debug.LogWarning("[SV move] Starmobile emission pass unavailable");
                emission=null;
            }
            var keys=moveTrack.Events.Where(c=>c.Target=="ATK" && c.Command=="Animation/SetBool" &&
                c.Name("Name")=="loop_attack_bool").ToArray();
            int start=keys.Single(c=>c.Flag("Param")).Start;
            int stop=keys.Single(c=>!c.Flag("Param")).Start;
            if (!moveTrack.Events.Any(c=>c.Target=="ATK" && c.Command=="Animation/SetInt" &&
                c.Name("Name")=="dan_int" && c.Integer("Param")==3 && c.Start==start))
                throw new InvalidDataException("Missing Torque action");
            var template=skin.sharedMaterials.First(m=>m && PcBattleModel.ColorSlot(m)!=null);
            // Hidden until its scene holds the camera (ShowStar): the battle
            // camera stands where the battler is much smaller, inside the car.
            var renderers=new List<Renderer>();
            MoveProp Mount(string name,string asset,Transform parent)
            {
                var prop=MountStar(name,asset,assets[asset].Result,parent,template,emission,start,stop);
                foreach (var renderer in prop.Root.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.forceRenderingOff=true;
                    renderers.Add(renderer);
                }
                return prop;
            }
            var body=Mount("StarVehicle",chassis,stage.transform);
            body.Root.SetPositionAndRotation(attacker.position,attacker.rotation);
            yield return 0;
            foreach (var part in parts)
            {
                Mount(part.name,part.asset,body.Bones["attach_"+part.socket]);
                yield return 0;
            }
            foreach (var renderer in attacker.GetComponentsInChildren<Renderer>(true))
                if (!renderer.forceRenderingOff) starHidden.Add(renderer);
            starRenderers=renderers.ToArray();
            // The scene returns the camera ten frames before it ends.
            starEnd=moveTrack.Events.Where(c=>c.Command=="Title/Battle/ResetBattleCamera").Select(c=>c.Start)
                .DefaultIfEmpty(int.MaxValue).Min();
            attacker=body.Root;
            Debug.Log($"[SV move] Starmobile {team.rider}, attack {start}–{stop}, {starTracks.Count} animated parts of {assets.Count} assets");
            yield return 0;
            // The banks this queues bind after these steps, as for any move.
            prepare();
        }

        MoveProp MountStar(string name,string asset,StarAsset source,Transform parent,Material template,Shader emission,int start,int stop)
        {
            var model=source.Model;
            var materials=new Dictionary<string,Material>();
            foreach (string key in model.Parts.Select(p=>p.Material).Distinct())
            {
                var surface=model.Surfaces[key];
                var mat=materials[key]=Own(surface.Transparent ? new Material(Shader.Find("UI/Default")) : new Material(template));
                string slot=surface.Transparent ? "_MainTex" : PcBattleModel.ColorSlot(mat);
                if (source.Colors.TryGetValue(key,out var color)) mat.SetTexture(slot,color.Texture);
                else
                {
                    if (!surface.Colors.TryGetValue("BaseColor",out var rgb)) throw new InvalidDataException("No color for "+key);
                    var pixel=Own(new Texture2D(1,1,TextureFormat.RGBA32,false,true));
                    pixel.SetPixel(0,0,new Color((float)rgb[0],(float)rgb[1],(float)rgb[2]));
                    pixel.Apply(false,true);
                    mat.SetTexture(slot,pixel);
                }
                mat.SetTextureScale(slot,Vector2.one);
                mat.SetTextureOffset(slot,Vector2.zero);
                foreach (string property in new[]{"_MaskTex","_BumpTex","_ComplexTex"})
                    if (mat.HasProperty(property)) mat.SetTexture(property,null);
            }
            var prop=new MoveProp {Root=new GameObject(name).transform,ActorPieces=new()};
            prop.Root.SetParent(parent,false);
            var clips=source.Suffixed(asset=="ob0010_dflags" ? (name.EndsWith("_left",StringComparison.Ordinal) ? "_l" : "_r") : "");
            if (clips.TryGetValue("idle",out var idle))
            {
                int entry=start,exit=stop;
                if (clips.ContainsKey("attack"))
                {
                    // Speaker, mirror, fan and woofer lights stay on
                    // after the chassis leaves its attack loop.
                    var switches=moveTrack.Events.Where(c=>c.Target==name && c.Command=="Animation/SetBool" &&
                        c.Name("Name")=="Attack_Enabled").ToArray();
                    entry=switches.Single(c=>c.Flag("Param")).Start;
                    exit=switches.Single(c=>!c.Flag("Param")).Start;
                }
                prop.Motion=idle;
                starTracks.Add(frame=>{
                    var pose=NatDexMoveMedia.StarPose(clips,frame,entry,exit);
                    prop.Start=frame;
                    prop.Motion=pose.motion;
                    prop.Offset=pose.sample;
                });
            }
            BindProp(name,model,materials,prop,null,true);
            // The accessory material curve modulates its own linear
            // emission, independent of the paint and scene lighting.
            if (emission)
                foreach (var (key,glow) in source.Glows)
                {
                    var baseMaterial=materials[key];
                    float gain=model.Surfaces[key].Scalars.GetValueOrDefault("EmissionIntensity");
                    var add=Own(new Material(emission){renderQueue=3001});
                    add.SetTexture("_EmissionColorMap",glow.Texture);
                    foreach (var part in prop.ActorPieces.Values.SelectMany(group=>group).OfType<SkinnedMeshRenderer>())
                    {
                        if (part.sharedMaterial!=baseMaterial) continue;
                        var mesh=part.sharedMesh;
                        var triangles=mesh.GetTriangles(0);
                        mesh.subMeshCount=2;
                        mesh.SetTriangles(triangles,1);
                        part.sharedMaterials=new[]{baseMaterial,add};
                    }
                    void Intensity(float value)=>add.SetVector("_Emission",new Vector4(value,value,value,0));
                    Intensity(gain);
                    prop.MaterialFrame+=time=>Intensity(source.Lighting.TryGetValue(prop.Motion,out var clip) ?
                        clip.Sample(key,"EmissionIntensity",time,gain) : gain);
                }
            prop.Root.gameObject.SetActive(true);
            return prop;
        }

        // The vehicle takes the battler's place while its scene holds the camera.
        void SampleStar(int frame)
        {
            if (starRenderers==null) return;
            ShowStar(frame<starEnd);
            foreach (var track in starTracks) track(frame);
        }

        void ShowStar(bool on)
        {
            if (starShown==on) return;
            starShown=on;
            foreach (var renderer in starRenderers) if (renderer) renderer.forceRenderingOff=!on;
            foreach (var renderer in starHidden) if (renderer) renderer.forceRenderingOff=on;
        }

        bool starOccluded;

        // The smaller battle stage can put the defender directly between
        // the lens and the vehicle during its head-on close-up. Preserve
        // the authored view and uncover the defender for the impact.
        void StarSightline(Camera camera,MoveProp body)
        {
            bool blocked=false;
            if (!hideDefender && moveShot is Cue shot && Composition(shot) && shot.Name("Target")=="ATK")
            {
                var eye=camera.transform.position;
                var delta=body.Bones["attach_pm"].position-eye;
                var ray=new Ray(eye,delta);
                var owner=defender.GetComponent<PcBattleModel>();
                var skins=owner && owner.ActiveSkin ? new[]{owner.ActiveSkin} : defender.GetComponentsInChildren<SkinnedMeshRenderer>();
                foreach (var skin in skins)
                    if (skin.enabled && PcBattleFraming.Box(new[]{skin},out var box) && box.IntersectRay(ray,out float distance) && distance<delta.magnitude)
                    {
                        blocked=true;
                        break;
                    }
            }
            if (starOccluded==blocked) return;
            starOccluded=blocked;
            if (blocked) HideActor(defender);
            else MoveVisibility(!moveIsolated);
        }
    }
}
#endif
