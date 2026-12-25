// PC platform layer: Ultra Sun field weather textures, emitter timing and UV curves.
using System;
using System.IO;
using System.Collections.Generic;

namespace PcConvert
{
    internal static class UltraWeather
    {
        static InvalidDataException Invalid() => new InvalidDataException("Invalid weather effect");
        static int I(byte[] d, int p)
        {
            if (p < 0 || p > d.Length - 4) throw Invalid();
            return BitConverter.ToInt32(d, p);
        }
        static float F(byte[] d, int p)
        {
            float v = BitConverter.Int32BitsToSingle(I(d, p));
            if (!(Math.Abs(v) < 100000)) throw Invalid();
            return v;
        }

        internal sealed class Image
        {
            public readonly int Width, Height;
            public readonly byte[] Rgba;

            /// <summary>Rows from the top, as the converter keeps every other texture.</summary>
            internal TrinityTexture Upright()
            {
                var rows=new byte[Rgba.Length];
                for (int y=0;y<Height;y++) System.Buffer.BlockCopy(Rgba,y*Width*4,rows,(Height-1-y)*Width*4,Width*4);
                return new TrinityTexture(Width,Height,rows);
            }

            // PICA tiles run bottom to top. Keep that order for Unity's raw upload.
            public Image(byte[] data, ref int p, int w, int h, int format)
            {
                if (w < 8 || h < 8 || w > 1024 || h > 1024 || ((w | h) & 7) != 0) throw Invalid();
                Width = w;
                Height = h;
                int bytes = format switch { 0 => w*h*4, 1 => w*h*3, 3 or 4 or 5 => w*h*2, 7 or 9 or 13 => w*h, 10 or 12 => w*h/2, _ => throw Invalid() };
                if (p < 0 || p > data.Length - bytes) throw Invalid();
                bool etc = format is 12 or 13;
                var alpha = format == 13 ? new byte[w*h] : null;
                var result = new byte[etc ? w*h/2 : w*h*4];
                for (int y = 0; y < h; y += 8)
                    for (int x = 0; x < w; x += 8)
                    {
                        if (etc)
                        {
                            for (int tile = 0; tile < 4; tile++)
                            {
                                int block = (y/4 + tile/2) * (w/4) + x/4 + tile%2;
                                if (alpha != null)
                                {
                                    ulong bits = BitConverter.ToUInt64(data, p);
                                    p += 8;
                                    for (int k = 0; k < 16; k++)
                                    {
                                        int col = x + tile%2*4 + k/4, row = y + tile/2*4 + k%4;
                                        alpha[row*w+col] = (byte)((bits & 15)*17);
                                        bits >>= 4;
                                    }
                                }
                                for (int b = 7; b >= 0; b--) result[8*block+b] = data[p++];
                            }
                            continue;
                        }
                        for (int i = 0; i < 64; i++)
                        {
                            int u = x + (i&1) + ((i>>1)&2) + ((i>>2)&4);
                            int v = y + ((i>>1)&1) + ((i>>2)&2) + ((i>>3)&4);
                            int offset = 4*(v*w + u);
                            if (format is 0 or 1)
                            {
                                result[offset+3]=255;
                                for (int j = format==0 ? 3 : 2; j >= 0; j--) result[offset+j] = data[p++];
                                continue;
                            }
                            if (format == 3)
                            {
                                int rgb = data[p] | data[p+1]<<8;
                                p += 2;
                                result[offset] = (byte)((rgb>>11)*255/31);
                                result[offset+1] = (byte)(((rgb>>5)&63)*255/63);
                                result[offset+2] = (byte)((rgb&31)*255/31);
                                result[offset+3] = 255;
                                continue;
                            }
                            if (format == 4)
                            {
                                int packed = BitConverter.ToUInt16(data,p);
                                p+=2;
                                for (int c=0;c<4;c++) result[offset+c]=(byte)(((packed>>(12-c*4))&15)*17);
                                continue;
                            }
                            if (format == 10)
                            {
                                int nibble = i % 2 == 0 ? data[p] & 15 : data[p++] >> 4;
                                result[offset] = result[offset+1] = result[offset+2] = (byte)(nibble*17);
                                result[offset+3] = 255;
                                continue;
                            }
                            if (format == 9)
                            {
                                byte both = data[p++];
                                result[offset+3] = (byte)((both&15)*17);
                                result[offset] = result[offset+1] = result[offset+2] = (byte)((both>>4)*17);
                                continue;
                            }
                            result[offset+3] = format == 5 ? data[p++] : (byte)255;
                            result[offset] = result[offset+1] = result[offset+2] = data[p++];
                        }
                    }
                Rgba = etc ? Etc.Decode(result, 0, w, h, Etc.ETC_RGB4) : result;
                if (alpha != null)
                    for (int i = 0; i < alpha.Length; i++) Rgba[4*i+3] = alpha[i];
            }
        }

        // Keep the sustained aura separate from the brief ground burst.
        // The burst starts at tick 151, with a second emission two ticks later.
        internal static float TrainerFlash(int tick) =>
            Math.Max(0,1-Math.Abs(tick-155)/3f);

        // Reference fit for the secondary light, in normalized particle age.
        internal static float HazeBlue(float life)
        {
            float rise=Math.Clamp((life-.10f)/.25f,0f,1f);
            float fall=Math.Clamp((life-.54f)/.22f,0f,1f);
            return .18f+.58f*rise-.44f*fall;
        }

