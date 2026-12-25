// PC platform layer: local particle texture and geometry banks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PcConvert
{
    internal sealed partial class TrinityParticles
    {
        // Each embedded resource uses pointers relative to its own file header.
        // Check the bank limit before following any pointer into the container.
        sealed class Bank
        {
            readonly byte[] data;
            public readonly int Start, End;

            public Bank(TrinityParticles archive, int section, string signature)
            {
                data = archive.bytes;
                Start = archive.Relative(section, 0x14);
                End = checked(Start + BitConverter.ToInt32(data, section + 4));
                if (End > data.Length || End < Start + 4 || archive.Tag(Start) != signature)
                    throw new InvalidDataException("Invalid particle bank header");
            }

            public int Check(int offset, int length)
            {
                if (offset < Start || length < 0 || offset > End - length)
                    throw new InvalidDataException("Particle bank offset outside resource");
                return offset;
            }

            public int Int(int p) => BitConverter.ToInt32(data, Check(p, 4));
            public int Short(int p) => BitConverter.ToUInt16(data, Check(p, 2));
            public int Pointer(int p) => Check(checked(Start + (int)BitConverter.ToUInt64(data, Check(p, 8))), 0);
            public string Name(int p)
            {
                int count = Short(p);
                return Encoding.UTF8.GetString(data, Check(p + 2, count), count);
            }
        }

        // VFXB stores variation numbers on emitters. BNSH pointers are
        // relative to the nested file, even for the reflection dictionaries.
        internal sealed class ShaderStage
        {
            public byte[] Code, Constants;
            // Generated quads use vec4 life and birth attributes at 0 and 1.
            // Position and normal on a Unity mesh only have three components.
            // Thirteen source attributes must fit twelve Unity channels.
            // Carry RGB8 in UV.z (all 24 bits fit an IEEE float) and alpha
            // in scale.w. Keep all three animated birth rows in UV streams.
            public int PackedScale => Inputs.Count==13 &&
                Inputs.TryGetValue("sysTexCoordAttr",out int uv) && uv==1 &&
                Inputs.TryGetValue("sysVertexColor0Attr",out int color) && color==3 &&
                Inputs.TryGetValue("sysScaleAttr",out int scale) &&
                Inputs.TryGetValue("sysEmtMat2Attr",out int last) &&
                (last==12 && (scale==7 || scale==6) || last==13 && scale==6 && !Inputs.ContainsValue(2)) ? scale : -1;

            public int Channel(int location)
            {
                int packed=PackedScale;
                if (packed>=0)
                {
                    if (location==3) return -1;
                    if (location==packed) return 3;
                    // Rock hitparts keep the normal at 2 but put scale at 6.
                    // The reflected matrix location distinguishes both layouts.
                    if (location==Inputs["sysEmtMat2Attr"]) return packed;
                }
                if (Inputs.ContainsKey("gl_VertexID")) return location+2;
                // Stripe vertices pack signed width and distance in W.
                if (Inputs.ContainsKey("sysEmitterPluginAttr0")) return location+4;
                // Some SV meshes omit the normal at location 2 but still
                // export a four-component matrix row at location 12.
                // Route that vec4 through the unused tangent slot.
                bool open=!Inputs.ContainsValue(2);
                if (open && location==12) return 2;
                // A mesh carries two UV sets in the one input at location 1,
                // and Unity's normal channel there drops the last number: the
                // second set's V. The light behind the Terastal crystal reads
                // its fade to black from it, Syrup Bomb's ring and Tera Blast's
                // glows their edges, and each filled its whole mesh with light.
                // It takes the tangent. The normal, or the start angles where
                // the last matrix row needs that slot, fits in the normal's.
                if (Inputs.TryGetValue("sysTexCoordAttr",out int uv) && uv==1)
                {
                    int free=!open ? Inputs.TryGetValue("sysNormalAttr",out int normal) && normal==2 ? 2 : -1
                        : !Inputs.ContainsValue(12) ? 2 : Inputs.TryGetValue("sysInitRotateAttr",out int turn) && turn>2 ? turn : -1;
                    if (free>0 && location==uv) return free;
                    if (free>0 && location==free) return uv;
                }
                return location;
            }
            // Billboards carry local position and lifetime in the tangent.
            // Mesh streaks keep their geometry and use a four-component UV.
            public (int position,int delta) MotionChannels(bool positionOnly=false)
            {
                if (!Inputs.TryGetValue("sysLocalPosAttr",out int pos) ||
                    !Inputs.TryGetValue("sysLocalDiffAttr",out int diff) && !positionOnly)
                    throw new InvalidDataException("Incomplete particle motion inputs");
                int p=Channel(pos), d=positionOnly ? -1 : Channel(diff);
                if (p<2 || p>=12 || !positionOnly && (d<4 || d>=12 || p==d))
                    throw new InvalidDataException("Unexpected particle motion channels");
                return (p,d);
            }
            // A plugin block alone does not identify a history strip.
            // Other plugins use different vertex layouts and parameters.
            internal bool ExplicitStripeDirection => Inputs.ContainsKey("sysEmitterPluginAttr4");

            internal void CheckMoveLayout(StripeProfile stripe,bool cameraBox=false)
            {
                int used=0;
                bool strip=Inputs.ContainsKey("sysEmitterPluginAttr0");
                foreach (var input in Inputs)
                {
                    if (input.Value<0) continue;
                    int channel=Channel(input.Value);
                    if (channel==-1 && PackedScale>=0) continue;
                    if ((uint)channel>=12 || (used & (1<<channel))!=0)
                        throw new InvalidDataException("Invalid particle vertex layout");
                    used|=1<<channel;
                }
                if (strip!=(stripe!=null) || (strip && cameraBox) || (strip || cameraBox)!=Buffers.ContainsKey("sysEmitterPluginUniformBlock"))
                    throw new InvalidDataException("Unmatched move particle plugin");
                if (!strip) return;
                int count=stripe.Extended ? 4 : 3;
                if (used!=((1<<count)-1)<<4) throw new InvalidDataException("Invalid stripe channels");
                // Mortal Spin omits attribute 2. Its UV and direction
                // occupy the last two contiguous input locations.
                if (ExplicitStripeDirection && !stripe.Extended)
                    throw new InvalidDataException("Unexpected direction on a basic stripe");
                for (int i=0;i<count;i++)
                {
                    int semantic=ExplicitStripeDirection && i>=2 ? i+1 : i;
                    if (!Inputs.TryGetValue("sysEmitterPluginAttr"+semantic,out int location) || location!=i)
                        throw new InvalidDataException("Invalid stripe attribute order");
                }
            }

            public readonly Dictionary<string,int> Inputs=new(), Samplers=new(), Buffers=new();

            // Violet's volume decals recover world position from camera depth,
            // reject points outside the projector, then reject up to eight
            // stencil classes (CSDP rows 10 and 11). Only a complete exclusion
            // of the foreground classes can draw against the terrain alone.
            internal bool FieldDecal(ReadOnlySpan<byte> custom)
            {
                if (custom.Length<192 || !Samplers.TryGetValue("Stencil",out int stencil) || stencil!=28 ||
                    !Samplers.TryGetValue("sysDepthBufferTexture",out int depth) || depth!=4 ||
                    Samplers.ContainsKey("sysFrameBufferTexture")) return false;
                int mask=0;
                for (int i=160;i<192;i+=4)
                {
                    float value=BitConverter.ToSingle(custom.Slice(i,4));
                    if (value==-2) continue;
                    if (!(value>=4 && value<=7) || value!=(int)value) return false;
                    mask|=1<<(int)value;
                }
                return mask==0xf0;
            }

            // Instanced draws (Lustre): a mesh particle's inputs other than its mesh's own (position, normal, UV,
            // vertex colour) hold one value per particle. Their locations in order, the order of each instance's
            // rows in InstanceBuffer; empty when the program cannot draw instanced (packed scale, generated quads,
            // stripes, no mesh position).
            internal static readonly string[] MeshInputs={"sysPosAttr","sysNormalAttr","sysTexCoordAttr","sysVertexColor0Attr"};
            public int[] InstanceInputs => PackedScale>=0 || Inputs.ContainsKey("gl_VertexID") || Inputs.ContainsKey("sysEmitterPluginAttr0") ||
                !Inputs.TryGetValue("sysPosAttr",out int position) || position<0 ? Array.Empty<int>() :
                Inputs.Where(p=>p.Value>=0 && Array.IndexOf(MeshInputs,p.Key)<0).Select(p=>p.Value).OrderBy(p=>p).ToArray();
        }
        // The converted programs' per-instance rows (a structured buffer of vec4) and their count per instance
        // (a $Globals float: 0 draws from vertex attributes as before). A program with them carries the pass tag
        // InstanceTag = "1".
        internal const string InstanceBuffer="LustreParticleData", InstanceStride="_LustreParticleStride", InstanceTag="LustreInstanced";

        // PcMegaSequence binds a Mega bank's root emitter and its trails to their converted programs. Name what
        // its binder cannot carry yet; prepare refuses the bank rather than letting anything else stand in.
        internal static string MegaDrawMismatch(Emitter root,(ShaderStage vertex,ShaderStage fragment)[] programs,ICollection<ulong> shapes)
        {
            foreach (var child in root.Children)
            {
                var stages=programs[child.ShaderIndex];
                if (!stages.vertex.Inputs.ContainsKey("gl_VertexID")) return "trail "+child.Name+" is not a vertex-ID billboard";
                if (stages.fragment.Samplers.ContainsValue(3)) return "trail "+child.Name+" samples the scene colour";
            }
            var program=programs[root.ShaderIndex];
            if (program.vertex.Inputs.ContainsKey("sysColor0Attr")) return "the program reads mesh vertex colour";
            bool billboard=!shapes.Contains(root.Mesh);
            if (billboard!=program.vertex.Inputs.ContainsKey("gl_VertexID"))
                return billboard ? "a mesh program without its mesh" : "a vertex-ID billboard program on a mesh";
            return null;
        }

        internal IEnumerable<(ShaderStage vertex,ShaderStage fragment)> Programs()
        {
            foreach (int section in Sections("GRSN"))
            {
                var bank=new Bank(this,section,"BNSH");
                int start=bank.Start;
                if (bank.Int(start+28)!=bank.End-start || Tag(bank.Check(start+96,4))!="grsc")
                    throw new InvalidDataException("Invalid particle shader archive");
                int count=bank.Int(start+124), variations=bank.Pointer(start+128);
                if ((uint)count>4096) throw new InvalidDataException("Invalid shader variation count");
                bank.Check(variations,count*64);

                ShaderStage ReadStage(int program,int stage)
                {
                    int record=bank.Pointer(program+8+stage*32);
                    int control=bank.Pointer(record+8), data=bank.Pointer(record+16);
                    int size=bank.Int(record+24), infoSize=bank.Int(record+28);
                    bank.Check(control,infoSize);
                    bank.Check(data,size);
                    if (control==start || data==start || infoSize<0x70c || size<128 || (size&7)!=0 ||
                        bank.Int(control)!=unchecked((int)0x98761234) || bank.Int(data)!=0x12345678)
                        throw new InvalidDataException("Invalid particle shader record");
                    int constant=bank.Int(control+0x700), end=bank.Int(control+0x704), header=bank.Int(control+0x708);
                    if (header!=48 || constant<128 || constant>end || end!=size)
                        throw new InvalidDataException("Invalid particle shader range");
                    var result=new ShaderStage {
                        Code=bytes.AsSpan(data+header,size-header).ToArray(),
                        Constants=bytes.AsSpan(data+constant,end-constant).ToArray()
                    };
                    int table=bank.Pointer(program+0x78), reflection=bank.Pointer(table+stage*32);
                    int slot=bank.Pointer(reflection+0x38);
                    if (table==start || reflection==start || slot==start)
                        throw new InvalidDataException("Missing particle shader reflection");
                    // Outputs occupy locations in the same array even though
                    // the linked stages communicate through their varying IDs.
                    foreach (var fields in new[]{result.Inputs,null,result.Samplers,result.Buffers})
                    {
                        int dict=bank.Pointer(reflection);
                        reflection+=8;
                        if (dict==start) continue;
                        int entries=bank.Int(dict+4);
                        if (Tag(dict)!="_DIC" || (uint)entries>256)
                            throw new InvalidDataException("Invalid shader dictionary");
                        for (int i=0;i<entries;i++,slot+=4)
                        {
                            string name=bank.Name(bank.Pointer(dict+32+i*16));
                            int location=bank.Int(slot);
                            if (fields!=null && !fields.TryAdd(name,location))
                                throw new InvalidDataException("Duplicate particle shader name");
                        }
                    }
                    return result;
                }

                for (int i=0;i<count;i++)
                {
                    int program=bank.Pointer(variations+64*i+16);
                    if (program==start) throw new InvalidDataException("Missing particle shader program");
                    yield return (ReadStage(program,0),ReadStage(program,1));
                }
            }
        }

        IEnumerable<int> Sections(string name)
        {
            foreach (int section in Chain(BitConverter.ToUInt16(bytes, 0x16), int.MaxValue))
            {
                if (Tag(section)!=name) continue;
                // VFXB keeps a zero-length section with a null data offset
                // when an effect uses no models or no local textures.
                if (BitConverter.ToInt32(bytes,section+4)==0 && BitConverter.ToInt32(bytes,section+20)==-1 &&
                    BitConverter.ToInt32(bytes,section+8)==-1) continue;
                yield return section;
            }
        }

        IEnumerable<(ulong id, string name)> Names(int section, string tag)
        {
            foreach (int child in Children(section))
            {
                if (Tag(child) != tag) continue;
                int end = Math.Min(bytes.Length, checked(child + 32 + BitConverter.ToInt32(bytes, child + 4)));
                int p = Relative(child, 0x14);
                while (p <= end - 16)
                {
                    int length = BitConverter.ToInt32(bytes, p + 12);
                    if (length < 0 || length > end - p - 16) throw new InvalidDataException("Invalid particle name");
                    yield return (BitConverter.ToUInt64(bytes, p), Encoding.UTF8.GetString(bytes, p + 16, length).TrimEnd('\0'));
                    int next = BitConverter.ToInt32(bytes, p + 8);
                    if (next == 0) break;
                    if (next < 16 + length || next > end - p) throw new InvalidDataException("Invalid particle ID record");
                    p += next;
                }
            }
        }

        public readonly HashSet<ulong> SrgbTextures=new();
        public readonly Dictionary<ulong,int> Components=new();

        // BNTX selects each output component independently. In particular
        // the dissolve maps fetch their alpha from red or green, even when
        // the compressed format has no physical alpha plane.
        internal static byte[] Swizzle(byte[] rgba,int selectors)
        {
            if (selectors==0x05040302) return rgba;
            var result=new byte[rgba.Length];
            for (int channel=0;channel<4;channel++)
            {
                int source=(selectors>>(8*channel))&255;
                if (source>5) throw new InvalidDataException("Invalid particle texture component");
                for (int i=0;i<rgba.Length;i+=4)
                    result[i+channel]=source<2 ? (byte)(source*255) : rgba[i+source-2];
            }
            return result;
        }

        // Unity can expose even an explicitly requested sRGB texture as
        // UNorm in a gamma player. Decode the colour before filtering and
        // before applying the BNTX selector. Physical alpha is always linear.
        static readonly float[] LinearChannel=Enumerable.Range(0,256).Select(i =>
        {
            double c=i/255.0;
            return (float)(c<=.04045 ? c/12.92 : Math.Pow((c+.055)/1.055,2.4));
        }).ToArray();

        internal static float[] LinearSamples(byte[] rgba,int selectors)
        {
            var result=new float[rgba.Length];
            for (int channel=0;channel<4;channel++)
            {
                int source=(selectors>>(8*channel))&255;
                if (source>5) throw new InvalidDataException("Invalid particle texture component");
                for (int i=0;i<rgba.Length;i+=4)
                    result[i+channel]=source switch
                    {
                        0 or 1 => source,
                        5 => rgba[i+3]/255f,
                        _ => LinearChannel[rgba[i+source-2]]
                    };
            }
            return result;
        }

        public IEnumerable<(ulong id, string name, TrinityTexture image)> Textures(bool mipmaps=false)
        {
            foreach (int section in Sections("GRTF"))
            {
                var ids = new Dictionary<string,ulong>(StringComparer.Ordinal);
                foreach (var entry in Names(section, "GTNT")) ids[entry.name] = entry.id;
                var bank = new Bank(this, section, "BNTX");
                int count = bank.Int(bank.Start + 0x24);
                int table = bank.Pointer(bank.Start + 0x28);
                bank.Check(table, checked(count * 8));
                for (int i = 0; i < count; i++)
                {
                    int header = bank.Pointer(table + i * 8);
                    if (Tag(bank.Check(header, 0x78)) != "BRTI") throw new InvalidDataException("Invalid particle texture");
                    string name = bank.Name(bank.Pointer(header + 0x60));
                    int levels=bank.Pointer(header+0x70);
                    int mip=bank.Pointer(bank.Check(levels,8));
                    int length = bank.Int(header + 0x50);
                    bank.Check(mip, length);
                    Components[ids[name]]=bank.Int(header+0x58);
                    if ((bank.Int(header+0x1c)&255)==6) SrgbTextures.Add(ids[name]);
                    yield return (ids[name], name, mipmaps
                        ? TrinityTexture.ParticleMips(bytes,header,bank.Start,levels,mip,mip+length)
                        : new TrinityTexture(bytes,header,mip,mip+length,0,true));
                }
            }
        }

        internal static float VertexValue(byte[] bytes, int p, int format) => format switch
        {
            0x1705 or 0x1805 or 0x1905 => BitConverter.ToSingle(bytes, p),
            0x1505 or 0x1205 => TrinityModel.Half(BitConverter.ToUInt16(bytes, p)),
            0x1202 => Math.Max(-1f, BitConverter.ToInt16(bytes, p) / 32767f),
            0x902 or 0xb02 => Math.Max(-1f, unchecked((sbyte)bytes[p]) / 127f),
            0x1501 or 0x1201 => BitConverter.ToUInt16(bytes, p) / 65535f,
            0x901 or 0xb01 => bytes[p] / 255f,
            _ => throw new InvalidDataException("Unknown particle vertex format")
        };

        internal sealed class Shape
        {
            public readonly ulong Id;
            public readonly string Name;
            public readonly List<float> Positions = new(), Normals = new();
            public readonly List<float> UV = new();
            // The mesh's second UV set (_u1), zero on parts without one.
            // Programs read it as sysTexCoordAttr.zw, usually to scroll
            // their noise and falloff textures.
            public readonly List<float> UV2 = new();
            public readonly List<float> Colors = new();
            public readonly List<int> Indices = new();
            // Volume-only geometry can omit UVs. Reject a missing stream
            // only when a draw actually reads it, never invent coordinates.
            public void RequireAttributes(IReadOnlyDictionary<string,int> inputs)
            {
                int vertices=Positions.Count/3;
                if (vertices==0 || Positions.Count%3!=0 || Indices.Count==0 || Indices.Count%3!=0 ||
                    Indices.Any(i=>(uint)i>=(uint)vertices))
                    throw new InvalidDataException("Invalid particle triangles: "+Name);
                if (Positions.Any(v=>!float.IsFinite(v)) || Normals.Any(v=>!float.IsFinite(v)) ||
                    UV.Any(v=>!float.IsFinite(v)) || Colors.Any(v=>!float.IsFinite(v)))
                    throw new InvalidDataException("Non-finite particle geometry: "+Name);
                if (inputs.ContainsKey("sysTexCoordAttr")) RequireUV();
                if (inputs.ContainsKey("sysNormalAttr") && Normals.Count!=3*vertices)
                    throw new InvalidDataException("Particle mesh has incomplete normals: "+Name);
                if (inputs.ContainsKey("sysVertexColor0Attr") && Colors.Count!=4*vertices)
                    throw new InvalidDataException("Particle mesh has incomplete colors: "+Name);
            }
            // FRES attributes belong to individual parts. A part without
            // vertex paint multiplies by white. Keep later painted vertices
            // aligned when combining the parts into one triangle list.
            internal void FinishPartColors(int first,int count)
            {
                if (Colors.Count==first*4)
                    for (int i=0;i<count*4;i++) Colors.Add(1f);
                if (Colors.Count!=(first+count)*4)
                    throw new InvalidDataException("Invalid particle part colors: "+Name);
            }
            internal void FinishPartUV(int first,int count)
            {
                while (UV2.Count<(first+count)*2) UV2.Add(0f);
                if (UV2.Count!=(first+count)*2)
                    throw new InvalidDataException("Invalid second particle UV set: "+Name);
            }
            public void RequireUV()
            {
                if (UV.Count!=Positions.Count/3*2)
                    throw new InvalidDataException("Particle mesh has incomplete UVs: "+Name);
            }
            public Shape(ulong id, string name) { Id = id; Name = name; }
        }

        // PRIM streams are padded to four floats per vertex, even
        // when a shader consumes only xyz or the first UV pair.
        internal Shape PrimitiveShape(ulong id)
        {
            if (!primitives.TryGetValue(id,out var range)) throw new InvalidDataException("Missing particle primitive");
            return ReadPrimitive(bytes,range.header,range.end);
        }

        internal static Shape ReadPrimitive(byte[] data,int header,int end)
        {
            if (header<0 || end>data.Length || end-header<0x58)
                throw new InvalidDataException("Truncated primitive header");
            int Word(int field)=>BitConverter.ToInt32(data,header+field);
            int Stream(int field,int count,int stride)
            {
                int offset=Word(field);
                if (offset<0x58 || count<=0 || count>(end-header-offset)/stride)
                    throw new InvalidDataException("Invalid primitive stream");
                return header+offset;
            }
            var shape=new Shape(BitConverter.ToUInt64(data,header),"PRIM");
            int vertices=Word(8);
            void Copy(int slot,int width,List<float> values)
            {
                int count=Word(8+8*slot);
                if (count==0 && slot!=0) return;
                if (count>vertices || Word(12+8*slot)!=width)
                    throw new InvalidDataException("Invalid primitive attribute");
                int first=Stream(0x3c+slot*4,count,16);
                for (int i=0;i<count;i++)
                for (int j=0;j<width;j++)
                    values.Add(BitConverter.ToSingle(data,first+16*i+4*j));
            }
            Copy(0,3,shape.Positions);
            Copy(1,3,shape.Normals);
            Copy(3,4,shape.Colors);
            Copy(4,2,shape.UV);
            int indices=Word(0x38);
            int start=Stream(0x50,indices,4);
            if (indices%3!=0) throw new InvalidDataException("Incomplete primitive triangle");
            for (int i=0;i<indices;i++)
            {
                int vertex=BitConverter.ToInt32(data,start+i*4);
                if ((uint)vertex>=(uint)vertices) throw new InvalidDataException("Invalid primitive index");
                shape.Indices.Add(vertex);
            }
            return shape;
        }

        // A single FMDL can contain both emission geometry and a textured
        // draw (e.g. a rock plus its sampling sphere). Keep the original
        // for volume sampling. A textured draw must only index parts with
        // their own UV stream. Never pad missing coordinates.
        internal Shape DrawShape(Shape shape,IReadOnlyDictionary<string,int> inputs)
        {
            if (shape==null || !inputs.ContainsKey("sysTexCoordAttr") || shape.UV.Count==0 ||
                shape.UV.Count==shape.Positions.Count/3*2) return shape;
            return Shapes(true).FirstOrDefault(s=>s.Id==shape.Id) ?? shape;
        }

        public IEnumerable<Shape> Shapes()=>Shapes(false);

        IEnumerable<Shape> Shapes(bool textured)
        {
            foreach (int section in Sections("G3PR"))
            {
                var bank = new Bank(this, section, "FRES");
                int pool = bank.Pointer(bank.Pointer(bank.Start + 0xb0) + 8);
                int model = bank.Pointer(bank.Start + 0x28);
                int count = bank.Int(bank.Pointer(bank.Start + 0x30) + 4);
                bank.Check(model, checked(count * 0x78));
                using var ids = Names(section, "G3NT").GetEnumerator();
                for (int i = 0; i < count; i++, model += 0x78)
                {
                    if (!ids.MoveNext() || Tag(model) != "FMDL") throw new InvalidDataException("Missing particle model");
                    var shape = new Shape(ids.Current.id, bank.Name(bank.Pointer(model + 8)));
                    int part = bank.Pointer(model + 0x28);
                    int parts = bank.Short(model + 0x6a);
                    bank.Check(part, parts * 0x60);
                    // An exported FMDL can include the artist's construction
                    // surface alongside a named VFX draw. The construction
                    // surface has no UV or vertex paint. Only select explicit
                    // effect parts when the model actually declares them.
                    var names=new string[parts];
                    for (int j=0;j<parts;j++) names[j]=bank.Name(bank.Pointer(part+0x60*j+8));
                    bool tagged=names.Any(n=>EffectPart(shape.Name,n));
                    for (int j=0;j<parts;j++,part+=0x60)
                    {
                        if (tagged && !EffectPart(shape.Name,names[j])) continue;
                        if (textured)
                        {
                            int vx=bank.Check(bank.Pointer(part+16),0x58);
                            int attributes=bank.Pointer(vx+8);
                            int length=bytes[vx+0x4c];
                            bank.Check(attributes,16*length);
                            if (!Enumerable.Range(0,length).Any(a=>bank.Name(bank.Pointer(attributes+16*a))=="_u0"))
                                continue;
                        }
                        ReadPart(bank,pool,part,shape);
                    }
                    yield return shape;
                }
            }
        }

        internal static bool EffectPart(string model,string part)=>
            part.StartsWith(model+"__VFX",StringComparison.Ordinal);

        void ReadPart(Bank bank, int pool, int part, Shape shape)
        {
            int vx = bank.Check(bank.Pointer(part + 16), 0x58);
            int mesh = bank.Check(bank.Pointer(part + 24), 0x34);
            int attribute = bank.Pointer(vx + 8), strideTable = bank.Pointer(vx + 0x38);
            int offset = checked(pool + bank.Int(vx + 0x48));
            int count = bank.Int(vx + 0x50);
            if (count <= 0 || count > 1000000) throw new InvalidDataException("Invalid particle mesh size");
            int first = shape.Positions.Count / 3;
            var buffers = new (int start, int stride)[bytes[vx + 0x4d]];
            for (int i = 0; i < buffers.Length; i++)
            {
                int stride = bank.Int(strideTable + 16 * i);
                int length = checked(stride * count);
                buffers[i] = (bank.Check(offset, length), stride);
                offset = checked(offset + ((length + 7) & ~7));
            }
            for (int a = 0; a < bytes[vx + 0x4c]; a++, attribute += 16)
            {
                string key = bank.Name(bank.Pointer(attribute));
                if (key is not ("_p0" or "_u0" or "_u1" or "_c0" or "_n0")) continue;
                int slot = bank.Short(attribute + 14);
                if (slot >= buffers.Length) throw new InvalidDataException("Missing particle vertex stream");
                var buffer = buffers[slot];
                int format = bank.Short(attribute + 8);
                int components = key == "_p0" ? 3 : key is "_u0" or "_u1" ? 2 : 4;
                var values = key == "_p0" ? shape.Positions : key == "_u0" ? shape.UV : key == "_u1" ? shape.UV2 : shape.Colors;
                int field = bank.Short(attribute + 12);
                if (key=="_n0")
                {
                    if (format!=0xe02 || field+4>buffer.stride) throw new InvalidDataException("Invalid packed particle normal");
                    for (int i=0;i<count;i++)
                    {
                        int packed=bank.Int(buffer.start+i*buffer.stride+field);
                        for (int j=0;j<3;j++)
                            shape.Normals.Add(Math.Max(-1,((packed<<(22-j*10))>>22)/511f));
                    }
                    continue;
                }
                int width = format switch
                {
                    0x1705 or 0x1805 or 0x1905 => 4, 0x1505 or 0x1205 or 0x1201 or 0x1202 or 0x1501 => 2, 0x901 or 0x902 or 0xb01 or 0xb02 => 1,
                    _ => throw new InvalidDataException("Unknown particle vertex format "+format.ToString("X")+" "+key)
                };
                if (field + components * width > buffer.stride) throw new InvalidDataException("Bad particle vertex stride");
                for (int i = 0; i < count; i++)
                    for (int c = 0; c < components; c++)
                    {
                        int p = buffer.start + i * buffer.stride + field + c * width;
                        values.Add(VertexValue(bytes, p, format));
                    }
            }
            if (shape.Positions.Count != (first + count) * 3)
                throw new InvalidDataException("Incomplete particle mesh");
            shape.FinishPartColors(first,count);
            shape.FinishPartUV(first,count);
            int index = checked(pool + bank.Int(mesh + 0x20));
            int type = bank.Int(mesh + 0x28), indices = bank.Int(mesh + 0x2c), start = bank.Int(mesh + 0x30);
            if ((type != 1 && type != 2) || indices % 3 != 0) throw new InvalidDataException("Invalid particle triangles");
            bank.Check(index, checked(indices * type * 2));
            for (int j = 0; j < indices; j++, index += type * 2)
            {
                int vertex = checked(start + (type == 1 ? bank.Short(index) : bank.Int(index)));
                if ((uint)vertex >= count) throw new InvalidDataException("Invalid particle index");
                shape.Indices.Add(first + vertex);
            }
        }
    }
}
