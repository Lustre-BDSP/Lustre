// PC platform layer: decode individual mip levels of a block-linear Trinity texture.
using System;
using System.IO;

namespace PcConvert
{
    internal sealed class TrinityTexture
    {
        public readonly int Width, Height;
        public readonly byte[] Pixels;

        public TrinityTexture(byte[] file) : this(file,
            file.AsSpan().IndexOf(new byte[] { 66, 82, 84, 73 }),
            file.AsSpan().IndexOf(new byte[] { 66, 82, 84, 68 }) + 16, file.Length) { }

        // Both primal forms use the same 128px BC6H environment with blur
        // 4.5. Keep mip four, in face order, for the desktop GPU to decode.
        internal static byte[] MetalProbe(byte[] file)
        {
            int header = file.AsSpan().IndexOf(new byte[] { 66, 82, 84, 73 });
            int Read(int offset) => BitConverter.ToInt32(file, header + offset);
            if (header < 0 || header > file.Length - 120 || Read(28) != 0x1f05 ||
                Read(36) != 128 || Read(40) != 128 || Read(48) != 6 ||
                BitConverter.ToUInt16(file, header+22) < 5)
                throw new InvalidDataException("Bad metal probe");
            long table = BitConverter.ToInt64(file, header + 112);
            if (table < 0 || table > file.Length - 40) throw new InvalidDataException("Bad probe mip table");
            long mip = BitConverter.ToInt64(file, (int)table + 32);
            int stride = Read(80) / 6;
            if (stride < 512 || mip < 0 || mip > file.Length - 512 - 5L*stride)
                throw new InvalidDataException("Truncated metal probe");
            var probe = new byte[6 * 64];
            for (int i = 0; i < 6; i++)
            {
                int start = (int)mip + i*stride;
                Untile(file, start, start+512, 0, 32, 2).CopyTo(probe, i*64);
            }
            return probe;
        }

        // The mask uses a single-level half-float cube alongside ordinary BC maps.
        // Preserve all six faces in source order and the authored mip levels of
        // each 2D map. Rebuilding those levels changes the displacement footprint.
        internal static (int side,int format,bool srgb,byte[][] images) MaskTexture(byte[] file,bool cube)
        {
            int header=file.AsSpan().IndexOf(new byte[] { 66,82,84,73 });
            int Read(int offset)=>BitConverter.ToInt32(file,header+offset);
            if (header<0 || header>file.Length-120) throw new InvalidDataException("Missing mask BRTI");
            int side=Read(36),level=Read(52),kind=Read(28);
            int mips=BitConverter.ToUInt16(file,header+22);
            long table=BitConverter.ToInt64(file,header+112);
            if (side<=0 || side>4096 || (side & (side-1))!=0 || side!=Read(40) || (uint)level>5 ||
                Read(48)!=(cube ? 6 : 1) || mips<1 || mips>13 || side>>(mips-1)==0 ||
                table<0 || table>file.Length-8*mips) throw new InvalidDataException("Invalid mask texture layout");
            long Pointer(int i)=>BitConverter.ToInt64(file,(int)table+8*i);
            long start=Pointer(0),end=start+Read(80);
            if (start<0 || end<=start || end>file.Length) throw new InvalidDataException("Truncated mask texture");
            if (cube)
            {
                int stride=side*side*8;
                if (kind!=0x1505 || mips!=1 || Read(80)!=6*stride || Read(88)!=0x05040302)
                    throw new InvalidDataException("Unexpected mask probe format");
                var faces=new byte[6][];
                for (int i=0;i<6;i++)
                {
                    int offset=(int)start+i*stride;
                    faces[i]=Untile(file,offset,offset+stride,level,side*8,side);
                }
                return (side,0,false,faces);
            }
            int format=kind switch { 0x1d01=>Bc.BC4, 0x1e01=>Bc.BC5, 0x2001 or 0x2006=>Bc.BC7,
                _=>throw new InvalidDataException("Unexpected mask map format") };
            var levels=new byte[mips][];
            for (int mip=0;mip<mips;mip++)
            {
                long at=Pointer(mip),next=mip+1<mips ? Pointer(mip+1) : end;
                if (at<start || next<=at || next>end) throw new InvalidDataException("Invalid mask mip range");
                int blocks=Math.Max(1,(side>>mip)/4);
                levels[mip]=Untile(file,(int)at,(int)next,level,blocks*Bc.BlockBytes(format),blocks);
            }
            return (side,format,kind==0x2006,levels);
        }

