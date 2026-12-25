// PC platform layer: persistent weather from the player's local field effects.
#if !SWITCH
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using PcConvert;
using UnityEngine;
using Object = UnityEngine.Object;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed class PcPrimalWeather : MonoBehaviour
    {
        static PcPrimalWeather current;
        Camera lens;
        float elapsed;
        int weather;
        readonly List<Object> owned = new();
        readonly List<Layer> layers = new();
        PcMegaSequence.Water storm;
        int stormLoop;
        int lastTick = -1;
        AssetBundle programs;
        Transform world;
        Field field;
        static readonly int[] stageProperties=Enumerable.Range(0,6).Select(i=>Shader.PropertyToID("_Stage"+i)).ToArray();

        internal sealed class Layer
        {
            public int Id;
            public UltraWeather.Emitter Source;
            public Mesh Geometry;
            public Material Surface;
            public bool Sprite;
            // Field weather only: the effect sits in the camera's space (Screen) at Place with Scale, or on the field.
            public bool Screen;
            public Vector3 Place;
            public float Scale = 1;
            readonly List<Vector2> maskUV=new();
            readonly List<Vector3> secondary=new();
            public readonly List<Vector3> Positions = new();
            public readonly List<Vector2> UV = new();
            public readonly List<Color> Colors = new();
            public readonly List<int> Indices = new();

            public void Begin()
            {
                Positions.Clear();
                UV.Clear();
                maskUV.Clear();
                secondary.Clear();
                Colors.Clear();
                Indices.Clear();
            }

            public void Quad(Vector2 center, Vector2 size, Color color, int tile = 0, float angle = 0, int age=0, int seed=0,int life=1,int birth=0,float depth=0,Vector3 upright=default)
            {
                if (color.a <= 0) return;
                var x = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (.5f * size.x);
                var y = (upright==default ? new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle),0) : upright) * (.5f * size.y);
                Corners(new Vector3(center.x,center.y,depth),x,y,color,tile,age,seed,life,birth);
            }

            // A quad in the mesh's own space with its half axes given.
            public void Quad3(Vector3 origin, Vector3 x, Vector3 y, Color color, int tile, int age, int seed, int life, int birth)
            {
                if (color.a <= 0) return;
                Corners(origin,x,y,color,tile,age,seed,life,birth);
            }

            void Corners(Vector3 origin, Vector3 x, Vector3 y, Color color, int tile, int age, int seed, int life, int birth)
            {
                int count = Positions.Count;
                Positions.Add(origin-x-y);
                Positions.Add(origin-x+y);
                Positions.Add(origin+x+y);
                Positions.Add(origin+x-y);
                int cols = Source?.Columns ?? 1, rows = Source?.Rows ?? 1;
                float u = (tile % cols)/(float)cols, v = 1 - (tile/cols + 1)/(float)rows;
                float du=Source?.MirrorU==true ? 2 : 1f/cols;
                float dv=Source?.MirrorV==true ? 2 : 1f/rows;
                UV.Add(new Vector2(u,v));
                UV.Add(new Vector2(u,v+dv));
                UV.Add(new Vector2(u+du,v+dv));
                UV.Add(new Vector2(u+du,v));
                if (Sprite && Source.Mask!=null)
                {
                    float x0=age*Source.MaskScrollU, y0=age*Source.MaskScrollV;
                    int columns=Mathf.Max(1,Mathf.RoundToInt(1/Source.MaskU));
                    int maskRows=Mathf.Max(1,Mathf.RoundToInt(1/Source.MaskV));
                    x0+=(seed%columns)*Source.MaskU;
                    // A mirrored half spans 0..2. The atlas row offset would
                    // shift its bright seam onto both outside edges.
                    if (!Source.MirrorMaskV) y0+=1-(seed/columns%maskRows+1)*Source.MaskV;
                    maskUV.Add(new Vector2(x0,y0));
                    maskUV.Add(new Vector2(x0,y0+Source.MaskV));
                    maskUV.Add(new Vector2(x0+Source.MaskU,y0+Source.MaskV));
                    maskUV.Add(new Vector2(x0+Source.MaskU,y0));
                }
                if (Sprite && Source.Program.DualTint)
                {
                    var rgb=Source.TintAt(age,life,birth,true,Id);
                    // The initial flash is gold. Restore the white crest as
                    // the rolling clouds expand, then let the haze dim.
                    if (Id==3884) rgb.b*=UltraWeather.HazeBlue(age/(float)life);
                    for (int i=0;i<4;i++) secondary.Add(new Vector3(rgb.r,rgb.g,rgb.b));
                }
                for (int i = 0; i < 4; i++) Colors.Add(color);
                Indices.Add(count); Indices.Add(count+1); Indices.Add(count+2);
                Indices.Add(count); Indices.Add(count+2); Indices.Add(count+3);
            }

            public void Upload()
            {
                Geometry.Clear();
                if (Positions.Count == 0) return;
                Geometry.SetVertices(Positions);
                Geometry.SetUVs(0, UV);
                if (Sprite)
                {
                    Geometry.SetUVs(1,maskUV.Count==0 ? UV : maskUV);
                    if (secondary.Count>0) Geometry.SetUVs(2,secondary);
                    else Geometry.SetUVs(2,UV);
                }
                Geometry.SetColors(Colors);
                Geometry.SetTriangles(Indices, 0);
            }
        }

        static string FileFor(int id) => PcMods.ModFilePath("Mega/Weather/" + id + ".bin");

        // Where Ultra Sun puts each field-weather bank (the weather swap of sequence command
        // 171). Heavy rain 15 with its thunder 18, and the sunlight 23 with its embers 21, are world effects created with
        // no transform of their own: each emitter's authored translation, rotation and volume place it
        // around the field's centre. The extreme-sun glow 22 and the storm billboard 4680
        // are camera effects at (0, 0, 5), turned 180 degrees about Y, scale 0.12. The start flare 1563 is placed by the
        // start sequence 906 (commands 53, 57, 58) in camera space at (2.2, 0, 5), turned 180 degrees, scale 0.03.
        static readonly Vector3 ScreenPlace = new(0,0,5), FlarePlace = new(2.2f,0,5);
        const float ScreenScale = .12f, FlareScale = .03f;
        // Ultra Sun's battle lens is about 30 degrees vertical: in the reference the start flare's centre (x 2.2 at
        // depth 5) sits on the screen's left edge.
        const float SourceLens = 30f;
        // Ultra Sun's singles field: the near Pokémon stands at z +200/+220/+250 by its size
        // class, facing 180 degrees, the far one at -200/-220/-250, so the field's centre is the origin.
        const float SourceSpacing = 2*220f;

        // Ultra Sun's battle space is right-handed: seen from behind the player's Pokémon +x is to the right, +y up and
        // +z toward the player's side. It maps onto BDSP's field so that the two default positions meet: the centre
        // between the first near and far ones, facing from near to far, one unit = their distance / 440.
        readonly struct Field
        {
            public readonly Vector3 Origin, Right, Back;
            public readonly float Unit;
            public Field(Vector3 near, Vector3 far)
            {
                Origin = (near + far)*.5f;
                var forward = Vector3.ProjectOnPlane(far - near, Vector3.up).normalized;
                Right = Vector3.Cross(Vector3.up, forward);
                Back = -forward;
                Unit = Vector3.Distance(near, far)/SourceSpacing;
            }
            public Vector3 Direction(Vector3 v) => v.x*Right + v.y*Vector3.up + v.z*Back;
            public Vector3 Point(Vector3 p) => Origin + Unit*Direction(p);
        }

        static Field FindField()
        {
            var game = Type.GetType("Mega.MegaUi, Assembly-CSharp", true).Assembly;
            var core = game.GetType("Dpr.Battle.View.BattleViewCore", true);
            var instance = core.GetProperty("Instance", BindingFlags.Public|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null)
                ?? throw new InvalidOperationException("No battle view for the field weather");
            var view = core.GetProperty("ViewSystem").GetValue(instance)
                ?? throw new InvalidOperationException("No battle view system for the field weather");
            var method = view.GetType().GetMethod("GetDefaultPokePos", BindingFlags.Public|BindingFlags.Instance)
                ?? throw new MissingMethodException("BattleViewSystem.GetDefaultPokePos");
            var parameters = method.GetParameters();
            (Vector3 position, int facing) Default(int slot)
            {
                var args = new object[] { Enum.ToObject(parameters[0].ParameterType, slot), Vector3.zero, 0,
                    Enum.ToObject(parameters[3].ParameterType, 0) };
                method.Invoke(view, args);
                return ((Vector3)args[1], (int)args[2]);
            }
            var near = Default(0);
            var far = Default(1);
            var field = new Field(near.position, far.position);
            if (!(field.Unit > 0)) throw new InvalidOperationException("The battle's default positions coincide");
            Debug.Log($"[Mega field] field near {near.position} {near.facing} far {far.position} {far.facing} -> origin {field.Origin} back {field.Back} unit {field.Unit}");
            return field;
        }

        Func<int> clientWeather;
        int lastWeather = -1;
        float retryAfter;

        // A switch-in ability can change the client field before the battle
        // camera is active, without a separate visual weather request.
        public static void Watch(GameObject battle, Func<int> read)
        {
            if (!battle || battle.GetComponent<PcPrimalWeather>() || FileFor(15) == null) return;
            battle.AddComponent<PcPrimalWeather>().clientWeather = read;
        }

        public static void Set(int kind)
        {
            if (current && current.weather == kind) return;
            if (current)
            {
                current.gameObject.SetActive(false);
                Destroy(current.gameObject);
                current = null;
            }
            if (kind == 0) return;
            if (FileFor(15) == null)
            {
                Debug.Log("[Mega field] No local weather bank");
                return;
            }
            // A weather request can arrive while a cut-in has disabled the
            // field camera. Bind to its scene object so the effect resumes with it.
            var camera = Camera.allCameras.FirstOrDefault(c => c.name == "BattleCamera_Main")
                ?? Resources.FindObjectsOfTypeAll<Camera>().FirstOrDefault(c =>
                    c.name == "BattleCamera_Main" && c.gameObject.scene.isLoaded);
            if (!camera)
            {
                Debug.LogWarning("[Mega field] Battle camera unavailable");
                return;
            }
            var go = new GameObject("Primal field");
            go.transform.SetParent(camera.transform, false);
            var view = go.AddComponent<PcPrimalWeather>();
            view.lens = camera;
            view.weather = kind;
            try
            {
                view.Load();
                current = view;
                Debug.Log($"[Mega field] weather {kind}, {view.layers.Count + (view.storm != null ? 1 : 0)} layers, lens {camera.fieldOfView:F1} near {camera.nearClipPlane}");
            }
            catch (Exception ex)
            {
                Destroy(go);
                Debug.LogError("[Mega field] " + ex.Message);
            }
        }

        T Own<T>(T asset) where T : Object { owned.Add(asset); return asset; }

        void Load()
        {
            byte[] Read(int id) => File.ReadAllBytes(FileFor(id));
            // Every field weather draws with its own converted programs.
            string path=PcMods.ModFilePath("Mega/Weather/water.bundle") ??
                throw new InvalidDataException("Missing the converted weather programs (Mega/Weather/water.bundle)");
            programs=PcSharedBundle.Acquire(path);
            if (weather == 7)
            {
                LoadStorm(Read(4680), Read(4682));
                return;
            }
            field = FindField();
            // The world emitters stay on the field while the camera moves, so they are not under it.
            world = new GameObject("Primal field (world)").transform;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(world.gameObject, lens.gameObject.scene);
            if (weather == 6 && FileFor(1563) != null)
                foreach (var burst in UltraWeather.Particles(Read(1563),true)) Add(1563, burst, true, FlarePlace, FlareScale);
            foreach (int id in weather == 5 ? new[] { 15,18 } : new[] { 22,23,21 })
                foreach (var emitter in UltraWeather.Particles(Read(id),true))
                    Add(id, emitter, id == 22, ScreenPlace, id == 22 ? ScreenScale : 1);
        }

        // The battle draws its arena with one camera and then, over it, the battlers and effects with another. Both draw the default
        // layer, which would add the weather's light twice, and the arena's own layers lie behind the battlers. Take a layer of the
        // second camera alone (a cut-in may have switched it off for now).
        int FieldLayer()
        {
            int own = 0;
            foreach (var camera in Resources.FindObjectsOfTypeAll<Camera>())
                if (camera.name == "CharaEffectCam" && camera.gameObject.scene.isLoaded) own |= camera.cullingMask;
            own &= ~lens.cullingMask;
            if (own == 0) own = lens.cullingMask;
            int effect = LayerMask.NameToLayer("Effect");
            return effect >= 0 && (own & (1 << effect)) != 0 ? effect : Enumerable.Range(0, 32).First(i => (own & (1 << i)) != 0);
        }

        // Delta Stream: Ultra Sun's storm billboard (model 4680, motion 4682) with its converted program, bound like
        // the cut-in water models, placed in camera space like the source (see ScreenPlace).
        void LoadStorm(byte[] pack, byte[] motionBytes)
        {
            var (model, images) = UltraWeather.WaterMesh(pack);
            var waterPrograms = UltraWeather.WaterPrograms(pack, false);
            var uv = new Dictionary<(string,int),(float[] u,float[] v)>();
            var scales = new Dictionary<(string,int),(float[] u,float[] v)>();
            var rotations = new Dictionary<(string,int),float[]>();
            UltraWeather.WaterMotion(motionBytes, uv, scales, rotations);
            var animation = AlolaMotion.Read(motionBytes, model);
            var colors = UltraWeather.WaterColors(motionBytes, animation.Frames);
            if (model.Parts.Count != 1) throw new InvalidDataException("Unexpected Delta Stream storm model");
            var part = model.Parts[0];
            var program = waterPrograms[part.Material];
            string name = "water_4680_" + program.Index;
            var shader = programs.LoadAsset<Shader>(name);
            if (!shader || !shader.isSupported) throw new InvalidDataException("Missing or unsupported weather program " + name);
            int n = part.Position.Length/3;
            var vertices = new Vector3[n];
            var coords = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                vertices[i] = new Vector3(-part.Position[3*i], part.Position[3*i+1], part.Position[3*i+2]);
                coords[i] = new Vector2(part.UV[2*i], part.UV[2*i+1]);
            }
            if (n == 0) throw new InvalidDataException("Empty Delta Stream storm model");
            var indices = (int[])part.Indices.Clone();
            // Reflection across X reverses the front face, as for the cut-in water models.
            if (program.Cull != 0)
                for (int t = 0; t < indices.Length; t += 3) (indices[t], indices[t+2]) = (indices[t+2], indices[t]);
            var mesh = Own(new Mesh { vertices = vertices, uv = coords, triangles = indices });
            var node = new GameObject("Field storm", typeof(MeshFilter), typeof(MeshRenderer)) { layer = FieldLayer() };
            node.transform.SetParent(transform, false);
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var material = Own(new Material(shader) { renderQueue = 3020 });
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            storm = new PcMegaSequence.Water { Node = node.transform, Surface = material, Pack = 4680, Start = 0, End = animation.Frames, Length = animation.Frames };
            PcMegaSequence.BindWater(storm, mesh, part, program, images, uv, colors, scales, rotations, Own, false);
            // The motion stores its loop endpoint as an extra frame (200 frames, 201 samples).
            stormLoop = Mathf.Max(1, animation.Frames - 1);
        }

        void Add(int id, UltraWeather.Emitter source, bool screen, Vector3 place, float scale)
        {
            var image = source.Texture;
            string name="sprite_"+id+"_"+source.Program.Index;
            var sprite=programs.LoadAsset<Shader>(name);
            if (!sprite || !sprite.isSupported) throw new InvalidDataException("Missing or unsupported weather program "+name);
            var texture = Own(new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false, true));
            texture.LoadRawTextureData(image.Rgba);
            texture.wrapMode = TextureWrapMode.Clamp;
            if (source.MirrorU) texture.wrapModeU=TextureWrapMode.Mirror;
            if (source.MirrorV) texture.wrapModeV=TextureWrapMode.Mirror;
            texture.Apply(false, true);
            var node = new GameObject("Field layer", typeof(MeshFilter), typeof(MeshRenderer)) { layer = FieldLayer() };
            node.transform.SetParent(screen ? transform : world, false);
            var mesh = Own(new Mesh());
            mesh.MarkDynamic();
            node.GetComponent<MeshFilter>().sharedMesh = mesh;
            var material = Own(new Material(sprite) { renderQueue = 3020 + layers.Count });
            {
                material.SetTexture("_Water0",texture);
                if (source.Mask!=null)
                {
                    var m=source.Mask;
                    var mask=Own(new Texture2D(m.Width,m.Height,TextureFormat.RGBA32,false,true));
                    mask.LoadRawTextureData(m.Rgba);
                    mask.wrapModeU=source.MirrorMaskU ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
                    mask.wrapModeV=source.MirrorMaskV ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
                    mask.Apply(false,true);
                    material.SetTexture("_Water1",mask);
                }
                for (int i=0;i<6;i++)
                {
                    int k=source.Program.Stages[i,3];
                    material.SetVector(stageProperties[i],(Color)new Color32((byte)k,(byte)(k>>8),(byte)(k>>16),(byte)(k>>24)));
                }
            }
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            layers.Add(new Layer { Source = source, Id = id, Geometry = mesh, Surface = material, Sprite = true,
                Screen = screen, Place = place, Scale = scale });
        }

        // Derive each birth from its timestamp so pausing or skipping a frame never changes RNG.
        static float Noise(int seed)
        {
            uint n = unchecked((uint)seed * 2654435761u);
            n = unchecked((n ^ (n >> 16)) * 2246822519u);
            return (n & 65535) / 65536f;
        }

        static Vector3 Source((float x,float y,float z) v) => new(v.x, v.y, v.z);

        // An emitter's rotation: X, then Y, then Z, right-handed like the source.
        static Vector3 Turn(Vector3 v, (float x,float y,float z) r)
        {
            float c = Mathf.Cos(r.x), s = Mathf.Sin(r.x);
            v = new Vector3(v.x, c*v.y - s*v.z, s*v.y + c*v.z);
            c = Mathf.Cos(r.y); s = Mathf.Sin(r.y);
            v = new Vector3(c*v.x + s*v.z, v.y, -s*v.x + c*v.z);
            c = Mathf.Cos(r.z); s = Mathf.Sin(r.z);
            return new Vector3(c*v.x - s*v.y, s*v.x + c*v.y, v.z);
        }

        // A birth point in the emitter's volume. 3 is a disc in XZ, 9 the same disc swept across Y, 7 a sphere; Fill is
        // the emitting share of the radius (1 filled, 0 the rim). 2 and 6 occur only in the start flare, with radii of
        // 10 and 1 units: they are drawn as a circle and a sphere (their exact shapes are not decoded).
        static Vector3 Spawn(UltraWeather.Emitter e, int seed)
        {
            float theta = 2*Mathf.PI*Noise(seed+7);
            float inner = 1 - Mathf.Clamp01(e.Fill);
            switch (e.Volume)
            {
                case 0:
                    return Vector3.zero;
                case 2:
                    return new Vector3(Mathf.Cos(theta)*e.ExtentX, 0, Mathf.Sin(theta)*e.ExtentZ);
                case 3:
                case 9:
                {
                    float r = Mathf.Sqrt(Mathf.Lerp(inner*inner, 1, Noise(seed+8)));
                    float y = e.Volume == 9 ? (2*Noise(seed+9) - 1)*e.ExtentY : 0;
                    return new Vector3(r*Mathf.Cos(theta)*e.ExtentX, y, r*Mathf.Sin(theta)*e.ExtentZ);
                }
                case 6:
                case 7:
                {
                    float z = 2*Noise(seed+9) - 1, ring = Mathf.Sqrt(1 - z*z);
                    float r = Mathf.Pow(Mathf.Lerp(inner*inner*inner, 1, Noise(seed+8)), 1/3f);
                    return new Vector3(ring*Mathf.Cos(theta)*e.ExtentX*r, z*e.ExtentY*r, ring*Mathf.Sin(theta)*e.ExtentZ*r);
                }
                default:
                    throw new InvalidDataException("Unhandled field weather volume " + e.Volume);
            }
        }

        // Camera effects keep the share of the screen they have under Ultra Sun's lens: x and y scale with the ratio of
        // the two lenses' tangents, depth sits just past the near plane. Source camera space is right-handed with +z ahead,
        // so its +x is to the left.
        float lensDepth, lensWidth, slope;
        Vector3 ScreenPoint(Vector3 p) => new(-p.x*lensWidth, p.y*lensWidth, p.z*lensDepth);
        // Turned 180 degrees about Y, as the source places its camera effects.
        static Vector3 Face(Vector3 v) => new(-v.x, v.y, -v.z);

        void Emit(Layer layer, int tick)
        {
            var e = layer.Source;
            int low = Math.Max(e.First, tick-e.Life+1);
            int high = Math.Min(tick, e.End-1);
            low += (e.Interval - (low-e.First)%e.Interval)%e.Interval;
            var view = lens.transform;
            for (int at = low; at <= high; at += e.Interval)
                for (int i = 0, births = e.Births(at); i < births; i++)
                {
                    int seed = at*101 + i*13 + layer.Id*761;
                    int life = e.Life - (int)(e.Variation * Noise(seed));
                    int age = tick - at;
                    if (age >= life) continue;
                    float t = age/(float)life;
                    // The particle in its effect's space: the volume, the emitter's own placement, then the launch
                    // velocity (the heading plus the radial push), the per-tick speed factor and the gravity.
                    var offset = Spawn(e, seed);
                    var origin = Source(e.Translation) + Turn(Vector3.Scale(Source(e.Scale), offset), e.Rotation);
                    var heading = Source(e.Heading);
                    if (heading != Vector3.zero) heading = Turn(heading.normalized, e.Rotation);
                    var radial = offset == Vector3.zero ? Vector3.zero : Turn(offset.normalized, e.Rotation);
                    float speed = e.Speed*(1 + e.VelocityVariation*(2*Noise(seed+6) - 1));
                    var velocity = heading*speed + radial*e.RadialSpeed;
                    float steps = e.Drag == 1 ? age : (1 - Mathf.Pow(e.Drag, age))/(1 - e.Drag);
                    float fall = e.Drag == 1 ? age*(age-1)*.5f : (age - steps)/(1 - e.Drag);
                    var position = origin + velocity*steps + Vector3.up*(e.Gravity*fall);
                    var motion = velocity*Mathf.Pow(e.Drag, age) + Vector3.up*(e.Gravity*age);

                    var dims = e.Size(t);
                    float size = 1 - e.SizeVariation*Noise(seed+5);
                    Vector3 center, along, across, toward;
                    float unit;
                    if (layer.Screen)
                    {
                        center = ScreenPoint(layer.Place + Face(position*layer.Scale));
                        along = ScreenPoint(Face(motion));
                        toward = -center;
                        across = Vector3.right;
                        unit = layer.Scale*lensWidth;
                    }
                    else
                    {
                        center = field.Point(position);
                        along = field.Direction(motion);
                        toward = view.position - center;
                        across = view.right;
                        unit = field.Unit;
                    }
                    Vector3 x, y;
                    if (e.Facing == 3 && along.sqrMagnitude > 0 && Vector3.Cross(toward, along).sqrMagnitude > 1e-12f)
                    {
                        // Stretched along the motion, turned to face the camera around it.
                        y = along.normalized;
                        x = Vector3.Cross(toward, y).normalized;
                        center += y*(dims.y*size*unit*e.PivotY);
                    }
                    else
                    {
                        // The bank keys its free sprites around half a turn, not zero: a roll of pi stands upright. The sunlight's
                        // haze (22) is a ramp that is bright at the top of the source's picture and gone at the ground.
                        // Mirroring the space reverses the sense of the roll.
                        float angle = Mathf.PI - (e.Angle - e.AngleRange*Noise(seed+3) + age*e.Spin);
                        var up = layer.Screen ? Vector3.up : view.up;
                        x = Mathf.Cos(angle)*across + Mathf.Sin(angle)*up;
                        y = -Mathf.Sin(angle)*across + Mathf.Cos(angle)*up;
                    }
                    int birth = e.Index*19 + at*7 + i*53;
                    var rgb = e.TintAt(age, life, birth, bank: layer.Id);
                    var tint = new Color(rgb.r, rgb.g, rgb.b, Mathf.Clamp01(e.Opacity(t)));
                    if (layer.Id == Haze) hazeLight += tint.a*Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b));
                    layer.Quad3(center, x*(.5f*dims.x*size*unit), y*(.5f*dims.y*size*unit), tint, e.Tile(age, seed), age, seed, life, birth);
                }
        }

        void LateUpdate()
        {
            if (clientWeather != null)
            {
                int value = clientWeather();
                int kind = value is 5 or 6 or 7 ? value : 0;
                if (kind != lastWeather || kind!=0 && !current && Time.unscaledTime>=retryAfter)
                {
                    Set(kind);
                    lastWeather = kind;
                    retryAfter=Time.unscaledTime+1;
                }
                return;
            }
            if (!lens) { Destroy(gameObject); return; }
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
            lensDepth = (lens.nearClipPlane + .1f)/ScreenPlace.z;
            slope = Mathf.Tan(lens.fieldOfView*Mathf.Deg2Rad*.5f);
            lensWidth = lensDepth*slope/Mathf.Tan(SourceLens*Mathf.Deg2Rad*.5f);
            if (storm != null)
            {
                storm.Node.SetLocalPositionAndRotation(ScreenPoint(ScreenPlace), Quaternion.Euler(0, 180, 0));
                storm.Node.localScale = new Vector3(lensWidth, lensWidth, lensDepth)*ScreenScale;
            }
            int tick = (int)(elapsed * 30);
            elapsed += Time.deltaTime;
            if (tick == lastTick) return;
            lastTick = tick;
            storm?.SampleMaterial(tick % stormLoop);
            hazeLight = 0;
            foreach (var layer in layers)
            {
                layer.Begin();
                Emit(layer, tick);
                layer.Upload();
            }
        }

        /// <summary>The view was given another lens after LateUpdate (PcBattleFraming steps back): keep the picture covered.</summary>
        internal static void Cover(Camera camera)
        {
            if (!current || current.lens != camera || current.slope <= 0) return;
            float wider = Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)/current.slope;
            current.transform.localScale = new Vector3(wider, wider, 1);
        }

        // Ultra Sun's screen ends at white: over a bright sky the haze only turns it yellow. Here the excess would go on into the
        // battle's bloom and flood the picture, so the bloom starts as much later as the haze adds.
        const int Haze = 22;
        static readonly int BloomThreshold = Shader.PropertyToID("_BloomThreshold");
        float hazeLight, bloomStart, bloomSet = float.NaN;

        void HoldBloom()
        {
            if (weather != 6) return;
            float now = Shader.GetGlobalFloat(BloomThreshold);
            if (now != bloomSet) bloomStart = now;
            bloomSet = bloomStart + hazeLight;
            if (now != bloomSet) Shader.SetGlobalFloat(BloomThreshold, bloomSet);
        }

        void ReleaseBloom()
        {
            if (Shader.GetGlobalFloat(BloomThreshold) == bloomSet) Shader.SetGlobalFloat(BloomThreshold, bloomStart);
            bloomSet = float.NaN;
        }

        void OnEnable()
        {
            if (world) world.gameObject.SetActive(true);
            Application.onBeforeRender += HoldBloom;
        }

        // The world emitters hide with the camera, as they did when they were under it.
        void OnDisable()
        {
            Application.onBeforeRender -= HoldBloom;
            ReleaseBloom();
            if (world) world.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (clientWeather != null) Set(0);
            if (current == this) current = null;
            if (world) Destroy(world.gameObject);
            foreach (var asset in owned) if (asset) Destroy(asset);
            PcSharedBundle.Release(programs);
        }
    }
}
#endif