        internal sealed class Emitter
        {
            public readonly int Index, First, End, Interval, Life, Variation, Columns, Rows;
            public readonly float Rate, Width, Height, Speed, Direction, Red, Green, Blue, Alpha, Rise, Fall;
            public readonly Image Texture;
            readonly int alphaIn,alphaOut,sizeIn,sizeOut;
            readonly float x0,y0,x1,y1,x2,y2;
            internal readonly float RadialSpeed,Drag,ExtentX,ExtentY,ExtentZ;
            internal readonly int Volume,Facing;
            /// <summary>Follow type (a field of the emitter record):
            /// 0 particles ride the emitter's live matrix, 1 each particle keeps a copy of the emitter matrix from its birth
            /// and so stays where it was emitted while the emitter moves on; 2 is the position-only
            /// variant.</summary>
            internal readonly int Follow;
            // The emitter's own placement in its effect (scale, XYZ rotation in radians, translation), the share of
            // the volume's radius that emits (1 = filled, 0 = the rim only) and the full launch direction.
            internal readonly (float x,float y,float z) Scale,Rotation,Translation,Heading;
            internal readonly float Fill;
            internal readonly bool MirrorU,MirrorV,MirrorMaskU,MirrorMaskV;
            internal readonly float PivotY,Gravity,VelocityVariation,SizeVariation,Angle,AngleRange,Spin;
            internal readonly Image Mask;
            internal readonly WaterProgram Program;
            internal readonly float MaskU,MaskV,MaskScrollU,MaskScrollV;
            readonly (float r,float g,float b) mid,final,second,secondMid,secondEnd;
            readonly int tintMode,secondMode,secondFirst,secondMiddle,secondLast;
            readonly int vertexPalette,constantPalette,cycles,secondCycles;
            readonly bool randomPhase,secondRandomPhase;
            readonly int firstColor,midColor,lastColor;
            readonly byte[] pattern;
            readonly int patternRate;

            // Use cumulative counts so fractional rates survive seeking and skipped frames.
            internal static int BurstCount(float rate,int burst) =>
                (int)Math.Floor((burst+1d)*rate)-(int)Math.Floor(burst*(double)rate);
            internal int Births(int at) => BurstCount(Rate,(at-First)/Interval);

            internal int Tile(int age,int seed)
            {
                int count=Columns*Rows;
                if (count==1) return 0;
                if (pattern==null) return seed%count;
                return pattern[(age/patternRate)%pattern.Length]%count;
            }

            // A time-based seed modulo three locks every third-frame emitter
            // to one colour. Mix the bank and birth seed before choosing a key,
            // so skipped frames and repeated draws still give the same tint.
            static uint PaletteSeed(int bank,int seed)
            {
                // Match the recorded green-to-gold-to-amber run for the
                // Burst core. Only the random sequence is fitted. All three
                // colour choices and their envelopes come from the bank.
                int stream=bank==1449 ? 7572526 : bank*761;
                uint n=unchecked((uint)(seed+stream)*2654435761u);
                return unchecked((n^(n>>16))*2246822519u);
            }

            internal static int PaletteKey(int bank,int seed) => (int)((PaletteSeed(bank,seed)&65535)*3>>16);

            // Sample the percentage keys directly when inspecting the palette without a live particle.
            internal (float r,float g,float b) Tint(float t,int seed=0,bool constant=false,int bank=0)
                => TintAt((int)Math.Round(100*t),100,seed,constant,bank);

            internal (float r,float g,float b) TintAt(int age,int lifetime,int seed,bool constant=false,int bank=0)
            {
                bool secondary=(constant ? constantPalette : vertexPalette)==1;
                var a=secondary ? second : (Red,Green,Blue);
                var b=secondary ? secondMid : mid;
                var c=secondary ? secondEnd : final;
                int mode=secondary ? secondMode : tintMode;
                if (mode==0) return a;
                if (mode==1) return PaletteKey(bank,seed) switch { 0=>a,1=>b,_=>c };
                int start=secondary ? secondFirst : firstColor, end=secondary ? secondLast : lastColor;
                int middle=secondary ? secondMiddle : midColor;
                // Ultra Sun divides the actual
                // lifetime into whole-tick cycles, then truncate each key
                // within a cycle. Coincident keys advance to the later colour.
                int period=lifetime/(secondary ? secondCycles : cycles);
                if (period==0) period=Math.Max(1,lifetime);
                uint phase=(secondary ? secondRandomPhase : randomPhase) ? PaletteSeed(bank,seed)>>6 : 0;
                int f=(int)(((uint)age+phase)%(uint)period);
                // ARM MUL wraps at 32 bits before signed division. A
                // permanent emitter can therefore start on its last key.
                start=unchecked(start*period)/100;
                middle=unchecked(middle*period)/100;
                end=unchecked(end*period)/100;
                if (f<start) return a;
                if (f>=end) return c;
                if (f>=middle) { a=b; b=c; start=middle; } else end=middle;
                float u=(f-start)/(float)(end-start);
                return (a.Item1+(b.r-a.Item1)*u,a.Item2+(b.g-a.Item2)*u,a.Item3+(b.b-a.Item3)*u);
            }

            // Keys are percentages of each particle's randomized lifetime.
            // A negative first key disables the growth segment.
            static float Envelope(float t,int first,int last,float start,float rise,float fall)
            {
                float percent=100*t;
                float up=first<0 ? 0 : first==0 ? 1 : Math.Min(1,percent/first);
                float down=last>=100 ? 0 : Math.Max(0,(percent-last)/(100-last));
                return start+rise*up+fall*down;
            }

            internal float Opacity(float t) => Envelope(t,alphaIn,alphaOut,Alpha,Rise,Fall);
            // An inward ray starts on an ellipse. Its pivot is measured from
            // the quad centre. Do not let the inner tip cross the focus and
            // draw a second streak on the opposite side of the launch.
            internal static float RayTravel(float radius,float height,float pivot,float travel)
            {
                float tip=height*(.5f+pivot);
                return Math.Min(travel,radius-tip);
            }