        static byte[] Untile(byte[] file, int data, int end, int level, int pitch, int rows)
        {
            if (pitch * rows > end - data) throw new InvalidDataException("Truncated texture");
            while (level > 0 && rows <= (4 << level)) level--;
            int group = 8 << level, columns = (pitch + 63) / 64;
            var linear = new byte[rows * pitch];
            // Groups of 64-byte by 8-row tiles. Within a tile, consecutive 16-byte
            // runs alternate between two rows before advancing horizontally.
            for (int y = 0; y < rows; y++)
            {
                int row = y / group * columns * (512 << level) + (y % group / 8) * 512
                    + ((y & 6) << 5) + ((y & 1) << 4);
                for (int x = 0; x < pitch; x += 16)
                {
                    int offset = row + x / 64 * (512 << level) + ((x & 32) << 3) + ((x & 16) << 1);
                    int length = Math.Min(16, pitch - x);
                    if (offset > end - data - length) throw new InvalidDataException("Truncated texture tile");
                    Buffer.BlockCopy(file, data + offset, linear, y*pitch+x, length);
                }
            }
            return linear;
        }

        // A move shader may query the derivative LOD or cap it explicitly.
        // The source levels can be painted separately, so keep their offsets
        // relative to the enclosing BNTX and never regenerate them from RGB.
        byte[][] levels;
        // The console decodes this image to linear light when a program samples it.
        internal readonly bool Srgb;
        internal int MipCount => levels?.Length ?? 1;
        internal byte[] Mip(int index) => index==0 ? Pixels : levels[index];

        internal static TrinityTexture ParticleMips(byte[] file,int header,int bank,int table,int start,int end)
        {
            if (header<0 || header>file.Length-120 || bank<0 || header<bank || start<header+120 ||
                start>=end || end>file.Length || table<bank || table>start)
                throw new InvalidDataException("Bad particle mip header");
            int count=BitConverter.ToUInt16(file,header+22);
            int size=Math.Max(BitConverter.ToInt32(file,header+36),BitConverter.ToInt32(file,header+40));
            if (count<1 || count>14 || (size>>(count-1))<1 || count>(start-table)/8 ||
                BitConverter.ToInt32(file,header+48)!=1)
                throw new InvalidDataException("Bad particle mip count");
            int Offset(int level)
            {
                if (level==count) return end;
                long offset=BitConverter.ToInt64(file,table+8*level);
                if (offset<start-bank || offset>=end-bank || level==0 && offset!=start-bank)
                    throw new InvalidDataException("Bad particle mip offset");
                return bank+(int)offset;
            }
            var top=new TrinityTexture(file,header,Offset(0),Offset(1),0,true);
            if (count==1) return top;
            top.levels=new byte[count][];
            top.levels[0]=top.Pixels;
            for (int i=1;i<count;i++)
                top.levels[i]=new TrinityTexture(file,header,Offset(i),Offset(i+1),i,true).Pixels;
            return top;
        }

