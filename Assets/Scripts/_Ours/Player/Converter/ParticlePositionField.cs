// PC platform layer: Violet's additive particle position field.
using System;
using System.IO;
using System.Numerics;

namespace PcConvert
{
    // FPAD. Unlike gravity this adds a displacement directly
    // to position on every update. Violet runs it after the other
    // built-in fields, without changing the velocity for the next tick.
    internal sealed class ParticlePositionField
    {
        internal readonly bool World;
        readonly Vector3 displacement;
        readonly TrinityParticles.FieldCurve curve;

        internal static ParticlePositionField Read(byte[] bytes,int at,int length)
        {
            if (at==0 && length==0) return null;
            if (length<0x14 || at<0 || length>bytes.Length-at)
                throw new InvalidDataException("Truncated particle position field");
            if (BitConverter.ToInt32(bytes,at+0x10)!=0 && length<0x10+0x94)
                throw new InvalidDataException("Truncated particle position keys");
            return new ParticlePositionField(bytes,at,length);
        }

        ParticlePositionField(byte[] bytes,int at,int length)
        {
            World=bytes[at]!=0;
            curve=TrinityParticles.FieldCurve.Read(bytes,at+0x10,length-0x10);
            if (curve!=null) return; // keyed values replace the static vector
            float Axis(int offset)
            {
                float value=BitConverter.ToSingle(bytes,at+offset);
                return float.IsFinite(value) ? value : throw new InvalidDataException("Nonfinite particle displacement");
            }
            displacement=new Vector3(Axis(4),Axis(8),Axis(12));
        }

        // Bank axes and units. The caller has the current emitter basis or
        // the particle's birth axes for a world-space projection. Each host
        // update is one source tick, including when display frames are skipped.
        internal Vector3 Sample(float age,int life,float random,float dynamics)
        {
            if (curve==null) return displacement*dynamics;
            var (x,y,z)=curve.At(age,life,random);
            return new Vector3(x,y,z)*dynamics;
        }
    }
}