            internal (float x,float y) Size(float t) =>
                (Width*Envelope(t,sizeIn,sizeOut,x0,x1,x2),Height*Envelope(t,sizeIn,sizeOut,y0,y1,y2));


            internal Emitter(byte[] data, int start, Image image, WaterProgram program=null, Image mask=null,int index=0)
            {
                float Read(int offset) => F(data, start + offset);
                int Count(int offset) => I(data, start + offset);
                Index=index;
                Texture = image;
                Program=program;
                Mask=mask;
                MaskU=Read(0x390); MaskV=Read(0x394);
                int maskWrap=Count(0x38c);
                MirrorMaskU=(maskWrap&1)!=0 && MaskU==2;
                MirrorMaskV=(maskWrap&2)!=0 && MaskV==2;
                MaskScrollU=Read(0x39c); MaskScrollV=Read(0x3a0);
                if (mask!=null && (!(MaskU>=1f/32 && MaskU<=2) || !(MaskV>=1f/32 && MaskV<=2))) throw Invalid();
                SizeVariation=Read(0x490);
                Angle=program==null ? 0 : Read(0x4c0);
                AngleRange=program==null ? 0 : Read(0x4cc);
                Spin=program==null ? 0 : Read(0x4d8);
                Gravity=Read(0x2b8);
                VelocityVariation=Read(0x290);
                (float,float,float) RGB(int p)=>(Read(p),Read(p+4),Read(p+8));
                tintMode=Count(0x3d8); secondMode=Count(0x3dc);
                // The material setup selects the vertex and combiner
                // palettes for the draw.
                // The caller skips setup for disabled materials, leaving both
                // selectors at zero. Emitters sharing a MATC can swap inputs.
                if (program!=null && data[start+0x130]!=0)
                {
                    vertexPalette=Count(0x120);
                    constantPalette=Count(0x124);
                    if ((uint)vertexPalette>1 || (uint)constantPalette>1) throw Invalid();
                }
                mid=RGB(0x3f0); final=RGB(0x400);
                second=RGB(0x410); secondMid=RGB(0x420); secondEnd=RGB(0x430);
                secondFirst=Count(0x444); secondMiddle=Count(0x44c); secondLast=Count(0x454);
                if (program!=null && ((uint)tintMode>2 || (uint)secondMode>2 || secondFirst<0 ||
                    secondFirst>secondMiddle || secondMiddle>secondLast || secondLast>100)) throw Invalid();
                cycles=Math.Max(1,Count(0x458)); secondCycles=Math.Max(1,Count(0x45c));
                randomPhase=Count(0x460)!=0; secondRandomPhase=Count(0x464)!=0;
                firstColor=Count(0x440); midColor=Count(0x448); lastColor=Count(0x450);
                if (firstColor<0 || firstColor>midColor || midColor>lastColor || lastColor>100) throw Invalid();
                patternRate=data[start+0x2ed];
                int tiles=data[start+0x2f2];
                if (data[start+0x2e8]==0 && tiles>1 && tiles<=32 && patternRate>0)
                    pattern=data.AsSpan(start+0x2f4,tiles).ToArray();
                Rate = Read(0x274);
                First = Count(0x278);
                End = Count(0x27c);
                Interval = Count(0x280);
                if (Interval == 0) Interval = 1; // continuous emission or a single burst
                Speed = Read(0x28c);
                Direction = Read(0x298);
                Life = Count(0x2cc);
                Variation = Count(0x2d0);
                // Mirrored sprites store just a half or quarter. A UV span
                // above one is not a one-cell atlas.
                int mirror=Count(0x314);
                MirrorU=(mirror&1)!=0 && Read(0x318)==2;
                MirrorV=(mirror&2)!=0 && Read(0x31c)==2;
                Columns = Math.Max(1, (int)Math.Round(1 / Read(0x318)));
                Rows = Math.Max(1, (int)Math.Round(1 / Read(0x31c)));
                (Red,Green,Blue)=RGB(program==null ? 0x3f0 : 0x3e0);
                Alpha = Read(0x46c);
                Rise = Read(0x470);
                Fall = Read(0x474);
                Width = Read(0x494);
                Height = Read(0x498);
                Volume=Count(0x200);
                Facing=Count(0x2d8);
                Follow=Count(0x140);
                // Read without the range check: only the field weather uses these, and other banks
                // may hold words here that are not floats.
                float Raw(int offset) => BitConverter.Int32BitsToSingle(I(data, start + offset));
                Scale=(Raw(0x1b8),Raw(0x1bc),Raw(0x1c0));
                Rotation=(Raw(0x1c4),Raw(0x1c8),Raw(0x1cc));
                Translation=(Raw(0x1d0),Raw(0x1d4),Raw(0x1d8));
                Heading=(Raw(0x294),Raw(0x298),Raw(0x29c));
                Fill=Raw(0x21c);
                PivotY=Read(0x2e0);
                ExtentX=Read(0x204);
                ExtentY=Read(0x208);
                ExtentZ=Read(0x20c);
                RadialSpeed=Read(0x288);
                Drag=Read(0x2b0);
                alphaIn=Count(0x478);
                alphaOut=Count(0x47c);
                sizeIn=Count(0x488);
                sizeOut=Count(0x48c);
                x0=Read(0x49c); y0=Read(0x4a0);
                x1=Read(0x4a4); y1=Read(0x4a8);
                x2=Read(0x4ac); y2=Read(0x4b0);
                if ((uint)alphaOut>100 || alphaIn>alphaOut || (uint)sizeOut>100 ||
                    sizeIn>sizeOut || !(Drag>=0 && Drag<=2)) throw Invalid();
                // Permanent sprites are a single emission, bounded by their
                // scene cue. Do not allow an unbounded trail with that lifetime.
                bool single=Life==int.MaxValue && First==0 && End==1 && Rate==1 && Variation==0;
                if (Life < 1 || (Life > 600 && !single) || Variation < 0 || Variation > Life || Interval < 1 ||
                    First < 0 || End <= First || Rate < 0 || Rate > 100 || Columns > 32 || Rows > 32)
                    throw Invalid();
            }
        }

