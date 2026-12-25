// PC platform layer: Shield camera-zoom motion blur.
using System;
using System.IO;

namespace PcConvert
{
    internal sealed class GalarRadial
    {
        internal bool Enabled;
        internal float X,Y,Zoom=.2f,Shutter;
        internal int Samples=-1;
        static readonly ulong flag=TrinityArchive.Hash("EffRadialBlurFlg");
        static readonly ulong set=TrinityArchive.Hash("EffRadialBlurSet");

        internal bool Add(ulong command,ReadOnlyMemory<byte> payload,int start,int end,
                          Action<int,Action> at,Action<int,int,Action<float>> curve)
        {
            if (command!=flag && command!=set) return false;
            int count=command==flag ? 2 : 7;
            if (payload.Length!=4*count) throw new InvalidDataException("Invalid Shield radial key");
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
            if (Word(count-1)!=0) return true; // secondary camera
            int until=NatDexMoveMedia.GalarTaskEnd(start,end);
            if (command==flag)
            {
                // The flag resets all parameters, including the automatic tap count.
                void Switch(bool on)
                {
                    Enabled=on;
                    X=Y=Shutter=0;
                    Zoom=.2f;
                    Samples=-1;
                }
                bool enabled=Word(0)!=0;
                at(start,()=>Switch(enabled));
                if (enabled && until>start) at(until,()=>Switch(false));
                return true;
            }

            float F(int i)
            {
                float value=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite Shield radial key");
                return value;
            }
            float x=F(0),y=F(1),zoom=F(2),shutter=F(3);
            int samples=Word(4),ease=Word(5);
            at(start,()=>{
                float sx=X,sy=Y,sz=Zoom,ss=Shutter;
                int taps=Samples;
                curve(start,until,time=>{
                    float t=NatDexMoveMedia.ScriptEase(ease,time);
                    float Mix(float a,float b)=>time>=1 ? b : a+(b-a)*t;
                    Enabled=true;
                    X=Mix(sx,x);
                    Y=Mix(sy,y);
                    Zoom=Mix(sz,zoom);
                    Shutter=Mix(ss,shutter);
                    Samples=time>=1 ? samples : (int)Mix(taps,samples);
                });
            });
            return true;
        }

        // Shield supplies two frusta with equal view, shift and clipping
        // planes. Inverse reprojection therefore contracts the image about
        // (-X,-Y) in NDC. For these inward tracks the longest path in the
        // 17-point, eight-interval motion check is the opposite corner.
        internal (int passes,int taps,int last,float step) Plan(float fov,int width,int height)
        {
            if (!Enabled || !(Shutter>0 && Zoom>0 && fov>0 && fov<180) || width<=0 || height<=0)
                return default;
            float half=fov*(MathF.PI/360);
            float travel=Shutter*(1-MathF.Tan(half*Math.Max(.01f,1-Zoom))/MathF.Tan(half));
            float x=(1+Math.Abs(X))*width*.5f,y=(1+Math.Abs(Y))*height*.5f;
            float pixels=travel*MathF.Sqrt(x*x+y*y);
            if (!float.IsFinite(pixels) || pixels+1<=1.1f) return default;
            // Shield limits exposure to one image height. The taps in
            // each pass have uniform weight. Shield reduces only the
            // last pass and grows spacing by the full tap count.
            if (pixels>height) { travel*=height/pixels; pixels=height; }
            int taps=Samples<0 ? 4 : Math.Clamp(Samples,3,8);
            int passes=(int)MathF.Ceiling(Math.Max(1,MathF.Log(pixels+1)/MathF.Log(taps)));
            float stride=MathF.Pow(taps,passes-1);
            int last=Math.Min(taps,(int)MathF.Ceiling((pixels+1)/stride));
            return (passes,taps,last,travel/(stride*last-1));
        }
    }
}
