// PC platform layer: Legends Arceus battle post-effect curves.
using System;
using System.IO;

namespace PcConvert
{
    // Legends Arceus identifies these two parameter blocks by field.
    // Their enable tracks toggle a flag without resetting the parameters.
    internal sealed class HisuiPost
    {
        internal bool Radial,Feedback;
        internal bool HasFeedback;
        internal readonly float[] Blur={.5f,.5f,0,0}; // x,y,strength,radius
        internal readonly float[] History={0,0,1,0,0,0,1}; // weight,rotation,scale,hue,saturation,brightness,contrast
        internal const int Samples=4; // RadialBlurSamples default
        internal float InvScale=>1/Math.Max(.001f,History[2]);

        static float Decode(float c)=>c<=.04045f ? c/12.92f : MathF.Pow((c+.055f)/1.055f,2.4f);

        // ObjectBlendColor has no shared HDR multiplier.
        internal static (float r,float g,float b,float alpha) Tint(float r,float g,float b,float alpha) =>
            (TrinityTimeline.RimChannel(Decode(r)),TrinityTimeline.RimChannel(Decode(g)),
             TrinityTimeline.RimChannel(Decode(b)),TrinityTimeline.RimChannel(alpha));

        // Legends Arceus converts OverrideRimColor to linear before the
        // renderer packs the three components with a shared multiplier.
        // ha_light reads the low byte even for HDR overflow.
        internal static (float r,float g,float b,float alpha,float power) Rim(
            float r,float g,float b,float alpha,float power)
        {
            r=Decode(r); g=Decode(g); b=Decode(b);
            int scale=1+(int)Math.Max(r,Math.Max(g,b));
            float Channel(float c)=>TrinityTimeline.RimChannel(c/scale)*(scale&255);
            float exponent=MathF.Floor(Math.Clamp(power,0,10)*6553.5f)/6553.5f;
            return (Channel(r),Channel(g),Channel(b),TrinityTimeline.RimChannel(alpha),exponent);
        }

        internal void Add(int kind,int start,int end,bool enabled,int ease,float[] values,
            Action<int,Action> at,Action<int,int,Action<float>> curve)
        {
            bool radial=kind is 138 or 139;
            if (!radial) HasFeedback=true;
            if (kind is 138 or 142)
            {
                void Switch(bool on)
                {
                    if (radial) Radial=on;
                    else Feedback=on;
                }
                at(start,()=>Switch(enabled));
                // Single-frame flags persist until the matching off key.
                // A ranged flag includes the final sample.
                if (end>start) at(checked(end+1),()=>Switch(!enabled));
                return;
            }
            var state=radial ? Blur : History;
            if (values.Length!=state.Length || Array.Exists(values,v=>!float.IsFinite(v)))
                throw new InvalidDataException("Invalid Hisui post-effect parameters");
            // Legends Arceus captures the live values once, then applies
            // the selected ease independently to all floats, preserving enable.
            at(start,()=>{
                var from=(float[])state.Clone();
                curve(start,end,t=>{
                    float f=NatDexMoveMedia.HisuiParticleEase(ease,t);
                    for (int i=0;i<state.Length;i++)
                        state[i]=t>=1 ? values[i] : from[i]+(values[i]-from[i])*f;
                });
            });
        }
    }
}