        // Primal field weather banks drawn with their own sprite programs: heavy rain (15, 18), harsh sunlight
        // (22, 23, 21) and its burst (1563). The strong winds' storm layer is a model bank.
        internal static readonly int[] PrimalWeatherBanks={15,18,21,22,23,1563};
        internal const int PrimalStorm=4680;
        // Ultra Sun's own Primal Reversion scene: Kyogre's sprite banks 1404-1411 (Groudon's eight entries later) and the
        // jewel model with its motion (4308 + 4314, Groudon 4320 + 4326).
        internal static readonly int[] PrimalReversionBanks={1404,1405,1406,1407,1408,1409,1410,1411,1412,1413,1414,1415,1416,1417,1418,1419};
        internal static readonly int[] PrimalEmblems={4308,4320};
        internal static int PrimalEmblemMotion(int model) => model+6;

        public static Emitter[] Particles(byte[] data,bool materials=false)
        {
            if (I(data, 0) != 0x44425053 || I(data, 4) != 51) throw Invalid();
            int pixels = I(data, 20), size = I(data, 24), count = I(data, 88);
            if (count < 1 || count > 32 || pixels < 0 || size < 1 || size > data.Length - pixels) throw Invalid();
            var result = new Emitter[count];
            // A material may bind an extra mask, and emitters can share a
            // texture. Use each primary texture descriptor's own byte range.
            for (int i = 0; i < count; i++)
            {
                int start = checked(80 + I(data, 100 + i*8));
                if (start < 16 || start > pixels - (materials ? 0x4dc : 0x4b4)) throw Invalid();
                Image Texture(int descriptor)
                {
                    int dimensions = I(data,descriptor-16);
                    int format = I(data,descriptor+0x5c) switch
                    {
                        18 => 13, 19 => 12, 21 => 10, 23 => 7, 25 => 9, 26 => 5, 28 => 4, 29 => 0, 31 => 3, _ => throw Invalid()
                    };
                    int length = I(data,descriptor+0x60), offset = I(data,descriptor+0x64);
                    if (offset < 0 || offset > size || length < 1 || length > size-offset) throw Invalid();
                    int p = pixels+offset;
                    var texture = new Image(data, ref p, dimensions & 65535, dimensions >> 16, format);
                    if (p != pixels+offset+length) throw Invalid();
                    return texture;
                }
                var primary=Texture(start);
                // Emitters can share a material. The offset is relative to
                // the MATC section, independent of the image byte ranges.
                var program=materials ? SpriteProgram(data,start) : null;
                var mask=materials && I(data,start+0x6c)!=0 ? Texture(start+0x7c) : null;
                if (mask!=null) program.Maps.Add(1,default);
                result[i] = new Emitter(data,start,primary,program,mask,i);
            }
            return result;
        }

        public static Image Emblem(byte[] pack)
        {
            if (I(pack, 0) != 65536 || I(pack, 4) != 1 || I(pack, 8) > 64) throw Invalid();
            for (int i = 0; i < I(pack,8); i++)
            {
                int name = I(pack, 28 + i*4);
                if (name < 0 || name >= pack.Length) throw Invalid();
                int p = I(pack, name + 1 + pack[name]);
                if (I(pack,p) != 0x15041213 || I(pack,p+104) != 0x1000100 || (I(pack,p+108)&65535) != 43)
                    continue;
                p += 128;
                return new Image(pack, ref p, 256, 256, 13);
            }
            throw Invalid();
        }

        static float[] Curve(byte[] data, ref int p, int frames)
        {
            int count = I(data,p);
            if (count < 2 || count > frames+1 || p > data.Length - 4 - count) throw Invalid();
            int times = p + 4;
            int stride=frames>255 ? 2 : 1;
            int Time(int index) => stride==1 ? data[times+index] : BitConverter.ToUInt16(data,times+2*index);
            p = (times + stride*count + 3) & ~3;
            float scale = F(data,p), bias = F(data,p+4), range = F(data,p+8), offset = F(data,p+12);
            p += 16;
            var track = new float[frames+1];
            if (Time(0) != 0 || Time(count-1) != frames) throw Invalid();
            for (int k = 1; k < count; k++)
            {
                int a = Time(k-1), b = Time(k);
                if (b <= a || b > frames) throw Invalid();
                int left = I(data,p+4*(k-1)), right = I(data,p+4*k);
                float lo = bias + scale*((left&65535)/65535f), hi = bias + scale*((right&65535)/65535f);
                float m = offset + range*((uint)left >> 16)/65535f;
                float n = offset + range*((uint)right >> 16)/65535f;
                for (int f = a; f <= b; f++)
                {
                    float t = (f-a)/(float)(b-a), u = 1-t;
                    track[f] = lo*u*u*(1+2*t) + hi*t*t*(1+2*u) + (b-a)*t*u*(u*m-t*n);
                }
            }
            p += 4*count;
            return track;
        }