        // Particle texture banks store all headers together. The mip pointer,
        // rather than the first data marker, identifies each top level.
        // Signed: a particle bank's BC4/BC5 SNORM map (the distortion maps). Its bytes keep the signed value plus 128, so
        // that decoding interpolates as the source does; SignedSample gives the value the program reads.
        internal readonly bool Signed;
        internal static float SignedSample(byte value) => Math.Max(-1f,(value-128)/127f);
        internal TrinityTexture(byte[] file, int header, int data, int end, int mip=0, bool particle=false)
        {
            if (header < 0 || header > file.Length - 56 || data < header + 56 || end > file.Length || data > end)
                throw new InvalidDataException("Incomplete texture header");
            int Read(int field) => BitConverter.ToInt32(file, header + field);
            Width = Read(0x24);
            Height = Read(0x28);
            int level = Read(0x34);
            if (Width <= 0 || Height <= 0 || Width > 8192 || Height > 8192 || (uint)level > 5)
                throw new InvalidDataException("Bad texture size");
            Width=Math.Max(1,Width>>mip);
            Height=Math.Max(1,Height>>mip);
            int format=Read(0x1c);
            Srgb=(format&0xff)==6;
            if (format==0x701)
            {
                // Packed RGB565 colour ramps. Expand each component with
                // the same integer normalization as the offline converter.
                var packed=Untile(file,data,end,level,Width*2,Height);
                Pixels=new byte[Width*Height*4];
                for (int i=0,j=0;i<packed.Length;i+=2,j+=4)
                {
                    int value=packed[i] | packed[i+1]<<8;
                    Pixels[j]=(byte)((value>>11)*255/31);
                    Pixels[j+1]=(byte)(((value>>5)&63)*255/63);
                    Pixels[j+2]=(byte)((value&31)*255/31);
                    Pixels[j+3]=255;
                }
                return;
            }
            if (format==0x501)
            {
                // Let's Go's small item icons: five bits a colour from the lowest up, and one of alpha.
                var packed=Untile(file,data,end,level,Width*2,Height);
                Pixels=new byte[Width*Height*4];
                for (int i=0,j=0;i<packed.Length;i+=2,j+=4)
                {
                    int value=packed[i] | packed[i+1]<<8;
                    for (int c=0;c<3;c++) Pixels[j+c]=(byte)((value>>5*c&31)*255/31);
                    Pixels[j+3]=(byte)(value>>15==0 ? 0 : 255);
                }
                return;
            }
            int kind = format >> 8;
            int channels = kind switch { 2 => 1, 9 => 2, 11 => 4, _ => 0 };
            int fmt = kind switch
            {
                0x1a => Bc.DXT1, 0x1b => Bc.DXT3, 0x1c => Bc.DXT5, 0x1d => Bc.BC4, 0x1e => Bc.BC5, 0x20 => Bc.BC7,
                _ when channels > 0 => 0,
                _ => throw new InvalidDataException("Unsupported Trinity texture format")
            };
            int stride = channels > 0 ? channels : Bc.BlockBytes(fmt);
            int rows = channels > 0 ? Height : (Height + 3) / 4;
            int pitch = (channels > 0 ? Width : (Width + 3) / 4) * stride;
            var linear = Untile(file, data, end, level, pitch, rows);
            if (channels > 0)
            {
                if (channels == 4) { Pixels = linear; return; }
                Pixels = new byte[Width * Height * 4];
                for (int i = 0, j = 0; i < linear.Length; i += channels, j += 4)
                {
                    Pixels[j] = linear[i];
                    Pixels[j+1] = channels == 2 ? linear[i+1] : linear[i];
                    Pixels[j+2] = channels == 2 ? (byte)0 : linear[i];
                    Pixels[j+3] = 255;
                }
                return;
            }
            Signed = particle && format is 0x1d02 or 0x1e02;
            if (Signed)
                for (int i=0;i<linear.Length;i+=8) { linear[i]^=128; linear[i+1]^=128; }
            Pixels = Bc.Decode(linear, 0, Width, Height, fmt);
            // Single-channel masks have the same value in all three color channels.
            if (fmt == Bc.BC4)
                for (int i = 0; i < Pixels.Length; i += 4) Pixels[i+1] = Pixels[i+2] = Pixels[i];
        }

        internal TrinityTexture(int width, int height, byte[] rgba)
        {
            Width = width;
            Height = height;
            Pixels = rgba;
        }

        TrinityTexture(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[checked(width * height * 4)];
        }

        // A mask's alpha is another layer weight. Premultiplication while scaling
        // would drop the other channels wherever the fourth layer has zero weight.
        internal byte[] Resize(int w, int h)
        {
            if (Width == w && Height == h) return Pixels;
            var tmp = new byte[checked(w * Height * 4)];
            var result = new byte[checked(w * h * 4)];
            void Pass(byte[] src, byte[] dst, int from, int to, int rows, int inputRow, int outputRow, int stride)
            {
                double scale = (double)from/to;
                double range = Math.Max(1, scale);
                for (int i = 0; i < to; i++)
                {
                    double center = (i + .5) * scale - .5;
                    int start = Math.Max(0, (int)Math.Floor(center-range)+1);
                    int end = Math.Min(from, (int)Math.Ceiling(center+range));
                    var weights = new double[end-start];
                    double total = 0;
                    for (int j = start; j < end; j++)
                        total += weights[j-start] = 1 - Math.Abs(center-j)/range;
                    for (int j = 0; j < weights.Length; j++)
                        weights[j] = Math.Floor(weights[j]/total * 4194304 + .5);
                    for (int r = 0; r < rows; r++)
                    for (int c = 0; c < 4; c++)
                    {
                        double value = 2097152;
                        for (int j = start; j < end; j++)
                            value += weights[j-start] * src[r*inputRow + j*stride+c];
                        dst[r*outputRow+i*stride+c] = (byte)((long)value >> 22);
                    }
                }
            }
            Pass(Pixels,tmp,Width,w,Height,Width*4,w*4,4);
            Pass(tmp,result,Height,h,w,4,4,w*4);
            return result;
        }

