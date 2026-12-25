// PC platform layer: temporary trainer rig for a local transformation cut-in.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using Object = UnityEngine.Object;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    internal sealed class PcMegaTrainer : IDisposable
    {
        readonly Dictionary<string, Transform> native = new();
        readonly Dictionary<string, (Transform target, Matrix4x4 bind)> mapping = new();
        readonly List<Action> restore = new();
        readonly Dictionary<string, Transform> face = new();
        readonly TrinityTrainer source;
        readonly TrinityMotion fieldMotion;
        readonly Transform root;
        readonly GameObject rig;
        Transform stone;
        public Transform Head => mapping["Head"].target;
        public Transform Neck => native["neck"];
        Vector3 stoneOffset;
        public Vector3 StonePosition => stone.TransformPoint(stoneOffset);
        readonly TrinityTrainer.CameraClip camera;
        readonly float[] cameraSample = new float[4];

        public bool CameraPose(float frame, out Vector3 eye, out Quaternion rotation, out float fov)
        {
            eye = default;
            rotation = Quaternion.identity;
            fov = 0;
            if (camera == null) return false;
            float sample = Mathf.Clamp(frame * camera.Fps / 30, 0, camera.Frames - 1);
            var q = cameraSample;
            camera.Position.Sample(sample, q);
            eye = root.TransformPoint(new Vector3(-q[0], q[1], q[2]));
            camera.Rotation.Sample(sample, q);
            // The source camera looks down local -Z. Reflect X together
            // with the rig before converting that axis to Unity's +Z.
            rotation = Facing * new Quaternion(q[0], -q[1], -q[2], q[3]) * Quaternion.Euler(0, 180, 0);
            fov = camera.Fov * Mathf.Rad2Deg;
            return true;
        }

        Vector3 fieldPosition;
        bool staged;

        public void Stage(Vector3 position)
        {
            if (!staged) fieldPosition = root.position;
            staged = true;
            root.position = position;
        }

        public Quaternion Facing => root.rotation;

        static Transform StageRoot(GameObject owner,SkinnedMeshRenderer body)
        {
            var node=body.transform;
            while (node.parent && !node.name.EndsWith("(Clone)",StringComparison.Ordinal) && node!=owner.transform)
                node=node.parent;
            return node;
        }

        // Both Z rigs have Origin directly under an unanimated zero root.
        // The female Flying gesture has a translation on Origin, so keep
        // its last sample even when no trainer mesh is bound.
        internal static Vector3 CalledOrigin(byte[] pack)
        {
            var skeleton=new TrinityModel();
            skeleton.Bones.Add(new TrinityModel.Bone { Name="Origin",Parent=-1,
                Translation=new double[3],Scale=new double[]{1,1,1} });
            var motion=AlolaMotion.Read(pack,skeleton);
            if (!motion.Bones.TryGetValue("Origin",out var tracks) || tracks[2]==null) return Vector3.zero;
            Span<float> p=stackalloc float[3];
            tracks[2].Sample(motion.Frames-1,p);
            return new Vector3(-p[0],p[1],p[2])*.01f;
        }

        readonly Vector3? calledOrigin;
        internal PcMegaTrainer(GameObject owner,Vector3 origin)
        {
            root=StageRoot(owner,owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .First(r=>r.name.Contains("baseSkin") && r.sharedMesh));
            calledOrigin=origin;
        }

        readonly TeraScene.Trainer violet;
        readonly TrinityModel violetRig;
        public PcMegaTrainer(GameObject owner,TrinityMotion shortMotion=null,int zPlayer=-1,byte[] gesture=null,float[][] shot=null,
            TeraScene.Trainer violet=null,TrinityModel faintRig=null,PcMegaSequence.ZCutAssets prepared=null)
        {
            this.violet=violet;
            violetRig=violet?.Rig??faintRig;
            fieldMotion=shortMotion;
            TrinityModel accessory=null;
            byte[] ringData=null;
            Dictionary<string,UltraWeather.Image> ringTextures=null;
            if (zPlayer>=0)
            {
                byte[] Read(string name) => File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/"+name+".bin"));
                ringData=prepared?.Ring ?? Read("zring"+zPlayer);
                (accessory,ringTextures)=prepared!=null ? (prepared.Rig,prepared.Images) : UltraWeather.WaterMesh(ringData,false);
                fieldMotion=prepared?.Motion ?? AlolaMotion.Read(gesture ?? Read("zpose"+zPlayer),accessory);
                zCamera=shot ?? UltraEffects.TrainerCamera(Read("zcamera"));
                if (shot==null && zCamera[0].Length!=fieldMotion.Frames) throw new InvalidDataException("Z camera duration");
            }
            else if (violetRig==null)
            {
                source = PcMegaSequence.MegaTrainerSource();      // (parsed ahead when the move list offered Mega: PcPrewarm)
                string path = PcMods.ModFilePath("Mega/Presentation/trainer.trcma");
                if (!string.IsNullOrEmpty(path)) camera = new TrinityTrainer.CameraClip(File.ReadAllBytes(path));
            }
            var skins = owner.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var body = skins.First(r => r.name.Contains("baseSkin") && r.sharedMesh);
            root=StageRoot(owner,body);
            rig = new GameObject("Transformation trainer rig");
            rig.transform.SetParent(root, false);
            try
            {
                BuildRig(skins,accessory);
                if (accessory!=null) PowerRing(body.gameObject.layer,accessory,ringTextures,ringData,zPlayer);
                else if (violetRig==null) Bracelet(body.gameObject.layer);
                foreach (var renderer in skins)
                    if (renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.sharedMesh)
                        Bind(renderer, renderer == body);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (staged && root) root.position = fieldPosition;
            foreach (var undo in restore)
                undo();
            restore.Clear();
            if (rig)
                Object.Destroy(rig);
        }

        static Vector3 Position(double[] t) => new Vector3(-(float)t[0], (float)t[1], (float)t[2]) * .01f;
        static Quaternion Rotation(double[] q) => new Quaternion((float)q[0], -(float)q[1], -(float)q[2], (float)q[3]);

        void BuildRig(SkinnedMeshRenderer[] skins,TrinityModel accessory)
        {
            var bind = new Dictionary<string, Matrix4x4>();
            foreach (var skin in skins)
            {
                if (!skin.sharedMesh)
                    continue;
                var poses = skin.sharedMesh.bindposes;
                var bones = skin.bones;
                for (int i = 0; i < Math.Min(bones.Length, poses.Length); i++)
                    if (bones[i])
                        bind.TryAdd(bones[i].name, poses[i].inverse);
            }
            var skeleton=accessory??violetRig??source.Hands;
            var nodes = new Transform[skeleton.Bones.Count];
            for (int j = 0; j < nodes.Length; j++)
            {
                var bone = skeleton.Bones[j];
                var t = nodes[j] = new GameObject(bone.Name).transform;
                t.SetParent(bone.Parent < 0 ? rig.transform : nodes[bone.Parent], false);
                t.localPosition = Position(bone.Translation);
                t.localRotation = Rotation(bone.Rotation);
                native.Add(bone.Name, t);
            }

            // Bind against the outfit's rest pose. A live trainer may already
            // be halfway through an idle animation when this command arrives.
            void Map(string key, string target, float width = 1, string child = null, string next = null,
                     bool align = false, float length = 1)
            {
                if (!native.TryGetValue(key, out var joint) || !bind.TryGetValue(target, out var old))
                    return;
                var rest = root.worldToLocalMatrix * joint.localToWorldMatrix;
                var rotation = Quaternion.identity;
                if (child != null && native.TryGetValue(child, out var end) && bind.TryGetValue(next, out var tip))
                {
                    var from = (Vector3)(tip.GetColumn(3) - old.GetColumn(3));
                    var to = root.InverseTransformVector(end.position - joint.position);
                    if (from.sqrMagnitude > 1e-8f && to.sqrMagnitude > 1e-8f)
                    {
                        length = to.magnitude / from.magnitude;
                        if (align)
                            rotation = Quaternion.FromToRotation(from, to);
                    }
                }
                var fix = Quaternion.Inverse(rest.rotation) * rotation * old.rotation;
                var fit = Matrix4x4.TRS(Vector3.zero, fix, new Vector3(length, width, width));
                if (accessory!=null && child!=null && bind.TryGetValue(next,out var endPose))
                {
                    // Scale along the outfit segment itself. The joint's local
                    // X axis is not the limb axis on every outfit.
                    var axis=old.inverse.MultiplyPoint3x4(endPose.GetColumn(3));
                    if (axis.sqrMagnitude>1e-8f)
                    {
                        var basis=Quaternion.FromToRotation(Vector3.right,axis);
                        fit=Matrix4x4.TRS(Vector3.zero,fix*basis,new Vector3(length,1,1))
                            *Matrix4x4.Rotate(Quaternion.Inverse(basis));
                    }
                }
                mapping[target] = (joint, fit * old.inverse);
            }
            if (accessory!=null)
            {
                // Alola uses the same joint names as the local outfit. Keep
                // the original finger weights and fit each limb at bind time.
                foreach (var bone in skeleton.Bones)
                {
                    string name=bone.Name;
                    string next=name switch
                    {
                        "Spine1"=>"Spine2","Spine2"=>"Spine3","Spine3"=>"Neck","Neck"=>"Head",
                        "LShoulder" or "RShoulder"=>name[0]+"Arm",
                        "LArm" or "RArm"=>name[0]+"ForeArm",
                        "LForeArm" or "RForeArm"=>name[0]+"Hand",
                        "LHand" or "RHand"=>name[0]+"FingerC1",
                        "LThigh" or "RThigh"=>name[0]+"Leg",
                        "LLeg" or "RLeg"=>name[0]+"Foot",
                        "LFoot" or "RFoot"=>name[0]+"Toe",
                        _ when name.Contains("Finger") && name.EndsWith("1")=>name.Substring(0,name.Length-1)+"2",
                        _ when name.Contains("Finger") && name.EndsWith("2")=>name.Substring(0,name.Length-1)+"3",
                        _=>null
                    };
                    Map(name,name,1,next,next,true);
                }
                // The local satchel hangs from the torso. The Alola bag
                // swings from the shoulder and has different strap pivots.
                if (native.ContainsKey("BagA") && mapping.TryGetValue("Spine2",out var torso) &&
                    bind.TryGetValue("Bag1",out var strap) && bind.ContainsKey("Bag2"))
                {
                    // Turn the whole satchel behind the shoulder for the arm
                    // sweep. Keep the strap and bag on a single rigid pivot.
                    Vector3 pivot=strap.GetColumn(3);
                    var swing=Matrix4x4.TRS(pivot+new Vector3(.074f,-.012f,-.085f),
                        Quaternion.AngleAxis(12,Vector3.right)*Quaternion.AngleAxis(-95,Vector3.up),Vector3.one)
                        *Matrix4x4.Translate(-pivot);
                    foreach (string name in bind.Keys)
                        if (name.StartsWith("Bag",StringComparison.Ordinal))
                            mapping[name]=(torso.target,torso.bind*swing);
                }
                // The names collide but the pivots differ. The outfit's
                // ForeArmEX sits at the elbow. Alola's ForeArmEX is a wrist
                // twist and belongs to the outfit's HandEX weights.
                foreach (string side in new[]{"L","R"})
                {
                    var elbow=mapping[side+"ForeArm"];
                    var twist=native[side+"ForeArmEX"];
                    mapping[side+"ForeArmEX"]=elbow;
                    mapping[side+"HandEX"]=(twist,twist.worldToLocalMatrix*elbow.target.localToWorldMatrix*elbow.bind);
                    mapping[side+"ShoulderEX"]=mapping[side+"Shoulder"];
                    var upper=mapping[side+"Arm"];
                    var roll=native[side+"ArmEX"];
                    mapping[side+"ArmEX"]=(roll,roll.worldToLocalMatrix*upper.target.localToWorldMatrix*upper.bind);
                }
                if (!mapping.ContainsKey("Head") || !mapping.ContainsKey("LHand"))
                    throw new InvalidDataException("Incompatible Z trainer");
                return;
            }
            Map("origin", "Origin");
            Map("hips", "Hips", 1.135f);
            Map("waist", "Waist", 1.135f);
            Map("spine_01", "Spine1", 1.135f, "spine_02", "Spine2");
            Map("spine_02", "Spine2", 1.135f, "spine_03", "Spine3");
            Map("spine_03", "Spine3", 1.135f, "neck", "Neck");
            Map("neck", "Neck", 1.04f, "head", "Head");
            Map("head", "Head", .953f, length: .92f);
            Map("bag", "Bag1");
            foreach (var side in new[] { "L", "R" })
            {
                string prefix = side == "L" ? "left_" : "right_";
                Map(prefix + "shoulder", side + "Shoulder", 1, prefix + "arm_01", side + "Arm", true);
                Map(prefix + "arm_01", side + "Arm", .98f, prefix + "arm_02", side + "ForeArm", true);
                Map(prefix + "arm_02", side + "ForeArm", .86f, prefix + "hand", side + "Hand", true);
                Map(prefix + "hand", side + "Hand", .945f, prefix + "middle_01", side + "FingerC1", true);
                Map(prefix + "leg_01", side + "Thigh", 1, prefix + "leg_02", side + "Leg");
                Map(prefix + "leg_02", side + "Leg", 1, prefix + "foot", side + "Foot");
                Map(prefix + "foot", side + "Foot", 1, prefix + "toe", side + "Toe");
                Map(prefix + "toe", side + "Toe");
                string[] names = { "thumb", "index", "middle", "ring", "pinky" };
                for (int j = 0; j < names.Length; j++)
                    for (int n = 1; n <= 3; n++)
                    {
                        string k = prefix + names[j] + "_0", name = side + "Finger" + "ABCDE"[j];
                        Map(k + n, name + n, .95f, k + (n + 1), name + (n + 1), true);
                    }
                var lower = mapping[side + "ForeArm"];
                mapping[side + "ArmEX"] = (native[prefix + "arm_01_roll"], mapping[side + "Arm"].bind);
                mapping[side + "ForeArmEX"] = (native[prefix + "arm_02_sub"], lower.bind);
                // Violet and Z-A name their secondary wrist joints differently.
                var roll = native[prefix + (violetRig==null ? "hand_sub" : "hand_roll")];
                mapping[side + "HandEX"] = (roll, roll.worldToLocalMatrix * lower.target.localToWorldMatrix * lower.bind);
            }
            if (!mapping.ContainsKey("Head"))
                throw new InvalidDataException("Incompatible trainer skeleton");
        }
        readonly float[][] zCamera;
        public Vector3 ZAnchor(string name) => name=="Origin" && calledOrigin is Vector3 p
            ? root.TransformPoint(p) : native[ZSocket(name)].position;

        /// <summary>The skeleton bone a Z cut's socket names. "Ref:" names a bone of the trainer's referenced skeleton. Lustre fit
        /// (signature cut 698): the zring skeleton has no hand end joint (Ref:EndLHand), so the middle finger's last joint, at the
        /// hand's end, stands in for it.</summary>
        internal static string ZSocket(string name, Func<string,bool> has)
        {
            if (name.StartsWith("Ref:", StringComparison.Ordinal)) name = name.Substring(4);
            if (!has(name) && name is "EndLHand" or "EndRHand") name = name[3] + "FingerC3";
            return name;
        }

        string ZSocket(string name) => ZSocket(name, native.ContainsKey);
        internal Vector3 ZStageOrigin => root.position;
        internal void ZPlacement(Vector3 offset,Quaternion rotation) =>
            rig.transform.SetLocalPositionAndRotation(offset,rotation);
        public void ZShot(Camera view,int frame,float[][] shot=null)
        {
            float At(int i) => (shot??zCamera)[i][frame];
            var eye=root.TransformPoint(new Vector3(-At(7),At(8),At(9))*.01f);
            var rotation=Quaternion.AngleAxis(-At(6)*Mathf.Rad2Deg,Vector3.forward)
                * Quaternion.AngleAxis(-At(5)*Mathf.Rad2Deg,Vector3.up)
                * Quaternion.AngleAxis(At(4)*Mathf.Rad2Deg,Vector3.right);
            view.transform.SetPositionAndRotation(eye,Facing*rotation*Quaternion.Euler(0,180,0));
            view.fieldOfView=At(2)*Mathf.Rad2Deg;
            // The source's near plane deliberately clips scenery passing
            // through the lens, e.g. the ropes during Malicious Moonsault.
            float near=At(0)*.01f,far=At(1)*.01f;
            if (near>0 && far>near)
            {
                view.nearClipPlane=near;
                view.farClipPlane=far;
            }
        }

        void PowerRing(int layer,TrinityModel model,Dictionary<string,UltraWeather.Image> images,
            byte[] data,int player)
        {
            stone=native["Bngl"];
            var bones=model.Bones.Select(b=>native[b.Name]).ToArray();
            var poses=bones.Select(b=>b.worldToLocalMatrix*rig.transform.localToWorldMatrix).ToArray();
            // Fit the complete accessory in socket space before skinning,
            // preserving the source twist and the crystal's placement.
            var socket=stone.worldToLocalMatrix*rig.transform.localToWorldMatrix;
            // These dimensions fit the two BDSP outfits to the USUM rig.
            float size=player==1 ? .72f : .80f;
            stoneOffset=player==1 ? new Vector3(.004f,-.001f,-.004f) : new Vector3(.007f,.001f,.001f);
            var fit=socket.inverse*Matrix4x4.TRS(stoneOffset,Quaternion.identity,Vector3.one*size)*socket;
            for (int j=0;j<poses.Length;j++) poses[j]*=fit;
            Texture2D OwnRingTexture(Texture2D texture)
            {
                restore.Add(()=>Object.Destroy(texture));
                return texture;
            }
            Shader shader=null;
            if (PcMods.ModFilePath("Mega/Weather/water.bundle") is string path)
            {
                var bundle=PcSharedBundle.Acquire(path);
                restore.Add(()=>PcSharedBundle.Release(bundle));
                shader=bundle.LoadAsset<Shader>("zring_"+player);
            }
            var program=shader ? UltraWeather.WaterPrograms(data,true).Values.Single() : null;
            var material=new Material(shader ? shader : Shader.Find("UI/Default"));
            restore.Add(()=>Object.Destroy(material));
            if (!shader)
            {
                // Pre-ring bundles retain their previous rendering until reimport.
                var image=images.First(t=>!t.Key.Contains("Rim")).Value;
                var tex=OwnRingTexture(new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,true));
                tex.SetPixelData(PcMegaSequence.Upright(image),0);
                tex.Apply(true,true);
                material.mainTexture=tex;
            }
            foreach (var part in model.Parts)
            {
                var node=new GameObject("Z-Power Ring",typeof(SkinnedMeshRenderer)) { layer=layer };
                node.transform.SetParent(rig.transform,false);
                var mesh=new Mesh();
                restore.Add(()=>Object.Destroy(mesh));
                var vertices=Enumerable.Range(0,part.Position.Length/3);
                mesh.vertices=vertices.Select(i=>new Vector3(-part.Position[3*i],part.Position[3*i+1],part.Position[3*i+2])*.01f).ToArray();
                mesh.uv=vertices.Select(i=>new Vector2(part.UV[i*2],part.UV[i*2+1])).ToArray();
                mesh.triangles=part.Indices.Reverse().ToArray();
                mesh.bindposes=poses;
                mesh.boneWeights=vertices.Select(i=>Weight(part.Joints,part.Weights,i)).ToArray();
                if (program!=null)
                {
                    // Skin the authored normals. The generated shader uses
                    // them for both the rim UV and the three lighting LUTs.
                    mesh.normals=vertices.Select(i=>new Vector3(-part.Normal[3*i],part.Normal[3*i+1],part.Normal[3*i+2]).normalized).ToArray();
                    part.DetailUV=part.UV;
                    var ring=new PcMegaSequence.Water {Surface=material,End=1};
                    PcMegaSequence.BindWater(ring,mesh,part,program,images,new(),new(),new(),new(),OwnRingTexture,true);
                    ring.SampleMaterial(0);
                }
                else mesh.RecalculateNormals();
                var skin=node.GetComponent<SkinnedMeshRenderer>();
                skin.bones=bones;
                skin.rootBone=rig.transform;
                skin.sharedMesh=mesh;
                skin.sharedMaterial=material;
                skin.updateWhenOffscreen=true;
            }
        }

        void Bracelet(int layer)
        {
            var image = source.Albedo;
            var tex = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, true);
            restore.Add(() => Object.Destroy(tex));
            // TrinityModel has already inverted the texture coordinates.
            tex.SetPixelData(image.Pixels, 0);
            tex.Apply(true, true);
            var material = new Material(Shader.Find("UI/Default")) { mainTexture = tex };
            restore.Add(() => Object.Destroy(material));
            stone = new GameObject("Wrist accessory").transform;
            stone.SetParent(native["bangle"], false);
            stone.localRotation = Quaternion.Euler(-35, 0, 0);
            stone.localScale = Vector3.one * .79f;
            var socket = source.Bracelet.Bones.FirstOrDefault(b => b.Name == "obj_stone_eff")?.Translation;
            if (socket != null)
                stoneOffset = new Vector3(-(float)socket[0], (float)socket[1], (float)socket[2]) * .01f;
            foreach (var part in source.Bracelet.Parts)
            {
                var node = new GameObject(part.Material, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                node.transform.SetParent(stone, false);
                var mesh = new Mesh();
                restore.Add(() => Object.Destroy(mesh));
                int n = part.Position.Length / 3;
                var vertices = new Vector3[n];
                var uv = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    vertices[i] =
                        new Vector3(-part.Position[3 * i], part.Position[3 * i + 1], part.Position[3 * i + 2]) * .01f;
                    uv[i] = new Vector2(part.UV[i * 2], part.UV[i * 2 + 1]);
                }
                mesh.vertices = vertices;
                mesh.uv = uv;
                var triangles = part.Indices.ToArray();
                for (int i = 0; i < triangles.Length; i += 3)
                    (triangles[i], triangles[i + 2]) = (triangles[i + 2], triangles[i]);
                mesh.triangles = triangles;
                mesh.RecalculateNormals();
                mesh.colors =
                    mesh.normals
                        .Select(normal =>
                                {
                                    float light =
                                        .62f + .38f * Mathf.Clamp01(Vector3.Dot(normal, new Vector3(-.41f, .86f, .30f)));
                                    return part.Material == "obj_stone" ? Color.white
                                                                        : new Color(light, light * .9f, light * .78f, 1);
                                })
                        .ToArray();
                node.GetComponent<MeshFilter>().sharedMesh = mesh;
                node.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        void Bind(SkinnedMeshRenderer renderer, bool body)
        {
            var original = renderer.sharedMesh;
            var old = renderer.bones;
            if (old.Length == 0)
                return;
            var replacement = body && !original.isReadable ? ReadOutfit(original) : Object.Instantiate(original);
            var offscreen=renderer.updateWhenOffscreen;
            var bounds=renderer.localBounds;
            restore.Add(() =>
                        {
                            if (renderer)
                            {
                                renderer.sharedMesh = original;
                                renderer.bones = old;
                                if (zCamera!=null)
                                {
                                    renderer.updateWhenOffscreen=offscreen;
                                    renderer.localBounds=bounds;
                                }
                            }
                            Object.Destroy(replacement);
                        });
            var bound = old.ToArray();
            var poses = original.bindposes;
            for (int j = 0; j < old.Length; j++)
                for (var node = old[j]; node && node != root; node = node.parent)
                {
                    if (!mapping.TryGetValue(node.name, out var row))
                        continue;
                    bound[j] = row.target;
                    poses[j] = row.bind;
                    if (node.name == "Head" && node != old[j])
                    {
                        string k = old[j].name;
                        if (!face.TryGetValue(k, out var target))
                        {
                            target = new GameObject("Expression " + k).transform;
                            target.SetParent(row.target, false);
                            face.Add(k, target);
                        }
                        bound[j] = target;
                    }
                    if (renderer.name.Contains("shoes") &&
                        (old[j].name.StartsWith("RHand", StringComparison.Ordinal) || old[j].name == "RForeArm"))
                    {
                        bound[j] = native[zCamera!=null ? "RHand" : "right_hand"];
                        poses[j] = Matrix4x4.Scale(Vector3.zero);
                    }
                    break;
                }
            if (body && source!=null)
                FitHands(renderer, replacement, ref bound, ref poses);
            replacement.bindposes = poses;
            renderer.sharedMesh = replacement;
            renderer.bones = bound;
            // Signature shots move the bound skeleton away from the original
            // battle root. Refresh its bounds just as for the ring itself.
            if (zCamera!=null) renderer.updateWhenOffscreen=true;
        }

        // Resolve the live outfit on the main thread. A worker can unpack the source
        // bundle, but must never dereference a Unity object or change the rig.
        internal static void PrewarmOutfit(GameObject owner)
        {
            if (!owner) return;
            var body = owner.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(r => r.name.Contains("baseSkin") && r.sharedMesh);
            if (!body || body.sharedMesh.isReadable) return;
            string name = body.sharedMesh.name;
            string path = OutfitPath(name);
            PcPrewarm.Hook();
            PcPrewarm.Start(TrainerSkin.PrefetchKey(path, name), () => TrainerSkin.Read(path, name));
        }

        static string OutfitPath(string name) =>
            PcMods.Resolve(Path.Combine(PcData.Root, "AssetAssistant/Characters/persons/battle", TrainerSkin.BundleName(name)));

        static Mesh ReadOutfit(Mesh original)
        {
            string name = original.name;
            string path = OutfitPath(name);
            var clock = Environment.GetEnvironmentVariable("LUSTRE_MEGA_TRACE") == "1"
                ? System.Diagnostics.Stopwatch.StartNew() : null;
            bool prefetched = PcPrewarm.Take(TrainerSkin.PrefetchKey(path, name), out TrainerSkin skin);
            if (!prefetched) skin = TrainerSkin.Read(path, name);
            if (clock != null)
                Debug.Log($"[Trainer] Outfit prefetched={prefetched}, wait {clock.Elapsed.TotalMilliseconds:0.0} ms");
            int n = skin.Positions.Length / 3;
            if (n != original.vertexCount || skin.Submeshes.Length != original.subMeshCount)
                throw new InvalidDataException("Trainer outfit changed");
            var vertices = new Vector3[n];
            var normals = new Vector3[n];
            var uv = new Vector2[n];
            var weights = new BoneWeight[n];
            for (int i = 0; i < n; i++)
            {
                vertices[i] = new Vector3(skin.Positions[3 * i], skin.Positions[3 * i + 1], skin.Positions[3 * i + 2]);
                normals[i] = new Vector3(skin.Normals[3 * i], skin.Normals[3 * i + 1], skin.Normals[3 * i + 2]);
                uv[i] = new Vector2(skin.UV[2 * i], skin.UV[2 * i + 1]);
                weights[i] = Weight(skin.Joints, skin.Weights, i);
            }
            var mesh = new Mesh { vertices = vertices, normals = normals, uv = uv, boneWeights = weights,
                                  subMeshCount = skin.Submeshes.Length };
            for (int i = 0; i < skin.Submeshes.Length; i++)
                mesh.SetTriangles(skin.Submeshes[i], i);
            return mesh;
        }

        internal static BoneWeight Weight(int[] joints, float[] weights,
                                 int i) => new BoneWeight { boneIndex0 = joints[4 * i],     boneIndex1 = joints[4 * i + 1],
                                                            boneIndex2 = joints[4 * i + 2], boneIndex3 = joints[4 * i + 3],
                                                            weight0 = weights[4 * i],       weight1 = weights[4 * i + 1],
                                                            weight2 = weights[4 * i + 2],   weight3 = weights[4 * i + 3] };

        static float Ramp(int a, int b, int frame) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, frame));
        readonly float[] output = new float[4];
        public int Frames => fieldMotion!=null ? (fieldMotion.Frames*30+fieldMotion.Fps-1)/fieldMotion.Fps :
            (source.Motion[0].Frames + 1) / 2 + 3 * (source.Motion[1].Frames / 2) + (source.Motion[2].Frames + 1) / 2;

        public void Pose(int frame)
        {
            if (fieldMotion!=null)
            {
                ApplyMotion(fieldMotion,frame);
                return;
            }
            FacialPose(frame);
            int intro = (source.Motion[0].Frames + 1) / 2;
            int loop = source.Motion[1].Frames / 2;
            int outro = intro + loop * 3;
            int key = frame < intro ? 0 : frame < outro ? 1 : 2;
            var clip = source.Motion[key];
            int time = key == 0 ? frame : key == 1 ? (frame - intro) % loop + 1 : frame - outro + 1;
            ApplyMotion(clip,time);
        }

        internal void ApplyMotion(TrinityMotion clip,int time)
        {
            ApplySample(clip,Math.Min(clip.Frames-1,time*clip.Fps/30));
        }

        // Violet camera and actor curves are both expressed on the original
        // 60 Hz timeline, including the exact release tick between the shots.
        internal Transform Socket(string name) => native.GetValueOrDefault(name);

        internal Transform PoseOrb(float frame)
        {
            var pose=violet.Sample(frame);
            var fade=violet.Fade(frame);
            if (fade.motion!=null) ApplySample(fade.motion,fade.local);
            ApplySample(pose.motion,pose.local,fade.weight);
            return native[violet.Socket];
        }

        // A weight below 1 blends from the pose already applied (a cross-fade).
        internal void ApplySample(TrinityMotion clip,float sample,float weight=1)
        {
            foreach (var row in clip.Bones)
            {
                if (!native.TryGetValue(row.Key, out var t))
                    continue;
                var tr = row.Value;
                if (tr[0] != null)
                {
                    tr[0].Sample(sample, output);
                    var v = new Vector3(output[0], output[1], output[2]);
                    t.localScale = weight >= 1 ? v : Vector3.Lerp(t.localScale, v, weight);
                }
                if (tr[1] != null)
                {
                    tr[1].Sample(sample, output);
                    var q = new Quaternion(output[0], -output[1], -output[2], output[3]);
                    t.localRotation = weight >= 1 ? q : Quaternion.Slerp(t.localRotation, q, weight);
                }
                if (tr[2] != null)
                {
                    tr[2].Sample(sample, output);
                    var p = new Vector3(-output[0], output[1], output[2]) * (zCamera!=null ? .01f : 1);
                    t.localPosition = weight >= 1 ? p : Vector3.Lerp(t.localPosition, p, weight);
                }
            }
        }
        // The source arm clips have no facial channels. Small local offsets follow the gesture.
        void FacialPose(int frame)
        {
            float blink = Ramp(30, 33, frame) * Ramp(37, 34, frame);
            float focus = Ramp(4, 25, frame) * Ramp(105, 87, frame);
            float call = Ramp(47, 54, frame) * Ramp(72, 61, frame);
            float mouth = call * (1 - .35f * Ramp(53, 56, frame) * Ramp(60, 57, frame));
            foreach (var it in face)
            {
                var k = it.Key;
                float side = k.StartsWith("L") ? -1 : 1;
                var d = Vector3.zero;
                if (k.Contains("Eyebrows"))
                    d.y = focus * (k.EndsWith("A") ? -.007f : k.EndsWith("B") ? -.004f : .0015f) + call * .002f;
                if (k.Contains("UpperEyelid"))
                    d.y = -Mathf.Max(focus * .004f, blink * (k.EndsWith("B") ? .039f : .026f));
                if (k.Contains("LowerEyelid"))
                    d.y = Mathf.Max(focus * .0015f, blink * (k.EndsWith("B") ? .023f : .018f));
                if (k.Contains("Eyeball"))
                    d.y = -.004f * Ramp(2, 12, frame) * Ramp(39, 31, frame);
                if (k.Contains("SideLip"))
                    d = new Vector3(-side * .003f * mouth, -.002f * focus - .004f * mouth, 0);
                if (k.Contains("LowerLip") || k == "LowerJaw" || k == "LowerTeeth" || k == "Tongue")
                    d = new Vector3(0, -.013f * mouth, -.002f * mouth);
                if (k.Contains("UpperLip"))
                    d.y = .002f * mouth;
                it.Value.localPosition = mapping["Head"].bind.MultiplyVector(d);
            }
        }
        void FitHands(SkinnedMeshRenderer renderer, Mesh mesh, ref Transform[] bound, ref Matrix4x4[] poses)
        {
            var verts = mesh.vertices;
            var uv = mesh.uv;
            var normals = mesh.normals;
            var weights = mesh.boneWeights;
            int start = verts.Length;
            int sub = Array.FindIndex(renderer.sharedMaterials,
                                      m => m.name.StartsWith("body", StringComparison.OrdinalIgnoreCase));

            if (sub < 0 || sub >= mesh.subMeshCount)
                return;
            var indices = mesh.GetTriangles(sub);
            var kept = new List<int>();
            int sample = 0;
            float score = 999;
            for (int j = 0; j < indices.Length; j += 3)
            {
                var a = verts[indices[j]];
                var b = verts[indices[j + 1]];
                var c = verts[indices[j + 2]];
                if (Math.Abs((a.x + b.x + c.x) / 3) > .366f)
                    continue;
                for (int k = j; k < j + 3; k++)
                {
                    int at = indices[k];
                    kept.Add(at);
                    float dist = Vector3.Distance(verts[at], new Vector3(.422f, 1.133f, .016f));
                    if (dist < score)
                    {
                        score = dist;
                        sample = at;
                    }
                }
            }
            var part = source.Hands.Parts.Single();
            int count = part.Position.Length / 3, end = start + count;
            Array.Resize(ref verts, end);
            Array.Resize(ref uv, end);
            Array.Resize(ref normals, end);
            Array.Resize(ref weights, end);
            var nodes = bound.ToList();
            var bind = poses.ToList();
            var ids = new Dictionary<int, int>();
            int Read(int joint)
            {
                if (!ids.TryGetValue(joint, out int id))
                {
                    id = nodes.Count;
                    ids.Add(joint, id);
                    var bone = native[source.Hands.Bones[joint].Name];
                    nodes.Add(bone);
                    bind.Add(bone.worldToLocalMatrix * root.localToWorldMatrix);
                }
                return id;
            }
            var joints = part.Joints.Select(Read).ToArray();
            for (int j = 0; j < count; j++)
            {
                int k = j * 3;
                verts[start + j] = new Vector3(-part.Position[k], part.Position[k + 1], part.Position[k + 2]) * .01f;
                uv[start + j] = uv[sample];
                normals[start + j] = new Vector3(-part.Normal[k], part.Normal[k + 1], part.Normal[k + 2]);
                weights[start + j] = Weight(joints, part.Weights, j);
            }
            int n = part.Indices.Length;
            for (int j = 0; j < n; j++)
                kept.Add(start + part.Indices[j / 3 * 3 + 2 - j % 3]);
            // Join two open cuffs by topology. Both edges continue to skin with their own rig.
            void Stitch(int begin, int finish, int side, bool hand, List<int> ring)
            {
                var edges = new Dictionary<(Vector3, Vector3), (int a, int b)>();
                for (int j = begin; j < finish; j += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int x = kept[j + k], y = kept[j + (k + 1) % 3];
                        var a = verts[x];
                        var b = verts[y];
                        if (a.x * side < (hand ? .29f : .35f) || b.x * side < (hand ? .29f : .35f))
                            continue;
                        Vector3 Q(Vector3 v) =>
                            new Vector3(Mathf.Round(v.x * 10000), Mathf.Round(v.y * 10000), Mathf.Round(v.z * 10000));
                        a = Q(a);
                        b = Q(b);
                        if (a == b)
                            continue;
                        if (!edges.Remove((b, a)))
                            edges[(a, b)] = (x, y);
                    }
                if (edges.Count == 0)
                    return;
                var first = edges.First().Key.Item1;
                var at = first;
                for (int k = 0; k < edges.Count; k++)
                {
                    var e = edges.FirstOrDefault(z => z.Key.Item1 == at);
                    if (e.Key.Item1 != at)
                        break;
                    ring.Add(e.Value.a);
                    at = e.Key.Item2;
                    if (at == first)
                        break;
                }
            }
            Vector3 Rest(int i)
            {
                var w = weights[i];
                Vector3 P(int j) => root.worldToLocalMatrix.MultiplyPoint3x4(
                    nodes[j].localToWorldMatrix.MultiplyPoint3x4(bind[j].MultiplyPoint3x4(verts[i])));
                return w.weight0 * P(w.boneIndex0) + w.weight1 * P(w.boneIndex1) + w.weight2 * P(w.boneIndex2) +
                       w.weight3 * P(w.boneIndex3);
            }
            int split = kept.Count - n, finish = kept.Count;
            foreach (int side in new[] { -1, 1 })
            {
                var arm = new List<int>();
                var hand = new List<int>();
                Stitch(0, split, side, false, arm);
                Stitch(split, finish, side, true, hand);
                if (arm.Count != 8 || hand.Count != 9)
                    return;
                hand.Reverse();
                int best = 0;
                float cost = float.MaxValue;
                for (int j = 0; j < hand.Count; j++)
                {
                    float sum = 0;
                    for (int k = 0; k < arm.Count; k++)
                        sum += (Rest(arm[k]) - Rest(hand[(j + Mathf.RoundToInt(k * 9f / 8)) % 9])).sqrMagnitude;
                    if (sum < cost)
                    {
                        cost = sum;
                        best = j;
                    }
                }
                int A(int j) => arm[j % 8];
                int H(int j) => hand[(j + best) % 9];
                int a = 0, b = 0;
                while (a < 8 || b < 9)
                {
                    kept.Add(A(a));
                    kept.Add(H(b));
                    if (a == 8 ||
                        (b < 9 && (Rest(A(a)) - Rest(H(b + 1))).sqrMagnitude < (Rest(A(a + 1)) - Rest(H(b))).sqrMagnitude))
                        kept.Add(H(++b));
                    else
                        kept.Add(A(++a));
                }
            }
            // Keep the bridge triangles inside one skin texel on the body atlas.
            int last = end;
            var copies = new Dictionary<int, int>();
            Array.Resize(ref verts, end + 34);
            Array.Resize(ref normals, end + 34);
            Array.Resize(ref uv, end + 34);
            Array.Resize(ref weights, end + 34);
            for (int j = finish; j < kept.Count; j++)
            {
                int from = kept[j];
                if (!copies.TryGetValue(from, out int to))
                {
                    to = last++;
                    copies.Add(from, to);
                    verts[to] = verts[from];
                    normals[to] = normals[from];
                    weights[to] = weights[from];
                    uv[to] = uv[sample];
                }
                kept[j] = to;
            }
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.boneWeights = weights;
            mesh.SetTriangles(kept, sub);
            mesh.RecalculateTangents();
            bound = nodes.ToArray();
            poses = bind.ToArray();
        }
    }
}
#endif
