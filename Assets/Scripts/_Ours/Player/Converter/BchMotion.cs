// PC platform layer: Gen 6 packed battle motion channels on the BCH rig.
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace PcConvert
{
    internal static class BchMotion
    {
        static float[] Curve(BinaryReader input,int frames,int code,int[] times)
        {
            var result=new float[frames];
            if (code<=5)
            {
                float constant=code switch { 2=>(float)Math.PI/2,3=>(float)Math.PI,4=>-(float)Math.PI/2,5=>input.ReadSingle(),_=>0 };
                Array.Fill(result,constant);
                return result;
            }
            int n=times.Length;
            var values=new float[n];
            var slopes=new float[n];
            for (int i=0;i<n;i++)
            {
                values[i]=input.ReadSingle();
                if (code==7) slopes[i]=input.ReadSingle()/30;
            }
            for (int f=0,k=0;f<frames;f++)
            {
                while (k+1<n && f>=times[k+1]) k++;
                if (k==n-1) { result[f]=values[k]; continue; }
                float d=times[k+1]-times[k], t=(f-times[k])/d, u=1-t;
                result[f]=code==6 ? u*values[k]+t*values[k+1] :
                    u*u*((1+2*t)*values[k]+t*d*slopes[k])+t*t*((1+2*u)*values[k+1]-u*d*slopes[k+1]);
            }
            return result;
        }

        internal static Dictionary<int,TrinityMotion> Read(byte[] pack,TrinityModel model,int[] slots)
        {
            var result=new Dictionary<int,TrinityMotion>();
            int count=BitConverter.ToInt32(pack,0);
            if ((uint)count>512 || count<1) throw new InvalidDataException("Bad motion pack");
            int first=BitConverter.ToInt32(pack,4);
            int n=pack[first], p=first+2+3*(n-1);
            if (n<1) throw new InvalidDataException("Missing motion skeleton");
            var names=new string[n];
            names[0]="Origin";
            for (int i=1;i<n;i++)
            {
                int end=Array.IndexOf(pack,(byte)0,p);
                names[i]=Encoding.ASCII.GetString(pack,p,end-p);
                p=end+1;
            }
            var rig=model.Bones.ToDictionary(b=>b.Name);
            foreach (int slot in slots)
            {
                if (slot<0 || slot+1>=count) continue;
                int from=BitConverter.ToInt32(pack,8+4*slot);
                if (from==0) continue;
                using var stream=new MemoryStream(pack,from,pack.Length-from);
                using var r=new BinaryReader(stream);
                int total=r.ReadUInt16(), frames=r.ReadUInt16()+1;
                if (total<2 || total>20000 || frames<2 || frames>4096) throw new InvalidDataException("Invalid motion");
                var codes=new int[total];
                for (int i=0;i<total;i+=8)
                {
                    int word=r.ReadUInt16()|(r.ReadByte()<<16);
                    for (int j=0;j<8 && i+j<total;j++) codes[i+j]=(word>>(j*3))&7;
                }
                int Time() => frames>256 ? r.ReadUInt16() : r.ReadByte();
                var times=new int[total][];
                for (int i=2;i<total;i++)
                {
                    if (codes[i]<6) continue;
                    if (frames>256 && (stream.Position&1)!=0) stream.Position++;
                    int size=Time();
                    if (size>frames) throw new InvalidDataException("Invalid key count");
                    times[i]=new int[size+2];
                    for (int j=1;j<=size;j++) times[i][j]=Time();
                    times[i][size+1]=frames-1;
                }
                stream.Position=(stream.Position+3)&~3L;
                var channels=new float[n*9][];
                for (int i=2,k=0;i<total && k<channels.Length;i++)
                {
                    if (codes[i]==1) { k+=3; continue; }
                    channels[k++]=Curve(r,frames,codes[i],times[i]);
                }
                var motion=new TrinityMotion(frames);
                for (int j=0;j<n;j++)
                {
                    if (!rig.TryGetValue(names[j],out var bone)) continue;
                    var tracks=new TrinityMotion.Track[3];
                    for (int axis=0;axis<3;axis++)
                    {
                        int start=j*9+3*axis;
                        if (channels[start]==null && channels[start+1]==null && channels[start+2]==null) continue;
                        var basis=axis==0 ? bone.Translation : axis==1 ? bone.Euler : bone.Scale;
                        int width=axis==1 ? 4 : 3;
                        var values=new float[frames*width];
                        var xyz=new double[3];
                        for (int f=0;f<frames;f++)
                        {
                            for (int t=0;t<3;t++) xyz[t]=channels[start+t]?[f] ?? basis[t];
                            var sample=axis==1 ? TrinityModel.Rotation(xyz) : xyz;
                            for (int t=0;t<width;t++) values[f*width+t]=(float)sample[t];
                        }
                        tracks[2-axis]=new TrinityMotion.Track(values,width);
                    }
                    motion.Bones[names[j]]=tracks;
                }
                result.Add(slot,motion);
            }
            return result;
        }
    }
}