        /// <summary>The one lid picture of an eye of Scarlet/Violet or Legends Z-A, in its layer's colour; what it leaves open is
        /// see-through. Many eyes get their shape from it: Froakie's narrow pupils, Falinks' and Tadbulb's eyes in their dark or
        /// skin-coloured surroundings, squinting, shut and dizzy ones. Null without one, for a picture that covers nothing, and for an
        /// eye with an upper and a lower lid (they only close over a finished eye, and rest outside it).</summary>
        internal static TrinityTexture Lid(TrinityModel.Surface surface,Func<string,TrinityTexture> resolve)
        {
            if (!surface.OneLid(out string slot,out string tint,out _)) return null;
            var source=resolve(surface.Maps[slot].File);
            surface.Colors.TryGetValue(tint,out var rgb);
            var result=new TrinityTexture(source.Width,source.Height);
            bool any=false;
            for (int i=0;i<source.Pixels.Length;i+=4)
            {
                for (int k=0;k<3;k++)
                    result.Pixels[i+k]=(byte)Math.Round(source.Pixels[i+k]*Math.Pow(Math.Clamp(rgb?[k] ?? 1,0,1),1/2.2));
                any|=(result.Pixels[i+3]=source.Pixels[i+3])>7;
            }
            return any ? result : null;
        }

        /// <summary>This picture with another over it. place: from this one's coordinates (upwards, 0 to 1) to the other's.</summary>
        internal TrinityTexture Under(TrinityTexture top,Func<float,float,(float u,float v)> place,TrinityModel.Address wrapU,TrinityModel.Address wrapV)
        {
            int w=Math.Max(Width,Math.Min(top.Width*2,1024)),h=Math.Max(Height,Math.Min(top.Height*2,1024));
            var result=new TrinityTexture(w,h,(byte[])Resize(w,h).Clone());
            static int At(float x,int size,TrinityModel.Address wrap)
            {
                int i=(int)MathF.Floor(x*size);
                if (wrap==TrinityModel.Address.Clamp) return Math.Clamp(i,0,size-1);
                int span=wrap==TrinityModel.Address.Mirror ? 2*size : size;
                i=(i%span+span)%span;
                return i<size ? i : span-1-i;
            }
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                var (u,v)=place((x+.5f)/w,1-(y+.5f)/h);
                int from=4*((top.Height-1-At(v,top.Height,wrapV))*top.Width+At(u,top.Width,wrapU)),to=4*(y*w+x);
                int alpha=top.Pixels[from+3];
                for (int k=0;k<3;k++) result.Pixels[to+k]=(byte)((top.Pixels[from+k]*alpha+result.Pixels[to+k]*(255-alpha)+127)/255);
            }
            return result;
        }

        internal static TrinityTexture Composite(TrinityTexture color,TrinityTexture layer,bool colorFirst)
        {
            var result=new TrinityTexture(layer.Width,layer.Height);
            var resized=color.Resize(layer.Width,layer.Height);
            var front=colorFirst ? resized : layer.Pixels;
            var back=colorFirst ? layer.Pixels : resized;
            for (int i=0;i<front.Length;i+=4)
            {
                int alpha=front[i+3];
                for (int k=i;k<i+3;k++)
                    result.Pixels[k]=(byte)((front[k]*alpha+back[k]*(255-alpha)+127)/255);
                result.Pixels[i+3]=255;
            }
            return result;
        }

        // The native material stores tangent X in alpha, Y in green and blue,
        // and occlusion (inverse accessibility) in the ambient green channel.
        internal TrinityTexture SurfaceMap(bool normal)
        {
            var output = new TrinityTexture(Width, Height);
            var dst = output.Pixels;
            for (int i=0; i<Pixels.Length; i+=4)
            {
                dst[i] = normal ? (byte)255 : (byte)0;
                dst[i+1] = normal ? Pixels[i+1] : (byte)(255-Pixels[i]);
                dst[i+2] = normal ? Pixels[i+1] : (byte)128;
                dst[i+3] = normal ? Pixels[i] : (byte)255;
            }
            return output;
        }

