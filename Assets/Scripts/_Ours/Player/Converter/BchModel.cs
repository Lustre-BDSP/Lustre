// PC platform layer: unpack Gen 6 BCH resources for the common 3DS mesh reader.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static PcConvert.TrinityModel;

namespace PcConvert
{
    internal sealed partial class AlolaModel
    {
        // The command stream sets fixed vertex inputs and unpack scale/bias
        // vectors through successive writes to the same registers.
        sealed class PicaState
        {
            readonly Dictionary<int,float[]> constant=new(), uniform=new();
            readonly uint[] words=new uint[4];
            int index,count;
            bool wide;
            static float Small(uint v) => (v&0x7fffff)==0 ? 0 :
                (float)(((v&0x800000)==0 ? 1 : -1)*(1+(v&65535)/65536.0)*Math.Pow(2,((v>>16)&127)-63.0));

            internal void Write(int key,uint value)
            {
                if (key==0x232 || key==0x2c0)
                {
                    index=(int)(value&255);
                    wide=key==0x2c0 && value>>31!=0;
                    count=0;
                    return;
                }
                bool vertex=key>=0x233 && key<=0x235;
                if (!vertex && (key<0x2c1 || key>0x2c8)) return;
                words[count++]=value;
                if (count<(wide ? 4 : 3)) return;
                count=0;
                var target=vertex ? constant : uniform;
                target[index++]=wide ? words.Reverse().Select(x=>BitConverter.Int32BitsToSingle((int)x)).ToArray()
                    : new[]{Small(words[2]),Small(words[2]>>24|words[1]<<8),Small(words[1]>>16|words[0]<<16),Small(words[0]>>8)};
            }

            /// <summary>The fixed (constant) value of an input with this semantic, as the command list set it, or null when
            /// the input comes from the vertex stream.</summary>
            internal float[] Fixed(int semantic,ulong perm,ulong fmt)
            {
                foreach (var pair in constant)
                    if (pair.Key<12 && ((fmt>>(48+pair.Key))&1)!=0 && (int)((perm>>(4*pair.Key))&15)==semantic) return pair.Value;
                return null;
            }

            internal void Apply(Part part,int nv,ulong perm,ulong fmt)
            {
                float Scale(int i,int j) => uniform.TryGetValue(i,out var vector) ? vector[j] : 1;
                uniform.TryGetValue(6,out var bias);
                for (int v=0;v<nv;v++)
                {
                    for (int j=0;j<3;j++)
                    {
                        part.Position[v*3+j]=part.Position[v*3+j]*Scale(7,0)+(bias?[j] ?? 0);
                        part.Normal[v*3+j]*=Scale(7,1);
                    }
                    for (int j=0;j<2;j++) part.UV[v*2+j]*=Scale(8,0);
                    foreach (var pair in constant)
                    {
                        int a=pair.Key;
                        if (a>=12 || ((fmt>>(48+a))&1)==0) continue;
                        int sem=(int)(perm>>(4*a))&15;
                        for (int j=0;j<4;j++)
                        {
                            if (sem==7) part.Joints[4*v+j]=(int)pair.Value[j];
                            if (sem==8) part.Weights[4*v+j]=pair.Value[j];
                        }
                    }
                }
            }
        }

        sealed class Bch
        {
            readonly byte[] data;
            readonly int root, end, names, namesEnd;
            internal int Int(int p) => BitConverter.ToInt32(data,p);
            internal int Short(int p) => BitConverter.ToUInt16(data,p);
            internal string Name(int p)
            {
                int i=Int(p), last=Array.IndexOf(data,(byte)0,i);
                if (last<i || last-i>1024) throw new InvalidDataException("Invalid BCH name");
                return Encoding.ASCII.GetString(data,i,last-i);
            }
            internal Bch(byte[] bytes)
            {
                data=bytes;
                if (Int(0)!=0x484342 || data[4]<6) throw new InvalidDataException("Expected BCH");
                bool ext=data[4]>32;
                int sections=ext ? 6 : 5;
                root=Int(8); names=Int(12);
                end=checked(root+Int(8+4*sections));
                namesEnd=checked(names+Int(12+4*sections));
                int gpu=Int(16), raw=Int(20), table=Int(4+sections*4), length=Int(4+sections*8);
                if (length<0 || table<0 || table>data.Length-length || end>data.Length) throw new InvalidDataException("Invalid BCH sections");
                for (int i=0;i<length;i+=4)
                {
                    uint entry=(uint)Int(table+i);
                    int kind=(int)(entry>>25), offset=(int)(entry&0x1ffffff);
                    int address=root+(kind==1 ? offset : offset*4);
                    int basis=kind switch { 0=>root,1=>names,2=>gpu,12=>raw,_=>-1 };
                    if (basis<0)
                    {
                        int mode=kind-(data[4]<8 ? 36 : 37);
                        basis=raw;
                        if (ext && mode>=5) { mode-=5; basis=Int(24); }
                        if (!ext && mode>=2) mode--;
                        if (mode<0 || mode>3) continue;
                        address=gpu+offset*4;
                        if (mode==2) basis|=int.MinValue;
                    }
                    BitConverter.GetBytes(unchecked(Int(address)+basis)).CopyTo(data,address);
                }
            }

