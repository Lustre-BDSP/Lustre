// PC platform layer: Shield battle screen-effect channels.
using System;
using System.IO;

namespace PcConvert
{
    // Shield keeps dispersion and history independent of the scene colour
    // filter. Sample the same timed tasks as the movement and material keys.
    internal sealed class GalarScreen
    {
        // Shield wires three path masks to views: 8 (path 3) to
        // "PostOutlinePath", 0x10 (path 4) to "PostFogPath", whose priority (33)
        // immediately precedes PPFX (34), and 0x20 (path 5) to
        // "DownsizedBufferPath". All three end up in the linear scene picture.
        // Scene grabs are already drawn by the separate refraction pass.
        internal static bool LinearEmitter(int path,bool reserved) => path is >=3 and <=5 && !reserved;

        internal bool OwnsDispersion,OwnsFeedback,Dispersing,FeedingBack;
        internal (float x,float y) Dispersion;
        internal (float weight,float rotation,float scale,float hue,float saturation,float brightness,float contrast)
            Feedback=(0,0,1,0,1,1,1);
        internal Action<bool> Publish;
        bool dirty;

        internal void Draw()
        {
            if (!dirty) return;
            dirty=false;
            Publish?.Invoke(false);
        }

        internal void Release()
        {
            var publish=Publish;
            Publish=null;
            if (OwnsDispersion || OwnsFeedback) publish?.Invoke(true);
        }

        static readonly ulong dispersionFlag=TrinityArchive.Hash("EffMagnificationFlg");
        static readonly ulong dispersionSet=TrinityArchive.Hash("EffMagnificationSet");
        static readonly ulong feedbackFlag=TrinityArchive.Hash("EffFeedbackEffectFlg");
        static readonly ulong feedbackSet=TrinityArchive.Hash("EffFeedbackEffectSet");

        internal bool Add(ulong command,ReadOnlyMemory<byte> payload,int start,int end,
                         Action<int,Action> at,Action<int,int,Action<float>> curve)
        {
            bool dispersion=command==dispersionFlag || command==dispersionSet;
            if (!dispersion && command!=feedbackFlag && command!=feedbackSet) return false;
            bool flag=command==dispersionFlag || command==feedbackFlag;
            int count=flag ? 2 : dispersion ? 4 : 9;
            if (payload.Length!=count*4) throw new InvalidDataException("Invalid Shield screen key");
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
            if (Word(count-1)!=0) return true; // Secondary camera.
            int until=NatDexMoveMedia.GalarTaskEnd(start,end);
            if (flag)
            {
                // Shield resets the channel at each switch.
                void Switch(bool enabled)
                {
                    if (dispersion)
                    {
                        OwnsDispersion=true;
                        Dispersing=enabled;
                        Dispersion=default;
                    }
                    else
                    {
                        OwnsFeedback=true;
                        FeedingBack=enabled;
                        Feedback=(0,0,1,0,1,1,1);
                    }
                    dirty=true;
                }
                bool on=Word(0)!=0;
                at(start,()=>Switch(on));
                if (on && until>start) at(until,()=>Switch(false));
                return true;
            }
            var values=new float[count-2];
            for (int i=0;i<values.Length;i++)
            {
                values[i]=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(values[i])) throw new InvalidDataException("Non-finite Shield screen key");
            }
            int ease=Word(count-2);
            at(start,()=>{
                var d=Dispersion;
                var f=Feedback;
                curve(start,until,time=>{
                    float t=NatDexMoveMedia.ScriptEase(ease,time);
                    float Mix(float from,int index)=>time>=1 ? values[index] : from+(values[index]-from)*t;
                    if (dispersion)
                    {
                        OwnsDispersion=true;
                        Dispersion=(Mix(d.x,0),Mix(d.y,1));
                    }
                    else
                    {
                        // Shield enables history even without
                        // a flag key, as in the Thunderous Kick timeline.
                        OwnsFeedback=FeedingBack=true;
                        Feedback=(Mix(f.weight,0),Mix(f.rotation,1),Mix(f.scale,2),Mix(f.hue,3),
                                  Mix(f.saturation,4),Mix(f.brightness,5),Mix(f.contrast,6));
                    }
                    dirty=true;
                });
            });
            return true;
        }
    }
}