        // The Python converter composites the panel in linear light and
        // supplies a separate mask for the illuminated part of the material.
        internal (TrinityTexture emission, TrinityTexture sparkle) Panel(
            TrinityModel.Surface surface, Func<string,TrinityTexture> resolve,bool wingContrast=false)
        {
            TrinityTexture Get(string key) => surface.Maps.TryGetValue(key,out var map) ? resolve(map.File) : null;
            var layers=Get("LayerMaskMap")?.Resize(Width,Height);
            var image=Get("EmissionColorMap")?.Resize(Width,Height);
            var rgb=new double[4][];
            var strength=new float[4];
            for (int j=0;j<4;j++)
            {
                if (!surface.Colors.TryGetValue("EmissionColorLayer"+(j+1),out var color) ||
                    Math.Max(color[0],Math.Max(color[1],color[2]))<=.01) continue;
                rgb[j]=color;
                surface.Scalars.TryGetValue("EmissionIntensityLayer"+(j+1),out strength[j]);
            }
            surface.Scalars.TryGetValue("EmissionIntensity",out float intensity);
            var mask=new TrinityTexture(Width,Height);
            var composite=new byte[Pixels.Length];
            var mean=new double[3];
            var light=new double[3];
            int count=0;
            double peak=0;
            static byte Encode(double v) => (byte)Math.Round(255*Math.Pow(Math.Clamp(v,0,1),1/2.2));
            for (int i=0;i<Pixels.Length;i+=4)
            {
                double e=0;
                light[0]=light[1]=light[2]=0;
                if (layers!=null)
                    for (int j=0;j<4;j++)
                    {
                        if (strength[j]<=0) continue;
                        double w=layers[i+j]/255d*Math.Min(1,strength[j]);
                        e+=w;
                        for (int k=0;k<3;k++) light[k]+=w*Math.Min(1,rgb[j][k]);
                    }
                if (image!=null && intensity>0)
                {
                    double w=Math.Max(image[i],Math.Max(image[i+1],image[i+2]))/255d*Math.Min(1,intensity);
                    e+=w;
                    for (int k=0;k<3;k++) light[k]+=w*Math.Pow(image[i+k]/255d,2.2);
                }
                e=Math.Min(1,e);
                peak=Math.Max(peak,e);
                byte level=(byte)Math.Round(e*255);
                for (int k=0;k<4;k++) mask.Pixels[i+k]=level;
                for (int k=0;k<3;k++)
                {
                    composite[i+k]=Encode(Math.Pow(Pixels[i+k]/255d,2.2)*(1-e)+light[k]);
                    if (e>.5) mean[k]+=light[k]/e;
                }
                composite[i+3]=Pixels[i+3];
                if (e>.5) count++;
            }
            if (peak<=.02) return default;
            Buffer.BlockCopy(composite,0,Pixels,0,Pixels.Length);
            if (wingContrast) TrinityHomeGrade.WingContrast(this,layers);
            if (!surface.InnerLight || Get("InsideEmissionParallaxIntensityMap") is not { } noise)
                return (mask,null);
            var sparkle=new TrinityTexture(noise.Width,noise.Height);
            for (int k=0;k<3;k++)
            {
                byte value=Encode(count==0 ? 1 : 1.6*mean[k]/count);
                for (int i=k;i<sparkle.Pixels.Length;i+=4) sparkle.Pixels[i]=value;
            }
            for (int i=0;i<noise.Pixels.Length;i+=4)
                sparkle.Pixels[i+3]=(byte)Math.Min(255,noise.Pixels[i]*2);
            return (mask,sparkle);
        }

        internal bool IsMetal()
        {
            long sum=0;
            for (int i=0; i<Pixels.Length; i+=4) sum+=Pixels[i];
            return sum > 127L * Width * Height;
        }