            internal IEnumerable<int> List(int id)
            {
                int q=root+12*id, n=Int(q+4);
                if ((uint)n>4096) throw new InvalidDataException("Invalid BCH table");
                for (int i=0;i<n;i++) yield return Int(Int(q)+4*i);
            }

            internal string[] Materials(AlolaModel reader)
            {
                var result=new List<string>();
                var parameters=List(1).ToArray();
                bool IsName(int p) => Int(p)>=names && Int(p)<namesEnd;
                for (int p=root;p<end-16 && result.Count<parameters.Length;p+=4)
                {
                    if (!IsName(p) || !IsName(p+12) || (Int(p+4)!=0 && !IsName(p+4)) || (Int(p+8)!=0 && !IsName(p+8))) continue;
                    string name=Name(p+12);
                    if (name.Contains("@") || Enumerable.Range(0,3).Any(i=>IsName(p+i*4) && Name(p+i*4).EndsWith(".tga",StringComparison.Ordinal))) continue;
                    reader.Pos=parameters[result.Count]+16;
                    float[] t=Enumerable.Range(0,5).Select(_=>reader.ReadSingle()).ToArray();
                    // subtracted like Ultra Sun's: both store the same UVs and offsets (AlolaModel.Material)
                    t[3]=0-t[3]; t[4]=0-t[4];
                    reader.transforms[name]=t;
                    var surface=new Surface { Shader="SSS" };
                    Address Wrap(float scale) => Math.Abs(Math.Abs(scale)-2)<0.001 ? Address.Mirror : Address.Repeat;
                    surface.Maps["BaseColorMap"]=(Name(p),Wrap(t[0]),Wrap(t[1]));
                    reader.model.Surfaces[name]=surface;
                    result.Add(name);
                }
                return result.ToArray();
            }
        }

        internal static TrinityModel LoadBch(byte[] bytes)
        {
            var file=new Bch(bytes);
            using var r=new AlolaModel(bytes);
            int m=file.List(0).FirstOrDefault();
            int Field(int i) => file.Int(m+i*4);
            if ((uint)Field(17)>4096 || (uint)Field(29)>2048) throw new InvalidDataException("Invalid BCH mesh");
            for (int i=0;i<Field(29);i++)
            {
                int bone=Field(28)+100*i;
                r.Pos=bone+8;
                var scale=r.Vector();
                var angles=r.Vector();
                r.model.Bones.Add(new Bone { Name=file.Name(bone+92),Parent=BitConverter.ToInt16(bytes,bone+4),
                    Scale=scale,Rotation=Rotation(angles),Translation=r.Vector(),Euler=angles });
            }
            var materials=file.Materials(r);
            for (int i=0;i<Field(17);i++)
            {
                int obj=Field(16)+56*i;
                string name=materials[file.Short(obj)];
                var state=new PicaState();
                r.Pos=file.Int(obj+8);
                var cmd=r.Commands(checked(file.Int(obj+12)*4),state.Write);
                int groups=file.Int(obj+20);
                if ((uint)groups>4096) throw new InvalidDataException("Invalid face groups");
                for (int j=0;j<groups;j++)
                {
                    int q=file.Int(obj+16)+52*j;
                    var palette=new byte[Math.Min(20,file.Short(q+2))];
                    for (int k=0;k<palette.Length;k++) palette[k]=checked((byte)file.Short(q+4+2*k));
                    r.Pos=file.Int(q+44);
                    var draw=r.Commands(checked(file.Int(q+48)*4));
                    uint addr=draw[0x227], n=draw[0x228];
                    if (n>3000000) throw new InvalidDataException("Invalid face size");
                    if (n<3) continue;
                    r.Pos=addr&int.MaxValue;
                    var indices=new int[n-n%3];
                    for (int k=0;k<indices.Length;k++) indices[k]=addr>>31!=0 ? r.ReadUInt16() : r.ReadByte();
                    r.Pos=cmd[0x203];
                    var part=r.Vertices(cmd,"mesh"+i,name,palette,indices.Max()+1,0,checked(bytes.Length-(int)r.Pos),state);
                    part.Indices=indices;
                    r.model.Parts.Add(part);
                }
            }
            return r.model;
        }

        internal static Dictionary<string,TrinityTexture> BchTextures(byte[][] parts)
        {
            var result=new Dictionary<string,TrinityTexture>();
            foreach (var bytes in parts)
            {
                if (bytes.Length<4 || BitConverter.ToInt32(bytes,0)!=0x484342) continue;
                var file=new Bch(bytes);
                using var r=new AlolaModel(bytes);
                foreach (int p in file.List(3))
                {
                    r.Pos=file.Int(p);
                    var regs=r.Commands(checked(file.Int(p+4)*4));
                    int dim=(int)regs[0x82], w=(dim>>16)&2047, h=dim&2047;
                    int channels=(regs[0x8e]&15) switch { 0=>4,1=>3,3=>2,_=>0 };
                    if (channels!=0) result[file.Name(p+28)]=Pixels(bytes,(int)regs[0x85],w,h,channels);
                }
            }
            return result;
        }
    }
}
