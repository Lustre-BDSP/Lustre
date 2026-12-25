// PC platform layer: read an extracted model GARC or a decrypted Alola image.
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal sealed class AlolaArchive : IDisposable
    {
        readonly BinaryReader reader;
        readonly List<(long start,int size)> entries = new();
        internal readonly Dictionary<(int,int),string> Models = new();
        public void Dispose() => reader.Dispose();
        long Offset { get => reader.BaseStream.Position; set => reader.BaseStream.Position = value; }
        uint Word(long at) { Offset=at; return reader.ReadUInt32(); }
        string Text(long at,int n)
        {
            if ((uint)n>512) throw new InvalidDataException("Bad RomFS name");
            Offset=at;
            return Encoding.Unicode.GetString(reader.ReadBytes(n));
        }

        // Battle-only. Keep it out of the National Dex candidate list.
        internal readonly int UltraModel;
        internal readonly bool Gen6;
        long Locate(string fileName)
        {
            if (Word(0)==0x47415243) return 0;
            long start=Word(256)==0x4453434e ? 512L*Word(288) : 0;
            if (Word(start+256)!=0x4843434e) throw new InvalidDataException("Expected NCCH, NCSD or GARC");
            long rom=start+512L*Word(start+432);
            if (Word(rom)!=0x43465649) throw new InvalidDataException("Expected decrypted RomFS");
            int shift=checked((int)Word(rom+76));
            if (shift>24) throw new InvalidDataException("Bad IVFC block size");
            long block=1L<<shift, root=rom+((96L+Word(rom+8)+block-1)&-block);
            long dirs=root+Word(root+12), files=root+Word(root+28), data=root+Word(root+36);
            long Find(long parent,string name,bool file)
            {
                var seen=new HashSet<uint>();
                for (uint i=Word(parent+(file ? 12 : 8)); i!=uint.MaxValue;)
                {
                    if (!seen.Add(i)) break;
                    long p=(file ? files : dirs)+i, len=p+(file ? 28 : 20);
                    if (Text(len+4,(int)Word(len))==name) return p;
                    i=Word(p+4);
                }
                throw new InvalidDataException("Missing model archive in RomFS");
            }
            long dirsCurrent=dirs;
            foreach (string part in new[]{"a","0",Gen6 ? "0" : "9"}) dirsCurrent=Find(dirsCurrent,part,false);
            Offset=Find(dirsCurrent,fileName,true)+8;
            return checked(data+reader.ReadInt64());
        }

        internal AlolaArchive(string path,bool ultra,int gen6Header=0)
        {
            Gen6=gen6Header!=0;
            string file=gen6Header switch { 4=>"7",3=>"8",_=>"4" };
            if (Directory.Exists(path)) path=Path.Combine(path,Gen6 ? "a/0/0" : "a/0/9",file);
            reader=new BinaryReader(File.OpenRead(path));
            try
            {
                long p=Locate(file), data=p+Word(p+16), t=p+Word(p+4);
                if (Word(p)!=0x47415243 || Word(t)!=0x4641544f) throw new InvalidDataException("Bad GARC");
                t+=Word(t+4);
                if (Word(t)!=0x46415442) throw new InvalidDataException("Missing GARC file table");
                int n=checked((int)Word(t+8));
                if (n>100000) throw new InvalidDataException("Bad GARC count");
                for (int i=0;i<n;i++)
                {
                    uint flags=reader.ReadUInt32();
                    entries.Add(default);
                    for (int j=0;j<32;j++) if ((flags&(1u<<j))!=0)
                    {
                        long from=reader.ReadUInt32(), end=reader.ReadUInt32();
                        reader.ReadUInt32();
                        if (j==0) entries[i]=(data+from,checked((int)(end-from)));
                    }
                }
                var index=Entry(0);
                for (int s=1;s<=(Gen6 ? 721 : ultra ? 807 : 802);s++)
                {
                    int i=(s-1)*4, first=BitConverter.ToUInt16(index,i), female=(index[i+3]>>1)&1;
                    for (int f=0;f<index[i+2]-female;f++)
                    {
                        if (ultra && !Gen6 && s==800 && f==3)
                            UltraModel=1+9*(first+f+female);
                        // Exclude Totems and Mega slots. The shared table maps
                        // national forms, while GARC counts extra female meshes.
                        if (f!=0 && (!NationalForm(s,f) || Gen6 && (s<=493 || s==658 || (s==718 && f>=1)))) continue;
                        int look=(s,f) switch {
                            (658,1) or (710 or 711,1 or 2) or (718,3) => 0, (718,2) => 1, _ => f
                        };
                        int at=first+look+(look==0 ? 0 : female);
                        Models.Add((s,SourceForms.Own(s,f)),(Gen6 ? gen6Header+8*at : 1+9*at).ToString());
                    }
                    // The female's mesh follows the first. A female Meowstic is a form in the later games.
                    if (female==1 && NatDexImport.Target(s,0))
                        Models.TryAdd((s,s==678 ? 1 : SexLooks.Female),(Gen6 ? gen6Header+8*(first+1) : 1+9*(first+1)).ToString());
                }
            }
            catch { Dispose(); throw; }
        }

        static bool NationalForm(int s,int f) => (s,f) switch {
            (25,<=7) or (19 or 20 or 26 or 27 or 28 or 37 or 38 or 50 or 51 or 52 or 53 or 74 or 75 or 76 or 88 or 89 or 103 or 105,1) => true,
            (550 or 555 or 592 or 593 or 641 or 642 or 645 or 647 or 648 or 678 or 681 or 720 or 741 or 746 or 778 or 801,1) => true,
            (646 or 658 or 744 or 745 or 800,<=2) or (649 or 669 or 671 or 718,<=4) or (670,<=5) => true,
            (666,<=19) or (676,<=9) or (710 or 711 or 741,<=3) or (773,<=17) or (774,<=13) => true,
            _ => false
        };

        byte[] Entry(int id)
        {
            var (start,size)=entries[id];
            if (size<=0 || size>32<<20) throw new InvalidDataException("Bad GARC entry");
            Offset=start;
            byte[] b=reader.ReadBytes(size);
            if (b.Length!=size) throw new EndOfStreamException();
            if (b[0]!=17) return b;
            int len=BitConverter.ToInt32(b,0)>>8 & 0xffffff, p=4;
            if (len==0) { len=BitConverter.ToInt32(b,p); p+=4; }
            if ((uint)len>32<<20) throw new InvalidDataException("Bad LZ11 length");
            var dst=new byte[len];
            for (int k=0;k<len;)
            {
                int flags=b[p++];
                for (int mask=128;mask!=0 && k<len;mask>>=1)
                {
                    if ((flags&mask)==0) { dst[k++]=b[p++]; continue; }
                    int a=b[p++], m=a>>4;
                    if (m<2)
                    {
                        int v=((a&15)<<8)|b[p++];
                        if (m==1) v=(v<<8)|b[p++];
                        m=(v>>4)+(m==0 ? 17 : 273);
                        a=v;
                    }
                    else m++;
                    int back=1+((a&15)<<8)+b[p++];
                    if (back>k || m>len-k) throw new InvalidDataException("Invalid LZ11 match");
                    while (m-->0) { dst[k]=dst[k-back]; k++; }
                }
            }
            return dst;
        }

        internal byte[][] Parts(int id)
        {
            byte[] b=Entry(id);
            int n=BitConverter.ToUInt16(b,2);
            if (b[0]!='P' || n>4096) throw new InvalidDataException("Bad Alola container");
            var parts=new byte[n][];
            for (int i=0;i<n;i++)
            {
                int a=BitConverter.ToInt32(b,4+i*4), end=BitConverter.ToInt32(b,8+i*4);
                parts[i]=b.AsSpan(a,end-a).ToArray();
            }
            return parts;
        }
    }
}
