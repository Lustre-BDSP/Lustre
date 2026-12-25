// PC platform layer: build a local Wwise cry bank for otherwise silent species and forms.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class NatDexVoice
    {
        const string Banks="Audio/GeneratedSoundBanks/Switch";
        static readonly string[] Variants={"INDEX","SAD","ANGER","GLAD1","EX2"};
        static readonly string[] Kinds={"PLAY_PV","PLAY_PV_BTL","PLAY_PV_EV"};
        static readonly int[] Magnitude={1,3,5,7,10,14,20,28};
        static readonly int[] Adjust={-1,0,0,0,1,1,2,2};
        static uint U(byte[] b,int i) => BitConverter.ToUInt32(b,i);
        static void Put(byte[] b,int i,uint x) => BitConverter.GetBytes(x).CopyTo(b,i);
        internal static uint Hash(string name)
        {
            uint h=2166136261;
            foreach (char c in name.ToLowerInvariant()) h=unchecked(h*16777619)^c;
            return h;
        }

        // The first two samples seed a second-order predictor. Channels are
        // interleaved by 36-byte blocks. Mix to mono before measuring the gain.
        internal static (int rate,double[] samples) Decode(byte[] wem)
        {
            var (rate,channels,pcm)=DecodeChannels(wem);
            var samples=new double[pcm.Length/channels];
            for (int i=0;i<pcm.Length;i++) samples[i/channels]+=pcm[i]/(double)channels;
            return (rate,samples);
        }

        // Check the entire block layout before accepting a battle animation.
        // A corrupt layer must still leave the original move available.
        internal static (int rate,int channels,int offset,int length) WemLayout(byte[] wem)
        {
            if (wem.Length<28) throw new InvalidDataException("Truncated audio");
            int channels=BitConverter.ToUInt16(wem,22), rate=(int)U(wem,24);
            if (BitConverter.ToUInt16(wem,20)!=0x8311 || channels is <1 or >2 || rate<=0 || rate>192000)
                throw new InvalidDataException("Unsupported Wwise codec");
            int p=12;
            while (p<=wem.Length-8 && U(wem,p)!=0x61746164) p=checked(p+8+(int)U(wem,p+4));
            if (p>wem.Length-8) throw new InvalidDataException("Missing audio data");
            int size=checked((int)U(wem,p+4));
            p+=8;
            if (size<=0 || size>wem.Length-p || size%(36*channels)!=0) throw new InvalidDataException("Invalid audio blocks");
            for (int i=p;i<p+size;i+=36)
                if (wem[i+4]>11) throw new InvalidDataException("Bad audio scale");
            return (rate,channels,p,checked(size/36*64));
        }

        // Move sounds retain every channel and the original sample rate.
        internal static (int rate,int channels,short[] pcm) DecodeChannels(byte[] wem)
        {
            var (rate,channels,p,length)=WemLayout(wem);
            var samples=new short[length];
            for (int k=0;k<samples.Length;k+=64*channels)
            for (int c=0;c<channels;c++,p+=36)
            {
                int a=BitConverter.ToInt16(wem,p), b=BitConverter.ToInt16(wem,p+2), exp=wem[p+4];
                samples[k+c]=(short)a;
                samples[k+channels+c]=(short)b;
                for (int j=0;j<62;j++)
                {
                    int nibble=wem[p+5+j/2]>>(4*(j&1))&15;
                    int index=nibble<8 ? 7-nibble : nibble-8;
                    int step=(Magnitude[index]<<exp)>>1;
                    int x=Math.Clamp(2*b-a+(nibble<8 ? -step : step),-32768,32767);
                    samples[k+(2+j)*channels+c]=(short)x;
                    a=b; b=x;
                    exp=Math.Clamp(exp+Adjust[index],0,11);
                }
            }
            return (rate,channels,samples);
        }

        static byte[] Pcm(int rate,double[] samples,double gain)
        {
            using var data=new MemoryStream();
            using var w=new BinaryWriter(data);
            w.Write(0x46464952); w.Write(44+2*samples.Length);
            w.Write(0x45564157); w.Write(0x20746d66); w.Write(24);
            w.Write((ushort)0xfffe); w.Write((ushort)1); w.Write(rate); w.Write(rate*2);
            w.Write((ushort)2); w.Write((ushort)16); w.Write((ushort)6); w.Write((ushort)16);
            w.Write(0x4101); w.Write(0x61746164); w.Write(samples.Length*2);
            foreach (double v in samples) w.Write((short)Math.Clamp(Math.Round(v*gain),-32768,32767));
            return data.ToArray();
        }

        internal sealed class Bank
        {
            internal readonly Dictionary<uint,(byte type,byte[] body)> Nodes=new();
            internal readonly byte[] Header;
            readonly Dictionary<uint,(string path,long pos,int size)> files=new();

            internal Bank(string path)
            {
                using var r=new BinaryReader(File.OpenRead(path));
                long audio=0;
                byte[] index=null;
                while (r.BaseStream.Position<r.BaseStream.Length)
                {
                    string tag=Encoding.ASCII.GetString(r.ReadBytes(4));
                    int length=r.ReadInt32();
                    long end=r.BaseStream.Position+length;
                    if (length<0 || end>r.BaseStream.Length) throw new InvalidDataException("Bad Wwise chunk");
                    switch (tag)
                    {
                        case "BKHD": Header=r.ReadBytes(length); break;
                        case "DIDX": index=r.ReadBytes(length); break;
                        case "DATA": audio=r.BaseStream.Position; break;
                        case "HIRC":
                            int count=r.ReadInt32();
                            for (int i=0;i<count;i++)
                            {
                                byte type=r.ReadByte();
                                int n=r.ReadInt32();
                                if (n<4 || n>end-r.BaseStream.Position) throw new InvalidDataException("Bad voice node");
                                var body=r.ReadBytes(n);
                                Nodes.TryAdd(U(body,0),(type,body));
                            }
                            break;
                    }
                    r.BaseStream.Position=end;
                }
                if (Header==null || U(Header,0)<122) throw new InvalidDataException("Unsupported voice bank");
                if (index!=null && audio!=0)
                    for (int i=0;i<index.Length;i+=12) files[U(index,i)]=(path,audio+U(index,i+4),(int)U(index,i+8));
            }

            // say: a package that should be there and is not, or cannot be read, is told with what it holds.
            internal void Package(string path,Action<string> say=null,string what=null)
            {
                if (!File.Exists(path))
                {
                    if (what!=null) SourceFiles.Left(say,what,SourceFiles.Absent(SourceFiles.Place(path)));
                    return;
                }
                try { Index(path); }
                catch (Exception e) when (what!=null && SourceFiles.Unreadable(e))
                { SourceFiles.Left(say,what,SourceFiles.Damaged(SourceFiles.Place(path),e)); }
            }

            void Index(string path)
            {
                using var r=new BinaryReader(File.OpenRead(path));
                if (r.ReadUInt32()!=0x4b504b41) throw new InvalidDataException("Expected Wwise package");
                long size=r.ReadUInt32();
                r.ReadUInt32();
                long map=r.ReadUInt32(), banks=r.ReadUInt32(), streams=r.ReadUInt32();
                long start=16+map+banks+streams;
                bool ext=start+4<=size && start+4+r.ReadUInt32()==size;
                r.BaseStream.Position=(ext ? 28 : 24)+map+banks;
                int count=r.ReadInt32();
                if (20L*count+4>streams) throw new InvalidDataException("Bad streamed file index");
                for (int i=0;i<count;i++)
                {
                    uint id=r.ReadUInt32();
                    long block=r.ReadUInt32();
                    int n=r.ReadInt32();
                    long offset=checked(block*r.ReadUInt32());
                    r.ReadUInt32();
                    files[id]=(path,offset,n);
                }
            }

            internal byte[] Action(uint id) => Nodes[U(Nodes[id].body,5)].body;
            uint Child(uint id,uint group,uint state)
            {
                byte[] b=Nodes[id].body;
                for (int p=4;p+14<=b.Length;p++)
                {
                    if (b[p]>1 || U(b,p+1)!=group || b[p+9]>1) continue;
                    uint n=U(b,p+10);
                    if (n==0 || n>=64) continue;
                    int q=p+14+4*(int)n;
                    uint rows=U(b,q);
                    q+=4;
                    for (int i=0;i<rows;i++)
                    {
                        uint key=U(b,q), count=U(b,q+4);
                        if (key==state && count>0) return U(b,q+8);
                        q=checked(q+8+4*(int)count);
                    }
                    return 0;
                }
                return 0;
            }

            // Skill events in this bank post one Play action directly to a
            // sound. Do not flatten a switch, random container or action list.
            internal (byte[] action, byte[] sound, byte[] media) Skill(string name)
            {
                var parts=SkillParts(name);
                if (parts.Length!=1) throw new InvalidDataException("Expected one skill action "+name);
                return parts[0];
            }

            // Some Z-A events post more than one Play action. Preserve
            // the order and the action parameters, including the delay.
            internal (byte[] action,byte[] sound,byte[] media)[] SkillParts(string name)
            {
                if (!Nodes.TryGetValue(Hash(name),out var e) || e.type!=4 || e.body.Length<9 ||
                    e.body[4]==0 || e.body.Length!=5+4*e.body[4])
                    throw new InvalidDataException("Unresolved skill audio "+name);
                var result=new (byte[],byte[],byte[])[e.body[4]];
                for (int i=0;i<result.Length;i++) result[i]=PlaySound(U(e.body,5+4*i));
                return result;
            }

            (byte[],byte[],byte[]) PlaySound(uint id)
            {
                InvalidDataException Bad() => new InvalidDataException("Unresolved skill action "+id);
                if (!Nodes.TryGetValue(id,out var a) || a.type!=3 || a.body.Length<10 ||
                    BitConverter.ToUInt16(a.body,4)!=0x403 ||
                    !Nodes.TryGetValue(U(a.body,6),out var s)) throw Bad();
                // A skill can switch between variations of a single clip.
                // Only collapse a switch when all children point at the same
                // medium. Use its authored default for the sound parameters.
                if (s.type==6)
                {
                    uint sound=SharedSwitchSound(s.body);
                    if (sound==0 || !Nodes.TryGetValue(sound,out s)) throw Bad();
                }
                if (s.type!=2 || s.body.Length<13 ||
                    !files.TryGetValue(U(s.body,9),out var file) || file.size<12 || file.size>64<<20) throw Bad();
                using var stream=File.OpenRead(file.path);
                if (file.pos<0 || file.pos>stream.Length-file.size) throw Bad();
                stream.Position=file.pos;
                var media=new byte[file.size];
                stream.ReadExactly(media);
                if (U(media,0)!=0x46464952 || U(media,8)!=0x45564157) throw Bad();
                return (a.body,s.body,media);
            }

            uint SharedSwitchSound(byte[] data)
            {
                for (int p=4;p+18<=data.Length;p++)
                {
                    if (data[p]>1 || data[p+9]>1) continue;
                    uint count=U(data,p+10);
                    if (count<2 || count>64 || p+18+4*count>data.Length) continue;
                    int at=p+14;
                    uint media=0;
                    var children=new HashSet<uint>();
                    for (int i=0;i<count;i++,at+=4)
                    {
                        uint id=U(data,at);
                        if (!Nodes.TryGetValue(id,out var child) || child.type!=2 || child.body.Length<13) break;
                        uint file=U(child.body,9);
                        if (i!=0 && file!=media) break;
                        media=file;
                        children.Add(id);
                    }
                    if (children.Count!=count || U(data,at)!=count) continue;
                    at+=4;
                    uint selected=0;
                    for (int i=0;i<count;i++,at+=12)
                    {
                        if (at>data.Length-12 || U(data,at+4)!=1 || !children.Remove(U(data,at+8))) break;
                        if (U(data,at)==U(data,p+5)) selected=U(data,at+8);
                    }
                    if (children.Count==0) return selected;
                }
                return 0;
            }

            internal byte[] Cry(int species,int form,string state)
            {
                uint e=Hash($"Play_PV_{species:D4}");
                if (!Nodes.ContainsKey(e)) return null;
                uint top=U(Action(e),6);
                uint branch=Child(top,Hash("FORM"),Hash($"FORM{form:D2}"));
                uint id=Child(branch==0 ? top : branch,Hash("PV"),Hash(state));
                if (!Nodes.TryGetValue(id,out var node)) return null;
                if (node.type!=2)
                {
                    byte[] body=node.body;
                    for (int p=4;p+4<=body.Length;p++)
                        if (Nodes.TryGetValue(U(body,p),out var sound) && sound.type==2) { node=sound; break; }
                }
                if (node.type!=2 || !files.TryGetValue(U(node.body,9),out var entry) || entry.size<=0 || entry.size>4<<20) return null;
                using var r=new BinaryReader(File.OpenRead(entry.path));
                r.BaseStream.Position=entry.pos;
                return r.ReadBytes(entry.size);
            }
        }

        readonly Dictionary<uint,byte[]> media=new();
        readonly Dictionary<uint,(byte type,byte[] body)> objects=new();
        Bank lumi;
        readonly uint bankId=Hash("NatDexVoice");

        uint Add(string name,byte type,byte[] b)
        {
            uint id=Hash(name);
            if (lumi.Nodes.ContainsKey(id) || !objects.TryAdd(id,(type,b))) throw new InvalidDataException("Voice ID collision");
            Put(b,0,id);
            return id;
        }

        void Build(string folder,Bank sv,NatDexTables tables,Action<string> say)
        {
            var imported=new Dictionary<(int,int),uint[]>();
            foreach (var (s,f) in tables.Enabled.OrderBy(k=>k.species).ThenBy(k=>k.form))
            {
                if (lumi.Nodes.ContainsKey(Hash($"PLAY_PV_{s:D3}_{f:D2}_00"))) continue;
                if (sv!=null && ((s>1010 && f==0) || (s==901 && f==1)))
                {
                    var clips=new List<(int rate,double[] samples)>();
                    foreach (var state in Variants)
                    {
                        var bytes=sv.Cry(s,SourceForms.Source(s,f),state);
                        if (bytes==null && clips.Count==0) break;
                        clips.Add(bytes==null ? clips[0] : Decode(bytes));
                    }
                    if (clips.Count>0)
                    {
                        double peak=clips.Max(x=>x.samples.Max(y=>Math.Abs(y)));
                        double rms=Math.Sqrt(clips[0].samples.Average(x=>x*x));
                        // Around -24 dBFS for the normal cry. Preserve the relative
                        // level of all five variants and leave headroom at the peak.
                        double gain=Math.Min(2075/Math.Max(1,rms),32000/Math.Max(1,peak));
                        var ids=new uint[Variants.Length];
                        for (int j=0;j<ids.Length;j++)
                        {
                            ids[j]=Hash($"natdex_pv_media_{s}_{f}_{Variants[j]}");
                            media.Add(ids[j],Pcm(clips[j].rate,clips[j].samples,gain));
                        }
                        imported.Add((s,f),ids);
                    }
                }
                if (!imported.TryGetValue((s,f),out var sources)) imported.TryGetValue((s,0),out sources);
                foreach (string kind in Kinds)
                for (int j=0;j<Variants.Length;j++)
                {
                    string name=$"{kind}_{s:D3}_{f:D2}_{j:D2}";
                    if (lumi.Nodes.ContainsKey(Hash(name))) continue;
                    uint target,bank;
                    byte[] action;
                    if (sources!=null)
                    {
                        action=(byte[])lumi.Action(Hash(kind+"_493_00_00")).Clone();
                        var sound=(byte[])lumi.Nodes[U(action,6)].body.Clone();
                        Put(sound,4,0x10001); sound[8]=0;
                        Put(sound,9,sources[j]); Put(sound,13,(uint)media[sources[j]].Length);
                        target=Add("natdex_sound_"+name,2,sound);
                        bank=bankId;
                    }
                    else
                    {
                        uint basis=Hash($"{kind}_{s:D3}_00_{j:D2}");
                        if (!lumi.Nodes.ContainsKey(basis)) continue;
                        action=(byte[])lumi.Action(basis).Clone();
                        target=U(action,6); bank=U(action,action.Length-4);
                    }
                    Put(action,6,target); Put(action,action.Length-4,bank);
                    uint aid=Add("natdex_action_"+name,3,action);
                    byte[] evt=new byte[9]; evt[4]=1; Put(evt,5,aid);
                    Add(name,4,evt);
                }
            }
            if (objects.Count==0) return;
            using var bankStream=new MemoryStream();
            using var writer=new BinaryWriter(bankStream);
            void Chunk(string tag,byte[] data)
            {
                writer.Write(Encoding.ASCII.GetBytes(tag));
                writer.Write(data.Length);
                writer.Write(data);
            }
            Put(lumi.Header,4,bankId);
            Chunk("BKHD",lumi.Header);
            using var index=new MemoryStream();
            using var entries=new BinaryWriter(index);
            using var data=new MemoryStream();
            foreach (var pair in media.OrderBy(p=>p.Key))
            {
                while (data.Length%16!=0) data.WriteByte(0);
                entries.Write(pair.Key); entries.Write((int)data.Position); entries.Write(pair.Value.Length);
                data.Write(pair.Value,0,pair.Value.Length);
            }
            if (media.Count>0) { Chunk("DIDX",index.ToArray()); Chunk("DATA",data.ToArray()); }
            using var nodes=new MemoryStream();
            using var h=new BinaryWriter(nodes);
            h.Write(objects.Count);
            foreach (var (type,body) in objects.Values) { h.Write(type); h.Write(body.Length); h.Write(body); }
            Chunk("HIRC",nodes.ToArray());
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,"NatDexVoice.bnk"),bankStream.ToArray());
            say($"Prepared {media.Count} cry clips and {objects.Count(x=>x.Value.type==4)} voice events.");
        }

        internal static void Write(string root,string output,string violet,NatDexTables tables,Action<string> say)
        {
            string path=LumiOriginals.Look(root,Banks+"/Delphis_Main.bnk");
            if (!File.Exists(path)) { say("Luminescent audio missing. No additional cries."); return; }
            try
            {
                Bank sv=null;
                string source=Path.Combine(violet ?? "","romfs/audio/wwise/bin/Switch");
                if (violet!=null && File.Exists(Path.Combine(source,"PM_VOICE.bnk")))
                {
                    sv=new Bank(Path.Combine(source,"PM_VOICE.bnk"));
                    foreach (string pack in new[]{"Stream.pck","SDC0.pck","SDC2.pck"}) sv.Package(Path.Combine(source,pack),say,pack=="Stream.pck" ? "some cries" : null);
                }
                else if (violet!=null) SourceFiles.Left(say,"cries of new Pokémon",SourceFiles.Absent(SourceFiles.Place(Path.Combine(source,"PM_VOICE.bnk"))));
                else say("Scarlet/Violet audio missing. Only existing cries can be reused.");
                new NatDexVoice { lumi=new Bank(path) }.Build(Path.Combine(output,NatDexImport.Assets,Banks),sv,tables,say);
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or KeyNotFoundException or OverflowException or EndOfStreamException or IndexOutOfRangeException)
            {
                SourceFiles.Skipped(say,"Skipping unsupported cry bank ("+SourceFiles.Why(e)+")");
            }
        }
    }
}