        // Section five animates individual material constant registers. A
        // material can have several, with independent opacity and light keys.
        // rest: the value of a channel the clip leaves alone.
        internal static Dictionary<(string material,int slot),float[][]> WaterColors(byte[] data,int frames,float rest=1)
        {
            var result=new Dictionary<(string,int),float[][]>();
            int sections=I(data,4);
            if (I(data,0)!=0x60000 || sections<1 || sections>8 || frames<1 || frames>4096) throw Invalid();
            using var input=new MemoryStream(data);
            using var r=new BinaryReader(input);
            for (int i=0;i<sections;i++)
            {
                if (I(data,8+12*i)!=5) continue;
                int p=I(data,16+12*i), length=I(data,12+12*i);
                if (p<0 || length<8 || p>data.Length-length) throw Invalid();
                int end=p+length, count=I(data,p), names=I(data,p+4);
                if ((uint)count>256 || names<0 || names>end-p-8-4*count) throw Invalid();
                input.Position=p+8+4*count;
                long next=input.Position+names;
                for (int j=0;j<count;j++)
                {
                    int units=I(data,p+8+4*j);
                    if ((uint)units>6 || input.Position>=next) throw Invalid();
                    string name=System.Text.Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                    long resume=input.Position;
                    if (resume>next) throw Invalid();
                    for (int k=0;k<units;k++)
                    {
                        if (next>end-12) throw Invalid();
                        input.Position=next;
                        int slot=r.ReadInt32(), flags=r.ReadInt32(), size=r.ReadInt32();
                        next=input.Position+size;
                        if ((uint)slot>=6 || size<0 || next>end) throw Invalid();
                        var channels=new float[4][];
                        for (int c=0;c<4;c++)
                            channels[c]=AlolaMotion.Channel(r,(flags>>(3*c))&7,frames,rest);
                        if (input.Position!=next || !result.TryAdd((name,slot),channels)) throw Invalid();
                    }
                    input.Position=resume;
                }
                if (next!=end) throw Invalid();
            }
            return result;
        }

        // The material section contains a list of texture units per material.
        // Offsets occupy the final two three-bit channels following scale and rotation.
        internal static Dictionary<string,(float[] u,float[] v)> WaterMotion(byte[] data, Dictionary<(string,int),(float[] u,float[] v)> layers=null,
            Dictionary<(string,int),(float[] u,float[] v)> scales=null,
            Dictionary<(string,int),float[]> rotations=null)
        {
            var result = new Dictionary<string,(float[],float[])>();
            int sections = I(data,4), frames = I(data,I(data,16)), p = -1;
            if (I(data,0) != 0x60000 || sections < 1 || sections > 8 || frames<1 || frames>4095 ||
                I(data,8)!=0 || I(data,16)<8+12*sections) throw Invalid();
            for (int i = 0; i < sections; i++)
                if (I(data,8+i*12) == 3)
                {
                    p=I(data,16+i*12);
                    if (p<8+12*sections) throw Invalid();
                }
            // A clip can drive just the skeleton, a colour register, or
            // duration. With no texture curves the material keeps its UVs.
            if (p<0) return result;
            int count = I(data,p);
            if (count < 1 || count > 16) throw Invalid();
            int name = checked(p+8+count*4), next = checked(name+I(data,p+4));
            for (int i = 0; i < count; i++)
            {
                int units = I(data,p+8+i*4);
                if (units < 1 || units > 3 || (uint)name >= data.Length) throw Invalid();
                int size = data[name++];
                string key = System.Text.Encoding.ASCII.GetString(data,name,size);
                name += size;
                for (int j = 0; j < units; j++)
                {
                    int unit = I(data,next);
                    int flags = I(data,next+4);
                    int end = checked(next+12+I(data,next+8));
                    next += 12;
                    float[] ReadAxis(int kind,bool scale=false)
                    {
                        if (kind == 0) kind=scale ? 2 : 1;
                        if (kind == 4) return Curve(data,ref next,frames);
                        if (kind == 1) return new float[frames+1];
                        if (kind is not (2 or 3)) throw Invalid();
                        var values = new float[frames+1];
                        Array.Fill(values,kind == 3 ? F(data,next) : 1f);
                        if (kind == 3) next += 4;
                        return values;
                    }
                    if ((flags&63)!=0)
                    {
                        var sx=ReadAxis(flags&7,true);
                        var sy=ReadAxis((flags>>3)&7,true);
                        scales?.Add((key,unit),(sx,sy));
                    }
                    // Rotation-only controllers are common on signature
                    // attack masks and leave both translations at rest.
                    if ((flags&0x1c0)!=0)
                    {
                        var angle=ReadAxis((flags>>6)&7);
                        rotations?.Add((key,unit),angle);
                    }
                    if ((flags&0x7e00)==0)
                    {
                        if (next!=end) throw Invalid();
                        continue;
                    }
                    var u = ReadAxis((flags>>9)&7);
                    var v = ReadAxis((flags>>12)&7);
                    if (next != end) throw Invalid();
                    if (j == 0) result.Add(key,(u,v));
                    layers?.Add((key,unit),(u,v));
                }
            }
            return result;
        }

