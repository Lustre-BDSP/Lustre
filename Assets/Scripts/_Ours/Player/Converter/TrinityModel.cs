// PC platform layer: shared Trinity model reader.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PcConvert
{
    internal sealed class TrinityModel
    {
        internal sealed class Bone
        {
            public string Name;
            public int Parent;
            public byte Billboard;
            public double[] Translation, Rotation, Scale, Euler;
        }
        internal sealed class Part
        {
            public string Shape, Material;
            public float[] Position, Normal, Tangent, UV, DetailUV, IrisUV, SecondUV, Weights, VertexColors;
            public int[] Joints, Indices;
        }
        internal Dictionary<string,UltraWeather.WaterProgram> Prism;
        /// <summary>Ultra Sun: the surfaces that draw with their own program (UltraSurfaces).</summary>
        internal Dictionary<string,UltraWeather.WaterProgram> Programs;
        public readonly List<Bone> Bones = new List<Bone>();
        public readonly List<Part> Parts = new List<Part>();
        /// <summary>BDSP's own models: the shapes their clips show and hide (Starly's folded wings), and what another game calls
        /// each where that is no spelling of its name (ShapeSwitches).</summary>
        internal readonly Dictionary<string,string> Switches = new(StringComparer.Ordinal);
        readonly Dictionary<int,int> joints = new Dictionary<int,int>();
        internal enum Address { Repeat, Mirror, Clamp }
        internal sealed class Surface
        {
            public string Shader;
            public int? EnableJewel;
            public float[] ColorTransform;
            // GF (Ultra Sun) texture units after the first: their rest UV transforms by unit.
            public readonly Dictionary<int, float[]> UnitTransforms = new();
            public string[] IrisSources;
            public bool InnerLight => Shader is "InsideEmissionParallax" or "InsideEmissionParallaxTransparent";
            public bool Transparent => Shader is "Transparent" or "IkCharacterTransparent" or "InsideEmissionParallaxTransparent";
            // Violet's move rim is part of deferred lighting. A transparent
            // overlay or unlit effect sheet has no lit surface to replace.
            public bool MoveRim => !Transparent && Shader is not ("Unlit" or "Effect");
            // Drawn at its own colour, without light.
            public bool SelfLit => Shader=="Unlit" && Scalars.TryGetValue("EmissionIntensity",out float intensity) && intensity>0;
            public bool Screen => Shader=="Unlit" && !Maps.ContainsKey("BaseColorMap") && Maps.ContainsKey("OpacityMap");
            // A display is composited over the goggle lens, even where
            // the lens mask is fully opaque. Reserve 3005-6 for its highlights.
            public int OverlayQueue => Screen ? 3007 : Transparent ? 3004 : 3001;
            public bool Flipbook;
            // Sword/Shield: drawn over what is behind it by its alpha, with or without writing depth.
            public bool Blend, NoDepth;
            public readonly Dictionary<string, (string File, Address U, Address V)> Maps = new();
            public readonly Dictionary<string, float> Scalars = new();
            public readonly Dictionary<string, double[]> Colors = new();

            /// <summary>Whether the eye has one lid picture, an upper or a lower one, and the names of its picture, colour and place.</summary>
            internal bool OneLid(out string slot,out string tint,out string place)
            {
                bool upper=Maps.ContainsKey("UpperEyelidColorMap");
                (slot,tint,place)=upper ? ("UpperEyelidColorMap","BaseColorLayer7","UVScaleOffset3") : ("LowerEyelidColorMap","BaseColorLayer8","UVScaleOffset4");
                return upper!=Maps.ContainsKey("LowerEyelidColorMap");
            }
        }
        public readonly Dictionary<string, Surface> Surfaces = new();
        readonly Dictionary<string,double[]> transforms = new Dictionary<string,double[]>();

        public static Dictionary<(int, int), string> Catalog(TrinityArchive archive, string prefix = "ik_")
        {
            // Catalog keys and folder numbers are both internal identifiers. Only
            // the personal table relates the catalog keys to National Dex numbers.
            var personal = new TrinityTable(archive.Read("avalon/data/personal_array.bin"));
            var numbers = new Dictionary<int,int>();
            foreach (var r in personal.Children(0))
                if (r.U16(0, 4) != 0) numbers[r.U16(0)] = r.U16(0, 4);
            var catalog = new TrinityTable(archive.Read(prefix + "pokemon/catalog/catalog/poke_resource_table.trpmcatalog"));
            var folders = new Dictionary<(int,int),string>();
            var pattern = new Regex(@"/(pm[0-9]{4}_[0-9]{2}_[0-9]{2})/(?:mdl/)?[^/]*$");
            foreach (var entry in catalog.Children(1))
            {
                if (!entry.Has(0)) continue;
                var key = entry.Table(0);
                if (!numbers.TryGetValue(key.U16(0), out int national)) continue;
                var match = pattern.Match(entry.Text(1));
                if (match.Success) SexLooks.Add(folders,national,key.U16(1),key.U8(2),match.Groups[1].Value);
            }
            return folders;
        }

        public static TrinityModel Load(TrinityArchive archive, string folder)
        {
            string stem = $"ik_pokemon/data/{folder.Substring(0,6)}/{folder}/{folder}.";
            return Load(ext => archive.Read(stem + ext));
        }

        public static TrinityModel Load(Func<string,byte[]> fetch, bool tangents=false)
        {
            TrinityTable Read(string ext) => new TrinityTable(fetch(ext));
            var model = new TrinityModel();
            model.Skeleton(Read("trskl"));
            model.Materials(Read("trmtr"));
            model.Geometry(Read("trmsh"), Read("trmbf"), tangents);
            foreach (var item in model.Surfaces)
            {
                if (item.Key.IndexOf("eye",StringComparison.OrdinalIgnoreCase)<0) continue;
                float x=float.PositiveInfinity,y=x,u=float.NegativeInfinity,v=u;
                foreach (var part in model.Parts)
                    if (part.Material==item.Key)
                        foreach (int index in part.Indices)
                        {
                            x=Math.Min(x,part.UV[2*index]); y=Math.Min(y,part.UV[2*index+1]);
                            u=Math.Max(u,part.UV[2*index]); v=Math.Max(v,part.UV[2*index+1]);
                        }
                item.Value.Flipbook=x<=u && u-x<=.51f && v-y<=.26f && u<=.51f && v<=.26f;
            }
            return model;
        }

        // Violet and Z-A keep some per-form layer colours in the .trmmt, not in the .trmtr: a "color" material animation
        // with one key per form, sampled by the game at the form (Ogerpon's masks recolour its coat and its club,
        // Squawkabilly's plumages, Minior's cores). The .trmtr holds frame 0. Minior's cores share a folder whose keys
        // run 0-6. Alcremie's frames are its seven sweets (the sweet and the eyes take its colour), not its creams:
        // every cream is shown with the strawberry, frame 0.
        internal static double FormFrame(int species, int look) => species switch
        {
            869 => 0,
            774 => look % 7,
            _ => SexLooks.Form(look)
        };

        // Write the set's colour animation, sampled at the frame, over the .trmtr's own values (a copy). The set is the
        // first named set or set_<sweet> (Alcremie). The values go to the material, so a part the animation leaves out
        // takes them too: Violet leaves Squawkabilly's lower eyelids out (a green lid on a blue bird), Z-A animates
        // them. Animated parts of one material that disagree are a converter bug: the import stops.
        internal static byte[] FormColors(byte[] trmtr, byte[] trmmt, string set, double frame,
            IEnumerable<(string shape, string material)> parts)
        {
            var sampled = new Dictionary<(string shape, string material), Dictionary<string, double[]>>();
            foreach (var entry in new TrinityTable(trmmt).Children(2))
            {
                string name = entry.Text(0);
                if (name != set && !name.StartsWith(set + "_", StringComparison.Ordinal)) continue;
                foreach (var animation in entry.Children(3))
                {
                    if (animation.Text(0) != "color" || !animation.Has(4)) continue;
                    var root = new TrinityTable(animation.Table(4).Blob(0));
                    foreach (var track in root.Children(1))
                    {
                        if (!track.Has(4)) continue;
                        foreach (var material in track.Table(4).Children(2))
                        foreach (var param in material.Children(2))
                        {
                            if (!param.Has(1)) continue;
                            var curves = param.Table(1);
                            var value = new double[4];
                            for (int c = 0; c < 4; c++)
                                value[c] = curves.Has(c) ? Sample(curves.Table(c), frame, c == 3 ? 1 : 0) : c == 3 ? 1 : 0;
                            var key = (track.Text(0), material.Text(0));
                            if (!sampled.TryGetValue(key, out var values)) sampled[key] = values = new Dictionary<string, double[]>();
                            values[param.Text(0)] = value;
                        }
                    }
                }
                break;
            }
            if (sampled.Count == 0) return trmtr;
            static bool Same(string shape, string track) => track == shape || track == shape + "_shape";
            var patch = new Dictionary<string, Dictionary<string, double[]>>();
            foreach (var group in parts.Distinct().GroupBy(p => p.material))
            {
                var tracks = group.Select(p => sampled.FirstOrDefault(s => s.Key.material == group.Key && Same(p.shape, s.Key.shape)).Value)
                    .Where(t => t != null).ToList();
                if (tracks.Count == 0) continue;
                if (tracks.Any(t => !t.Keys.ToHashSet().SetEquals(tracks[0].Keys) ||
                        t.Any(v => !v.Value.SequenceEqual(tracks[0][v.Key]))))
                    throw new InvalidDataException("Material " + group.Key + " is animated differently on its parts");
                patch[group.Key] = tracks[0];
            }
            var bytes = (byte[])trmtr.Clone();
            foreach (var material in new TrinityTable(bytes).Children(1))
            {
                if (!patch.TryGetValue(material.Text(0), out var values)) continue;
                foreach (var vector in material.Children(7))
                    if (vector.Has(1) && values.TryGetValue(vector.Text(0), out var v))
                        for (int c = 0; c < 4; c++) BitConverter.TryWriteBytes(bytes.AsSpan(vector.Offset(1) + 4 * c), (float)v[c]);
                foreach (var scalar in material.Children(4))
                {
                    if (!values.TryGetValue(scalar.Text(0), out var v)) continue;
                    // (none of Violet's and Z-A's animated scalars leaves its stored value out; one that did would need a new table)
                    if (scalar.Has(1)) BitConverter.TryWriteBytes(bytes.AsSpan(scalar.Offset(1)), (float)v[0]);
                    else if ((float)v[0] != 0) throw new InvalidDataException("Animated scalar " + scalar.Text(0) + " has no stored value");
                }
            }
            return bytes;
        }

        // Keys: 0 frame (absent = 0), 1 value. Linear between keys, held past the last.
        static double Sample(TrinityTable curve, double frame, double fallback)
        {
            var keys = curve.Children(0).Select(k => (t: k.Floats(0, 1)[0], v: k.Floats(1, 1)[0])).OrderBy(k => k.t).ToList();
            if (keys.Count == 0) return fallback;
            if (frame <= keys[0].t) return keys[0].v;
            for (int i = 1; i < keys.Count; i++)
                if (frame <= keys[i].t)
                    return keys[i-1].v + (keys[i].v - keys[i-1].v) * (frame - keys[i-1].t) / Math.Max(keys[i].t - keys[i-1].t, 1e-9);
            return keys[^1].v;
        }

        internal static double[] Rotation(double[] r)
        {
            double x = r[0] / 2, y = r[1] / 2, z = r[2] / 2;
            double a = Math.Sin(x), b = Math.Sin(y), c = Math.Sin(z);
            double u = Math.Cos(x), v = Math.Cos(y), w = Math.Cos(z);
            return new[] { a*v*w-u*b*c, u*b*w+a*v*c, u*v*c-a*b*w, u*v*w+a*b*c };
        }

        internal void Skeleton(TrinityTable data)
        {
            int n = data.Count(1);
            foreach (var node in data.Children(1))
            {
                int joint = node.Int(5, -1);
                if (joint >= 0) joints[joint] = Bones.Count;
                int parent = node.Int(4, -1);
                var bone = new Bone { Name = node.Text(0), Parent = parent >= 0 && parent < n ? parent : -1 };
                if (node.Has(1))
                {
                    var pose = node.Table(1);
                    bone.Scale = pose.Floats(0, 3, 1);
                    bone.Rotation = Rotation(pose.Floats(1, 3));
                    bone.Translation = pose.Floats(2, 3);
                    for (int i = 0; i < 3; i++) bone.Translation[i] *= 100;
                }
                else
                {
                    bone.Scale = new[] { 1d, 1d, 1d };
                    bone.Rotation = new[] { 0d, 0d, 0d, 1d };
                    bone.Translation = new double[3];
                }
                Bones.Add(bone);
            }
        }

        void Materials(TrinityTable data)
        {
            // Trinity uses value 6 for mirror addressing on half-width body textures.
            // Repeating those UVs paints the opposite side of the atlas onto the model.
            Address Wrap(int value) => value == 6 ? Address.Mirror :
                value == 0 || value == 1 ? Address.Repeat : Address.Clamp;
            foreach (var material in data.Children(1))
            {
                var surface = new Surface();
                string name = material.Text(0);
                Surfaces[name] = surface;
                foreach (var flag in material.Children(9))
                    if (flag.Text(0)=="EnableJewel") surface.EnableJewel=flag.Int(1);
                if (material.Has(1) && material.Count(1) > 0) surface.Shader = material.Child(1, 0).Text(0);
                int count = material.Has(3) ? material.Count(3) : 0;
                foreach (var slot in material.Children(2))
                {
                    int index = slot.Int(2);
                    Address u = Address.Repeat, v = Address.Repeat;
                    if ((uint)index < count)
                    {
                        var sampler = material.Child(3, index);
                        u = Wrap(sampler.Int(9));
                        v = Wrap(sampler.Int(10));
                    }
                    surface.Maps[slot.Text(0)] = (slot.Text(1), u, v);
                }
                if (material.Has(4))
                    foreach (var scalar in material.Children(4))
                        surface.Scalars[scalar.Text(0)] = BitConverter.Int32BitsToSingle(scalar.Int(1));
                foreach (var vector in material.Children(7))
                {
                    if (!vector.Has(1)) continue;
                    string key = vector.Text(0);
                    var components = vector.Floats(1, 4);
                    surface.Colors[key] = components;
                    if (key == "UVScaleOffset") transforms[name] = components;
                }
            }
        }

        internal static float Half(ushort value)
        {
            int sign = (value & 32768) << 16, exponent = (value >> 10) & 31, fraction = value & 1023;
            if (exponent == 0) return (sign == 0 ? fraction : -1f * fraction) / 16777216f;
            int power = exponent == 31 ? 255 : exponent + 112;
            return BitConverter.Int32BitsToSingle(sign | (power << 23) | (fraction << 13));
        }

        static float Component(byte[] data, int p, int format, int k) => format switch
        {
            51 or 48 or 53 => BitConverter.ToSingle(data, p + k * 4),
            43 or 41 => Half(BitConverter.ToUInt16(data, p + k * 2)),
            22 => data[p + k],
            39 => BitConverter.ToUInt16(data, p + k * 2) / 65535f,
            _ => throw new InvalidDataException("Unknown vertex format " + format)
        };
        void Geometry(TrinityTable mesh, TrinityTable buffers, bool tangents)
        {
            int count = mesh.Count(1);
            bool effect = false;
            foreach (var surface in Surfaces.Values) effect |= surface.Shader == "Effect";
            if (buffers.Count(1) != count) throw new InvalidDataException("Inconsistent shape count");
            for (int i = 0; i < count; i++)
            {
                var shape = mesh.Child(1, i);
                var buffer = buffers.Child(1, i);
                var layout = shape.Child(3, 0);
                int stride = layout.Child(1, 0).Int(0);
                byte[] vertices = buffer.Child(1, 0).Blob(0), triangles = buffer.Child(0, 0).Blob(0);
                if (stride <= 0 || vertices.Length % stride != 0) throw new InvalidDataException("Invalid stride");
                int n = vertices.Length / stride;
                var pos = new float[checked(3*n)];
                var normal = new float[3*n];
                var uv = new float[2*n];
                float[] detail = null, tangent = null;
                var bones = new int[checked(4*n)];
                var weights = new float[4*n];
                foreach (var attr in layout.Children(0))
                {
                    int layer = attr.Int(2);
                    if (layer != 0 && (layer != 1 || attr.Int(1) != 6)) continue;
                    if (layer == 1) detail = new float[2*n];
                    int kind = attr.Int(1), fmt = attr.Int(3), offset = attr.Int(4);
                    // Preserve authored tangent handedness for normal-mapped ball props too.
                    if (kind == 3 && !effect && !tangents) continue;
                    if (kind==3 && fmt==43) tangent=new float[4*n];
                    int size = kind switch { 1 or 2 => 3, 3 when fmt==43 => 4, 6 => 2, 7 or 8 => 4, _ => 0 };
                    if (size == 0) continue;
                    int bytes = fmt switch { 22 => 1, 39 or 41 or 43 => 2, _ => 4 };
                    if (offset < 0 || offset > stride - size * bytes) throw new InvalidDataException("Invalid vertex attribute");
                    for (int v = 0; v < n; v++)
                    for (int k = 0; k < size; k++)
                    {
                        float x = Component(vertices, v*stride + offset, fmt, k);
                        int dst = v*size + k;
                        switch (kind)
                        {
                            case 1: pos[dst] = x * 100; break;
                            case 2: normal[dst] = x; break;
                            case 3: tangent[dst]=x; break;
                            case 6: (layer == 0 ? uv : detail)[dst] = x; break;
                            case 7: joints.TryGetValue((int)x, out bones[dst]); break;
                            case 8: weights[dst] = x; break;
                        }
                    }
                }
                for (int j = 0; j < weights.Length; j += 4)
                {
                    float total = Math.Max(1e-9f, weights[j]+weights[j+1]+weights[j+2]+weights[j+3]);
                    for (int k = j; k < j+4; k++) weights[k] /= total;
                }
                int width = shape.Int(2) == 1 ? 2 : 4;
                foreach (var range in shape.Children(4))
                {
                    int start = range.Int(1), length = range.Int(0);
                    if (start < 0 || length < 0 || start > triangles.Length / width - length || length % 3 != 0)
                        throw new InvalidDataException("Invalid triangle range");
                    var indices = new int[length];
                    for (int k = 0; k < length; k++)
                    {
                        int p = (start + k) * width;
                        int index = width == 2 ? BitConverter.ToUInt16(triangles, p) : BitConverter.ToInt32(triangles, p);
                        if ((uint)index >= n) throw new InvalidDataException("Invalid vertex index");
                        indices[k] = index;
                    }
                    string name = range.Text(3);
                    // The game's own programs sample at (uv - offset) * scale.
                    transforms.TryGetValue(name, out var tr);
                    float[] mapped = new float[uv.Length];
                    for (int k = 0; k < mapped.Length; k++)
                    {
                        int axis = k % 2;
                        double x = tr == null ? uv[k] : (uv[k]-tr[axis+2])*tr[axis];
                        mapped[k] = (float)(axis == 0 ? x : 1-x);
                    }
                    Parts.Add(new Part { Shape = shape.Text(12), Material = name, Position = pos, Normal = normal,
                        UV = mapped, Tangent = tangent, DetailUV = detail, Joints = bones, Weights = weights, Indices = indices });
                }
            }
        }
    }
}
