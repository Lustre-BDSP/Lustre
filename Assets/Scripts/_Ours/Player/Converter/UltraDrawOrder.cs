// PC platform layer: the draw order of an Ultra Sun effect pack's parts, from its GF material records. Our own code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcConvert
{
    internal static class UltraDrawOrder
    {
        static InvalidDataException Invalid() => new InvalidDataException("Invalid effect material order");
        static int I(byte[] d,int p)
        {
            if (p<0 || p>d.Length-4) throw Invalid();
            return BitConverter.ToInt32(d,p);
        }

        // A GF material record ("material", size, -1) holds four names, three table hashes, a word, the bump map and
        // six constant slots, twelve colours, 36 edge/rim/bake/shader words, the texture unit count and the units
        // (hash, name, 42 bytes each). At the next 16-byte boundary come the command length, the render priority, a
        // 24-bit word and the render layer. The 3DS draws a model's meshes by layer, then by priority, so a pack's
        // backdrop (e.g. the type-cut dome, priority 0 under priority 1 floor and mist) is drawn before its overlays.
        internal static Dictionary<string,(int layer,int priority)> Read(byte[] data)
        {
            var result=new Dictionary<string,(int layer,int priority)>();
            for (int pos=0;pos<=data.Length-16;pos++)
            {
                if (data[pos]!='m' || I(data,pos)!=0x6574616d || I(data,pos+4)!=0x6c616972 || I(data,pos+12)!=-1) continue;
                int size=I(data,pos+8),p=pos+16;
                if (size<48 || size>data.Length-p) throw Invalid();
                int end=p+size;
                string name=null;
                for (int i=0;i<4;i++)
                {
                    p+=4;
                    if (p>=end || data[p]>=end-p) throw Invalid();
                    if (i==0) name=System.Text.Encoding.ASCII.GetString(data,p+1,data[p]);
                    p+=1+data[p];
                }
                int units=I(data,p+168),t=p+172;
                if ((uint)units>3) throw Invalid();
                for (int u=0;u<units;u++)
                {
                    t+=4;
                    if (t>=end) throw Invalid();
                    t+=1+data[t]+42;
                }
                t=pos+((t-pos+15)&~15);
                int commands=I(data,t),priority=I(data,t+4),layer=I(data,t+12);
                if (commands<=0 || commands>end-t-16 || (uint)priority>255 || (uint)layer>15) throw Invalid();
                result.TryAdd(name,(layer,priority));
                pos=end-1;
            }
            return result;
        }

        // Rank of each part in draw order (layer, then priority, then the pack's own part order).
        internal static int[] Ranks(byte[] data,IReadOnlyList<string> materials)
        {
            var order=Read(data);
            (int,int) Key(string m)=>order.TryGetValue(m,out var k) ? k : throw Invalid();
            var sorted=Enumerable.Range(0,materials.Count).OrderBy(i=>Key(materials[i]).Item1)
                .ThenBy(i=>Key(materials[i]).Item2).ThenBy(i=>i).ToArray();
            var rank=new int[materials.Count];
            for (int r=0;r<sorted.Length;r++) rank[sorted[r]]=r;
            return rank;
        }
    }
}