        // A GF effect pack associates its materials with separate fragment
        // programs. Keep all six combiner stages and their constant selectors.
        internal sealed class WaterProgram
        {
            internal int Index, BufferMask, Blend, Depth, AlphaThreshold, Cull;
            internal byte[] Reflection;
            internal bool SceneReflection;
            // PICA packs RGB factors in bits 16..23 and separate alpha
            // factors above them. The battle colour pass uses the RGB pair.
            internal (int source,int destination) BlendFactors => Blend switch
            {
                0x01010000 => (1,0),
                0x08040000 => (2,0), // destination colour, zero
                0x11710000 => (1,10), // premultiplied
                0x06160000 or 0x16160000 or 0x16160202 or 0x71160000 or 0x71160002 or 0x76160000 => (5,1),
                0x76760000 or 0x71760000 => (5,10),
                _=>throw new InvalidDataException("Unknown water blend")
            };
            /// <summary>The emitter's constant-colour stage mask (bit i = combiner stage i). Ultra
            /// Sun's particle draw rewrites
            /// the constant register of each stage in this mask for every draw: stage 0 with opaque white, stages 1-5
            /// with the particle colour. MATC leaves all of them zero. Set by SpriteProgram, which writes stage 0's white
            /// into Stages[0,3] itself.</summary>
            internal int ConstantStages;
            internal bool DualTint=>(ConstantStages&~1)!=0;
            /// <summary>Masked stages above zero use the emitter's selected constant palette.</summary>
            internal bool ReadsTint(int i) => i>0 && (ConstantStages>>i&1)!=0;
            internal int Inputs;
            // PICA lighting LUT output scales (register 0x1d2, 3 bits per table: reflection blue 16, green 20, red 24).
            internal int LutScale;
            internal static float LutFactor(int scale,int c) => ((scale>>(24-4*c))&7) switch
            {
                0=>1f, 1=>2f, 2=>4f, 3=>8f, 6=>.25f, 7=>.5f,
                _=>throw new InvalidDataException("Unknown lighting LUT scale")
            };
            // PICA combiner constants are encoded RGBA. A material clip
            // replaces the register per channel, including animated alpha.
            internal (float r,float g,float b,float a) StageColor(int stage,int frame,float[][] keys)
            {
                int packed=Stages[stage,3];
                float Channel(int i)=>keys==null ? ((packed>>(8*i))&255)/255f :
                    keys[i][Math.Min(frame,keys[i].Length-1)];
                return (Channel(0),Channel(1),Channel(2),Channel(3));
            }
            internal readonly int[] Slots=new int[6];
            internal readonly int[,] Stages=new int[6,5];
            internal readonly Dictionary<int,(string image,float u,float v,float angle,float x,float y,int wrapU,int wrapV)> Maps=new();
            /// <summary>Battle models: how each unit gets its coordinates (0 the mesh's, 2 the normal seen by the camera), from which
            /// of the mesh's UV sets (uniform 0 of the vertex program), the light the vertex program puts into the vertex colour (byte 1 from behind, 2 highlight, 3 rim) with the powers and
            /// scales of rim and highlight, and the stencil test (0x105) and action (0x106) registers.</summary>
            internal readonly int[] Mapping=new int[3], UvSet=new int[3];
            internal int EdgeLight, StencilTest, StencilAction, Order;
            internal readonly float[] Edge=new float[4];
        }

        // The model references fragment programs by name and the three
        // reflection tables by hash. The latter are signed 8-bit addresses
        // into 12-bit PICA light curves, not RGB texture coordinates.
        internal static Dictionary<string,WaterProgram> PrismPrograms(byte[] mesh,byte[] bank,bool textured=true)
        {
            int count=I(bank,0)>>16;
            if ((I(bank,0)&65535)!=0x5350 || count<1 || count>128) throw Invalid();
            var fragments=new Dictionary<string,int>();
            for (int i=0;i<count;i++)
            {
                int p=I(bank,4+4*i);
                if (p<0 || p>bank.Length-344) throw Invalid();
                if ((uint)I(bank,p+196)!=0x804f00c0u) continue;
                string key=System.Text.Encoding.ASCII.GetString(bank,p+32,64).TrimEnd((char)0);
                fragments.Add(key,p);
            }
            var tables=new Dictionary<int,int>();
            for (int p=16;p<=mesh.Length-1036;p+=4)
                if (I(mesh,p+4)==0xf01c5 && I(mesh,p+12)==0xfff01c8)
                    tables.Add(I(mesh,p-16),p+8);
            var result=new Dictionary<string,WaterProgram>();
            for (int pos=0;pos<=mesh.Length-16;pos+=4)
            {
                if (I(mesh,pos)!=0x6574616d || I(mesh,pos+4)!=0x6c616972 || I(mesh,pos+12)!=-1) continue;
                int p=pos+16,size=I(mesh,pos+8);
                if (size<48 || size>mesh.Length-p) throw Invalid();
                int end=p+size;
                string ReadName()
                {
                    p+=4;
                    if (p>=end || mesh[p]>=end-p) throw Invalid();
                    int n=mesh[p++];
                    p+=n;
                    return System.Text.Encoding.ASCII.GetString(mesh,p-n,n);
                }
                string name=ReadName();
                ReadName(); ReadName();
                if (!fragments.TryGetValue(ReadName(),out int shader) || p>end-48) throw Invalid();
                var program=new WaterProgram { Index=result.Count, Reflection=new byte[1024], BufferMask=I(bank,shader+336) };
                for (int c=0;c<3;c++)
                {
                    int hash=I(mesh,p+4*c);
                    if (hash==0) continue;
                    if (!tables.TryGetValue(hash,out int table)) throw Invalid();
                    for (int j=0;j<256;j++)
                    {
                        int value=I(mesh,table+(j==0 ? 0 : 4+4*j))&4095;
                        program.Reflection[4*(j^128)+c]=(byte)((value*255+2047)/4095);
                    }
                }
                for (int i=0;i<6;i++)
                {
                    int stage=shader+192+24*i;
                    int slot=program.Slots[i]=mesh[p+17+i];
                    if (slot>=6 || (uint)I(bank,stage+4)!=0x804f00c0u+8*i+(i>=4 ? 16 : 0)) throw Invalid();
                    program.Stages[i,0]=I(bank,stage);
                    for (int j=1;j<5;j++) program.Stages[i,j]=I(bank,stage+4+4*j);
                    program.Stages[i,3]=I(mesh,p+24+4*slot);
                }
                program.EdgeLight=I(mesh,p+52);
                for (int c=0;c<4 && p+92+4*c<=end;c++) program.Edge[c]=F(mesh,p+88+4*c);
                for (int k=p+48;k<=end-36;k++)
                {
                    if (!AlolaModel.TextureName(mesh,k,end)) continue;
                    int n=mesh[k],q=k+1+n;
                    program.Mapping[mesh[q]]=mesh[q+1];
                    program.Maps.Add(mesh[q],(System.Text.Encoding.ASCII.GetString(mesh,k+1,n),
                        F(mesh,q+2),F(mesh,q+6),F(mesh,q+10),F(mesh,q+14),F(mesh,q+18),I(mesh,q+22),I(mesh,q+26)));
                    k=q+29;
                }
                for (int k=pos+16;k<=end-8;k+=4)
                    switch (I(mesh,k+4))
                    {
                        case 0xf0040 when !textured: program.Cull=I(mesh,k)&3; break;
                        case 0xf0101: program.Blend=I(mesh,k); break;
                        case 0xf0105: program.StencilTest=I(mesh,k); break;
                        case 0xf0106: program.StencilAction=I(mesh,k); break;
                        case 0xf0107: program.Depth=I(mesh,k); break;
                        case 0xf01d1: program.Inputs=I(mesh,k); break;
                        case 0xf01d2: program.LutScale=I(mesh,k); break;
                        case 0x30104: program.AlphaThreshold=(I(mesh,k)&1)!=0 ? (I(mesh,k)>>8)&255 : -1; break;
                    }
                for (int k=pos+16;k<=end-24;k+=4)
                    if (I(mesh,k)==int.MinValue && (I(mesh,k+4)&0xffff)==0x2c0 && ((I(mesh,k+4)>>20)&0x7ff)>=4)
                    {
                        for (int c=0;c<3;c++) program.UvSet[c]=F(mesh,k+20-4*c) is 1f ? 1 : F(mesh,k+20-4*c) is 2f ? 2 : 0;
                        break;
                    }
                if (textured && !program.Maps.ContainsKey(0)) throw Invalid();
                result.Add(name,program);
                pos=end-4;
            }
            if (result.Count==0) throw Invalid();
            return result;
        }