        public static TrinityTexture Bake(TrinityModel.Surface surface, Func<string, TrinityTexture> resolve, bool baseAlpha=false)
        {
            TrinityTexture Get(string key) => surface.Maps.TryGetValue(key, out var map) ? resolve(map.File) : null;
            // Some unlit eye screens store their full image in the opacity
            // channel. The optional second map cuts a pupil out of each cell.
            if (surface.Screen && Get("OpacityMap") is { } maskImage)
            {
                int width=maskImage.Width,height=maskImage.Height;
                var resultImage=new TrinityTexture(width,height);
                surface.Colors.TryGetValue("UVScaleOffset1",out var tiles);
                surface.Colors.TryGetValue("BaseColor",out var rgb);
                int Cell(int size,int axis)=>Math.Max(1,size/Math.Max(1,(int)Math.Round(tiles?[axis] ?? 1)));
                int cw=Cell(width,0),ch=Cell(height,1);
                var pupil=Get("OpacityMap1")?.Resize(cw,ch);
                for (int j=0;j<height;j++)
                for (int i=0;i<width;i++)
                {
                    int index=4*(j*width+i);
                    double weight=maskImage.Pixels[index]/255d;
                    if (pupil!=null) weight*=1-pupil[4*((j%ch)*cw+i%cw)]/255d;
                    for (int k=0;k<3;k++)
                        resultImage.Pixels[index+k]=(byte)Math.Round(255*Math.Pow(weight*Math.Clamp(rgb?[k] ?? 1,0,1),1/2.2));
                    resultImage.Pixels[index+3]=255;
                }
                return resultImage;
            }
            var color = Get("BaseColorMap");
            if (color == null) return color;
            // Violet's SSS body shader blends the layer colours as Standard does. On every shader a layer's weight is its
            // mask channel times LayerMaskScaleN, capped at 1: 0 turns a layer off (Pikachu's cheeks, Spiritomb's face,
            // Starmie's black overlay in Z-A). Alcremie's creams, Vivillon's patterns and Flabébé's flowers are layer
            // colours on a white albedo; baked this way they match Z-A's copies of the same models. The 3DS models' SSS
            // surfaces have no layer mask and keep their albedo.
            bool sss = surface.Shader == "SSS";
            if (sss && !surface.Maps.ContainsKey("LayerMaskMap")) return color;
            if (Get("BodyLayer") is { } overlay)
                return Composite(color,overlay,surface.Scalars["SwitchPriority"]!=0);
            // The fifth layer has a mask of its own, OpacityMap1 (Yveltal's black back, Xerneas, Zygarde, Dragapult, Black Kyurem).
            // Without it the grey of the albedo underneath shows. FresnelBlend's fifth colour is a rim, not a layer.
            var fifth = surface.Shader is "Standard" or "IkCharacter" or "SSS" ? Get("OpacityMap1") : null;
            var layers = new double[fifth == null ? 4 : 5][];
            var scales = new double[] { 1, 1, 1, 1, 1 };
            surface.Colors.TryGetValue("BaseColor", out var tint);
            bool layered = tint != null;
            for (int i = 0; i < layers.Length; i++)
            {
                layered |= surface.Colors.TryGetValue("BaseColorLayer" + (i+1), out layers[i]);
                if (surface.Scalars.TryGetValue("LayerMaskScale" + (i+1), out float scale))
                    scales[i] = Math.Max(0, scale);
            }
            if (!layered) return color;
            var mask = Get("LayerMaskMap");
            var glint = Get("HighlightMaskMap");
            var largest = color;
            foreach (var extra in new[] { mask, glint, fifth })
                if (extra != null && extra.Pixels.Length > largest.Pixels.Length) largest = extra;
            int w = largest.Width, h = largest.Height;
            var result = new TrinityTexture(w,h);
            var src = color.Resize(w,h);
            var blend = mask?.Resize(w,h);
            var highlight = glint?.Resize(w,h);
            var last = fifth?.Resize(w,h);
            var linear = new double[256];
            for (int j = 0; j < 256; j++) linear[j] = Math.Pow(j/255d, 2.2);
            bool transparent = surface.Transparent;
            for (int i = 0; i < src.Length; i += 4)
            {
                double shine = highlight == null ? 0 : highlight[i]/255d;
                for (int c = 0; c < 4; c++)
                {
                    if (c == 3 && !transparent) { result.Pixels[i+c] = src[i+c]; continue; }
                    double value = tint == null ? 1 : tint[c];
                    if (!(baseAlpha && c == 3))
                    for (int l = 0; l < layers.Length; l++)
                    {
                        var weights = l == 4 ? last : blend;
                        if (layers[l] == null || weights == null) continue;
                        double weight = Math.Min(1, weights[i+l%4]/255d*scales[l]);
                        value = value*(1-weight) + Math.Min(1, layers[l][c])*weight;
                    }
                    double output = c == 3 ? value*src[i+c] :
                        255 * Math.Pow(Math.Max(0, linear[src[i+c]]*value*(1-shine) + shine), 1/2.2);
                    result.Pixels[i+c] = (byte)Math.Max(0, Math.Min(255, output+.5));
                }
            }
            return result;
        }
    }
}
