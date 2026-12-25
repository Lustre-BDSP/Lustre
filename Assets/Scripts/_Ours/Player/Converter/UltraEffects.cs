// PC platform layer: read local Ultra Sun battle resources.
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static partial class UltraEffects
    {
        const int Limit = 16 << 20;

        static InvalidDataException Invalid() => new InvalidDataException("Invalid Ultra Sun battle resource");

        // LZ11 back references can overlap the destination, including runs of a single byte.
        internal static byte[] Expand(byte[] input)
        {
            if (input.Length < 4) throw Invalid();
            if (input[0] != 17) return input;
            int length = BitConverter.ToInt32(input, 0) >> 8 & 0xffffff;
            int cursor = 4;
            int Next() => cursor < input.Length ? input[cursor++] : throw Invalid();
            if (length == 0)
                length = Next() | Next() << 8 | Next() << 16 | Next() << 24;
            if (length < 1 || length > Limit) throw Invalid();
            var output = new byte[length];
            int end = 0;
            while (end < length)
            {
                int flags = Next();
                for (int bit = 128; bit != 0 && end < length; bit >>= 1)
                {
                    if ((flags & bit) == 0)
                    {
                        output[end++] = (byte)Next();
                        continue;
                    }
                    int first = Next();
                    int count = first >> 4;
                    int low = first & 15;
                    if (count < 2)
                    {
                        int offset = count == 0 ? 17 : 273;
                        if (count == 1) low = low * 256 + Next();
                        int b = Next();
                        count = offset + low * 16 + (b >> 4);
                        low = b & 15;
                    }
                    else count++;
                    int distance = low * 256 + Next() + 1;
                    if (distance > end || count > length - end) throw Invalid();
                    while (count-- > 0)
                    {
                        output[end] = output[end - distance];
                        end++;
                    }
                }
            }
            return output;
        }

        static byte[] Read(BinaryReader reader, long start, int size)
        {
            if (size < 0 || size > Limit || start < 0 || start > reader.BaseStream.Length - size) throw Invalid();
            reader.BaseStream.Position = start;
            byte[] result = reader.ReadBytes(size);
            if (result.Length != size) throw Invalid();
            return result;
        }

        static int Word(byte[] bytes, int index)
        {
            if (index < 0 || index > bytes.Length - 4) throw Invalid();
            return BitConverter.ToInt32(bytes, index);
        }

        // Follow the three directory components directly. Never turn a name
        // in the provided RomFS into an output path on the host.
        static int Child(byte[] table, int entry, int nameOffset, string wanted)
        {
            for (int budget = table.Length / nameOffset; budget > 0 && entry >= 0; budget--)
            {
                if (entry > table.Length - nameOffset - 6) throw Invalid();
                int p = entry + nameOffset;
                if (Word(table,p)==2*wanted.Length && p<=table.Length-4-2*wanted.Length &&
                    Encoding.Unicode.GetString(table,p+4,2*wanted.Length)==wanted) return entry;
                entry = Word(table, entry + 4);
            }
            throw Invalid();
        }

        internal static bool IsArchive(string path)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            return reader.ReadUInt32() == 0x47415243;
        }

        static long Locate(BinaryReader reader, char bank = '7', char folder = '8', char group = '0',bool sound=false)
        {
            var header = Read(reader, 0, 512);
            if (Word(header, 0) == 0x47415243) return 0;
            long partition = Word(header, 256) == 0x4453434e ? Word(header, 0x120) * 512L : 0;
            header = Read(reader, partition, 512);
            if (Word(header, 256) != 0x4843434e) throw Invalid();
            long rom = partition + Word(header, 0x1b0) * 512L;
            var iv = Read(reader, rom, 96);
            if (Encoding.ASCII.GetString(iv, 0, 4) != "IVFC")
                throw new InvalidDataException("Provide an extracted or decrypted Ultra Sun dump.");
            int shift = Word(iv, 76);
            if (shift < 9 || shift > 24) throw Invalid();
            long block = 1L << shift;
            long root = rom + ((96L + Word(iv, 8) + block - 1) & -block);
            var index = Read(reader, root, 40);
            var dirs = Read(reader, root + Word(index, 12), Word(index, 16));
            var files = Read(reader, root + Word(index, 28), Word(index, 32));
            int dir = 0;
            var path=sound ? new[]{"data","sound"} : new[]{"a",group.ToString(),folder.ToString()};
            foreach (string name in path) dir = Child(dirs, Word(dirs, dir + 8), 20, name);
            int file = Child(files, Word(dirs, dir + 12), 28, sound ? "niji_sound.bcsar" : bank.ToString());
            return checked(root + Word(index, 36) + BitConverter.ToInt64(files, file + 8));
        }

        // SESD v3 records have no length field. Decode only the command
        // layouts used by the cut-in and reject unknown layouts before
        // advancing into the next record.
        internal sealed class BondScene
        {
            internal readonly int Duration;
            internal readonly bool Burst;
            internal readonly Dictionary<int,float> Height=new();
            readonly List<(int id,int start,int end,float size)> modelSizes=new();
            internal float ModelScale(int id,float frame)
            {
                float scale=1;
                foreach (var key in modelSizes)
                    if (key.id==id && frame>=key.start)
                        scale=frame>=key.end ? key.size :
                            scale+(key.size-scale)*(frame-key.start)/(key.end-key.start);
                return scale;
            }
            internal int Hide=-1, Exchange=-1, Reveal=-1, Appeal=-1;
            internal int HideTrainers=-1, HideOthers=-1, RestoreTrainers=-1, RestoreOthers=-1;
            internal int FadeStart=-1, FieldReturn=-1, FadeEnd=-1;
            internal (float r,float g,float b) FadeColor;
            internal float FadeOpacity(int frame)
            {
                if (frame<=FadeStart || frame>=FadeEnd) return 0;
                return frame<FieldReturn ? (frame-FadeStart)/(float)(FieldReturn-FadeStart)
                    : (FadeEnd-frame)/(float)(FadeEnd-FieldReturn);
            }
            internal readonly List<(int start,int end,float r,float g,float b,float a)> Background=new();
            internal readonly List<(int id,int start,int end)> Particles=new(), Models=new();
            internal readonly Dictionary<int,int> Motions=new();
            internal readonly Dictionary<int,float> Scale=new();
            internal int AppealSlot=-1;
            internal readonly Dictionary<int,int> StopEmission=new();
            internal float WipeDepth;
            internal readonly Dictionary<int,float> ScreenDepth=new();
            internal readonly Dictionary<int,int> Attachments=new();
            readonly List<(int id,int start,int end,float size)> particleSizes=new();

            internal float ParticleScale(int id,float frame)
            {
                float scale=1;
                foreach (var key in particleSizes)
                    if (key.id==id && frame>=key.start)
                        scale=frame>=key.end ? key.size :
                            scale+(key.size-scale)*(frame-key.start)/(key.end-key.start);
                return scale;
            }
            internal readonly List<(int start,int end,int node,float distance,float elevation,float target,float lens,int curve)> Camera=new();
            internal readonly List<(int start,int end,float from,float to,float cycles,int axis)> Shakes=new();

            internal readonly List<(string name,int slot,int start,int end,float r,float g,float b,float a)> Colors=new();

            // The two circular ramps use complementary arcs. The lens
            // has its own linear interpolator, even during a curved move.
            internal static float Ramp(int curve,float t) => curve switch
            {
                0 => t,
                1 => (float)Math.Sqrt(t*(2-t)),
                2 => 1-(float)Math.Sqrt((1-t)*(1+t)),
                3 => (float)(.5-.5*Math.Cos(Math.PI*t)),
                _ => throw Invalid()
            };

            internal (float distance,float elevation,float target,float lens) Eye(float frame,float initialLens,float pivot)
            {
                float distance=0,elevation=0,target=0,lens=initialLens;
                foreach (var shot in Camera)
                {
                    if (frame<shot.start) break;
                    float t=frame>=shot.end ? 1 : (frame-shot.start)/(shot.end-shot.start);
                    float amount=Ramp(shot.curve,t);
                    // Resolve both ends in floor space. Switching reference
                    // joints must not teleport the eye at the start of a move.
                    float origin=shot.node is 0 or 16 ? 0 : pivot;
                    distance+=(shot.distance-distance)*amount;
                    elevation+=(origin+shot.elevation-elevation)*amount;
                    target+=(origin+shot.target-target)*amount;
                    if (shot.lens!=0) lens+=(shot.lens-lens)*t;
                    if (t<1) break;
                }
                return (distance,elevation,target,lens);
            }

            internal (float x,float y,float z) Shake(float frame)
            {
                float x=0,y=0,z=0;
                foreach (var cue in Shakes)
                {
                    if (frame<cue.start || frame>=cue.end) continue;
                    float t=(frame-cue.start)/(cue.end-cue.start);
                    float amplitude=cue.from+(cue.to-cue.from)*t;
                    float value=amplitude*(float)Math.Sin(2*Math.PI*cue.cycles*t);
                    if (cue.axis==0) x=value;
                    else if (cue.axis==1) y=value;
                    else z=value;
                }
                return (x,y,z);
            }

            internal BondScene(byte[] bytes,bool burst=false)
            {
                Burst=burst;
                if (Word(bytes,0)!=0x44534553 || Word(bytes,4)!=3) throw Invalid();
                Duration=Word(bytes,12);
                if (Duration<1 || Duration>900 || bytes.Length>65536) throw Invalid();
                var groups=new Dictionary<int,int>();
                var effects=new Dictionary<int,int>();
                int p=16;
                while (Word(bytes,p)!=-1)
                {
                    int start=Word(bytes,p), end=Word(bytes,p+4), group=Word(bytes,p+8);
                    int code=(int)((uint)Word(bytes,p+12)>>16);
                    if (start<0 || end<start || end>Duration) throw Invalid();
                    int count=code switch {
                        4 when burst => 0,
                        3 or 101 or 125 when burst => 1,
                        19 or 90 when burst => 2,
                        126 when burst => 4,
                        51 or 191 => 0,
                        11 or 36 or 105 or 117 or 156 or 169 => 1,
                        10 or 21 or 97 or 124 or 172 => 2,
                        14 or 88 => 3,
                        40 or 53 or 57 or 69 or 72 or 75 or 76 or 111 or 123 => 4,
                        5 or 50 or 110 or 122 => 5,
                        103 or 104 => 6, 86 => 13, // Fixed 32-byte node name, then five words.
                        96 => 7, 62 => 8, 22 => 9, 54 or 73 => 11, 34 => 15,
                        _ => throw Invalid()
                    };
                    p+=16;
                    if (p>bytes.Length-count*4) throw Invalid();
                    int Arg(int i) => Word(bytes,p+4*i);
                    float Scalar(int i) => BitConverter.Int32BitsToSingle(Arg(i));
                    switch (code)
                    {
                        case 10 when Arg(0)==0:
                            if (Arg(1)==0) Hide=start; else Reveal=start;
                            break;
                        case 10 when Arg(0)==1:
                            if (Arg(1)==0) HideOthers=start; else RestoreOthers=start;
                            break;
                        case 156:
                            if (Arg(0)==0) HideTrainers=start; else RestoreTrainers=start;
                            break;
                        case 126:
                            if (Arg(0)!=0 || start>=end || FadeStart>=0) throw Invalid();
                            FadeStart=start;
                            FieldReturn=end;
                            float Component(int i) => Scalar(i)>=0 && Scalar(i)<=255 ? Scalar(i)/255f : throw Invalid();
                            FadeColor=(Component(1),Component(2),Component(3));
                            break;
                        case 125:
                            if (Arg(0)!=0 || start!=FieldReturn || end<=start || FadeEnd>=0) throw Invalid();
                            FadeEnd=end;
                            break;
                        case 123:
                            Background.Add((start,end,Scalar(0),Scalar(1),Scalar(2),Scalar(3)));
                            break;
                        case 172 when Arg(0)==0: Exchange=start; break;
                        case 14 when Arg(0)==0:
                            Appeal=start;
                            AppealSlot=Arg(1);
                            break;
                        case 50:
                            if (burst ? Arg(0) is not (>=1445 and <=1457 or 1539) : Arg(0) is <1420 or >1426) throw Invalid();
                            effects[group]=Arg(0);
                            Particles.Add((Arg(0),start,end));
                            break;
                        case 51:
                            if (!effects.TryGetValue(group,out int stopped)) throw Invalid();
                            StopEmission[stopped]=start;
                            break;
                        case 53:
                            if (!effects.TryGetValue(group,out int screen) || !(Scalar(2)>0 && Scalar(2)<10000))
                                throw Invalid();
                            ScreenDepth[screen]=Scalar(2);
                            break;
                        case 54:
                            if (!effects.TryGetValue(group,out int attached)) throw Invalid();
                            Attachments[attached]=Arg(1);
                            if (!(Math.Abs(Scalar(3))<10000)) throw Invalid();
                            Height[attached]=Scalar(3);
                            break;
                        case 57:
                            if (!effects.TryGetValue(group,out int fx) || !(Scalar(0)>0 && Scalar(0)<100) ||
                                Scalar(0)!=Scalar(1) || Scalar(0)!=Scalar(2)) throw Invalid();
                            // Cmd 57/75 use the scale attained at this key's start
                            // as the multiplier basis (as on the Z timelines).
                            float size=Scalar(0)*(Arg(3)!=0 ? ParticleScale(fx,start) : 1);
                            if (!(size>0 && size<100)) throw Invalid();
                            particleSizes.Add((fx,start,end,size));
                            break;
                        case 69:
                            if (burst ? Arg(0) is not (4350 or 4648) : Arg(0) is <4329 or >4332) throw Invalid();
                            groups[group]=Arg(0);
                            Models.Add((Arg(0),start,end));
                            break;
                        case 75:
                            // The Ultra charge contracts before expanding again.
                            float scale=Scalar(0);
                            if (!groups.TryGetValue(group,out int id) || !(scale>0 && scale<100) ||
                                scale!=Scalar(1) || scale!=Scalar(2)) throw Invalid();
                            if (Arg(3)!=0) scale*=ModelScale(id,start);
                            if (!(scale>0 && scale<100)) throw Invalid();
                            Scale[id]=scale;
                            modelSizes.Add((id,start,end,scale));
                            break;
                        case 72:
                            if (!groups.TryGetValue(group,out int plane) || plane!=4331 ||
                                !(Scalar(2)>0 && Scalar(2)<10000)) throw Invalid();
                            WipeDepth=Scalar(2);
                            break;
                        case 86:
                            string name=Encoding.ASCII.GetString(bytes,p,32).TrimEnd('\0');
                            if ((uint)Arg(8)>5) throw Invalid();
                            Colors.Add((name,Arg(8),start,end,Scalar(9),Scalar(10),Scalar(11),Scalar(12)));
                            break;
                        case 88:
                            if (!groups.TryGetValue(group,out int model) ||
                                (burst ? (model,Arg(0)) is not ((4350,4352) or (4648,4655)) : Arg(0) is <4333 or >4336) ||
                                !Motions.TryAdd(model,Arg(0))) throw Invalid();
                            break;
                        case 34:
                            float distance=Scalar(4), elevation=Scalar(3), target=Scalar(6);
                            if (!(distance>0 && distance<10000 && Math.Abs(elevation)<10000 && Math.Abs(target)<10000)) throw Invalid();
                            float lens=Scalar(8);
                            if ((burst ? Arg(1) is not (0 or 4 or 6 or 15) : Arg(1) is not (15 or 16)) || (uint)Arg(14)>3 || !(lens>=0 && lens<180) ||
                                (Camera.Count==0 && start!=end)) throw Invalid();
                            Camera.Add((start,end,Arg(1),distance,elevation,target,lens,Arg(14)));
                            break;
                        case 40:
                            if (end<=start || (uint)Arg(3)>2 || !(Math.Abs(Scalar(0))<10000 &&
                                Math.Abs(Scalar(1))<10000 && Math.Abs(Scalar(2))<10000)) throw Invalid();
                            Shakes.Add((start,end,Scalar(0),Scalar(1),Scalar(2),Arg(3)));
                            break;
                    }
                    p+=4*count;
                }
                if (p+4!=bytes.Length || Hide<0 || Exchange<Hide || Reveal<=Exchange ||
                    Appeal<Reveal || Appeal>=Duration || Camera.Count==0) throw Invalid();
                if (burst && FadeEnd<0) throw Invalid();
                int meshes=burst ? 2 : 4;
                if (Models.Count!=meshes || Motions.Count!=meshes || Scale.Count!=meshes ||
                    Particles.Count!=(burst ? 14 : 7) || (!burst && WipeDepth<=0)) throw Invalid();
            }
        }

        static byte[] Entry(BinaryReader reader,long offsets,long allocation,long data,int id)
        {
            int record = Word(Read(reader, offsets + 12 + id * 4, 4), 0);
            var span = Read(reader, allocation + 12 + record, 16);
            int first = Word(span, 4), last = Word(span, 8);
            if ((Word(span, 0) & 1) == 0 || first < 0 || last <= first) throw Invalid();
            return Expand(Read(reader, data + first, last - first));
        }

        // The common message files are one GARC per language, a/0/3/0-9 in Lumi's language order. Null when an extracted
        // folder lacks that language.
        internal static byte[] UltraText(string source,int language,int file)
        {
            if (language is < 0 or > 9) throw Invalid();
            bool folder=Directory.Exists(source);
            string path=folder ? Path.Combine(source,"a/0/3/"+language) : source;
            // A lone GARC is a model archive, not the game image.
            if (!File.Exists(path) || IsArchive(path)!=folder) return null;
            using var reader=new BinaryReader(File.OpenRead(path));
            long start=Locate(reader,(char)('0'+language),'3');
            var header=Read(reader,start,36);
            if (Word(header,0)!=0x47415243) throw Invalid();
            long offsets=start+Word(header,4);
            var index=Read(reader,offsets,12);
            if (Word(index,0)!=0x4641544f || (uint)file>=BitConverter.ToUInt16(index,8)) throw Invalid();
            return Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),file);
        }

        /// <summary>Ultra Sun's item icons (a/0/6/1), each a small 3DS layout picture; MegaItems knows which item has which. Null when the source
        /// has no such archive.</summary>
        internal static Func<int,byte[]> ItemIcons(string source) =>
            Menu(source,'1',count=>count==769 ? Enumerable.Range(0,count) : throw Invalid()) is { } icons ? i=>icons[i] : null;

        /// <summary>The layout archive (SARC) of Ultra Sun's move list in battle, with the buttons of Mega Evolution, Z-Power and Ultra Burst.
        /// Null when the source has none.</summary>
        internal static byte[] BattleMenu(string source)
        {
            if (Menu(source,'7',count=>count>8 ? new[]{8} : throw Invalid()) is not { } files) return null;
            // (a table of the layout's names comes first)
            int start=files[0].AsSpan().IndexOf(new byte[]{0x53,0x41,0x52,0x43});
            return start<0 ? throw Invalid() : files[0][start..];
        }

        // Files of one of the menus' archives, a/0/6/x.
        static byte[][] Menu(string source,char bank,Func<int,IEnumerable<int>> wanted)
        {
            if (string.IsNullOrEmpty(source)) return null;
            bool folder=Directory.Exists(source);
            string path=folder ? Path.Combine(source,"a/0/6/"+bank) : source;
            if (!File.Exists(path) || IsArchive(path)!=folder) return null;
            using var reader=new BinaryReader(File.OpenRead(path));
            long start=Locate(reader,bank,'6');
            var header=Read(reader,start,36);
            if (Word(header,0)!=0x47415243) throw Invalid();
            long offsets=start+Word(header,4);
            var index=Read(reader,offsets,12);
            if (Word(index,0)!=0x4641544f) throw Invalid();
            return wanted(BitConverter.ToUInt16(index,8)).Select(i=>Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),i)).ToArray();
        }

        static T PersonalArchive<T>(string source,Func<Func<int,byte[]>,T> read)
        {
            string path=Directory.Exists(source) ? Path.Combine(source,"a/0/1/7") : source;
            using var reader=new BinaryReader(File.OpenRead(path));
            long start=Locate(reader,'7','1');
            var header=Read(reader,start,36);
            if (Word(header,0)!=0x47415243) throw Invalid();
            long offsets=start+Word(header,4);
            var index=Read(reader,offsets,12);
            int count=BitConverter.ToUInt16(index,8);
            byte[] Personal(int id)
            {
                if ((uint)id>=count) throw Invalid();
                var row=Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),id);
                if (row.Length!=84) throw Invalid();
                return row;
            }
            return read(Personal);
        }

        // Ultra Sun's Mega Evolution table (a/0/1/5, one 16-byte entry per species): two (form, method, argument, 0) rows,
        // method 1 = holding the item named by the argument, 2 = knowing a move (Rayquaza: Dragon Ascent). Primal Reversion
        // is not in it: the orbs are fixed in the battle code, as Z-A's importer has them. Empty without the personal GARC.
        internal static List<MegaRule> UltraMega(string source)
        {
            if (string.IsNullOrEmpty(source) || (Directory.Exists(source)
                ? !File.Exists(Path.Combine(source,"a/0/1/7")) || !File.Exists(Path.Combine(source,"a/0/1/5")) : IsArchive(source)))
                return new List<MegaRule>();
            return PersonalArchive(source,Personal =>
            {
                string path=Directory.Exists(source) ? Path.Combine(source,"a/0/1/5") : source;
                using var reader=new BinaryReader(File.OpenRead(path));
                long start=Locate(reader,'5','1');
                var header=Read(reader,start,36);
                if (Word(header,0)!=0x47415243) throw Invalid();
                long offsets=start+Word(header,4);
                var index=Read(reader,offsets,12);
                if (BitConverter.ToUInt16(index,8)<808) throw Invalid();
                var rules=new List<MegaRule>();
                int[] Values(byte[] r) => new int[]{ r[6],r[7],r[24],r[25],r[26],r[0],r[1],r[2],r[4],r[5],r[3],
                    BitConverter.ToUInt16(r,36),BitConverter.ToUInt16(r,38) };
                byte[] Form(int species,int form)
                {
                    var basis=Personal(species);
                    int first=BitConverter.ToUInt16(basis,28);
                    if (first<=807 || form>=basis[32]) throw Invalid();
                    return Personal(first+form-1);
                }
                for (int species=1;species<=807;species++)
                {
                    var entry=Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),species);
                    if (entry.Length!=16) throw Invalid();
                    for (int p=0;p<16;p+=8)
                    {
                        int form=BitConverter.ToUInt16(entry,p), method=BitConverter.ToUInt16(entry,p+2), item=BitConverter.ToUInt16(entry,p+4);
                        if (form==0) continue;
                        if (method is not (1 or 2) || (method==1) != (item!=0) || form>63) throw Invalid();
                        rules.Add(new MegaRule { Species=species, To=form, Item=item, Move=method==2 ? 620 : 0, Values=Values(Form(species,form)),
                            Base=Values(Personal(species))[5..11] });
                    }
                }
                foreach (var (species,orb) in new[]{(382,535),(383,534)})
                    rules.Add(new MegaRule { Species=species, To=1, Item=orb, Primal=true, Values=Values(Form(species,1)),
                        Base=Values(Personal(species))[5..11] });
                if (rules.Count==0) throw Invalid();
                return rules;
            });
        }

        internal static byte[] UltraPersonal(string source) => PersonalArchive(source,Personal =>
        {
            var basis=Personal(800);
            int first=BitConverter.ToUInt16(basis,28);
            if (basis[32]!=4 || first<=807) throw Invalid();
            return Personal(first+2);
        });

        // Signature compatibility belongs to a specific personal form. In
        // particular the same held crystal can work on several species.
        internal readonly struct Signature
        {
            public readonly int Species, Form, Item, Move, Result;
            public Signature(int species,int form,int item,int move,int result) =>
                (Species,Form,Item,Move,Result)=(species,form,item,move,result);
        }

        internal static List<Signature> Signatures(Func<int,byte[]> personal)
        {
            var rows=new List<Signature>();
            for (int species=1;species<=807;species++)
            {
                var basis=personal(species);
                if (basis.Length!=84) throw Invalid();
                int first=BitConverter.ToUInt16(basis,28);
                // Cosmetic variants without personal rows share the base.
                int forms=first==0 ? 1 : basis[32];
                if (first!=0 && first<=807) throw Invalid();
                for (int form=0;form<forms;form++)
                {
                    var row=form==0 ? basis : personal(first+form-1);
                    if (row.Length!=84) throw Invalid();
                    int item=BitConverter.ToUInt16(row,76);
                    if (item==0) continue;
                    int move=BitConverter.ToUInt16(row,78);
                    int result=BitConverter.ToUInt16(row,80);
                    // Reject references to a bag-only duplicate or an
                    // unrelated slot before making any destination edits.
                    if (item is not (794 or >=798 and <=806 or 836 or >=921 and <=926)
                        || move is <1 or >728 || result is <658 or >728 || result==move)
                        throw Invalid();
                    rows.Add(new Signature(species,SourceForms.Own(species,form),item,move,result));
                }
            }
            return rows;
        }

        internal static List<Signature> ReadSignatures(string source)
        {
            // An effects-only GARC can still supply weather playback.
            if (string.IsNullOrEmpty(source) || (Directory.Exists(source)
                ? !File.Exists(Path.Combine(source,"a/0/1/7")) : IsArchive(source)))
                return new List<Signature>();
            return PersonalArchive(source,Signatures);
        }

        // WD stores a physical/special pair index and the actual Z power
        // per move, including multi-hit and variable-power exceptions.
        internal static List<(int move,int result,int power)> ZPowers(byte[] pack,List<(int move,int effect)> status=null)
        {
            if (pack.Length<8 || pack[0]!='W' || pack[1]!='D') throw Invalid();
            int count=BitConverter.ToUInt16(pack,2);
            if (count!=729 || pack.Length<8+count*4 || Word(pack,4+count*4)!=pack.Length)
                throw Invalid();
            int Offset(int id)
            {
                int offset=Word(pack,4+id*4);
                if (offset<8+count*4 || offset>pack.Length-40 || Word(pack,8+id*4)!=offset+40)
                    throw Invalid();
                return offset;
            }
            var rows=new List<(int,int,int)>();
            for (int id=1;id<count;id++)
            {
                int offset=Offset(id);
                int pair=BitConverter.ToUInt16(pack,offset+30);
                int power=pack[offset+32];
                int type=pack[offset],category=pack[offset+2];
                if (pair==0 && power==0)
                {
                    // Status Z-Moves retain their original ID and PP slot. Effect 0 (Metronome, Nature Power, Assist, Healing
                    // Wish, Lunar Dance) is a valid selection with no bonus; a status Z-Move itself (Extreme Evoboost) has 1 PP.
                    int effect=pack[offset+33];
                    if (category==0 && (effect!=0 || pack[offset+5]>1))
                    {
                        if (type>=18 || effect>30) throw Invalid();
                        status?.Add((id,effect));
                    }
                    continue;
                }
                if (type>=18 || category is not (1 or 2) || pair!=622+2*type || power==0)
                    throw Invalid();
                int result=pair+category-1;
                int z=Offset(result);
                if (pack[z]!=type || pack[z+2]!=category || pack[z+3]!=1 || pack[z+5]!=1)
                    throw Invalid();
                rows.Add((id,result,power));
            }
            return rows;
        }

        /// <summary>Lustre extension (option mega.znew): what Ultra Sun's own rows say about a move it has no row for. Steps:
        /// base power -> Z power over its ordinary moves (one hit, fixed base power). Hits: multi-hit moves with the same hits and
        /// power per hit that all have one Z power. Variable: a later variable-power move whose Gen 7 counterparts all have one Z
        /// power. Log: the steps, every row that breaks them, and every group that has no single answer.</summary>
        internal sealed class ZSteps
        {
            internal readonly List<(int power,int z)> Steps=new();
            internal readonly List<(int power,int min,int max,int z)> Hits=new();
            internal readonly List<(int move,int z)> Variable=new();
            internal readonly List<string> Log=new();
            /// <summary>Each Ultra Sun row's base power (1 = not fixed) and hits (0 = one hit).</summary>
            internal readonly Dictionary<int,(int basis,int min,int max)> Rows=new();

            /// <summary>A later multi-hit move: the value of Ultra Sun's moves with the
            /// same hits and power per hit when they all agree (matched), else the step for its power per hit.</summary>
            internal int MultiHit(int power,int min,int max,out bool matched)
            {
                foreach (var group in Hits)
                    if (group.power==power && group.min==min && group.max==max) { matched=true; return group.z; }
                matched=false;
                return Step(power);
            }

            /// <summary>The import log line for each later multi-hit move in the destination's move table: which rule gave its Z
            /// power. Moves: id, damage class, power per hit, fewest and most hits.</summary>
            internal void LogMultiHit(IEnumerable<(int move,int damage,int power,int min,int max)> moves)
            {
                foreach (var m in moves.OrderBy(m=>m.move))
                {
                    if (m.move<=728 || m.move is >=757 and <=774 || m.damage is not (1 or 2) || m.power<=1 || m.max<=1) continue;
                    int z=MultiHit(m.power,m.min,m.max,out bool matched);
                    Log.Add($"Multi-hit move {m.move} ({m.power} x {m.min}-{m.max}): Z power {z}, "+(matched ? "matched" : "step"));
                }
            }

            /// <summary>The step's Z power: the highest step at or below the base power (the lowest step below the first).</summary>
            internal int Step(int power)
            {
                int z=0;
                foreach (var s in Steps)
                {
                    if (z!=0 && s.power>power) break;
                    z=s.z;
                }
                return z;
            }
        }

        // Later moves with no fixed base power, and the Ultra Sun moves whose power is worked out the same way.
        static readonly (int move,string name,string basis,int[] like)[] VariableLike =
        {
            (732,"Pika Papow","friendship",new[]{216,218}),                      // Return, Frustration
            (877,"Ruination","half the target's HP",new[]{162,717}),              // Super Fang, Nature's Madness
            (894,"Comeuppance","the damage taken",new[]{68,243,368}),             // Counter, Mirror Coat, Metal Burst
            (912,"Hard Press","the target's remaining HP",new[]{378,462}),        // Wring Out, Crush Grip
        };

        // Record: +3 base power (1 = not fixed), +7 hits (low nibble the fewest, high nibble the most; 0 = one hit).
        internal static ZSteps DeriveZSteps(byte[] pack,List<(int move,int result,int power)> rows,ZSteps derived=null)
        {
            derived??=new ZSteps();
            var moves=rows.Select(r =>
            {
                int offset=Word(pack,4+r.move*4);
                return (r.move,basis:(int)pack[offset+3],min:pack[offset+7]&15,max:pack[offset+7]>>4,z:r.power);
            }).ToList();
            foreach (var m in moves) derived.Rows[m.move]=(m.basis,m.min,m.max);
            // Each base power's most common Z power, then the heaviest run of base powers whose Z power never goes down: a lone
            // base power above the next ones' value is a special case (V-create), not a step.
            var levels=moves.Where(m=>m.basis>1 && m.max<=1).GroupBy(m=>m.basis).OrderBy(g=>g.Key).Select(g =>
            {
                var top=g.GroupBy(m=>m.z).OrderByDescending(v=>v.Count()).ThenBy(v=>v.Key).First();
                return (power:g.Key,z:top.Key,count:top.Count());
            }).ToList();
            var best=new int[levels.Count];
            var previous=new int[levels.Count];
            for (int i=0;i<levels.Count;i++)
            {
                best[i]=levels[i].count;
                previous[i]=-1;
                for (int j=0;j<i;j++)
                    if (levels[j].z<=levels[i].z && best[j]+levels[i].count>best[i])
                    {
                        best[i]=best[j]+levels[i].count;
                        previous[i]=j;
                    }
            }
            var kept=new List<int>();
            int end=-1;
            for (int i=0;i<levels.Count;i++) if (end<0 || best[i]>best[end]) end=i;
            for (int i=end;i>=0;i=previous[i]) kept.Add(i);
            kept.Reverse();
            foreach (int i in kept)
                if (derived.Steps.Count==0 || derived.Steps[^1].z!=levels[i].z) derived.Steps.Add((levels[i].power,levels[i].z));
            int ordinary=moves.Count(m=>m.basis>1 && m.max<=1);
            derived.Log.Add($"Z-Move steps from {ordinary} ordinary Ultra Sun moves (base power and up -> Z power): "+
                string.Join(", ",derived.Steps.Select(s=>$"{s.power} -> {s.z}")));
            foreach (var m in moves.Where(m=>m.basis>1 && m.z!=derived.Step(m.basis)))
                derived.Log.Add($"Ultra Sun row off the steps: move {m.move}, base power {m.basis}"+
                    (m.max>1 ? $", {m.min}-{m.max} hits" : "")+$", Z power {m.z} (steps: {derived.Step(m.basis)})");
            foreach (var group in moves.Where(m=>m.basis>1 && m.max>1).GroupBy(m=>(m.basis,m.min,m.max)).OrderBy(g=>g.Key))
            {
                var values=group.Select(m=>m.z).Distinct().ToList();
                if (values.Count==1) derived.Hits.Add((group.Key.basis,group.Key.min,group.Key.max,values[0]));
                else derived.Log.Add($"Multi-hit group {group.Key.basis} x {group.Key.min}-{group.Key.max} has no single Z power: "+
                    string.Join(", ",group.Select(m=>$"move {m.move} {m.z}")));
            }
            derived.Log.Add("Ultra Sun variable-power rows by Z power: "+string.Join("; ",moves.Where(m=>m.basis<=1)
                .GroupBy(m=>m.z).OrderBy(g=>g.Key).Select(g=>g.Key+": "+string.Join(" ",g.Select(m=>m.move)))));
            var known=moves.ToDictionary(m=>m.move,m=>m);
            foreach (var later in VariableLike)
            {
                var values=later.like.Select(id=>known.TryGetValue(id,out var m) && m.basis<=1 ? m.z : 0).Distinct().ToList();
                if (values.Count==1 && values[0]!=0)
                {
                    derived.Variable.Add((later.move,values[0]));
                    derived.Log.Add($"{later.name} ({later.move}, power from {later.basis}): Z power {values[0]}, as moves {string.Join(" ",later.like)}");
                }
                else derived.Log.Add($"{later.name} ({later.move}) has no Z-Move: moves {string.Join(" ",later.like)} give {string.Join(", ",values)}");
            }
            return derived;
        }

        // The newest values win: a Z-Move's power follows its move's power as the game has it now (Luminescent's
        // change, or a newer title's), through Ultra Sun's own steps. A row on the steps for its Ultra Sun base power whose move
        // now has another fixed power takes that power's step; a multi-hit row takes its group's value for the new power per hit
        // when Ultra Sun has one. Ultra Sun's exception rows (off the steps) and variable-power rows keep their value.
        internal static List<(int move,int result,int power)> Rebase(List<(int move,int result,int power)> rows,ZSteps steps,
            Func<int,int> current)
        {
            var result=new List<(int move,int result,int power)>();
            foreach (var row in rows)
            {
                int power=current(row.move), z=row.power;
                if (steps.Rows.TryGetValue(row.move,out var r) && r.basis>1 && power>1 && power!=r.basis)
                {
                    string why;
                    if (r.max<=1 && row.power==steps.Step(r.basis)) { z=steps.Step(power); why="the same step"; }
                    else if (r.max>1)
                    {
                        var hits=steps.Hits.FirstOrDefault(h=>h.power==power && h.min==r.min && h.max==r.max);
                        if (hits.z!=0) z=hits.z;
                        why=hits.z!=0 ? "the same group value" : "kept: Ultra Sun has no group for its new power";
                    }
                    else why="kept: Ultra Sun's own exception";
                    steps.Log.Add($"Move {row.move}: power {r.basis} in Ultra Sun, {power} now; Z power "+
                        (z!=row.power ? $"{row.power} -> {z}" : $"{row.power} ({why})"));
                }
                result.Add((row.move,row.result,z));
            }
            return result;
        }

        internal static List<(int move,int result,int power)> ReadZPowers(string source,List<(int move,int effect)> status=null,ZSteps steps=null)
        {
            byte[] Record(char bank,int id)
            {
                string file=Directory.Exists(source) ? Path.Combine(source,"a/0/1/"+bank) : source;
                using var reader=new BinaryReader(File.OpenRead(file));
                long start=Locate(reader,bank,'1');
                var header=Read(reader,start,36);
                if (Word(header,0)!=0x47415243) throw Invalid();
                long offsets=start+Word(header,4);
                var index=Read(reader,offsets,12);
                if (id>=BitConverter.ToUInt16(index,8)) throw Invalid();
                return Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),id);
            }
            if (Directory.Exists(source) && (!File.Exists(Path.Combine(source,"a/0/1/1")) ||
                !File.Exists(Path.Combine(source,"a/0/1/9")))) return new();
            for (int item=776;item<=793;item++)
            {
                var row=Record('9',item);
                if (row.Length!=36 || row[9]!=3 || row[15]!=item-775 || row[16]!=row[15])
                    throw Invalid();
            }
            var pack=Record('1',0);
            var rows=ZPowers(pack,status);
            if (steps!=null) DeriveZSteps(pack,rows,steps);
            return rows;
        }

        // The signature move has its own trainer motion pack. The first two
        // slots match the male and female player rigs, including the Bngl socket.
        internal static byte[] PackSlot(byte[] pack, int magic, int slot)
        {
            if (pack.Length<12 || (Word(pack,0)&65535)!=magic) throw Invalid();
            int count=BitConverter.ToUInt16(pack,2);
            if ((uint)slot>=count || count>(pack.Length-8)/4) throw Invalid();
            int first=Word(pack,4+slot*4), last=Word(pack,8+slot*4);
            if (first<8+4*count || last<=first || last>pack.Length) throw Invalid();
            return pack.AsSpan(first,last-first).ToArray();
        }

        // Section nine carries near, far, vertical FOV, aspect, Euler XYZ
        // and eye XYZ. Use the same quantized splines as the player motion.
        // An SESD group can own a particle and a model simultaneously.
        // Attachment and scale keys belong to that instance, not to the bank.
        internal sealed class ZCue
        {
            internal bool AttackScript;
            internal int Start,End,Code,Group,Side;
            internal int[] Args;
            // Ultra Sun assigns animation 16 to the defender.
            // A later damage display (116) is not a second animation.
            internal bool DefenderReaction => Code==14 && Args[0]==1 && Args[1]==16;
            internal bool ReactionCrossed(int previous,int tick,bool hit=true,bool scripted=true) =>
                hit && previous<Start && Start<=tick && (scripted ? DefenderReaction : Code==116 && Args[0]==1);
            internal float Number(int i) => BitConverter.Int32BitsToSingle(Args[i]);
            // Command 33's last word is relative,
            // the preceding word is the position curve. Command 34 blends
            // both endpoints by a percentage before easing.
            internal bool RelativeCamera => Code==33 && Args[8]!=0;
            internal (float move,float lens) CameraWeights(int tick)
            {
                float t=tick>=End ? 1 : tick<=Start ? 0 : (tick-Start)/(float)(End-Start);
                float move=BondScene.Ramp(Args[Code==33 ? 7 : 14],t);
                // Both commands create a separate linear FOV track.
                return (Code==34 ? move*(Args[9]*.01f) : move,t);
            }
            internal string Socket;
            internal readonly List<ZCue> Keys=new();

            // Ultra Sun (codes 57 and 75) multiplies
            // relative goals by the current scale once, when the key fires.
            // Sampling a later frame directly must yield the same result.
            internal (float x,float y,float z) ScaleAt(int tick)
            {
                (float x,float y,float z) from=(1,1,1),to=from;
                int start=0,end=0;
                (float x,float y,float z) Sample(int at)
                {
                    if (at>=end) return to;
                    float t=(at-start)/(float)(end-start);
                    return (from.x+(to.x-from.x)*t,from.y+(to.y-from.y)*t,from.z+(to.z-from.z)*t);
                }
                foreach (var key in Keys)
                {
                    if (key.Code is not (57 or 75) || tick<key.Start) continue;
                    from=Sample(key.Start);
                    start=key.Start;
                    end=key.End;
                    to=(key.Number(0),key.Number(1),key.Number(2));
                    if (key.Args[3]!=0) to=(to.x*from.x,to.y*from.y,to.z*from.z);
                }
                return Sample(tick);
            }
        }

        // Ultra Sun assigns a single component per task. Both
        // clip cameras and look-at cameras add this
        // stage-space vector to eye and target, with no rotation change.
        internal static (float x,float y,float z) CameraShake(List<ZCue> cues,int tick)
        {
            float x=0,y=0,z=0;
            foreach (var key in cues)
            {
                if (key.Code!=40 || tick<key.Start || tick>=key.End) continue;
                float t=(tick-key.Start)/(float)(key.End-key.Start);
                float amplitude=key.Number(0)+(key.Number(1)-key.Number(0))*t;
                float wave=amplitude*(float)Math.Sin(2*Math.PI*key.Number(2)*t);
                switch (key.Args[3])
                {
                    case 0: x=wave; break;
                    case 1: y=wave; break;
                    case 2: z=wave; break;
                }
            }
            return (x,y,z);
        }

        // Sequences 1010 and 1011 advance one frame per 30 Hz tick.
        // Keep the requested shorter pause before the name (2026-12-16):
        // only the settling pose after the last cmd 40 shake runs at 3x.
        // The name and all 896 attack frames play at their authored rate.
        internal const int ZSettleStart=461, ZAttackStart=500;
        internal const int ZAttackTick=ZSettleStart+(ZAttackStart-ZSettleStart)/3;
        internal static int ZFrame(int tick) => tick<ZSettleStart ? tick : tick<ZAttackTick
            ? ZSettleStart+3*(tick-ZSettleStart) : ZAttackStart+tick-ZAttackTick;

        // Scene 1010 keeps the owner's scale across camera and motion
        // changes. Only a new code 5 for that battler replaces it.
        internal static float GestureScale(List<ZCue> cues,int frame)
        {
            if (cues==null) return frame<240 ? 1.3f : 1; // legacy loose banks
            float scale=1;
            foreach (var cue in cues)
                if (cue.Code==5 && cue.Start<=frame && cue.Args[0]==0)
                    scale=cue.Number(1);
            return scale;
        }

        // Old data has a premixed soundtrack on a different clock. Keep
        // that clock only for those mixes until the next Ultra Sun import.
        internal const int LegacyGestureTicks=1404;
        internal static int LegacyZFrame(int tick)
        {
            if (tick<254) return tick*240/254;
            if (tick<455) return 240+(tick-254)*181/201;
            if (tick<495) return 421+tick-455;
            if (tick<508) return 461+3*(tick-495);
            int attack=tick-508;
            // Align projectile contact with the reverse shot. Recover the two
            // extra frames inside the white transition before the explosion.
            if (attack>=640 && attack<668) return 1140+(attack-640)*26/28;
            if (attack>=668 && attack<716) return 500+attack-2;
            return 500+attack;
        }

        // SESD v3 has no per-command size. Read both sides before selecting
        // the local camera so neither branch loses its required resources.
        internal static List<ZCue> ZCommands(byte[] bytes)
        {
            if (bytes.Length<20 || bytes.Length>65536 || Word(bytes,0)!=0x44534553 || Word(bytes,4)!=3)
                throw Invalid();
            int duration=Word(bytes,12),p=16;
            if (duration<=0 || duration>3600) throw Invalid();
            var result=new List<ZCue>();
            while (Word(bytes,p)!=-1)
            {
                int group=Word(bytes,p+8),code=(int)((uint)Word(bytes,p+12)>>16);
                int count=code switch {
                    4 or 51 or 52 or 71 or 168 or 191=>0,
                    3 or 11 or 12 or 25 or 27 or 36 or 45 or 46 or 48 or 79 or 85 or 101 or 105 or 117
                        or 118 or 125 or 156 or 157 or 179 or 180 or 181 or 182=>1,
                    9 or 10 or 13 or 17 or 18 or 19 or 21 or 23 or 90 or 97 or 98 or 99 or 120 or 124
                        or 153 or 155 or 158 or 162 or 167 or 175 or 178=>2,
                    14 or 28 or 31 or 47 or 88 or 116 or 159 or 161=>3,
                    7 or 15 or 37 or 40 or 53 or 57 or 58 or 59 or 69 or 72 or 75 or 76 or 77 or 111
                        or 112 or 123 or 126 or 135 or 138 or 139=>4,
                    5 or 50 or 67 or 87 or 94 or 109 or 110 or 122 or 128 or 131 or 152 or 154=>5,
                    6 or 42 or 103 or 104 or 107 or 141 or 142 or 143 or 145=>6,
                    1 or 16 or 26 or 96 or 144=>7, 62 or 81=>8, 22 or 33=>9, 91=>10,
                    2 or 35 or 41 or 54 or 73 or 136=>11, 86=>13, 34=>15, 43 or 61 or 80 or 134=>18,
                    24 or 63=>19, 133 or 146 or 147=>20, 82=>21,
                    _=>throw Invalid()
                };
                var cue=new ZCue { Start=Word(bytes,p), End=Word(bytes,p+4), Code=code,
                    Group=group&65535, Side=group>>16, Args=new int[count] };
                p+=16;
                if (p>bytes.Length-count*4 || cue.Start<0 || cue.End<cue.Start || cue.End>duration) throw Invalid();
                if (code is 24 or 63 or 82) cue.Socket=Encoding.ASCII.GetString(bytes,p+8,32).TrimEnd('\0');
                if (code==86) cue.Socket=Encoding.ASCII.GetString(bytes,p,32).TrimEnd('\0');
                if (code is 61 or 80 or 91) cue.Socket=Encoding.ASCII.GetString(bytes,p+4,32).TrimEnd('\0');
                for (int j=0;j<count;j++,p+=4) cue.Args[j]=Word(bytes,p);
                if (code==86)
                {
                    if ((uint)cue.Args[8]>=6) throw Invalid();
                    for (int j=9;j<13;j++)
                        if (!(cue.Number(j)>=0 && cue.Number(j)<=1)) throw Invalid();
                }
                result.Add(cue);
            }
            if (p+4!=bytes.Length) throw Invalid();
            return result;
        }

        internal static void CollectZBanks(byte[] scene,SortedSet<int> banks)
        {
            foreach (var cue in ZCommands(scene))
            {
                var a=cue.Args;
                switch (cue.Code)
                {
                    case 41: case 42: case 43: case 178: // camera rig and clip
                        banks.Add(a[0]); banks.Add(a[1]); break;
                    case 50: case 69: case 88: case 134: // spawn and motion
                    case 179: case 180: case 181: case 182: // preload
                        banks.Add(a[0]); break;
                    case 15: case 161: banks.Add(a[1]); break;
                    case 16:
                        for (int i=1;i<=4;i++) banks.Add(a[i]);
                        break;
                    case 133:
                        banks.Add(a[0]);
                        if (a[1]>=500) banks.Add(a[1]);
                        break;
                }
            }
        }

        // Store exact timelines and their individual local bank entries, once
        // per resource. The same cut can use different cameras on either side.
        // Returns the move-name entries the cuts' code 91 asks for (ZNameIndex).
        internal static SortedSet<int> PrepareZScenes(BinaryReader scenes,long offsets,long allocation,long data,
            Func<int,byte[]> resource,string destination)
        {
            var banks=new SortedSet<int>();
            var names=new SortedSet<int>();
            using var writer=new BinaryWriter(File.Create(destination));
            writer.Write(1);
            writer.Write(83);
            for (int id=929;id<=1011;id++)
            {
                var scene=Entry(scenes,offsets,allocation,data,id);
                CollectZBanks(scene,banks);
                foreach (var cue in ZCommands(scene))
                    if (cue.Code==91)
                    {
                        if (id is >=948 and <=965) names.Add(ZNameIndex(cue.Args[0],id-948));
                        else names.Add(cue.Args[0]);
                    }
                writer.Write(id); writer.Write(scene.Length); writer.Write(scene);
            }
            writer.Write(banks.Count);
            long total=0;
            foreach (int id in banks)
            {
                if ((uint)id>=6917) throw Invalid();
                var bytes=resource(id);
                total+=bytes.Length;
                if (bytes.Length==0 || total>256L*1024*1024) throw Invalid();
                writer.Write(id); writer.Write(bytes.Length); writer.Write(bytes);
            }
            return names;
        }

        // Code 91 loads a/0/8/7 entry <index> and puts it into a title material's
        // texture slot. Index 59 in an elemental attack (seq 948-965) becomes 59 plus the move's type.
        internal static int ZNameIndex(int index,int type) => index==59 && type is >=0 and <=17 ? 59+type : index;

        // The move-name entries hold one texture per language, the GARC sub-file bit being the 3DS language id, the same
        // number as BDSP's MsgLangId (2 English, 3 French, 4 Italian, 5 German, 7 Spanish, 8 Korean, 9 Simplified and
        // 10 Traditional Chinese); sub-file 0 is the default, the Japanese name. All are kept, so the cut shows the name
        // in the game's language.
        internal static void PrepareZNames(BinaryReader reader,long offsets,long allocation,long data,SortedSet<int> names,
            string destination)
        {
            if (names.Count==0) throw Invalid();
            var files=new List<(int index,int language,byte[] bytes)>();
            long total=0;
            foreach (int id in names)
            {
                if ((uint)id>=6917) throw Invalid();
                int record=Word(Read(reader,offsets+12+id*4,4),0);
                int bits=Word(Read(reader,allocation+12+record,4),0);
                if ((bits&1)==0) throw Invalid();
                var spans=Read(reader,allocation+16+record,12*BitCount(bits));
                for (int language=0,n=0;language<32;language++)
                {
                    if ((bits>>language&1)==0) continue;
                    int first=Word(spans,12*n+0), last=Word(spans,12*n+4);
                    n++;
                    if (first<0 || last<=first) throw Invalid();
                    var bytes=Expand(Read(reader,data+first,last-first));
                    _=UltraWeather.Texture(bytes,0);
                    total+=bytes.Length;
                    if (total>128L*1024*1024) throw Invalid();
                    files.Add((id,language,bytes));
                }
            }
            using var writer=new BinaryWriter(File.Create(destination));
            writer.Write(1);
            writer.Write(files.Count);
            foreach (var (index,language,bytes) in files)
            {
                writer.Write(index); writer.Write(language); writer.Write(bytes.Length); writer.Write(bytes);
            }
        }

        static int BitCount(int bits)
        {
            int count=0;
            for (;bits!=0;bits&=bits-1) count++;
            return count;
        }

        // The move name of entry <index> in that language (MsgLangId), else its default sub-file as the 3DS reads it
        // (Japanese has no sub-file of its own), else null when the archive has no such entry. From PrepareZNames.
        internal static byte[] ZName(string path,int index,int language)
        {
            using var reader=new BinaryReader(File.OpenRead(path));
            var file=reader.BaseStream;
            if (file.Length<8 || reader.ReadInt32()!=1) throw Invalid();
            int count=reader.ReadInt32();
            if (count<=0 || count>4096) throw Invalid();
            (long offset,int length) chosen=(-1,0), fallback=(-1,0);
            for (int i=0;i<count;i++)
            {
                int id=reader.ReadInt32(),lang=reader.ReadInt32(),size=reader.ReadInt32();
                if (size<=0 || size>Limit || file.Position+size>file.Length) throw Invalid();
                if (id==index && lang==language) chosen=(file.Position,size);
                if (id==index && lang==0) fallback=(file.Position,size);
                file.Position+=size;
            }
            if (file.Position!=file.Length) throw Invalid();
            if (chosen.offset<0) chosen=fallback;
            return chosen.offset<0 ? null : Read(reader,chosen.offset,chosen.length);
        }

        // Physical and special forms share a presentation. Signature variants
        // select different actor rigs, so never silently reuse a different one.
        // Every signature Z-Move has its cut, Extreme Evoboost (702, a status
        // move whose cut hides the defender) included. Light That Burns the Sky
        // (723) plays the Ultra Burst gesture path.
        internal static IEnumerable<int> PlayableZScenes()
        {
            for (int move=622;move<=656;move+=2) yield return move;
            yield return 658;
            for (int move=695;move<=703;move++) yield return move;
            yield return 719;
            for (int move=724;move<=728;move++) yield return move;
        }

        // Either form of an elemental Z-Move, or a signature one with its cut.
        internal static bool PlayableZScene(int move) =>
            move is (>=622 and <=657) or 658 or (>=695 and <=703) or 719 or (>=724 and <=728);

        internal static IEnumerable<(int move,int variant)> PlayableZCuts()
        {
            foreach (int move in PlayableZScenes())
                for (int variant=0;variant<SignatureZVariants(move);variant++)
                    yield return (move,variant);
        }

        static int SignatureZVariants(int move) => move switch { 724 or 725 or 726 or 728 => 2, 727 => 3, _ => 1 };

        // Ultra Sun's Z table (25 rows {move, user form or -1, trainer seq, attack seq}) picks
        // the row whose form matches the user's model: Dusk Mane (800-1) and Dawn Wings (800-2) Necrozma,
        // Totem Mimikyu (778-2/3), Lycanroc's three forms and Totem Kommo-o (784-1) have their own cuts.
        internal static int SignatureZVariant(int move,int species,int form) => (move,species) switch
        {
            (724,800) => form==1 ? 1 : 0,
            (725,800) => form==2 ? 1 : 0,
            (726,778) => form>=2 ? 1 : 0,
            (727,745) => form is 1 or 2 ? form : 0,
            (728,784) => form==1 ? 1 : 0,
            _ => 0
        };

        internal static (int trainer,int attack) ZScenePair(int move,int variant=0)
        {
            if (move is >=622 and <=657 && variant==0)
            {
                int type=(move-622)/2;
                return (929+type,948+type);
            }
            int trainer=(move,variant) switch
            {
                (658,0)=>966, (702,0)=>968, (701,0)=>970, (703,0)=>972,
                (695,0)=>974, (696,0)=>976, (697,0)=>978, (700,0)=>980,
                (698,0)=>982, (699,0)=>984, (719,0)=>986,
                (726,0 or 1)=>988+2*variant, (728,0 or 1)=>992+2*variant,
                (727,>=0 and <=2)=>996+2*variant, (725,0 or 1)=>1002+2*variant,
                (724,0 or 1)=>1006+2*variant, (723,0)=>1010,
                _=>throw Invalid()
            };
            return (trainer,trainer+1);
        }

        // Seek to the selected pair and its dependencies without allocating
        // the complete archive or retaining an open handle across battles.
        internal sealed class ZScene
        {
            readonly Dictionary<int,(long offset,int length)> entries=new();
            readonly BinaryReader reader;
            internal readonly byte[] Trainer,Attack;
            internal ZScene(BinaryReader stream,int move,int variant=0)
                : this(stream,ZScenePair(move,variant)) {}

            // A worker has already validated the same archive and selected
            // both scripts. Read remaining banks from the battle thread's
            // own stream, never the worker's disposed file handle.
            internal ZScene(BinaryReader stream,ZScene prepared)
            {
                reader=stream;
                Trainer=prepared.Trainer;
                Attack=prepared.Attack;
                entries=prepared.entries;
            }

            ZScene(BinaryReader stream,(int trainer,int attack) pair)
            {
                reader=stream;
                var file=reader.BaseStream;
                if (!file.CanSeek || file.Length is <12 or >268435456 || reader.ReadInt32()!=1 ||
                    reader.ReadInt32()!=83) throw Invalid();
                var required=new SortedSet<int>();
                for (int i=929;i<=1011;i++)
                {
                    if (reader.ReadInt32()!=i) throw Invalid();
                    int size=reader.ReadInt32();
                    if (size<20 || size>65536 || file.Position+size>file.Length) throw Invalid();
                    if (i==pair.trainer || i==pair.attack)
                    {
                        var scene=reader.ReadBytes(size);
                        CollectZBanks(scene,required);
                        if (i==pair.trainer) Trainer=scene; else Attack=scene;
                    }
                    else file.Position+=size;
                }
                int count=reader.ReadInt32(),last=-1;
                if (count<0 || count>6917) throw Invalid();
                for (int i=0;i<count;i++)
                {
                    int id=reader.ReadInt32(),size=reader.ReadInt32();
                    if (id<=last || id>=6917 || size<=0 || size>Limit || file.Position+size>file.Length)
                        throw Invalid();
                    if (required.Remove(id)) entries.Add(id,(file.Position,size));
                    last=id;
                    file.Position+=size;
                }
                if (file.Position!=file.Length || required.Count!=0) throw Invalid();
            }

            internal byte[] Bank(int id)
            {
                if (!entries.TryGetValue(id,out var entry)) throw Invalid();
                return Read(reader,entry.offset,entry.length);
            }
        }

        // Each SESD file owns its group namespace. Resolve references before
        // joining the trainer and attack clocks. Model and effect ids overlap.
        internal sealed class ZTimeline
        {
            internal readonly List<ZCue> Events=new();
            internal readonly int AttackStart,Duration,SoundDuration,StartTick,StatusTextTick;
            internal ZTimeline(byte[] trainer,byte[] attack,bool trainerOnly=false,bool called=false)
            {
                if (trainerOnly && called) throw Invalid();
                AttackStart=Append(trainer,0,false);
                // Ultra Sun substitutes the active bonus text for id 0x694.
                // Use the cue's own time (229 on the Ultra Sun type gestures).
                StatusTextTick=AttackStart;
                if (trainerOnly)
                    foreach (var cue in Events)
                        if (cue.Code==167 && cue.Args[0]==0x694)
                        { StatusTextTick=cue.Start; break; }
                StartTick=called ? AttackStart : 0;
                if (called)
                {
                    // Several elemental attacks hold the outgoing camera for
                    // a few ticks. Preserve that clip and all carried state
                    // (visibility, colour, etc.) without binding expired media.
                    var lastCamera=Events.LastOrDefault(c=>c.Code is 41 or 42 or 43);
                    Events.RemoveAll(c=>c.Code is 50 or 69 && c.End<=StartTick ||
                        c.Code is 41 or 42 or 43 && c!=lastCamera);
                }
                // A status activation ends with the type gesture's own aura
                // and camera return. The existing stereo mix includes both tracks.
                Duration=trainerOnly ? AttackStart : Append(attack,AttackStart,true);
                SoundDuration=trainerOnly ? checked(AttackStart+Word(attack,12)) : Duration;
            }

            // The move list knows only the type gesture. The called-move
            // marker names the exact attack and its incoming camera.
            internal IEnumerable<(int code,int id)> PrewarmBanks() => Events
                .Where(c=>(StartTick>0 || !c.AttackScript) && c.Code is 41 or 42 or 43 or 50 or 69 or 161)
                .Select(c=>(c.Code,c.Args[c.Code is 50 or 69 ? 0 : 1])).Distinct();

            // Group numbers identify command tracks. The battler lives in
            // the first payload word, even on the trainer's camera track.
            internal int FirstVisible(int actor)
            {
                foreach (var cue in Events)
                    if (cue.Code==10 && cue.Args[0]==actor && cue.Args[1]!=0) return cue.Start;
                throw Invalid();
            }

            int Append(byte[] scene,int offset,bool attackScript)
            {
                var active=new Dictionary<(bool,int),ZCue>();
                int duration=Word(scene,12);
                foreach (var cue in ZCommands(scene))
                {
                    if (cue.Side==21) continue;
                    cue.AttackScript=attackScript;
                    cue.Start+=offset;
                    cue.End+=offset;
                    var key=(cue.Code>=69,cue.Group);
                    if (cue.Code is 50 or 69)
                    {
                        if (cue.End==cue.Start) cue.End=offset+duration;
                        active[key]=cue;
                    }
                    else if (cue.Code is (>=51 and <=63) or (>=71 and <=82) or 86 or 88 or 90 or 91)
                    {
                        // Signature timelines can clear an optional mesh
                        // before assigning its group. A clear is idempotent.
                        if (!active.TryGetValue(key,out var owner))
                        {
                            if (cue.Code is 52 or 71) continue;
                            throw Invalid();
                        }
                        if (cue.Code is 52 or 71) owner.End=Math.Min(owner.End,cue.Start);
                        else owner.Keys.Add(cue);
                        continue;
                    }
                    Events.Add(cue);
                }
                return offset+duration;
            }
        }

        internal static List<ZCue> Attack(byte[] bytes)
        {
            if (bytes.Length>65536 || Word(bytes,0)!=0x44534553 || Word(bytes,4)!=3 || Word(bytes,12)!=896)
                throw Invalid();
            var cues=new List<ZCue>();
            var active=new Dictionary<(bool,int),ZCue>();
            foreach (var cue in ZCommands(bytes))
            {
                int code=cue.Code;
                if (cue.Side==21) continue; // Opposite-side variant.
                var key=(code>=69,cue.Group);
                if (code is 50 or 69)
                {
                    if (cue.End==cue.Start) cue.End=896;
                    active[key]=cue;
                    cues.Add(cue);
                }
                else if (code is 51 or 52 or 53 or 54 or 57 or 58 or 61 or 71 or 72 or 73 or 75 or 79 or 80 or 88 or 90 or 91)
                {
                    if (!active.TryGetValue(key,out var target)) continue;
                    if (code is 52 or 71) target.End=Math.Min(target.End,cue.Start);
                    else target.Keys.Add(cue);
                }
                else if (cue.DefenderReaction || code is 10 or 15 or 34 or 40 or 42 or 5 or 26 or 125 or 126) cues.Add(cue);
            }
            return cues;
        }

        internal static float[][] TrainerCamera(byte[] data)
        {
            // Some shots include a key or light section before the camera.
            if (data.Length<32 || Word(data,0)!=0x60000 || Word(data,8)!=0) throw Invalid();
            int section=Word(data,4) switch {
                2=>20, 3 when Word(data,20) is 6 or 8=>32, _=>throw Invalid()
            };
            if (Word(data,section)!=9) throw Invalid();
            int count=Word(data,Word(data,16));
            int at=Word(data,section+8);
            if ((uint)count>=4096 || Word(data,at)!=1) throw Invalid();
            int names=Word(data,at+4);
            if ((uint)names>256) throw Invalid();
            at+=8+names;
            int flags=Word(data,at);
            if (Word(data,at+8)!=data.Length-at-12) throw Invalid();
            using var input=new MemoryStream(data);
            using var reader=new BinaryReader(input);
            input.Position=at+12;
            var channels=new float[10][];
            for (int i=0;i<channels.Length;i++)
            {
                channels[i]=AlolaMotion.Channel(reader,(flags>>(3*i))&7,count+1,0);
                foreach (float value in channels[i])
                    if (!(Math.Abs(value)<1000000) || i==2 && !(value>0 && value<Math.PI)) throw Invalid();
            }
            if (input.Position!=data.Length) throw Invalid();
            return channels;
        }

        static void PrepareRing(string source,string output,int player,byte[] gestures)
        {
            char folder=player==0 ? '8' : '9', bank=player==0 ? '0' : '3';
            if (Directory.Exists(source))
            {
                source=Path.Combine(source,"a","1",folder.ToString(),bank.ToString());
                if (!File.Exists(source)) return;
            }
            using var reader=new BinaryReader(File.OpenRead(source));
            long start=Locate(reader,bank,folder,'1');
            var header=Read(reader,start,36);
            if (Word(header,0)!=0x47415243) throw Invalid();
            long offsets=start+Word(header,4);
            var index=Read(reader,offsets,12);
            if (BitConverter.ToUInt16(index,8)<2) throw Invalid();
            // Entry zero is the earlier Z-Ring. Entry one is the Z-Power Ring.
            var accessory=Entry(reader,offsets,offsets+Word(index,4),start+Word(header,16),1);
            var mesh=PackSlot(accessory,0x4d43,0);
            var motion=PackSlot(gestures,0x4350,player);
            var ring=UltraWeather.WaterMesh(mesh,false);
            if (!ring.model.Bones.Exists(b=>b.Name=="Bngl") || AlolaMotion.Read(motion,ring.model).Frames<1)
                throw Invalid();
            File.WriteAllBytes(Path.Combine(output,$"zring{player}.bin"),mesh);
            File.WriteAllBytes(Path.Combine(output,$"zpose{player}.bin"),motion);
        }

        internal static void Prepare(string source, string output,bool burst=false)
        {
            string game=source;
            bool directory=Directory.Exists(source);
            string sequence=directory ? Path.Combine(source,"a/0/8/8") : null;
            if (directory) source = Path.Combine(source, "a/0/8/7");
            using var reader = new BinaryReader(File.OpenRead(source));
            long start = Locate(reader);
            var header = Read(reader, start, 36);
            if (Word(header, 0) != 0x47415243) throw Invalid();
            long offsets = start + Word(header, 4);
            var index = Read(reader, offsets, 12);
            if (BitConverter.ToUInt16(index, 8) != 6917) throw Invalid();
            long allocation = offsets + Word(index, 4);
            long data = start + Word(header, 16);
            Directory.CreateDirectory(output);
            var banks=new List<int> { 15,16,17,18,19,20,21,22,23,4680,4682,
                1404,1405,1406,1407,1408,1409,1410,1411,1412,1413,1414,1415,1416,1417,1418,1419,
                4308,4320,4314,4326,1563, 1420,1421,1422,1423,1424,1425,1426, 4329,4330,4331,4332,4333,4334,4335,4336 };
            if (burst)
            {
                for (int i=1445;i<=1457;i++) banks.Add(i);
                banks.AddRange(new[]{1539,4350,4352,4648,4655});
            }
            foreach (int id in banks)
            {
                var bytes = Entry(reader,offsets,allocation,data,id);
                int magic = id is 4308 or 4320 or 4350 or 4648 or 4680 or (>= 4329 and <= 4332) ? 0x10000 : id is 4352 or 4655 or 4682 or 4314 or 4326 or (>= 4333 and <= 4336) ? 0x60000 : 0x44425053;
                if (Word(bytes, 0) != magic) throw Invalid();
                File.WriteAllBytes(Path.Combine(output, id + ".bin"), bytes);
            }
            // An isolated effect GARC has no companion sequence archive.
            if (directory ? !File.Exists(sequence) : start==0) return;
            if (burst)
            {
                foreach (var pair in new[]{(5894,5934),(5895,5935),(6603,6619),(6860,6866),(5896,5936),(6606,6622)})
                {
                    var mesh=Entry(reader,offsets,allocation,data,pair.Item1);
                    var track=Entry(reader,offsets,allocation,data,pair.Item2);
                    var model=UltraWeather.WaterMesh(mesh).model;
                    _=AlolaMotion.Read(track,model);
                    File.WriteAllBytes(Path.Combine(output,pair.Item1+".bin"),mesh);
                    File.WriteAllBytes(Path.Combine(output,pair.Item2+".bin"),track);
                }
                var gestures=Entry(reader,offsets,allocation,data,1233);
                for (int player=0;player<2;player++) PrepareRing(game,output,player,gestures);
                var camera=Entry(reader,offsets,allocation,data,599);
                _=TrainerCamera(camera);
                File.WriteAllBytes(Path.Combine(output,"zcamera.bin"),camera);
                // The charge is a separate shot with two camera clips and
                // three skeletal clips. Keep these local to the converted mod.
                foreach (int id in new[]{600,601,5910,5911,5912})
                {
                    var clip=Entry(reader,offsets,allocation,data,id);
                    if (Word(clip,0)!=0x60000) throw Invalid();
                    if (id<1000) _=TrainerCamera(clip);
                    File.WriteAllBytes(Path.Combine(output,id+".bin"),clip);
                }
                foreach (int id in new[]{4122,3861,3862,4115,4121,4126,4125,1462,3863,3866,3864})
                {
                    var light=Entry(reader,offsets,allocation,data,id);
                    _=UltraWeather.Particles(light,true);
                    File.WriteAllBytes(Path.Combine(output,id+".bin"),light);
                }
            }
            if (burst)
            {
                // Copy only to the player's converted mod, never into the project.
                void Export(int id)
                {
                    var bytes=Entry(reader,offsets,allocation,data,id);
                    if (id<1000) _=TrainerCamera(bytes);
                    else if (id<4000) _=UltraWeather.Particles(bytes,true);
                    else if (id<5909) _=UltraWeather.WaterMesh(bytes);
                    else if (id==5909) _=AlolaModel.Load(bytes.AsSpan(128).ToArray(),true);
                    else if (Word(bytes,0)!=0x60000) throw Invalid();
                    File.WriteAllBytes(Path.Combine(output,id+".bin"),bytes);
                }
                for (int id=602;id<=606;id++) Export(id);
                for (int id=3867;id<=3889;id++) if (id!=3877 && id!=3878) Export(id);
                foreach (int id in new[]{3860,5891,5892,5897,5899,5900,5901,5903,5905,5906,5907,5908,5909,
                    5913,5914,5915,5916,5917,5918,5929,5930,5931,5932,5937,5939,5940,5941,5943,5945,5946,5947,
                    5948,5949,5950,5951,5952}) Export(id);
            }
            long battleIndex=offsets;
            using var sceneReader=new BinaryReader(File.OpenRead(sequence??source));
            long scene=Locate(sceneReader,'8');
            header=Read(sceneReader,scene,36);
            if (Word(header,0)!=0x47415243) throw Invalid();
            offsets=scene+Word(header,4);
            index=Read(sceneReader,offsets,12);
            if (BitConverter.ToUInt16(index,8)<=913) throw Invalid();
            if (BitConverter.ToUInt16(index,8)>1011)
            {
                var names=PrepareZScenes(sceneReader,offsets,offsets+Word(index,4),scene+Word(header,16),
                    id=>Entry(reader,battleIndex,allocation,data,id),Path.Combine(output,"zscenes.bin"));
                PrepareZNames(reader,battleIndex,allocation,data,names,Path.Combine(output,"znames.bin"));
                if (burst)
                {
                    PrepareZSounds(game,output);
                    // Signature clips refer to their owner's handheld skeleton.
                    // An effects-only folder may omit the companion model GARC.
                    if (!directory || File.Exists(Path.Combine(game,"a/0/9/4")))
                    {
                        using var models=new AlolaArchive(game,true);
                        foreach (var row in ReadSignatures(game))
                        {
                            if (!PlayableZScenes().Contains(row.Result) ||
                                !models.Models.TryGetValue((row.Species,row.Form),out var id)) continue;
                            var rig=models.Parts(int.Parse(id))[0];
                            _=AlolaModel.Load(rig);
                            File.WriteAllBytes(Path.Combine(output,$"zrig{row.Result}_{row.Species}_{row.Form}.bin"),rig);
                        }
                    }
                }
            }
            byte[] cut=Entry(sceneReader,offsets,offsets+Word(index,4),scene+Word(header,16),913);
            _=new BondScene(cut);
            File.WriteAllBytes(Path.Combine(output,"bond.bin"),cut);
            if (burst)
            {
                if (BitConverter.ToUInt16(index,8)<=1011) throw Invalid();
                var attack=Entry(sceneReader,offsets,offsets+Word(index,4),scene+Word(header,16),1011);
                _=Attack(attack);
                File.WriteAllBytes(Path.Combine(output,"zattack.bin"),attack);
                var sceneBytes=Entry(sceneReader,offsets,offsets+Word(index,4),scene+Word(header,16),923);
                _=new BondScene(sceneBytes,true);
                File.WriteAllBytes(Path.Combine(output,"burst.bin"),sceneBytes);
            }
        }
    }
}