        internal static WaterProgram SpriteProgram(byte[] data,int start)
        {
            int section=I(data,64),length=I(data,68),offset=I(data,start+0x108);
            if (section<80 || length<388 || length>data.Length-section || offset<0 || offset>length-388)
                throw Invalid();
            int p=section+offset;
            // Opaque cutouts omit blend colour and logic-op register pairs.
            // Depth, alpha test and the six combiners move together.
            int shift=I(data,p+40)==0xf0107 ? -16 : 0;
            if (offset>length-(404+shift) || I(data,p)!=0x4354414d || I(data,p+24)!=0xf0101 || I(data,p+56+shift)!=0xf0107 ||
                I(data,p+392+shift)!=0x200e0) throw Invalid();
            int test=I(data,p+60+shift);
            var program=new WaterProgram { Index=offset,Blend=I(data,p+20),Depth=I(data,p+52+shift),
                BufferMask=I(data,p+388+shift),AlphaThreshold=(test&255)==0x61 ? (test>>8)&255 : 0 };
            program.Maps.Add(0,default);
            for (int i=0;i<6;i++)
            {
                int stage=p+244+shift+24*i;
                if ((uint)I(data,stage+4)!=0x804f00c0u+8*i+(i>=4 ? 16 : 0)) throw Invalid();
                for (int j=0;j<5;j++) program.Stages[i,j]=I(data,stage+(j==0 ? 0 : 4+j*4));
            }
            // The game fills the constant registers named by the emitter's stage mask at draw time (ConstantStages).
            int stages=I(data,start+0x118);
            if ((uint)stages>63) throw Invalid();
            program.ConstantStages=stages;
            if ((stages&1)!=0) program.Stages[0,3]=-1;
            return program;
        }

