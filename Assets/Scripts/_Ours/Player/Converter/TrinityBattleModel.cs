// PC platform layer: prepare local battle models from a Trinity archive.
using System.Linq;
using System;
using Grade = (string game, int species, int form);
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace PcConvert
{
    internal sealed class TrinityBattleModel
    {
        // Keep source rig and motion identifiers together. An animation need never
        // pass through an unrelated species' rest pose or sampled rotation curves.
        internal enum Role { Wait, Land, Roar, Strike, Special, Damage, Down, Appeal, Eyes, Strike2, RangeStart, RangeLoop, RangeEnd, Damage2, Signature, Direction1, Direction2, Direction3, DownLoop, DownEnd }
        internal static readonly string[] Clips = {
            "0001_battlewait01_loop", "0152_jumpdown01_start", "0300_roar01",
            "0400_attack01", "0450_rangeattack01", "0500_damage01",
            "0520_down01_start", "0620_megaappeal01", "8000_eye01"
        };
        // The original model stores a fixed array of roles. Extended roles
        // live only in move sidecars so older models remain readable.
        internal static readonly (Role role,string name)[] MoveClips={
            (Role.Strike,Clips[(int)Role.Strike]), (Role.Special,Clips[(int)Role.Special]),
            (Role.Damage,Clips[(int)Role.Damage]), (Role.Strike2,"0410_attack02"),
            (Role.RangeStart,"0460_rangeattack02_start"), (Role.RangeLoop,"0461_rangeattack02_loop"),
            (Role.RangeEnd,"0462_rangeattack02_end"), (Role.Damage2,"0501_damage02"),
            (Role.Direction1,"0630_directionattack01"), (Role.Direction2,"0631_directionattack02"),
            (Role.Direction3,"0632_directionattack03")
        };

        // Violet's down01_bool state machine has three phases. Keep the original
        // model's fixed Down slot intact. The move supplement owns all three when
        // timed faint playback needs the exact Scarlet/Violet take.
        internal static readonly (Role role,string name)[] DownClips={
            (Role.Down,Clips[(int)Role.Down]), (Role.DownLoop,"0521_down01_loop"), (Role.DownEnd,"0522_down01_end")
        };

        // directionattack_int is one-based, independent of MotionType.
        internal static Role? DirectionRole(int index)=>index switch {
            1=>Role.Direction1, 2=>Role.Direction2, 3=>Role.Direction3, _=>null
        };

        internal static bool RangePhase(Role role)=>role is Role.RangeStart or Role.RangeLoop or Role.RangeEnd;
        internal static Role Reaction(int damage,bool hasSecond)=>damage==2 && hasSecond ? Role.Damage2 : Role.Damage;

        internal static Role? AttackRole(int type)=>type switch
        {
            1=>Role.Strike, 2=>Role.Strike2, 3=>Role.Special, 10=>Role.RangeStart, _=>null
        };

        // The owner scene winds up, then plays the jumping second strike.
        // Its apex is 54 ticks into the clip, coinciding with the hit cue.
        internal static int HammerMotion(int type)=>type switch { 4=>3, 5=>2, _=>type };

        static readonly string[] Components = { "trskl", "trmsh", "trmbf", "trmtr", "_rare.trmtr" };
        // Keep the original unadorned model readable. The other local
        // model formats occupy revision tags 2 through 4.
        const int Version = 5;

        // The panel loop has its own clock. Restarting it at each idle or
        // attack transition can keep the later atlas cells from ever playing.
        internal sealed class PanelLoop
        {
            internal readonly struct Key
            {
                public readonly float Emission, Fade, U, V, Height;
                public Key(float emission,float fade,float u,float v,float height)
                    => (Emission,Fade,U,V,Height)=(emission,fade,u,v,height);
            }
            readonly Key[] keys;
            readonly float fps;
            PanelLoop(Key[] keys,float fps) { this.keys=keys; this.fps=fps; }

            internal Key Sample(double seconds)
            {
                // The final frame repeats the first. Interpolate the intensity
                // channels only. Blending UVs would sweep across adjacent cells.
                double frame=seconds*fps%(keys.Length-1);
                int index=(int)frame;
                float t=(float)(frame-index);
                var a=keys[index];
                var b=keys[index+1];
                return new Key(a.Emission+t*(b.Emission-a.Emission),a.Fade+t*(b.Fade-a.Fade),a.U,a.V,a.Height+t*(b.Height-a.Height));
            }

            static void Check(int count,int frames,float fps)
            {
                if (count is <1 or >64 || frames is <2 or >8192 || !(fps>0 && fps<=240))
                    throw new InvalidDataException("Invalid panel loop dimensions");
            }

            internal static bool Prepare(string json,Stream output)
            {
                var root=(Dictionary<string,object>)Json.Parse(json);
                if (root.GetValueOrDefault("position_match") is not Dictionary<string,object> matches ||
                    root.GetValueOrDefault("clips") is not Dictionary<string,object> clips ||
                    clips.FirstOrDefault(p=>p.Key.EndsWith("_loop01",StringComparison.Ordinal)).Value
                        is not Dictionary<string,object> clip) return false;
                var tracks=(Dictionary<string,object>)clip["tracks"];
                int frames=Convert.ToInt32(clip["frames"]);
                float fps=Convert.ToSingle(clip["fps"]);
                var panels=new List<(string name,List<object> emission,List<object> fade,List<object> uv,List<object> height)>();
                foreach (var pair in matches)
                {
                    if (pair.Value is not string material) continue;
                    List<object> Track(string suffix)
                    {
                        string name="CusAnimMat_"+material+suffix;
                        var node=tracks.FirstOrDefault(x=>string.Equals(x.Key,name,StringComparison.OrdinalIgnoreCase)).Value;
                        return (node as Dictionary<string,object>)?.GetValueOrDefault("xyz") as List<object>;
                    }
                    // Some glowing inlays pulse without an atlas. Others put
                    // the moving texture on the base layer rather than layer 1.
                    var uv=Track("_UV_Layer1UVTranslate") ?? Track("_UV_ColorUVTranslate");
                    var emission=Track("_F_EmissionMaskVal");
                    var fade=Track("_F_Layer1OverLerpValue");
                    if (emission!=null || uv!=null && Track("_F_ConstantAlpha")!=null)
                        panels.Add((pair.Key,emission,fade ?? Track("_F_ConstantAlpha"),uv,
                            Track("_F_ParallaxIntensity_L1") ?? Track("_F_ParallaxIntensity_L0")));
                }
                if (panels.Count==0) return false;
                Check(panels.Count,frames,fps);
                using var w=new BinaryWriter(output,System.Text.Encoding.UTF8,true);
                w.Write(2); w.Write(panels.Count); w.Write(frames); w.Write(fps);
                foreach (var panel in panels)
                {
                    if (new[]{panel.emission,panel.fade,panel.uv,panel.height}.Any(track=>track!=null && track.Count!=frames))
                        throw new InvalidDataException("Inconsistent panel track length");
                    w.Write(panel.name);
                    for (int i=0;i<frames;i++)
                    {
                        float Axis(List<object> track,int axis)=>Convert.ToSingle(((List<object>)track[i])[axis]);
                        w.Write(panel.emission==null ? 1f : -100*Axis(panel.emission,0));
                        w.Write(panel.fade==null ? 1f : -100*Axis(panel.fade,0));
                        w.Write(panel.uv==null ? 0f : -100*Axis(panel.uv,0));
                        w.Write(panel.uv==null ? 0f : 100*Axis(panel.uv,1));
                        w.Write(panel.height==null ? float.NaN : -100*Axis(panel.height,0));
                    }
                }
                return true;
            }

            internal static Dictionary<string,PanelLoop> Read(Stream input)
            {
                using var r=new BinaryReader(input,System.Text.Encoding.UTF8,true);
                int revision=r.ReadInt32();
                if (revision is not (1 or 2)) throw new InvalidDataException("Unknown panel revision");
                int count=r.ReadInt32(),frames=r.ReadInt32();
                float fps=r.ReadSingle();
                Check(count,frames,fps);
                var result=new Dictionary<string,PanelLoop>();
                for (int i=0;i<count;i++)
                {
                    string name=r.ReadString();
                    var keys=new Key[frames];
                    for (int j=0;j<frames;j++)
                        keys[j]=new Key(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),
                            revision==2 ? r.ReadSingle() : float.NaN);
                    result.Add(name,new PanelLoop(keys,fps));
                }
                return result;
            }
        }

        internal readonly byte[] Probe;
        internal readonly Dictionary<string,TrinityTexture> Effects = new();
        internal readonly Dictionary<Role,MaterialClip> Lighting = new();

        internal static byte EmissionMask(byte[] rgba,int pixel,int layer)
        {
            // Each successive layer replaces part of the previous result.
            // Layer five is the unpainted base underneath all four channels.
            int i=checked(pixel*4);
            if ((uint)layer>4) throw new ArgumentOutOfRangeException(nameof(layer));
            float weight=layer==4 ? 255 : rgba[i+layer];
            for (int k=layer==4 ? 0 : layer+1;k<4;k++) weight*=1-rgba[i+k]/255f;
            return (byte)(weight+.5f);
        }

        // Material curves run beside the matching skeletal animation. Multiple
        // mesh shapes may refer to the same material and parameter.
        internal sealed class MaterialClip
        {
            readonly Dictionary<(string, string), (float frame, float value)[]> tracks = new();

            public MaterialClip(byte[] bytes)
            {
                var root = new TrinityTable(bytes);
                foreach (var shape in root.Children(1))
                {
                    if (!shape.Has(4)) continue;
                    var binding = shape.Table(4);
                    if (!binding.Has(2)) continue;
                    foreach (var material in binding.Children(2))
                    {
                        if (material.Has(2))
                            foreach (var vector in material.Children(2))
                            {
                                var names=vector.Text(0) switch { "UVScaleOffset"=>("AtlasU","AtlasV"), "UVScaleOffset3"=>("UpperU","UpperV"),
                                    "UVScaleOffset4"=>("LowerU","LowerV"), _=>default };
                                if (names.Item1==null) continue;
                                var uv=vector.Table(1);
                                for (int axis=2;axis<4;axis++)
                                {
                                    if (!uv.Has(axis)) continue;
                                    var samples=new List<(float,float)>();
                                    foreach (var key in uv.Table(axis).Children(0))
                                    {
                                        float time=BitConverter.Int32BitsToSingle(key.Int(0));
                                        float offset=BitConverter.Int32BitsToSingle(key.Int(1));
                                        if (!(time>=0 && time<=100000 && Math.Abs(offset)<=10000))
                                            throw new InvalidDataException("Invalid atlas key");
                                        samples.Add((time,offset));
                                    }
                                    if (samples.Count>0) tracks[(material.Text(0),axis==2 ? names.Item1 : names.Item2)]=samples.ToArray();
                                }
                            }
                        if (!material.Has(1)) continue;
                        foreach (var track in material.Children(1))
                        {
                            string name = track.Text(0);
                            if (name!="FlipBookFrame" && !name.StartsWith("EmissionIntensity", StringComparison.Ordinal)) continue;
                            var keys = new List<(float, float)>();
                            foreach (var key in track.Table(1).Children(0))
                            {
                                float frame = BitConverter.Int32BitsToSingle(key.Int(0));
                                float value = BitConverter.Int32BitsToSingle(key.Int(1));
                                if (!(frame >= 0 && frame <= 100000 && Math.Abs(value) <= 10000))
                                    throw new InvalidDataException("Invalid material key");
                                keys.Add((frame, value));
                            }
                            if (keys.Count > 0) tracks[(material.Text(0), name)] = keys.ToArray();
                        }
                    }
                }
            }

            // Atlas changes hold the last key. Interpolating slides two
            // expressions across the face in the middle of a blink.
            internal static float Hold((float frame,float value)[] keys,float frame)
            {
                float result=keys[0].value;
                foreach (var key in keys)
                {
                    if (key.frame>frame) break;
                    result=key.value;
                }
                return result;
            }

            // Effect sheets can start a loop on a nonzero row. Unlike an
            // eye atlas, their offsets are absolute, including the first key.
            internal (float u,float v) EffectAtlas(string surface,float frame)
            {
                float u=tracks.TryGetValue((surface,"AtlasU"),out var columns)
                    ? Hold(columns,frame) : 0;
                return (u,Sample(surface,"AtlasV",frame,0));
            }

            /// <summary>Where a lid picture lies (TrinityTexture.Lid), absolute; false: the clip does not say.</summary>
            internal bool TryLid(string surface,bool upper,float frame,out float u,out float v)
            {
                u=v=0;
                if (!tracks.TryGetValue((surface,upper ? "UpperU" : "LowerU"),out var columns) ||
                    !tracks.TryGetValue((surface,upper ? "UpperV" : "LowerV"),out var rows)) return false;
                u=Hold(columns,frame);
                v=Hold(rows,frame);
                return true;
            }

            internal bool TryAtlas(string surface,float frame,out float u,out float v)
            {
                u=v=0;
                if (tracks.TryGetValue((surface,"FlipBookFrame"),out var cells))
                {
                    int cell=(int)Hold(cells,frame);
                    u=(cell%2)*.5f;
                    v=(cell/2)*.25f;
                    return true;
                }
                if (tracks.TryGetValue((surface,"AtlasV"),out var rows)) v=Hold(rows,frame)-rows[0].value;
                if (tracks.TryGetValue((surface,"AtlasU"),out var columns)) u=Hold(columns,frame)-columns[0].value;
                return rows!=null || columns!=null;
            }

            public bool Has(string surface, string parameter) => tracks.ContainsKey((surface,parameter));

            public float Sample(string surface, string parameter, float frame, float fallback)
            {
                if (!tracks.TryGetValue((surface, parameter), out var keys)) return fallback;
                return Interpolate(keys, frame);
            }

            // Both endpoints are held outside the keyed portion of the clip.
            internal static float Interpolate((float frame, float value)[] keys, float frame)
            {
                var previous = keys[0];
                foreach (var next in keys)
                {
                    if (next.frame > frame)
                    {
                        float span = next.frame - previous.frame;
                        if (span <= 0) return previous.value;
                        return previous.value + (next.value - previous.value) * ((frame - previous.frame) / span);
                    }
                    previous = next;
                }
                return previous.value;
            }
        }

        internal readonly TrinityModel Model;
        internal readonly Dictionary<string,TrinityTexture> Colors = new();
        internal readonly Dictionary<Role,TrinityMotion> Motions = new();

        static void Block(BinaryWriter writer, byte[] data)
        {
            writer.Write(data.Length);
            writer.Write(data);
        }

        static byte[] Block(BinaryReader reader, int maxBytes)
        {
            int n = reader.ReadInt32();
            if (n < 0 || n > maxBytes) throw new InvalidDataException("Bad model block size");
            var bytes = reader.ReadBytes(n);
            if (bytes.Length != n) throw new EndOfStreamException();
            return bytes;
        }

        static void WriteColors(BinaryWriter writer, Grade grade, TrinityModel model, Func<string,TrinityTexture> resolve,bool shiny=false)
            => StoreColors(writer,model,BakeColors(grade,model,resolve,shiny));

        /// <summary>Before a surface's name: its lid picture (TrinityTexture.Lid).</summary>
        internal const string LidOf="Lid:";

        static Dictionary<string,TrinityTexture> BakeColors(Grade grade, TrinityModel model, Func<string,TrinityTexture> resolve,bool shiny=false)
        {
            var maps = new Dictionary<string,TrinityTexture>();
            foreach (var surface in model.Surfaces)
            {
                // The ice lens takes alpha from the base tint alone.
                var color = TrinityTexture.Bake(surface.Value, resolve,
                    grade.species==713 && grade.form==1 && surface.Key=="body_b_03");
                // Raw albedos can be shared by several materials and variants.
                if (color != null) maps.Add(surface.Key,
                    new TrinityTexture(color.Width,color.Height,(byte[])color.Pixels.Clone()));
                if (grade.game is "sv" or "za" && TrinityTexture.Lid(surface.Value,resolve) is { } lid) maps.Add(LidOf+surface.Key,lid);
            }
            TrinityHomeGrade.Apply(model,maps,grade,shiny);
            // HOME uses self-lit eye surfaces on the electronic family.
            // EyeClearCoat on ancient species has dormant emission parameters.
            if (grade.game is "sv" or "za")
                foreach (var (name,surface) in model.Surfaces)
                {
                    // The fifth layer has a separate mask and may be the
                    // only active layer. The weather trio already animates
                    // that texture via its dedicated flow pass.
                    if (grade.game=="za" && grade.species is not (382 or 383 or 384) &&
                        HasInset(surface) && resolve(surface.Maps["OpacityMap1"].File) is { } inset)
                        maps.Add("LightInset:"+name,inset);
                    if (!maps.TryGetValue(name,out var image) || surface.Screen ||
                        !Emissive(grade.species,surface,grade.game=="za")) continue;
                    if (grade.game=="za" && !surface.InnerLight && !IsParadox(grade.species) &&
                        surface.Maps.TryGetValue("LayerMaskMap",out var layerMask))
                    {
                        // Keep the four source weights independent. Baking emission
                        // into HOME albedo clips HDR and subjects it to shadows.
                        maps.Add("LightLayers:"+name,resolve(layerMask.File));
                        continue;
                    }
                    var (emission,sparkle)=image.Panel(surface,resolve,grade.species==994 && surface.InnerLight);
                    if (emission!=null) maps.Add("EmissionMask:"+name,emission);
                    if (sparkle!=null) maps.Add("Panel:"+name,sparkle);
                }
            return maps;
        }

        internal static bool IsParadox(int species) => species is >=984 and <=995 or >=1005 and <=1010 or >=1020 and <=1023;
        internal static bool HasPanels(int species) => species is >=990 and <=995 or 1006 or 1008 or 1010 or 1022 or 1023;

        static bool HasMetalProbe(TrinityModel.Surface surface) =>
            surface.Maps.TryGetValue("LocalReflectionMap",out var probe) &&
            probe.File.IndexOf("metal",StringComparison.OrdinalIgnoreCase)>=0;

        // Match the offline converter: the probe is shared by skin, eyes and
        // metal. Unpainted pixels dilute the weighted material coverage.
        internal static bool LayerMetal(TrinityModel.Surface surface,TrinityTexture mask)
        {
            if (!HasMetalProbe(surface)) return false;
            if (surface.Scalars.GetValueOrDefault("Metallic")>=.5f) return true;
            if (mask==null) return false;
            double weighted=0,coverage=0;
            for (int c=0;c<4;c++)
            {
                long sum=0;
                for (int i=c;i<mask.Pixels.Length;i+=4) sum+=mask.Pixels[i];
                weighted+=sum*(double)surface.Scalars.GetValueOrDefault("MetallicLayer"+(c+1));
                coverage+=sum;
            }
            return weighted>=.5*Math.Max(coverage,255.0*mask.Width*mask.Height);
        }

        // Move clips ship separately. A dark resting pose can still use its
        // layer mask during a charge, including on a variant from another game.
        internal static bool HasDormantLight(TrinityModel.Surface surface) =>
            Enumerable.Range(1,5).Any(i =>
                surface.Scalars.TryGetValue("EmissionIntensityLayer"+i,out var gain) && gain==0 &&
                surface.Colors.TryGetValue("EmissionColorLayer"+i,out var tint) && tint.Take(3).Any(v=>v>0));

        internal static bool HasInset(TrinityModel.Surface surface) =>
            surface.Maps.ContainsKey("OpacityMap1") && surface.Scalars.GetValueOrDefault("EmissionIntensityLayer5")>0 &&
            surface.Colors.TryGetValue("EmissionColorLayer5",out var tint) && tint.Length>=3 && tint.Take(3).Any(v=>v>0);

        internal static bool Emissive(int species,TrinityModel.Surface surface,bool za=false)
        {
            // The same parallax shader also occurs on Z-A magma and core panels.
            if (surface.InnerLight) return true;
            if (surface.Shader=="EyeClearCoat") return false;
            // A Z-A rig can have a parallax core and separate luminous inlays.
            // A layer is active only when its own mask, colour and gain exist.
            if (za && surface.Maps.ContainsKey("LayerMaskMap"))
                for (int layer=1;layer<=4;layer++)
                    if (surface.Scalars.GetValueOrDefault("EmissionIntensityLayer"+layer)>0 &&
                        surface.Colors.TryGetValue("EmissionColorLayer"+layer,out var color) &&
                        color.Take(3).Any(channel=>channel>.01)) return true;
            if (!IsParadox(species)) return false;
            if (surface.Shader=="Eye") return HasPanels(species);
            if (surface.Maps.ContainsKey("EmissionColorMap")) return HasPanels(species);
            return surface.Maps.ContainsKey("LayerMaskMap") &&
                surface.Scalars.Any(p=>p.Key.StartsWith("EmissionIntensityLayer",StringComparison.Ordinal) && p.Value>0);
        }

        static void StoreColors(BinaryWriter writer, TrinityModel model, Dictionary<string,TrinityTexture> maps)
        {
            var names=model.Surfaces.Keys.Union(maps.Keys).ToArray();
            writer.Write(names.Length);
            foreach (string name in names)
            {
                writer.Write(name);
                maps.TryGetValue(name,out var color);
                writer.Write(color?.Width ?? 0);
                if (color == null) continue;
                writer.Write(color.Height);
                Block(writer, color.Pixels);
            }
        }

        internal static void Prepare(TrinityArchive source, string folder, Stream output, Grade grade, string prefix = "ik_", string baseFolder = null, bool donor = false)
        {
            string parent = prefix + "pokemon/data/" + folder.Substring(0,6) + "/";
            string directory = parent + folder + "/";
            string stem = directory + folder;
            using var zip = new DeflateStream(output, CompressionLevel.Fastest, true);
            using var writer = new BinaryWriter(zip);
            writer.Write(Version);
            var files = new Dictionary<string,byte[]>();
            foreach (string component in Components)
                files.Add(component, source.Read(stem + (component[0] == '_' ? "" : ".") + component));
            if (source.Has(stem + ".trmmt"))
            {
                // Per-form layer colours (the .trmmt's colour animation at the form's frame) go into both material sets.
                var mmt = source.Read(stem + ".trmmt");
                var parts = TrinityModel.Load(key => files[key]).Parts.Select(p => (p.Shape, p.Material)).ToList();
                double frame = TrinityModel.FormFrame(grade.species, grade.form);
                files["trmtr"] = TrinityModel.FormColors(files["trmtr"], mmt, "normal", frame, parts);
                files["_rare.trmtr"] = TrinityModel.FormColors(files["_rare.trmtr"], mmt, "rare", frame, parts);
            }
            foreach (string component in Components) Block(writer, files[component]);
            var textures = new Dictionary<string,TrinityTexture>();
            // Some alternate forms share a sibling's color masks. These are archive keys.
            string Key(string file) => file.StartsWith("../../../share/",StringComparison.Ordinal) ? prefix+"pokemon/"+file.Substring(9)
                : file.StartsWith("../",StringComparison.Ordinal) ? parent+file.Substring(3) : directory+file;
            TrinityTexture Resolve(string file)
            {
                string key = Key(file);
                if (!textures.TryGetValue(key, out var image))
                    textures[key] = image = new TrinityTexture(source.Read(key));
                return image;
            }
            var maps = new SortedSet<string>(StringComparer.Ordinal);
            byte[] probe = null;
            bool reflective = folder.StartsWith("pm0384_51_", StringComparison.Ordinal) ||
                folder.StartsWith("pm0382_51_", StringComparison.Ordinal) ||
                folder.StartsWith("pm0383_51_", StringComparison.Ordinal);
            foreach (bool rare in new[] { false, true })
            {
                var model = TrinityModel.Load(key => files[rare && key == "trmtr" ? "_rare.trmtr" : key]);
                WriteColors(writer, grade, model, Resolve,rare);
                foreach (var surface in model.Surfaces.Values)
                {
                    // Store shared material inputs once, outside the graded
                    // albedo variants. Some games reference global sentinels.
                    if (grade.game is "sv" or "za")
                        foreach (var key in new[]{"NormalMap","AOMap","OcclusionMap","MetallicMap","RoughnessMap"})
                            if (surface.Maps.TryGetValue(key,out var input) && !input.File.StartsWith("../",StringComparison.Ordinal)
                                && source.Has(directory+input.File)) maps.Add(input.File);
                    if (!reflective &&
                        surface.Maps.TryGetValue("LayerMaskMap",out var paint) &&
                        ((HasMetalProbe(surface) &&
                          Enumerable.Range(1,4).Any(i=>surface.Scalars.GetValueOrDefault("MetallicLayer"+i)>=.5f)) ||
                         (!paint.File.StartsWith("../../../share/",StringComparison.Ordinal) && HasDormantLight(surface))))
                    {
                        if (source.Has(Key(paint.File))) maps.Add(paint.File);
                    }
                    if ((grade.game is "sv" or "za") && surface.InnerLight)
                        foreach (string slot in new[]{"ParallaxMap","InsideEmissionParallaxIntensityMap"})
                            if (surface.Maps.TryGetValue(slot,out var input)) maps.Add(input.File);
                    if (donor && (surface.Maps.TryGetValue("AOMap",out var occlusion) ||
                        surface.Maps.TryGetValue("OcclusionMap",out occlusion)) &&
                        !occlusion.File.EndsWith("white_msk.bntx",StringComparison.Ordinal))
                        maps.Add(occlusion.File);
                    if (reflective)
                    {
                        if (surface.Maps.TryGetValue("LayerMaskMap", out var mask)) maps.Add(mask.File);
                        if (surface.Maps.TryGetValue("SpecularMaskMap", out var spec)) maps.Add(spec.File);
                        if (surface.Maps.TryGetValue("OpacityMap1",out var opacity) &&
                            surface.Colors.ContainsKey("EmissionColorLayer5")) maps.Add(opacity.File);
                        if (surface.Maps.TryGetValue("RimLightMaskMap", out var rim)) maps.Add(rim.File);
                        if (probe == null && surface.Maps.TryGetValue("LocalReflectionMap", out var env) &&
                            env.File.StartsWith("../../../share/specular_prb/", StringComparison.Ordinal))
                            probe = TrinityTexture.MetalProbe(source.Read("ik_pokemon/" + env.File.Substring(9)));
                    }
                    if (surface.Shader == "Unlit" && surface.Maps.TryGetValue("DisplacementMap", out var flow))
                        maps.Add(flow.File);
                }
            }
            for (int stance = 0; stance < 3; stance++)
            foreach (string clip in Clips)
            {
                string suffix = "_" + stance + clip + ".tranm";
                string key = stem + suffix;
                // National forms can share the base rig's motions. Some species
                // only supply the ordinary waiting animation, including in battle.
                if (baseFolder != null && !source.Has(key))
                {
                    string basis = prefix + "pokemon/data/" + baseFolder.Substring(0,6) + "/" + baseFolder + "/" + baseFolder;
                    if (source.Has(basis + suffix)) key = basis + suffix;
                    else if (clip == Clips[0])
                    {
                        string idle = "_" + stance + "0000_defaultwait01_loop.tranm";
                        key = source.Has(stem + idle) ? stem + idle : basis + idle;
                    }
                }
                Block(writer, source.Has(key) ? source.Read(key) : Array.Empty<byte>());
                // The selected motion can be the base form or default idle.
                // Visibility lives beside that motion even on unlit meshes.
                string material = Path.ChangeExtension(key,"tracm");
                Block(writer, source.Has(material) ? source.Read(material) : Array.Empty<byte>());
            }
            Block(writer, probe ?? Array.Empty<byte>());
            writer.Write(maps.Count);
            foreach (string name in maps)
            {
                var image = Resolve(name);
                writer.Write(name);
                writer.Write(image.Width);
                writer.Write(image.Height);
                Block(writer, image.Pixels);
            }
        }

        const int PackedModel = 2, Alola = 3, Bch = 4, Prism = 6, LiveAdditivePack = 7, AlolaPrograms = 8;
        static readonly int[] HandheldSlots={0,3,7,8,12,16,17,1,-1};
        // Ultra Sun's battle pack also has the eye sheet's cells in order (Sword's eye01), which the idle blink picks from:
        // half closed a third of a second in, closed after two.
        const int HandheldEyes=19;

        internal static void Prepare(AlolaArchive archive,int id,Stream output,int basis,Grade grade,
            Action<TrinityModel,Dictionary<string,TrinityTexture>,Dictionary<string,TrinityTexture>> upgrade=null)
        {
            using var zip=new DeflateStream(output,CompressionLevel.Fastest,true);
            using var writer=new BinaryWriter(zip);
            if (archive.Gen6)
            {
                writer.Write(Bch);
                byte[] raw=archive.Parts(id)[0];
                Block(writer,raw);
                var rig=AlolaModel.LoadBch(raw);
                var colors=AlolaModel.BchTextures(archive.Parts(id+2));
                var rare=AlolaModel.BchTextures(archive.Parts(id+3));
                WriteColors(writer, grade,rig,key=>colors.GetValueOrDefault(key));
                WriteColors(writer, grade,rig,key=>rare.GetValueOrDefault(key) ?? colors.GetValueOrDefault(key),true);
                var packs=archive.Parts(id+5);
                if (packs.Length==0 || packs[0].Length<8 || BitConverter.ToInt32(packs[0],0)==0) packs=archive.Parts(basis+5);
                Block(writer,packs[0]);
                return;
            }
            bool prism=grade==("usum",800,3);
            var parts=archive.Parts(id);
            var bytes=parts[0];
            var model=AlolaModel.Load(bytes);
            // Greninja takes finer textures from a later game (upgrade); its surfaces stay sheets.
            var programs=prism || upgrade!=null || parts.Length<3 ? null : UltraWeather.PrismPrograms(bytes,parts[2],textured:false);
            var images=UltraSurfaces.Textures(archive.Parts(id+1));
            var kept=programs==null ? new() : UltraSurfaces.Choose(model,programs,images.ToDictionary(t=>t.Key,t=>t.Value.format),
                AlolaModel.LayeredEyes(bytes,images.Where(t=>t.Value.format is 2 or 3 or 4).Select(t=>t.Key).ToHashSet()),
                archive.Parts(id+4).Where(c=>c.Length>=4 && BitConverter.ToInt32(c,0)==0x60000).SelectMany(c=>AlolaMotion.Sliding(c,model)).ToHashSet());
            writer.Write(prism ? Prism : kept.Count!=0 ? AlolaPrograms : Alola);
            Block(writer,bytes);
            if (!prism && kept.Count!=0)
            {
                Block(writer,parts[2]);
                var run=kept.Where(k=>k.Value==UltraSurfaces.Kind.Run).Select(k=>k.Key).ToArray();
                writer.Write(run.Length);
                foreach (string name in run) writer.Write(name);
            }
            if (prism)
            {
                if (parts.Length<3) throw new InvalidDataException("Missing Ultra Necrozma shaders");
                Block(writer,parts[2]);
                model.Prism=UltraWeather.PrismPrograms(bytes,parts[2]);
            }
            var normal=AlolaModel.Textures(archive.Parts(id+1),prism);
            var shiny=AlolaModel.Textures(archive.Parts(id+2),prism);
            // Grade each source before transfer. Grading a projected surface
            // again would apply the Alola transform to the donor's colors.
            var standardMaps = BakeColors(grade,model,key=>normal.GetValueOrDefault(key));
            var shinyMaps = BakeColors(grade,model,key=>shiny.GetValueOrDefault(key) ?? normal.GetValueOrDefault(key),true);
            upgrade?.Invoke(model,standardMaps,shinyMaps);
            // The secondary units carry incandescence, normals and coverage.
            // Never apply the HOME albedo fit to these shader inputs.
            if (prism)
                foreach (var program in model.Prism.Values)
                    foreach (var map in program.Maps.Values)
                    {
                        if (!normal.TryGetValue(map.image,out var image)) throw new InvalidDataException("Missing prism texture");
                        standardMaps[map.image]=image;
                        shinyMaps[map.image]=shiny.GetValueOrDefault(map.image,image);
                    }
            // Keep view-dependent maps outside the albedo grading and transfer.
            foreach (var surface in model.Surfaces)
            {
                var layers=surface.Value.Maps;
                if (!layers.ContainsKey("SphereMap") && grade.species!=658) continue;
                foreach (string layer in new[]{"SphereMap","NormalMap"})
                {
                    if (!layers.TryGetValue(layer,out var map) || !normal.TryGetValue(map.File,out var image)) continue;
                    if (map.File=="DummyTex.tga") continue;
                    string key=layer+":"+surface.Key;
                    if (layer=="NormalMap" && !surface.Value.Scalars.ContainsKey("NormalU")) continue;
                    TrinityTexture Convert(TrinityTexture src)=>layer=="NormalMap"
                        ? NatDexSurface.TangentMap(model,surface.Key,src) : src;
                    standardMaps[key]=Convert(image);
                    shinyMaps[key]=shiny.TryGetValue(map.File,out var alt) ? Convert(alt) : standardMaps[key];
                }
            }
            foreach (var maps in new[]{standardMaps,shinyMaps}) AlolaModel.IrisWindows(bytes,maps,key=>normal.GetValueOrDefault(key));
            if (kept.Count!=0)
            {
                var rare=UltraSurfaces.Textures(archive.Parts(id+2));
                UltraSurfaces.Store(kept,programs,standardMaps,key=>images.GetValueOrDefault(key).image);
                UltraSurfaces.Store(kept,programs,shinyMaps,key=>rare.GetValueOrDefault(key).image ?? images.GetValueOrDefault(key).image);
            }
            StoreColors(writer,model,standardMaps);
            StoreColors(writer,model,shinyMaps);
            var motions=archive.Parts(id+4);
            // Some flower colours have a distinct mesh but share all motions.
            var fallback=id==basis ? motions : archive.Parts(basis+4);
            foreach (int slot in HandheldSlots.Select(s=>s<0 ? HandheldEyes : s))
            {
                var clip=slot>=0 && slot<motions.Length ? motions[slot] : Array.Empty<byte>();
                if (clip.Length==0 && slot>=0 && slot<fallback.Length) clip=fallback[slot];
                // Eyes with a material each have a clip each.
                if (slot==HandheldEyes && clip.Length!=0)
                    clip=AlolaMotion.Join(clip,(motions.ElementAtOrDefault(slot)?.Length>0 ? motions : fallback).ElementAtOrDefault(slot+1));
                Block(writer,clip);
            }
        }

        // Fixed, per-frame and keyed shape visibility use little-endian bits.
        // Sparse values hold until the next key, including across duplicate times.
        internal static byte[] VisibilityBits(int frames,int kind,byte[] times,byte[] values)
        {
            if (frames<=0 || frames>(1<<20) || kind<1 || kind>4)
                throw new InvalidDataException("Invalid visibility track");
            var result=new byte[(frames+7)/8];
            int width=kind==3 ? 2 : 1;
            if (times.Length%width!=0) throw new InvalidDataException("Partial visibility key");
            int count=times.Length/width;
            int key=kind>=3 && count>0 ? -1 : 0;
            for (int frame=0;frame<frames;frame++)
            {
                // Dense tracks can end before the skeletal clip. The last
                // sample holds, as it does on the sparse companion tracks.
                if (kind==2) key=Math.Min(frame,values.Length*8-1);
                if (kind>=3)
                    while (key+1<count && (width==1 ? times[key+1] : BitConverter.ToUInt16(times,(key+1)*2))<=frame)
                        key++;
                if (key>=0 && key/8<values.Length && (values[key/8] & (1<<(key%8)))!=0)
                    result[frame/8]|=(byte)(1<<(frame%8));
            }
            return result;
        }

        // Model exporters pad terminal mesh indices independently of the
        // companion visibility clip (chain01 vs chain_shape1). Preserve
        // embedded digits such as the move ID and prefer literal matches.
        internal static string VisibilityKey(string name)
        {
            string key=System.Text.RegularExpressions.Regex.Replace(
                name.ToLowerInvariant(),@"^(ik_)?pm\d{4}(_\d{2}){1,2}_|skin|mesh|shape|_","");
            return System.Text.RegularExpressions.Regex.Replace(key,@"(?<!\d)0+(?=\d+$)","");
        }

        internal static void ReadVisibility(TrinityTable root,TrinityMotion motion,TrinityModel model,bool packed=false)
        {
            if (packed) GfModel.ReadTranslations(root,motion,model);
            var names=model.Parts.Select(p=>p.Shape).Where(n=>!string.IsNullOrEmpty(n)).Distinct().ToList();
            foreach (var (name,visibility) in Visibilities(root,motion.Frames,packed))
                if (names.Contains(name)) motion.Visibility[name]=visibility;
                else foreach (var other in names.Where(n=>VisibilityKey(n)==VisibilityKey(name))) motion.Visibility[other]=visibility;
        }

        /// <summary>What the clip shows and hides, by the names of its own game.</summary>
        internal static IEnumerable<(string name,byte[] bits)> Visibilities(TrinityTable root,int frames,bool packed=false)
        {
            if (packed && !root.Has(3)) yield break;
            foreach (var entry in packed ? root.Table(3).Children(0) : root.Children(1))
            {
                if (!entry.Has(0) || !packed && (!entry.Has(5) || !entry.Table(5).Has(2))) continue;
                var track=packed ? entry : entry.Table(5).Table(2);
                int kind=track.U8(packed ? 1 : 0);
                int slot=packed ? 2 : 1;
                if (kind<1 || kind>4 || kind>1 && !track.Has(slot)) continue;
                var value=track.Has(slot) ? track.Table(slot) : default;
                byte[] times=kind>=3 && value.Has(0) ? value.Elements(0,kind==3 ? 2 : 1) : Array.Empty<byte>();
                int field=kind==2 ? 0 : 1;
                byte[] bits=kind==1 ? new byte[]{(byte)(track.Has(slot) && value.U8(0)!=0 ? 1 : 0)}
                    : value.Has(field) ? value.Blob(field) : Array.Empty<byte>();
                yield return (entry.Text(0),VisibilityBits(frames,kind,times,bits));
            }
        }

        internal readonly float MotionScale = 1;
        internal readonly bool IsPackedModel;
        static readonly string[] PackedClips = {
            "ba10_waitA01", "ba01_landA01", "ba02_roar01", "ba20_buturi01", "ba21_tokusyu01",
            "ba30_damageS01", "ba41_down01", "ba10_waitB01", "eye01"
        };

        internal static void Prepare(GfPack pack,bool arceus,Stream output, Grade grade,GfPack basis=null,bool liveAdditive=false)
        {
            using var zip = new DeflateStream(output,CompressionLevel.Fastest,true);
            using var writer = new BinaryWriter(zip);
            string stem = pack.Stem;
            if (arceus)
            {
                writer.Write(Version);
                var files = new Dictionary<string,byte[]>();
                foreach (string component in Components)
                {
                    var bytes = pack.Read(stem+(component[0]=='_' ? "" : ".")+component);
                    files.Add(component,bytes);
                    Block(writer,bytes);
                }
                foreach (bool rare in new[]{false,true})
                {
                    var model = TrinityModel.Load(key=>files[rare && key=="trmtr" ? "_rare.trmtr" : key]);
                    WriteColors(writer, grade,model,pack.Texture,rare);
                }
            }
            else
            {
                // Animated layer colour cannot be flattened into albedo,
                // even when the layers share UVs. Preserve that choice for
                // the runtime mesh reader without changing legacy packs.
                writer.Write(liveAdditive ? LiveAdditivePack : PackedModel);
                byte[] bytes = pack.Read(stem+".gfbmdl");
                Block(writer,bytes);
                var model = GfModel.Load(bytes,liveAdditive:liveAdditive);
                // These maps carry shader inputs. Keep them out of HOME colour
                // fitting and share the source channels across both variants.
                var inputs=new Dictionary<string,TrinityTexture>();
                foreach (var surface in model.Surfaces)
                foreach (var channel in new[]{"NormalMap","Ambient","SphereMap","EmissionMask"})
                    if (surface.Value.Maps.TryGetValue(channel,out var map) && pack.Texture(map.File) is { } image)
                        inputs.Add(channel+":"+surface.Key,image);
                foreach (bool rare in new[]{false,true})
                {
                    TrinityTexture Resolve(string name) => rare ? pack.Texture(name+"_rare") ?? pack.Texture(name) : pack.Texture(name);
                    var colors=BakeColors(grade,model,Resolve,rare);
                    foreach (var pair in inputs) colors.Add(pair.Key,pair.Value);
                    StoreColors(writer,model,colors);
                }
            }
            for (int stance=0;stance<3;stance++)
            for (int k=0;k<Clips.Length;k++)
            {
                string file = arceus ? stem+"_"+stance+Clips[k]+".tranm" : stem+"_"+PackedClips[k]+".gfbanm";
                var selected=pack;
                if (!pack.Has(file) && basis!=null && basis.Has(basis.Stem+file.Substring(stem.Length)))
                {
                    selected=basis;
                    file=basis.Stem+file.Substring(stem.Length);
                }
                if (arceus && k==0 && !selected.Has(file))
                {
                    string suffix="_"+stance+"0000_defaultwait01_loop.tranm";
                    selected=pack.Has(stem+suffix) ? pack : basis ?? pack;
                    file=selected.Stem+suffix;
                }
                bool found=(arceus || stance==0) && selected.Has(file);
                Block(writer,found ? selected.Read(file) : Array.Empty<byte>());
                if (arceus)
                {
                    string material=Path.ChangeExtension(file,"tracm");
                    Block(writer,found && selected.Has(material) ? selected.Read(material) : Array.Empty<byte>());
                }
            }
            if (arceus)
            {
                Block(writer,Array.Empty<byte>());
                writer.Write(0);
            }
        }

        internal static void WriteField(Stream output,byte[][] clips,bool alola,byte[][] materials,bool packed)
        {
            using var zip=new DeflateStream(output,CompressionLevel.Fastest,true);
            using var writer=new BinaryWriter(zip);
            // Tags 0 and 1 retain the old skeletal-only layout. Tag 2 has
            // paired tracks and tag 3 carries visibility in the motion itself.
            bool paired=!alola && materials.Any(m=>m!=null && m.Length>0);
            writer.Write((byte)(packed ? 3 : paired ? 2 : alola ? 1 : 0));
            for (int i=0;i<clips.Length;i++)
            {
                Block(writer,clips[i] ?? Array.Empty<byte>());
                if (paired) Block(writer,materials[i] ?? Array.Empty<byte>());
            }
        }

        internal static TrinityMotion[] ReadField(Stream input,TrinityModel model)
        {
            using var zip=new DeflateStream(input,CompressionMode.Decompress,true);
            using var reader=new BinaryReader(zip);
            int format=reader.ReadByte();
            if (format>3) throw new InvalidDataException("Unknown field clip format");
            var clips=new TrinityMotion[3];
            for (int i=0;i<clips.Length;i++)
            {
                var bytes=Block(reader,16<<20);
                var material=format==2 ? Block(reader,16<<20) : Array.Empty<byte>();
                if (bytes.Length==0) continue;
                var motion=format==1 ? AlolaMotion.Read(bytes,model) : new TrinityMotion(bytes);
                if (format==3) ReadVisibility(new TrinityTable(bytes),motion,model,true);
                if (material.Length>0) ReadVisibility(new TrinityTable(material),motion,model);
                if (motion.Bones.Count>0) clips[i]=motion;
            }
            return clips;
        }

        // Optional local supplement for a missing named role. Preserve the
        // donor key timing, including sparse keys, and translate its rest pose
        // only when loading onto the destination skeleton.
        internal readonly Dictionary<Role,TrinityMotion> MoveMotions = new();
        internal readonly Dictionary<Role,MaterialClip> MoveLighting = new();

        internal void AddMotions(Stream input,bool battleMove=false) =>
            AddMotions(input,battleMove ? MoveMotions : Motions,battleMove ? MoveLighting : Lighting,battleMove);

        internal void AddMotions(Stream input,Dictionary<Role,TrinityMotion> motions,Dictionary<Role,MaterialClip> lighting,bool battleMove)
        {
            using var reader=new BinaryReader(input,System.Text.Encoding.UTF8,true);
            int count=reader.ReadByte();
            int limit=battleMove ? (int)Role.DownEnd+1 : Clips.Length;
            if (count>limit) throw new InvalidDataException("Too many supplemental motions");
            for (int i=0;i<count;i++)
            {
                var role=(Role)reader.ReadByte();
                if (role==Role.Signature || (uint)role>=limit)
                    throw new InvalidDataException("Unknown supplemental motion");
                var source=new TrinityModel();
                source.Skeleton(new TrinityTable(Block(reader,4<<20)));
                var motion=new TrinityMotion(Block(reader,16<<20));
                motion.Retarget(source,Model,MotionScale);
                byte[] material=Block(reader,16<<20);
                if (motion.Bones.Count==0 || motions.ContainsKey(role)) continue;
                if (material.Length!=0)
                {
                    ReadVisibility(new TrinityTable(material),motion,Model);
                    lighting[role]=new MaterialClip(material);
                }
                motions.Add(role,motion);
            }
        }

        internal static void WriteMotions(Stream output,List<(Role role,byte[] rig,byte[] clip,byte[] material)> entries)
        {
            using var writer=new BinaryWriter(output,System.Text.Encoding.UTF8,true);
            writer.Write(checked((byte)entries.Count));
            foreach (var entry in entries)
            {
                writer.Write((byte)entry.role);
                Block(writer,entry.rig);
                Block(writer,entry.clip);
                Block(writer,entry.material);
            }
        }

        /// <summary>Whether a stored model came from Sun/Moon or Ultra Sun/Moon (its first bytes say so).</summary>
        internal static bool FromHandheld(Stream input)
        {
            using var zip = new DeflateStream(input, CompressionMode.Decompress, true);
            using var reader = new BinaryReader(zip);
            return reader.ReadInt32() is Alola or AlolaPrograms;
        }

        /// <summary>A 3DS game's model: its eyes are painted on sheets with the skin around them, whatever their meshes are named.</summary>
        internal readonly bool Handheld;

        internal TrinityBattleModel(Stream input, bool rare, int stance)
        {
            using var zip = new DeflateStream(input, CompressionMode.Decompress, true);
            using var reader = new BinaryReader(zip);
            int version = reader.ReadInt32();
            bool prism=version==Prism;
            if (prism) version=Alola;
            bool programs=version==AlolaPrograms;
            if (programs) version=Alola;
            bool liveAdditive=version==LiveAdditivePack;
            if (liveAdditive) version=PackedModel;
            IsPackedModel=version==PackedModel;
            Handheld=version is Alola or Bch;
            if (version==Alola || version==Bch || version==PackedModel)
            {
                var mesh=Block(reader,32 << 20);
                Model = version==Bch ? AlolaModel.LoadBch(mesh) : version==Alola ? AlolaModel.Load(mesh) : GfModel.Load(mesh,liveAdditive:liveAdditive);
                if (prism) Model.Prism=UltraWeather.PrismPrograms(mesh,Block(reader,4<<20));
                if (programs)
                {
                    var all=UltraWeather.PrismPrograms(mesh,Block(reader,4<<20),textured:false);
                    int kept=reader.ReadInt32();
                    if ((uint)kept>256) throw new InvalidDataException("Too many surface programs");
                    Model.Programs=new();
                    for (int i=0;i<kept;i++)
                    {
                        string name=reader.ReadString();
                        Model.Programs[name]=all.TryGetValue(name,out var program) ? program : throw new InvalidDataException("Missing surface program");
                    }
                    UltraSurfaces.Arrange(Model,mesh);
                }
                MotionScale = .01f; // GF skeletal translations are in centimetres.
            }
            else
            {
                if (version != 1 && version != Version) throw new InvalidDataException("Unknown model revision");
                var files = new Dictionary<string,byte[]>();
                foreach (string component in Components) files.Add(component, Block(reader, 32 << 20));
                Model = TrinityModel.Load(key => files[rare && key == "trmtr" ? "_rare.trmtr" : key]);
            }
            for (int variant = 0; variant < 2; variant++)
            {
                int count = reader.ReadInt32();
                if ((uint)count > 1024) throw new InvalidDataException("Too many surfaces");
                for (int i = 0; i < count; i++)
                {
                    string name = reader.ReadString();
                    int w = reader.ReadInt32();
                    if (w == 0) continue;
                    int h = reader.ReadInt32();
                    if (w < 1 || h < 1 || w > 8192 || h > 8192) throw new InvalidDataException("Bad color map");
                    byte[] rgba = Block(reader, w*h*4);
                    if (rgba.Length != w*h*4) throw new InvalidDataException("Bad color data");
                    if (rare == (variant == 1)) Colors.Add(name, new TrinityTexture(w,h,rgba));
                }
            }
            if (version==Alola)
            {
                UltraSurfaces.Unplace(Model,Colors);
                AlolaModel.LayerEyes(Model,Colors);
            }
            if (version==Bch)
            {
                var tracks=BchMotion.Read(Block(reader,16<<20),Model,HandheldSlots);
                for (int k=0;k<HandheldSlots.Length;k++)
                    if (tracks.TryGetValue(HandheldSlots[k],out var clip)) Motions[(Role)k]=clip;
            }
            else
            for (int mode = 0; mode < (version==Alola ? 1 : 3); mode++)
            for (int k = 0; k < Clips.Length; k++)
            {
                var bytes = Block(reader, 16 << 20);
                var role = (Role)k;
                byte[] material = version == Version ? Block(reader, 16 << 20) : Array.Empty<byte>();
                if (bytes.Length != 0 && (mode == stance || !Motions.ContainsKey(role)))
                {
                    Motions[role] = version==Alola ? AlolaMotion.Read(bytes,Model) : new TrinityMotion(bytes);
                    if (version==Alola && role==Role.Eyes) AlolaMotion.Companion(bytes,Model,Motions[role]);
                    if (version==PackedModel) ReadVisibility(new TrinityTable(bytes),Motions[role],Model,true);
                    Lighting.Remove(role);
                    if (material.Length != 0)
                    {
                        Lighting[role] = new MaterialClip(material);
                        ReadVisibility(new TrinityTable(material),Motions[role],Model);
                    }
                }
            }
            Probe = version == Version ? Block(reader, 384) : Array.Empty<byte>();
            if (Probe.Length != 0 && Probe.Length != 384) throw new InvalidDataException("Bad reflection probe");
            int maps = version == Version ? reader.ReadInt32() : 0;
            if ((uint)maps > 1024) throw new InvalidDataException("Too many effect maps");
            for (int i = 0; i < maps; i++)
            {
                string name = reader.ReadString();
                int w = reader.ReadInt32(), h = reader.ReadInt32();
                if (w < 1 || h < 1 || w > 8192 || h > 8192) throw new InvalidDataException("Bad effect map");
                var pixels = Block(reader, w*h*4);
                if (pixels.Length != w*h*4) throw new InvalidDataException("Bad effect data");
                Effects.Add(name, new TrinityTexture(w,h,pixels));
            }
            if (!Motions.ContainsKey(Role.Wait)) throw new InvalidDataException("No battle idle");
        }
    }
}
