// PC platform layer: decodes Wwise Vorbis sounds (.wem) of the source games to PCM. Written from the Vorbis I specification and the
// public descriptions of Wwise's packing (ww2ogg's documentation); giving out the codewords follows libvorbis (BSD-3-Clause, THIRD_PARTY.md).
//
// Sword/Shield and Legends Arceus keep their move sounds as Wwise Vorbis, Scarlet/Violet and Legends Z-A some Terastal and Alpha ones. All of
// them have the one newest packing, and only that is read here:
//   fmt  size 0x42, codec 0xFFFF: channels and rate as usual; 0x18 samples, 0x28 size of the seek table, 0x2C start of the audio packets, 0x40 the
//        two block sizes (powers of two)
//   data the seek table, the setup packet, the audio packets; each packet has its u16 size before it
// The setup packet names its codebooks by number (WwiseCodebooks) and leaves out what is fixed in Vorbis; an audio packet starts with its mode
// and leaves out the packet type and the neighbours' window sizes.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcConvert
{
    internal static class WwiseVorbis
    {
        internal static bool Is(byte[] wem) => wem.Length>=0x60 && BitConverter.ToUInt32(wem,0)==0x46464952 && BitConverter.ToUInt16(wem,20)==0xffff;

        /// <summary>The sound as interleaved PCM16. Damaged data: InvalidDataException or an index out of range, never an endless loop.</summary>
        internal static (int rate,int channels,short[] pcm) Decode(byte[] wem)
        {
            if (!Is(wem) || BitConverter.ToInt32(wem,16)!=0x42) throw new InvalidDataException("Unknown packing of a Wwise sound");
            int channels=BitConverter.ToUInt16(wem,22), rate=BitConverter.ToInt32(wem,24), samples=BitConverter.ToInt32(wem,20+0x18);
            int seek=BitConverter.ToInt32(wem,20+0x28), audio=BitConverter.ToInt32(wem,20+0x2c);
            int small=wem[20+0x40], large=wem[20+0x41];
            if (channels is <1 or >8 || rate is <1 or >192000 || samples is <1 or >20_000_000 || small is <6 or >13 || large<small || large>13)
                throw new InvalidDataException("Invalid Wwise sound");
            int p=12;
            while (p<=wem.Length-8 && BitConverter.ToUInt32(wem,p)!=0x61746164)
            {
                int skip=BitConverter.ToInt32(wem,p+4);
                if (skip<0) throw new InvalidDataException("Invalid Wwise sound");
                p=checked(p+8+skip+(skip&1));
            }
            if (p>wem.Length-8) throw new InvalidDataException("Missing audio data");
            int data=p+8, end=checked(data+BitConverter.ToInt32(wem,p+4));
            if (end>wem.Length || end<data || seek<0 || audio>end-data || audio-2<seek) throw new InvalidDataException("Truncated audio");
            var setup=Packet(wem,data+seek,data+audio) ?? throw new InvalidDataException("Missing Vorbis setup");
            var decoder=new Decoder(new Bits(wem,setup.at,setup.size),channels,1<<small,1<<large);

            // (before asking for memory: no packet has more samples than half a large block)
            long most=0;
            for (var every=Packet(wem,data+audio,end);every is { } one && most<samples;every=Packet(wem,one.at+one.size,end)) most+=1<<large-1;
            if (most<samples) throw new InvalidDataException("Truncated audio");
            var pcm=new short[checked(samples*channels)];
            int written=0;
            var packet=Packet(wem,data+audio,end);
            while (packet is { } now && written<samples)
            {
                var next=Packet(wem,now.at+now.size,end);
                var block=decoder.Block(new Bits(wem,now.at,now.size),next is { } n ? new Bits(wem,n.at,n.size) : null,out int count);
                for (int i=0;i<count && written<samples;i++,written++)
                    for (int c=0;c<channels;c++)
                        pcm[written*channels+c]=(short)Math.Clamp((int)MathF.Round(block[c][i]*32767f),-32768,32767);
                packet=next;
            }
            // (the count of samples is exact in the games' sounds; a file cut short ends early)
            if (written<samples) throw new InvalidDataException("Truncated audio");
            return (rate,channels,pcm);
        }

        static (int at,int size)? Packet(byte[] wem,int p,int end)
        {
            if (p>end-2) return null;
            int size=BitConverter.ToUInt16(wem,p);
            if (size==0) return null;
            if (size>end-p-2) throw new InvalidDataException("Truncated audio");
            return (p+2,size);
        }

        static int Log(int v) { int n=0; while (v>0) { n++; v>>=1; } return n; }

        // Least significant bit first. Past the end: zeroes, and End is set (a Vorbis packet may stop early).
        sealed class Bits
        {
            readonly byte[] data;
            long at;
            readonly long end;
            internal bool End;
            internal Bits(byte[] bytes,int start,int size) { data=bytes; at=8L*start; end=at+8L*size; }
            internal int Bit()
            {
                if (at>=end) { End=true; return 0; }
                int v=data[at>>3]>>(int)(at&7)&1;
                at++;
                return v;
            }
            internal int Read(int n)
            {
                if (at+n>end) { End=true; at=end; return 0; }
                int v=0;
                for (int have=0;have<n;)
                {
                    int shift=(int)(at&7), take=Math.Min(8-shift,n-have);
                    v|=(data[at>>3]>>shift&(1<<take)-1)<<have;
                    have+=take; at+=take;
                }
                return v;
            }
        }

        sealed class Codebook
        {
            internal readonly int Dimensions;
            internal readonly float[] Vectors;              // null: scalars only
            readonly int[] tree;                            // pairs of children: >0 a node, <0 ~entry, 0 none

            internal Codebook(Bits b)
            {
                Dimensions=b.Read(4);
                int entries=b.Read(14), used=0;
                if (Dimensions==0 || entries==0) throw new InvalidDataException("Invalid Vorbis codebook");
                var lengths=new byte[entries];
                if (b.Bit()==1)
                    for (int i=0,length=b.Read(5)+1;i<entries;length++)
                    {
                        int run=b.Read(Log(entries-i));
                        if (run>entries-i || length>32 || b.End) throw new InvalidDataException("Invalid Vorbis codebook");
                        while (run-->0) lengths[i++]=(byte)length;
                    }
                else
                {
                    int size=b.Read(3);
                    bool sparse=b.Bit()==1;
                    if (size is 0 or >5) throw new InvalidDataException("Invalid Vorbis codebook");
                    for (int i=0;i<entries;i++) if (!sparse || b.Bit()==1) lengths[i]=(byte)(b.Read(size)+1);
                }
                if (b.Bit()==1)
                {
                    float min=Float(b.Read(32)), step=Float(b.Read(32));
                    int size=b.Read(4)+1;
                    bool sequence=b.Bit()==1;
                    int values=(int)Math.Floor(Math.Pow(entries,1.0/Dimensions))+1;
                    while (Power(values,Dimensions)>entries) values--;
                    var table=new float[values];
                    for (int i=0;i<values;i++) table[i]=b.Read(size)*step+min;
                    Vectors=new float[entries*Dimensions];
                    for (int e=0;e<entries;e++)
                    {
                        float last=0;
                        for (int d=0,rest=e;d<Dimensions;d++,rest/=values)
                        {
                            float v=table[rest%values]+last;
                            if (sequence) last=v;
                            Vectors[e*Dimensions+d]=v;
                        }
                    }
                }
                if (b.End) throw new InvalidDataException("Invalid Vorbis codebook");

                // The codewords in the order of the entries: each the lowest free one of its length.
                var nodes=new List<int> { 0,0 };
                var free=new uint[33];
                int only=0;
                for (int e=0;e<entries;e++)
                {
                    int length=lengths[e];
                    if (length==0) continue;
                    used++; only=e;
                    uint word=free[length];
                    if (length<32 && word>>length!=0) throw new InvalidDataException("Invalid Vorbis codebook");
                    for (int bit=length-1,node=0;bit>=0;bit--)
                    {
                        int child=node+(int)(word>>bit&1);
                        if (bit==0) { nodes[child]=~e; break; }
                        if (nodes[child]<0) throw new InvalidDataException("Invalid Vorbis codebook");
                        if (nodes[child]==0) { nodes[child]=nodes.Count; nodes.Add(0); nodes.Add(0); }
                        node=nodes[child];
                    }
                    uint taken=word;
                    for (int j=length;j>0;j--)
                    {
                        if ((free[j]&1)!=0)
                        {
                            if (j==1) free[1]++; else free[j]=free[j-1]<<1;
                            break;
                        }
                        free[j]++;
                    }
                    for (int j=length+1;j<33 && free[j]>>1==taken;j++) { taken=free[j]; free[j]=free[j-1]<<1; }
                }
                if (used==1) nodes[0]=nodes[1]=~only;           // (one entry: any bit is it)
                tree=nodes.ToArray();
            }

            static long Power(int v,int n) { long r=1; while (n-->0 && r<=1<<20) r*=v; return r; }

            static float Float(int packed)
            {
                double v=(packed&0x1fffff)*Math.Pow(2,(packed>>21&0x3ff)-788);
                return (float)(packed<0 ? -v : v);
            }

            /// <summary>The next entry, or -1 at the end of the packet.</summary>
            internal int Next(Bits b)
            {
                for (int node=0;;)
                {
                    int child=tree[node+b.Bit()];
                    if (b.End) return -1;
                    if (child<0) return ~child;
                    if (child==0) throw new InvalidDataException("Invalid Vorbis data");
                    node=child;
                }
            }
        }

        sealed class Floor
        {
            readonly int[] classes, classSize, classBits, classBook, places, sorted, low, high;
            readonly int[][] books;
            readonly int factor, range;
            static readonly int[] Ranges={256,128,86,64};
            // -139.45 dB to 0 dB in steps of 35/64 dB
            static readonly float[] Amplitude=MakeAmplitude();
            static float[] MakeAmplitude() { var t=new float[256]; for (int i=0;i<256;i++) t[i]=(float)Math.Pow(10,(i-255)*0.546875/20); return t; }

            internal int Values => places.Length;

            internal Floor(Bits b,int codebooks)
            {
                classes=new int[b.Read(5)];
                int count=0;
                for (int i=0;i<classes.Length;i++) count=Math.Max(count,(classes[i]=b.Read(4))+1);
                classSize=new int[count]; classBits=new int[count]; classBook=new int[count]; books=new int[count][];
                int Book(int n) => n<codebooks ? n : throw new InvalidDataException("Invalid Vorbis floor");
                for (int i=0;i<count;i++)
                {
                    classSize[i]=b.Read(3)+1;
                    classBits[i]=b.Read(2);
                    if (classBits[i]>0) classBook[i]=Book(b.Read(8));
                    books[i]=new int[1<<classBits[i]];
                    for (int j=0;j<books[i].Length;j++) books[i][j]=Book(b.Read(8)-1);
                }
                factor=b.Read(2)+1;
                range=Ranges[factor-1];
                int bits=b.Read(4);
                var x=new List<int> { 0,1<<bits };
                foreach (int c in classes) for (int j=0;j<classSize[c];j++) x.Add(b.Read(bits));
                places=x.ToArray();
                sorted=new int[places.Length];
                for (int i=0;i<sorted.Length;i++) sorted[i]=i;
                Array.Sort(sorted,(i,j)=>places[i].CompareTo(places[j]));
                for (int i=1;i<sorted.Length;i++) if (places[sorted[i]]==places[sorted[i-1]]) throw new InvalidDataException("Invalid Vorbis floor");
                low=new int[places.Length]; high=new int[places.Length];
                for (int i=2;i<places.Length;i++)
                {
                    low[i]=0; high[i]=1;
                    for (int j=0;j<i;j++)
                    {
                        if (places[j]<places[i] && places[j]>places[low[i]]) low[i]=j;
                        if (places[j]>places[i] && places[j]<places[high[i]]) high[i]=j;
                    }
                }
            }

            /// <summary>The curve's points; false: this channel is silent in the block.</summary>
            internal bool Read(Bits b,Codebook[] codebooks,int[] y)
            {
                if (b.Bit()==0 || b.End) return false;
                int bits=Log(range-1);
                y[0]=b.Read(bits); y[1]=b.Read(bits);
                int at=2;
                foreach (int c in classes)
                {
                    int value=0;
                    if (classBits[c]>0 && (value=codebooks[classBook[c]].Next(b))<0) return false;
                    for (int j=0;j<classSize[c];j++,value>>=classBits[c])
                    {
                        int book=books[c][value&(1<<classBits[c])-1];
                        int v=book<0 ? 0 : codebooks[book].Next(b);
                        if (v<0) return false;
                        y[at++]=v;
                    }
                }
                return !b.End;
            }

            static int Point(int x0,int y0,int x1,int y1,int x)
            {
                int dy=y1-y0, off=Math.Abs(dy)*(x-x0)/(x1-x0);
                return dy<0 ? y0-off : y0+off;
            }

            /// <summary>Multiplies the spectrum by the curve.</summary>
            internal void Apply(int[] y,float[] spectrum,int n)
            {
                var used=new bool[places.Length];
                var level=new int[places.Length];
                used[0]=used[1]=true; level[0]=y[0]; level[1]=y[1];
                for (int i=2;i<places.Length;i++)
                {
                    int l=low[i], h=high[i], predicted=Point(places[l],level[l],places[h],level[h],places[i]);
                    int above=range-predicted, below=predicted, room=2*Math.Min(above,below), v=y[i];
                    if (v==0) { level[i]=predicted; continue; }
                    used[l]=used[h]=used[i]=true;
                    level[i]=v>=room ? above>below ? v-below+predicted : predicted-v+above-1
                        : (v&1)!=0 ? predicted-(v+1)/2 : predicted+v/2;
                }
                int lx=0, ly=level[sorted[0]]*factor, hx=0;
                for (int i=1;i<sorted.Length;i++)
                {
                    int k=sorted[i];
                    if (!used[k]) continue;
                    hx=places[k];
                    int hy=level[k]*factor;
                    Line(lx,ly,hx,hy,spectrum,n);
                    lx=hx; ly=hy;
                }
                for (int x=hx;x<n;x++) spectrum[x]*=Amplitude[ly];
            }

            static void Line(int x0,int y0,int x1,int y1,float[] spectrum,int n)
            {
                int dy=y1-y0, width=x1-x0, step=dy/width, sign=dy<0 ? step-1 : step+1, part=Math.Abs(dy)-Math.Abs(step*width);
                for (int x=x0,y=y0,error=0;x<x1 && x<n;x++)
                {
                    spectrum[x]*=Amplitude[y];
                    error+=part;
                    if (error>=width) { error-=width; y+=sign; } else y+=step;
                }
            }
        }

        sealed class Residue
        {
            readonly int type, begin, end, size, classes, classBook;
            readonly int[][] books;                         // [class][pass], -1 none

            internal Residue(Bits b,Codebook[] codebooks)
            {
                type=b.Read(2);
                begin=b.Read(24); end=b.Read(24); size=b.Read(24)+1; classes=b.Read(6)+1; classBook=b.Read(8);
                if (type>2 || classBook>=codebooks.Length) throw new InvalidDataException("Invalid Vorbis residue");
                var passes=new int[classes];
                for (int i=0;i<classes;i++) { passes[i]=b.Read(3); if (b.Bit()==1) passes[i]|=b.Read(5)<<3; }
                books=new int[classes][];
                for (int i=0;i<classes;i++)
                {
                    books[i]=new int[8];
                    for (int j=0;j<8;j++)
                    {
                        books[i][j]=(passes[i]>>j&1)!=0 ? b.Read(8) : -1;
                        if (books[i][j]>=codebooks.Length || books[i][j]>=0 && codebooks[books[i][j]].Vectors==null) throw new InvalidDataException("Invalid Vorbis residue");
                    }
                }
            }

            /// <summary>Adds to the spectra of the channels (null: a silent one). Stops where the packet ends.</summary>
            internal void Read(Bits b,Codebook[] codebooks,float[][] spectra,int n)
            {
                int channels=spectra.Length;
                if (Array.TrueForAll(spectra,s=>s==null)) return;
                // Type 2: the channels interleaved as one, also the silent ones.
                int streams=type==2 ? 1 : channels, length=type==2 ? n*channels : n;
                int from=Math.Min(begin,length), to=Math.Min(end,length), parts=(to-from)/size;
                if (parts<=0) return;
                var word=codebooks[classBook];
                int perWord=word.Dimensions;
                var kind=new int[streams][];
                for (int s=0;s<streams;s++) kind[s]=new int[parts+perWord];
                for (int pass=0;pass<8;pass++)
                    for (int part=0;part<parts;)
                    {
                        if (pass==0)
                            for (int s=0;s<streams;s++)
                            {
                                if (type!=2 && spectra[s]==null) continue;
                                int value=word.Next(b);
                                if (value<0) return;
                                for (int i=perWord-1;i>=0;i--,value/=classes) kind[s][part+i]=value%classes;
                            }
                        for (int i=0;i<perWord && part<parts;i++,part++)
                            for (int s=0;s<streams;s++)
                            {
                                if (type!=2 && spectra[s]==null) continue;
                                int number=books[kind[s][part]][pass];
                                if (number<0) continue;
                                var book=codebooks[number];
                                int at=from+part*size, d=book.Dimensions;
                                if (type==0)
                                {
                                    int step=size/d;
                                    for (int j=0;j<step;j++)
                                    {
                                        int e=book.Next(b);
                                        if (e<0) return;
                                        for (int k=0;k<d;k++) spectra[s][at+j+k*step]+=book.Vectors[e*d+k];
                                    }
                                }
                                else
                                    for (int j=0;j<size;)
                                    {
                                        int e=book.Next(b);
                                        if (e<0) return;
                                        for (int k=0;k<d && j<size;k++,j++)
                                            if (type==1) spectra[s][at+j]+=book.Vectors[e*d+k];
                                            else if (spectra[(at+j)%channels] is { } spectrum) spectrum[(at+j)/channels]+=book.Vectors[e*d+k];
                                    }
                            }
                    }
            }
        }

        sealed class Mapping
        {
            internal (int magnitude,int angle)[] Couples=Array.Empty<(int,int)>();
            internal int[] Of;                              // the submap of each channel
            internal int[] Floors, Residues;
        }

        // y[n] = sum of x[k] cos(2 pi/N (n + 1/2 + N/4)(k + 1/2)): as a DCT-IV of N/2 points by a complex transform of N/4.
        internal sealed class Transform
        {
            readonly int half, quarter;
            readonly float[] turnRe, turnIm, rootRe, rootIm, re, im, dct;
            readonly int[] order;

            internal Transform(int size)
            {
                half=size/2; quarter=size/4;
                turnRe=new float[quarter]; turnIm=new float[quarter]; rootRe=new float[quarter/2]; rootIm=new float[quarter/2];
                re=new float[quarter]; im=new float[quarter]; dct=new float[half]; order=new int[quarter];
                for (int i=0;i<quarter;i++)
                {
                    double a=-Math.PI*(8*i+1)/(8.0*half);
                    turnRe[i]=(float)Math.Cos(a); turnIm[i]=(float)Math.Sin(a);
                    for (int bit=1,v=i;bit<quarter;bit<<=1,v>>=1) order[i]=order[i]<<1|v&1;
                }
                for (int i=0;i<quarter/2;i++)
                {
                    double a=-2*Math.PI*i/quarter;
                    rootRe[i]=(float)Math.Cos(a); rootIm[i]=(float)Math.Sin(a);
                }
            }

            internal void Inverse(float[] x,float[] y)
            {
                for (int i=0;i<quarter;i++)
                {
                    float a=x[2*i], c=x[half-1-2*i];
                    int o=order[i];
                    re[o]=a*turnRe[i]-c*turnIm[i];
                    im[o]=a*turnIm[i]+c*turnRe[i];
                }
                for (int span=1;span<quarter;span*=2)
                    for (int start=0,stride=quarter/(2*span);start<quarter;start+=2*span)
                        for (int i=0;i<span;i++)
                        {
                            int u=start+i, v=u+span;
                            float wr=rootRe[i*stride], wi=rootIm[i*stride], r=re[v]*wr-im[v]*wi, m=re[v]*wi+im[v]*wr;
                            re[v]=re[u]-r; im[v]=im[u]-m;
                            re[u]+=r; im[u]+=m;
                        }
                for (int i=0;i<quarter;i++)
                {
                    dct[2*i]=re[i]*turnRe[i]-im[i]*turnIm[i];
                    dct[half-1-2*i]=-(re[i]*turnIm[i]+im[i]*turnRe[i]);
                }
                for (int i=0;i<quarter;i++)
                {
                    y[i]=dct[quarter+i];
                    y[quarter+i]=-dct[half-1-i];
                    y[half+i]=-dct[quarter-1-i];
                    y[half+quarter+i]=-dct[i];
                }
            }
        }

        sealed class Decoder
        {
            readonly Codebook[] codebooks;
            readonly Floor[] floors;
            readonly Residue[] residues;
            readonly Mapping[] mappings;
            readonly (bool large,int mapping)[] modes;
            readonly int channels, modeBits;
            readonly int[] sizes;
            readonly Transform[] transforms;
            readonly float[][] slopes;                      // the rising half of each size's window
            float[][] tail;                                 // the second half of the block before, windowed
            int before;                                     // its size, 0 at the start
            bool beforeLarge;

            internal Decoder(Bits b,int channels,int small,int large)
            {
                this.channels=channels;
                sizes=new[]{small,large};
                codebooks=new Codebook[b.Read(8)+1];
                for (int i=0;i<codebooks.Length;i++)
                {
                    var (library,at,size)=WwiseCodebooks.Get(b.Read(10));
                    codebooks[i]=new Codebook(new Bits(library,at,size));
                }
                floors=new Floor[b.Read(6)+1];
                for (int i=0;i<floors.Length;i++) floors[i]=new Floor(b,codebooks.Length);
                residues=new Residue[b.Read(6)+1];
                for (int i=0;i<residues.Length;i++) residues[i]=new Residue(b,codebooks);
                mappings=new Mapping[b.Read(6)+1];
                for (int i=0;i<mappings.Length;i++)
                {
                    var m=mappings[i]=new Mapping();
                    int submaps=b.Bit()==1 ? b.Read(4)+1 : 1;
                    if (b.Bit()==1)
                    {
                        m.Couples=new (int,int)[b.Read(8)+1];
                        int bits=Log(channels-1);
                        for (int j=0;j<m.Couples.Length;j++)
                        {
                            m.Couples[j]=(b.Read(bits),b.Read(bits));
                            if (m.Couples[j].magnitude==m.Couples[j].angle || m.Couples[j].magnitude>=channels || m.Couples[j].angle>=channels)
                                throw new InvalidDataException("Invalid Vorbis mapping");
                        }
                    }
                    if (b.Read(2)!=0) throw new InvalidDataException("Invalid Vorbis mapping");
                    m.Of=new int[channels];
                    if (submaps>1) for (int c=0;c<channels;c++) if ((m.Of[c]=b.Read(4))>=submaps) throw new InvalidDataException("Invalid Vorbis mapping");
                    m.Floors=new int[submaps]; m.Residues=new int[submaps];
                    for (int j=0;j<submaps;j++)
                    {
                        b.Read(8);
                        m.Floors[j]=b.Read(8); m.Residues[j]=b.Read(8);
                        if (m.Floors[j]>=floors.Length || m.Residues[j]>=residues.Length) throw new InvalidDataException("Invalid Vorbis mapping");
                    }
                }
                modes=new (bool,int)[b.Read(6)+1];
                modeBits=Math.Max(1,Log(modes.Length-1));                  // (one bit also for a sound with a single mode: such sounds came out as noise)
                for (int i=0;i<modes.Length;i++)
                {
                    modes[i]=(b.Bit()==1,b.Read(8));
                    if (modes[i].mapping>=mappings.Length) throw new InvalidDataException("Invalid Vorbis mode");
                }
                if (b.End) throw new InvalidDataException("Truncated Vorbis setup");
                transforms=new[]{new Transform(small),new Transform(large)};
                slopes=new float[2][];
                for (int s=0;s<2;s++)
                {
                    slopes[s]=new float[sizes[s]/2];
                    for (int i=0;i<slopes[s].Length;i++)
                    {
                        double v=Math.Sin((i+0.5)/sizes[s]*Math.PI);
                        slopes[s][i]=(float)Math.Sin(Math.PI/2*v*v);
                    }
                }
            }

            (bool large,int mapping) Mode(Bits b)
            {
                int i=b.Read(modeBits);
                return i<modes.Length ? modes[i] : throw new InvalidDataException("Invalid Vorbis data");
            }

            /// <summary>One packet: the samples that are finished with it (none with the first).</summary>
            internal float[][] Block(Bits b,Bits next,out int count)
            {
                var mode=Mode(b);
                bool nextLarge=next!=null && Mode(next).large;
                int size=sizes[mode.large ? 1 : 0], half=size/2;
                var map=mappings[mode.mapping];
                var spectra=new float[channels][];
                var points=new int[channels][];
                var sounds=new bool[channels];
                for (int c=0;c<channels;c++)
                {
                    var floor=floors[map.Floors[map.Of[c]]];
                    points[c]=new int[floor.Values];
                    sounds[c]=floor.Read(b,codebooks,points[c]);
                    spectra[c]=new float[half];
                }
                var wanted=(bool[])sounds.Clone();
                foreach (var (m,a) in map.Couples) if (wanted[m] || wanted[a]) wanted[m]=wanted[a]=true;
                for (int s=0;s<map.Residues.Length;s++)
                {
                    var of=new List<float[]>();
                    for (int c=0;c<channels;c++) if (map.Of[c]==s) of.Add(wanted[c] ? spectra[c] : null);
                    if (of.Count>0) residues[map.Residues[s]].Read(b,codebooks,of.ToArray(),half);
                }
                for (int i=map.Couples.Length-1;i>=0;i--)
                {
                    float[] magnitude=spectra[map.Couples[i].magnitude], angle=spectra[map.Couples[i].angle];
                    for (int k=0;k<half;k++)
                    {
                        float m=magnitude[k], a=angle[k];
                        if (m>0) { if (a>0) angle[k]=m-a; else { angle[k]=m; magnitude[k]=m+a; } }
                        else if (a>0) angle[k]=m+a; else { angle[k]=m; magnitude[k]=m-a; }
                    }
                }
                var made=new float[channels][];
                int leftSize=mode.large && !beforeLarge ? 0 : mode.large ? 1 : 0, rightSize=mode.large && nextLarge ? 1 : 0;
                for (int c=0;c<channels;c++)
                {
                    made[c]=new float[size];
                    if (!sounds[c]) continue;
                    floors[map.Floors[map.Of[c]]].Apply(points[c],spectra[c],half);
                    transforms[mode.large ? 1 : 0].Inverse(spectra[c],made[c]);
                    Window(made[c],size,slopes[leftSize],slopes[rightSize]);
                }
                count=before==0 ? 0 : before/4+size/4;
                var output=new float[channels][];
                for (int c=0;c<channels && count>0;c++)
                {
                    output[c]=new float[count];
                    int shift=before/4-size/4;
                    for (int i=0;i<count;i++)
                    {
                        float v=i<before/2 ? tail[c][i] : 0;
                        int k=i-shift;
                        if (k>=0 && k<half) v+=made[c][k];
                        output[c][i]=v;
                    }
                }
                tail=new float[channels][];
                for (int c=0;c<channels;c++) tail[c]=made[c].AsSpan(half).ToArray();
                before=size; beforeLarge=mode.large;
                return output;
            }

            static void Window(float[] y,int size,float[] left,float[] right)
            {
                int start=size/4-left.Length/2;
                Array.Clear(y,0,start);
                for (int i=0;i<left.Length;i++) y[start+i]*=left[i];
                start=size*3/4-right.Length/2;
                for (int i=0;i<right.Length;i++) y[start+i]*=right[right.Length-1-i];
                Array.Clear(y,start+right.Length,size-start-right.Length);
            }
        }
    }
}