        internal static Dictionary<string,WaterProgram> WaterPrograms(byte[] data,bool scene=false)
        {
            var result=new Dictionary<string,WaterProgram>();
            int count=I(data,20), textures=I(data,8), vertex=I(data,12);
            if (I(data,0)!=65536 || I(data,4)!=1 || (uint)count>16 ||
                (uint)textures>32 || (uint)vertex>16 || I(data,16)!=0) throw Invalid();
            int Entry(int i)
            {
                int at=I(data,24+4*i);
                if ((uint)at>=data.Length) throw Invalid();
                return I(data,at+1+data[at]);
            }
            // Locator packs have a rig but no drawable geometry or shaders.
            if (count==0)
            {
                if (textures!=0 || vertex!=0 || I(data,Entry(0))!=0x15122117) throw Invalid();
                return result;
            }
            int limit=Entry(1);
            if ((uint)limit>data.Length) throw Invalid();
            var tables=new Dictionary<int,int>();
            if (scene)
                for (int at=Entry(0)+16;at<=limit-1036;at+=4)
                    if (I(data,at+4)==0xf01c5 && I(data,at+12)==0xfff01c8)
                        tables.TryAdd(I(data,at-16),at+8);
            // Multiple materials may reference a single fragment program.
            // Preserve a per-material output index because their blend states,
            // textures and light tables can still differ.
            var shaders=new Dictionary<string,int>();
            for (int i=0;i<count;i++)
            {
                int address=Entry(1+textures+vertex+i);
                if (address<0 || address>data.Length-344 || I(data,address)!=0x15041213) throw Invalid();
                string key=System.Text.Encoding.ASCII.GetString(data,address+32,64).TrimEnd('\0');
                shaders.TryAdd(key,address);
            }
            var definitions=new Dictionary<string,(int start,int length)>();
            for (int pos=Entry(0);pos>=0 && pos<=limit-16;pos++)
            {
                if (data[pos]!='m' || I(data,pos)!=0x6574616d || I(data,pos+4)!=0x6c616972 || I(data,pos+12)!=-1) continue;
                int size=I(data,pos+8), p=pos+16;
                if (size<48 || size>limit-p) throw Invalid();
                int end=p+size;
                string name=null,fragment=null;
                for (int i=0;i<4;i++)
                {
                    p+=4;
                    if (p>=end || data[p]>=end-p) throw Invalid();
                    if (i==0) name=System.Text.Encoding.ASCII.GetString(data,p+1,data[p]);
                    if (i==3) fragment=System.Text.Encoding.ASCII.GetString(data,p+1,data[p]);
                    p+=1+data[p];
                }
                // Instanced scenery can repeat the same material record for
                // each piece. Share only byte-identical definitions.
                if (definitions.TryGetValue(name,out var prior))
                {
                    if (!data.AsSpan(prior.start,prior.length).SequenceEqual(data.AsSpan(pos+16,size))) throw Invalid();
                    pos=end-1;
                    continue;
                }
                if (p>end-48 || result.Count>=64) throw Invalid();
                definitions.Add(name,(pos+16,size));
                var program=new WaterProgram { Index=result.Count };
                if (scene)
                    for (int c=0;c<3;c++)
                    {
                        int hash=I(data,p+4*c);
                        if (hash==0) continue;
                        if (!tables.TryGetValue(hash,out int table)) throw Invalid();
                        program.SceneReflection=true;
                        program.Reflection??=new byte[1024];
                        for (int j=0;j<256;j++)
                        {
                            int sample=I(data,table+(j==0 ? 0 : 4+4*j))&4095;
                            program.Reflection[4*(j^128)+c]=(byte)((sample*255+2047)/4095);
                        }
                    }
                for (int i=0;i<6;i++)
                {
                    program.Slots[i]=data[p+17+i];
                    if (program.Slots[i]>=6) throw Invalid();
                }
                for (int k=p+48;k<end-30;k++)
                {
                    if (!AlolaModel.TextureName(data,k,end)) continue;
                    int n=data[k],q=k+1+n;
                    program.Maps.Add(data[q],(System.Text.Encoding.ASCII.GetString(data,k+1,n),
                        F(data,q+2),F(data,q+6),F(data,q+10),F(data,q+14),F(data,q+18),I(data,q+22),I(data,q+26)));
                    k=q+29;
                }
                for (int k=pos+16;k<=end-8;k+=4)
                {
                    if (scene && I(data,k+4)==0xf0040) program.Cull=I(data,k)&3;
                    if (I(data,k+4)==0xf0101) program.Blend=I(data,k);
                    // Opaque meshes cut the silhouette from the animated alpha.
                    // Without the register threshold their entire carrier is visible.
                    if (I(data,k+4)==0x30104) program.AlphaThreshold=(I(data,k)&1)!=0 ? (I(data,k)>>8)&255 : -1;
                    if (I(data,k+4)==0xf0107) program.Depth=I(data,k);
                    if (I(data,k+4)==0xf01d1) program.Inputs=I(data,k);
                    if (I(data,k+4)==0xf01d2) program.LutScale=I(data,k);
                }
                if (program.Cull>2) throw Invalid();
                // The stadium pullback crosses beneath the outer bank.
                // A two-sided arena floor would fill the view with its
                // underside until the fade, hiding the impact entirely.
                if (scene && program.Cull==0 && name.Contains("_BG_ground")) program.Cull=2;
                if (!shaders.TryGetValue(fragment,out int shader)) throw Invalid();
                for (int i=0;i<6;i++)
                {
                    int stage=shader+192+i*24;
                    if ((uint)I(data,stage+4)!=0x804f00c0u+8*i+(i>=4 ? 16 : 0)) throw Invalid();
                    program.Stages[i,0]=I(data,stage);
                    for (int j=1;j<5;j++) program.Stages[i,j]=I(data,stage+4+4*j);
                }
                program.BufferMask=I(data,shader+336);
                result.Add(name,program);
                pos=end-1;
            }
            if (result.Count==0) throw Invalid();
            return result;
        }

        // One texture record (0x15041213, its name, size and PICA format in a 128-byte header, then the pixels).
        internal static Image Texture(byte[] data,int p)
        {
            if (p<0 || p>data.Length-128 || I(data,p)!=0x15041213) throw Invalid();
            int wh = I(data,p+104);
            int format = (I(data,p+108)&65535) switch {
                2 => 3, 3 => 1, 4 => 0, 22 => 4, 35 => 5, 37 => 7, 39 => 9, 40 => 10, 42 => 12, 43 => 13, _ => throw Invalid()
            };
            p += 128;
            return new Image(data,ref p,wh&65535,wh>>16,format);
        }

        internal static (TrinityModel model,Dictionary<string,Image> textures) WaterMesh(byte[] data, bool staticEffect=true)
        {
            int count = I(data,8);
            if (I(data,0)!=65536 || I(data,4)!=1 || (uint)count>32) throw Invalid();
            var images = new Dictionary<string,Image>();
            int Entry(int i)
            {
                int name = I(data,24+i*4);
                if ((uint)name >= data.Length) throw Invalid();
                return I(data,name+1+data[name]);
            }
            var model = AlolaModel.Load(data.AsSpan(Entry(0)).ToArray(),staticEffect);
            for (int i = 1; i <= count; i++)
            {
                int p = Entry(i);
                var image=Texture(data,p);
                string name = System.Text.Encoding.ASCII.GetString(data,p+40,64).Split('\0')[0];
                // Shared effect textures can occupy multiple slots under the same name.
                if (images.TryGetValue(name,out var previous) && (previous.Width!=image.Width ||
                    previous.Height!=image.Height || !previous.Rgba.AsSpan().SequenceEqual(image.Rgba))) throw Invalid();
                images[name]=image;
            }
            return (model,images);
        }
    }
}
