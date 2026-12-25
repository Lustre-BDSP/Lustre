// PC platform layer: import Shield's authored light presets and TexUtil passes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Numerics;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class GalarGlare
    {
        internal const string FileName="glare.bin";
        const int MaxPacket=4<<20, MaxProgram=64<<10, MaxEntries=8192;
        // File order is part of the private layer format. Resolve by technique, never
        // by program index: indices move when the source program bank is rebuilt.
        internal enum Pass { Luminance, Remap, Blur3, Blur5, Blur9, Copy, Combine2, Combine7, Linear }
        internal static string Asset(Pass pass)=>"galar_glare_"+((int)pass).ToString(CultureInfo.InvariantCulture);
        internal static string Name(Pass pass)=>pass switch
        {
            Pass.Luminance=>"tech_BrightPassT1_THRESHOLD_LUMINANCE_S1",
            Pass.Remap=>"tech_BrightPassT1_THRESHOLD_LUMINANCE_REMAP_S1",
            Pass.Blur3=>"tech_MadT1_S3", Pass.Blur5=>"tech_MadT1_S5", Pass.Blur9=>"tech_MadT1_S9",
            Pass.Copy=>"tech_MadT1", Pass.Combine2=>"tech_MadT2", Pass.Combine7=>"tech_MadT7",
            Pass.Linear=>"tech_TonemapHDR_Exposure_Gamma_LINEAR",
            _=>throw new InvalidDataException("Unknown Shield glare pass")
        };
        internal readonly struct Stage
        {
            internal readonly int Index;
            internal readonly byte[] Code,C1;
            internal Stage(int index,byte[] code,byte[] constants,bool vertex)
            {
                if ((uint)index>=MaxEntries || code.Length<80 || code.Length>MaxProgram ||
                    constants.Length>MaxProgram || (code[0]&0x1f)!=(vertex ? 1:2))
                    throw new InvalidDataException("Invalid Shield TexUtil shader");
                Index=index; Code=code; C1=constants;
            }
        }
        internal readonly struct Profile
        {
            internal readonly bool AutoExposure,Enabled;
            internal readonly int Tonemap,Filter;
            internal readonly float ExposureEV,Strength,Threshold,Remap;
            internal Profile(int auto,float ev,int tonemap,int enabled,int filter,float strength,float threshold,float remap)
            {
                if ((uint)auto>1 || (uint)enabled>1 || !float.IsFinite(ev) || !float.IsFinite(strength) ||
                    !float.IsFinite(threshold) || !float.IsFinite(remap) || tonemap<0 || filter<0)
                    throw new InvalidDataException("Invalid Shield glare profile");
                AutoExposure=auto!=0; ExposureEV=ev; Tonemap=tonemap; Enabled=enabled!=0; Filter=filter;
                Strength=strength; Threshold=threshold; Remap=remap;
            }
            // As in Shield. Omitted scalar fields
            // are zero. The one-based tonemap selector is preserved as stored.
            internal static Profile Read(byte[] data)
            {
                var p=new TrinityTable(data);
                float F(int i)=>BitConverter.Int32BitsToSingle(p.Int(i));
                return new Profile(p.U8(1),F(17),p.Int(18),p.U8(27),p.Int(28),F(29),F(30),F(31));
            }
            // Filter 0 = Bloom. Shield compares remap to exactly
            // one. Only the non-remapped mode bypasses at zero threshold.
            internal bool TryBloom(out Pass extraction)
            {
                extraction=Remap==1 ? Pass.Luminance : Pass.Remap;
                return Enabled && !AutoExposure && Tonemap==1 && Filter==0 && Remap>0 && (Remap!=1 || Threshold!=0) && Strength>0;
            }
        }

        readonly Dictionary<(int,int),Profile> presets=new();
        readonly Dictionary<Pass,(Stage vertex,Stage pixel)> passes=new();
        internal int Count=>presets.Count;
        internal Profile? Find(int area,int variant)=>presets.TryGetValue((area,variant),out var p) ? p : null;
        internal (Stage vertex,Stage pixel) Program(Pass pass)=>passes[pass];

        // For network battles Shield
        // chooses fel_999. Ordinary
        // map battles take their map's preset (FieldBattle), one flag selects fel_181.
        // Only collapse time slots when the actual imported settings agree.
        internal Profile? LinkBattle()
        {
            if (Find(999,0) is not Profile p) return null;
            for (int i=1;i<5;i++) if (!p.Equals(Find(999,i))) return null;
            return p;
        }

        // Any other battle takes the light preset of the map it is fought on.
        // Shield fights on maps of their own: the placement archive has their
        // records, bare but for the preset's name, and they name fel_300 and up,
        // while the routes themselves name fel_000 and up. No BDSP arena has a
        // Shield name, so they all get fel_300, the one most of those maps name.
        // The hour picks the slot: one table groups the day
        // into seven zones and another maps those onto the
        // five presets. Together: morning 6-8, day 9-18, evening 19, night 20-23
        // and 4-5, midnight 0-3, the order of BDSP's own PeriodOfDay.
        internal Profile? FieldBattle(int period)=>Find(300,(uint)period<5 ? period : 1);

        // Shield's default HDR Bloom path. Cache this per target size and
        // preset. The two scripted inputs are read dynamically on each draw.
        internal sealed class Plan
        {
            readonly Controls controls;
            const float HdrRange=64;
            internal readonly float Exposure;
            internal readonly Vector4 C13,C14,C15;
            internal Vector4 C16=>new Vector4(0,0,0,controls.Threshold);
            internal float Gain=>HdrRange*.035f*controls.Strength;
            internal readonly Layer[] Layers=new Layer[7];

            internal Plan(int width,int height,Controls controls)
            {
                if (width<1 || height<1 || !controls.Preset.TryBloom(out _))
                    throw new ArgumentException("Unsupported Shield Bloom configuration");
                this.controls=controls;
                // As in Shield. No adaptive exposure or
                // vignette in this profile. MadT7 restores the HDR range
                // and applies the profile gain.
                Exposure=MathF.Pow(2,controls.Preset.ExposureEV);
                float square=controls.Preset.Remap*controls.Preset.Remap;
                C13=new Vector4(4/square-2,1,1/square,square*.5f);
                C14=new Vector4(Exposure);
                C15=new Vector4(1/HdrRange);
                // As in Shield. The first two levels
                // share a resolution. Each later level downsamples by two.
                int w=Math.Max(16,(int)(width*.25f+.99f));
                int h=Math.Max(16,(int)(w/((float)width/height)+.499999f));
                for (int i=0;i<Layers.Length;i++)
                {
                    int divisor=1<<Math.Max(0,i-1);
                    int Size(int n)=>Math.Max(3,(int)((float)n/divisor+.99f));
                    Layers[i]=new Layer(Size(w),Size(h),i==0);
                }
            }
        }

        /// <summary>
        /// One level of the glare picture with the taps of its blur, the same across and down.
        /// </summary>
        internal sealed class Layer
        {
            // Texels on each side that the Gaussian is normalised over.
            const int Extent = 14;

            internal readonly int Width, Height;
            internal readonly Pass Pass;
            // Weight of each tap for red, green, blue and alpha.
            internal readonly Vector4[] Weights;
            // Distance of each tap from the pixel, in texels.
            internal readonly float[] Offsets;

            internal Layer(int width, int height, bool first)
            {
                Width = width;
                Height = height;
                Pass = first ? Pass.Blur3 : Pass.Blur5;

                // Red spreads the most, which gives the glare its warm rim. Alpha stays sharp.
                double spread = first ? 1.1 : 2.2 * 0.8660254;
                double[] red = Gaussian(spread);
                double[] green = Gaussian(spread * 540 / 615);
                double[] blue = Gaussian(spread * 465 / 615);
                double[] alpha = Gaussian(1e-8);

                int taps = first ? 3 : 5;
                Weights = new Vector4[taps];
                Offsets = new float[taps];
                Weights[0] = new Vector4((float)red[0], (float)green[0], (float)blue[0], (float)alpha[0]);

                // Every other tap lies between two texels and lets the linear filter mix them. The
                // weights are not raised to a sum of 1 for the texels beyond the last tap.
                for (int near = 1; near < taps; near += 2)
                {
                    int far = near + 1;
                    var weight = new Vector4(
                        (float)(red[near] + red[far]), (float)(green[near] + green[far]),
                        (float)(blue[near] + blue[far]), (float)(alpha[near] + alpha[far]));
                    // Each colour has its own best point, but a tap has only one place.
                    float offset = (float)(near + (FarShare(red, near) + FarShare(green, near)
                        + FarShare(blue, near) + FarShare(alpha, near)) / 4);

                    Weights[near] = Weights[far] = weight;
                    Offsets[near] = offset;
                    Offsets[far] = -offset;
                }
            }

            // Weights of the texels at distance 0, 1, 2... on one side.
            static double[] Gaussian(double deviation)
            {
                var weights = new double[Extent + 1];
                double sum = 0;
                for (int n = 0; n <= Extent; n++)
                {
                    weights[n] = System.Math.Exp(-n * n / (2 * deviation * deviation));
                    sum += n == 0 ? weights[n] : 2 * weights[n];
                }
                for (int n = 0; n <= Extent; n++) weights[n] /= sum;
                return weights;
            }

            // How far the mixing point lies from texel "near" towards the next one. A colour
            // without weight there (alpha) counts with the farther texel.
            static double FarShare(double[] weights, int near)
            {
                double both = weights[near] + weights[near + 1];
                return both > 0 ? weights[near + 1] / both : 1;
            }
        }

        internal sealed class Controls
        {
            static readonly ulong Command=TrinityArchive.Hash("EffGlareControl");
            internal readonly Profile Preset;
            internal float Strength,Threshold;
            internal Controls(Profile profile)
            {
                Preset=profile;
                Strength=profile.Strength;
                Threshold=profile.Threshold;
            }

            // As in Shield. A reset targets the original light
            // preset. A second camera owns a different set of controls.
            internal bool Add(ulong command,ReadOnlyMemory<byte> payload,int start,int end,
                Action<int,Action> at,Action<int,int,Action<float>> curve)
            {
                if (command!=Command) return false;
                if (payload.Length!=20) throw new InvalidDataException("Invalid Shield glare command");
                int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
                if (payload.Span[16]!=0) return true;
                bool reset=payload.Span[0]!=0;
                float strength=reset ? Preset.Strength : BitConverter.Int32BitsToSingle(Word(1));
                float threshold=reset ? Preset.Threshold : BitConverter.Int32BitsToSingle(Word(2));
                int ease=Word(3);
                if (!float.IsFinite(strength) || !float.IsFinite(threshold))
                    throw new InvalidDataException("Non-finite Shield glare command");
                at(start,()=>{
                    float from=Strength,cut=Threshold;
                    curve(start,NatDexMoveMedia.GalarTaskEnd(start,end),time=>{
                        float t=NatDexMoveMedia.ScriptEase(ease,time);
                        Strength=time>=1 ? strength : from+(strength-from)*t;
                        Threshold=time>=1 ? threshold : cut+(threshold-cut)*t;
                    });
                });
                return true;
            }
        }

        static int Number(string text)
        {
            if (!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int value))
                throw new InvalidDataException("Invalid Shield TexUtil number");
            return value;
        }

        // TexUtil_NVN_NX is a length-prefixed zlib member in .rodata. Probe
        // only the fixed header before allocating the declared size. There are
        // other compressed banks in the same executable, including other .tfxo.
        internal static byte[] Bank(byte[] ro)
        {
            var prefix=new byte[80];
            int probes=0;
            for (int i=4;i<=ro.Length-6;i++)
            {
                if (ro[i]!=0x78 || (ro[i+1]&32)!=0 || (0x7800+ro[i+1])%31!=0) continue;
                int size=BitConverter.ToInt32(ro,i-4);
                if (size<80 || size>64<<20) continue;
                if (++probes>1024) throw new InvalidDataException("Excessive Shield TexUtil candidates");
                using var z=new ZLibStream(new MemoryStream(ro,i,ro.Length-i,false),CompressionMode.Decompress);
                try { z.ReadExactly(prefix); }
                catch (Exception e) when (e is InvalidDataException or IOException) { continue; }          // (memory only)
                if (Encoding.ASCII.GetString(prefix,0,11)!=".tfxo file\0" ||
                    Encoding.ASCII.GetString(prefix,64,15)!="TexUtil_NVN_NX\n") continue;
                var result=new byte[size];
                prefix.CopyTo(result,0);
                z.ReadExactly(result.AsSpan(prefix.Length));
                if (z.ReadByte()!=-1) throw new InvalidDataException("Oversized Shield TexUtil bank");
                return result;
            }
            throw new InvalidDataException("Shield TexUtil bank missing");
        }

        internal void ReadPrograms(byte[] data)
        {
            string Field(int at,int size)
            {
                int end=Array.IndexOf(data,(byte)0,at,size);
                if (end<0) throw new InvalidDataException("Unterminated Shield TexUtil field");
                return Encoding.ASCII.GetString(data,at,end-at);
            }
            if (data.Length<80 || Field(0,16)!=".tfxo file" || Number(Field(16,16))!=data.Length-64)
                throw new InvalidDataException("Invalid Shield TexUtil header");
            int size=Number(Field(32,16)),count=Number(Field(48,8));
            if (size<16 || size>2<<20 || count<1 || count>MaxEntries || 64+size+256*count>data.Length)
                throw new InvalidDataException("Invalid Shield TexUtil directory");
            int table=64+size,blob=table+count*256;
            int Word(int at)=>BitConverter.ToInt32(data,at);
            Stage Shader(string name,int index,bool vertex)
            {
                if (index>=count) throw new InvalidDataException("Invalid Shield TexUtil index");
                int at=table+index*256;
                if (Field(at,224)!="TexUtil_NVN_NX\\"+name+(vertex ? ".vso":".pso"))
                    throw new InvalidDataException("Mismatched Shield TexUtil stage");
                int offset=Number(Field(at+224,16)),length=Number(Field(at+240,16));
                if (length<2852 || offset>data.Length-blob-length)
                    throw new InvalidDataException("Invalid Shield TexUtil range");
                int start=blob+offset,control=start+720,code=start+2848;
                if (Word(start)!=0x19866891 || Word(control)!=unchecked((int)0x98761234) || Word(code)!=0x12345678)
                    throw new InvalidDataException("Unknown Shield NVN program");
                int c=Word(control+0x700),end=Word(control+0x704),header=Word(control+0x708);
                if (header!=48 || c<header+80 || end<c || end>length-2848 || end-header>MaxProgram)
                    throw new InvalidDataException("Invalid Shield NVN range");
                return new Stage(index,data.AsSpan(code+header,end-header).ToArray(),data.AsSpan(code+c,end-c).ToArray(),vertex);
            }

            using var lines=new StringReader(Encoding.ASCII.GetString(data,64,size));
            if (lines.ReadLine()!="TexUtil_NVN_NX") throw new InvalidDataException("Invalid Shield TexUtil bank");
            int rows=Number(lines.ReadLine());
            if (rows>MaxEntries) throw new InvalidDataException("Oversized Shield technique table");
            var wanted=new Dictionary<string,Pass>();
            foreach (Pass p in Enum.GetValues(typeof(Pass))) wanted.Add(Name(p),p);
            for (int i=0;i<rows;i++)
            {
                string row=lines.ReadLine();
                if (row==null || row.Length>2048) throw new InvalidDataException("Invalid Shield technique row");
                var fields=row.Split(',');
                if (!wanted.TryGetValue(fields[0],out var pass)) continue;
                if (fields.Length!=5 || !passes.TryAdd(pass,(Shader(fields[1],Number(fields[2]),true),
                    Shader(fields[3],Number(fields[4]),false)))) throw new InvalidDataException("Invalid Shield technique");
            }
            if (passes.Count!=wanted.Count) throw new InvalidDataException("Incomplete Shield glare programs");
        }

        internal void Add(int area,int variant,Profile p)
        {
            if ((uint)area>=1000 || (uint)variant>=5 || !presets.TryAdd((area,variant),p))
                throw new InvalidDataException("Invalid Shield glare preset key");
        }

        internal byte[] Encode()
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(1);
            w.Write(presets.Count);
            foreach (var pair in presets)
            {
                var p=pair.Value;
                w.Write(pair.Key.Item1); w.Write(pair.Key.Item2);
                w.Write(p.AutoExposure); w.Write(p.ExposureEV); w.Write(p.Tonemap);
                w.Write(p.Enabled); w.Write(p.Filter); w.Write(p.Strength); w.Write(p.Threshold); w.Write(p.Remap);
            }
            void Write(Stage s)
            {
                w.Write(s.Index);
                w.Write(s.Code.Length); w.Write(s.Code);
                w.Write(s.C1.Length); w.Write(s.C1);
            }
            foreach (Pass id in Enum.GetValues(typeof(Pass)))
            {
                var pair=Program(id);
                Write(pair.vertex); Write(pair.pixel);
            }
            return stream.ToArray();
        }

        internal static GalarGlare Decode(byte[] packet)
        {
            using var r=new BinaryReader(new MemoryStream(packet,false));
            if (packet.Length>MaxPacket || r.ReadInt32()!=1) throw new InvalidDataException("Invalid Shield glare version");
            int count=r.ReadInt32();
            if (count<1 || count>5000) throw new InvalidDataException("Invalid Shield preset count");
            var result=new GalarGlare();
            for (int i=0;i<count;i++)
                result.Add(r.ReadInt32(),r.ReadInt32(),new Profile(r.ReadByte(),r.ReadSingle(),r.ReadInt32(),
                    r.ReadByte(),r.ReadInt32(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()));
            byte[] Part()
            {
                int n=r.ReadInt32();
                if ((uint)n>MaxProgram || n>packet.Length-r.BaseStream.Position)
                    throw new InvalidDataException("Invalid Shield shader size");
                return r.ReadBytes(n);
            }
            Stage Read(bool vertex)
            {
                var s=new Stage(r.ReadInt32(),Part(),Part(),vertex);
                if (!s.Code.AsSpan().EndsWith(s.C1) || s.Code.Length-s.C1.Length<80)
                    throw new InvalidDataException("Mismatched Shield shader constants");
                return s;
            }
            foreach (Pass p in Enum.GetValues(typeof(Pass))) result.passes.Add(p,(Read(true),Read(false)));
            if (r.BaseStream.Position!=packet.Length) throw new InvalidDataException("Trailing Shield glare bytes");
            return result;
        }

        internal static GalarGlare Load(string directory)
        {
            string path=Path.Combine(directory,FileName);
            if (!File.Exists(path)) return null;
            if (File.Length(path)>MaxPacket) throw new InvalidDataException("Oversized Shield glare file");
            return Decode(File.ReadAllBytes(path));
        }

        internal static void Export(string root,string directory,IKrakenDecoder decoder,Action<string> report,Func<bool> cancelled)
        {
            string pack=Path.Combine(root,"romfs/bin/archive/field/resident/lightpreset.gfpak");
            string main=Path.Combine(root,"exefs/main");
            if (!File.Exists(pack) || !File.Exists(main))
            {
                report("Sword/Shield glare unavailable without lightpreset.gfpak and exefs/main.");
                return;
            }
            try
            {
                var presets=new GfPack(pack,decoder);
                var result=new GalarGlare();
                for (int area=0;area<1000;area++)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    for (int variant=0;variant<5;variant++)
                    {
                        string name=FormattableString.Invariant($"fel_{area:000}_{variant:00}.gfbpfx");
                        if (presets.Has(name)) result.Add(area,variant,Profile.Read(presets.Read(name)));
                    }
                }
                if (result.Count==0) throw new InvalidDataException("No Shield light presets");
                if (File.Length(main)>128<<20) throw new InvalidDataException("Oversized Shield executable");
                byte[] nso=File.ReadAllBytes(main);
                if (nso.Length<256 || BitConverter.ToUInt32(nso,0x18)>64<<20 || BitConverter.ToUInt32(nso,0x28)>64<<20)
                    throw new InvalidDataException("Invalid Shield segment sizes");
                result.ReadPrograms(Bank(NsoImage.Read(nso).Rodata));
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory,FileName),result.Encode());
                report($"Sword/Shield glare: {result.Count} light presets and {result.passes.Count} TexUtil passes.");
            }
            catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException or ConvertException))
            {
                report("Sword/Shield glare unavailable: "+SourceFiles.Why(e));
            }
        }
    }
}
