// PC platform layer: Violet's random velocity field.
using System;
using System.IO;
using System.Numerics;

namespace PcConvert
{
    internal sealed class ParticleImpulse
    {
        // Xorshift128 with the standard MT seed expansion. The table and
        // the live sequence of emitter seeds use independent streams.
        internal struct Stream
        {
            uint x,y,z,w;

            internal Stream(uint seed)
            {
                static uint Expand(uint value,uint step) =>
                    unchecked(1812433253u*(value^(value>>30))+step);
                x=Expand(seed,1);
                y=Expand(x,2);
                z=Expand(y,3);
                w=Expand(z,4);
            }

            internal uint Next()
            {
                uint t=x^(x<<11);
                x=y;
                y=z;
                z=w;
                w^=(w>>19)^t^(t>>8);
                return w;
            }
        }

        // Violet fills two 512-entry tables in lockstep. FRN1
        // uses the first (independent signed components). The following
        // three draws feed the separate unit direction table.
        static readonly Vector3[] table=Build();

        static Vector3[] Build()
        {
            var rng=new Stream(12345679);
            float Signed() => (rng.Next()>>9)*(1f/4194304f)-1f;
            var values=new Vector3[512];
            for (int i=0;i<values.Length;i++)
            {
                values[i]=new Vector3(Signed(),Signed(),Signed());
                for (int axis=0;axis<3;axis++) rng.Next();
            }
            return values;
        }

        internal readonly int Mode;
        internal readonly uint AuthoredSeed, Interval;
        readonly Vector3 amplitude;
        readonly TrinityParticles.FieldCurve curve;

        internal static ParticleImpulse Read(byte[] bytes,int at,int length,int block)
        {
            if (at<0 || length<0x14 || length>bytes.Length-at || block<0 || block>bytes.Length-0x764)
                throw new InvalidDataException("Truncated particle impulse");
            if (BitConverter.ToInt32(bytes,at+0x10)!=0 && length<0xa4)
                throw new InvalidDataException("Truncated particle impulse keys");
            return new ParticleImpulse(bytes,at,length,block);
        }

        ParticleImpulse(byte[] bytes,int at,int length,int block)
        {
            Mode=bytes[block+0x757];
            if (Mode>2) throw new InvalidDataException("Unknown particle impulse seed mode");
            AuthoredSeed=BitConverter.ToUInt32(bytes,block+0x760);
            Interval=BitConverter.ToUInt32(bytes,at+12);
            curve=TrinityParticles.FieldCurve.Read(bytes,at+0x10,length-0x10);
            if (curve!=null) return;
            float Axis(int offset)
            {
                float value=BitConverter.ToSingle(bytes,at+offset);
                return float.IsFinite(value) ? value : throw new InvalidDataException("Nonfinite particle impulse");
            }
            amplitude=new Vector3(Axis(0),Axis(4),Axis(8));
        }

        // As in Violet, draw one set seed at set creation
        // and an emitter seed only in mode 0. The upper half of the seed
        // belongs to the unrelated unit direction cursor.
        internal ushort InitialCursor(uint emitterSeed,uint setSeed)
        {
            uint seed=Mode switch
            {
                0=>emitterSeed,
                1=>setSeed,
                _=>unchecked(AuthoredSeed*0xdfdc1c35u)
            };
            return unchecked((ushort)seed);
        }

        // Violet uses unsigned integer division, with quotient zero
        // for a zero interval. Advance once per due particle in simulation
        // order, and once per successful spawn.
        // Birth consumes one row before any active particle updates. Prefix
        // sums preserve the shared emitter cursor when Unity draws particles
        // in another order or advances several ticks at once.
        internal (int[] offsets,ushort[] rows) Schedule((int start,int life)[] births,ushort cursor)
        {
            int length=0,end=0;
            foreach (var (start,life) in births)
            {
                if (start<0 || start>1048576 || life<1 || life>65536 || life>1048576-length)
                    throw new InvalidDataException("Excess impulse history");
                length+=life;
                end=Math.Max(end,start+life);
            }
            var next=new int[end];
            foreach (var (start,life) in births)
            {
                next[start]++;
                for (int age=0;age<life;age++)
                    if (Due(age,Interval)) next[start+age]++;
            }
            int offset=cursor;
            for (int i=0;i<end;i++)
            {
                int after=offset+next[i];
                next[i]=offset;
                offset=after;
            }
            foreach (var (start,_) in births) next[start]++;
            var offsets=new int[births.Length];
            var rows=new ushort[length];
            int index=0;
            for (int i=0;i<births.Length;i++)
            {
                var (start,life)=births[i];
                offsets[i]=index;
                for (int age=0;age<life;age++,index++)
                    if (Due(age,Interval)) rows[index]=unchecked((ushort)next[start+age]++);
            }
            return (offsets,rows);
        }

        internal static bool Due(int tick,uint interval) =>
            tick==0 || (tick>0 && interval!=0 && (uint)tick%interval==0);

        internal static Vector3 Sample(int cursor) => table[cursor&511];

        // Source axes. Unlike gravity this is a discrete velocity impulse,
        // not an acceleration multiplied by the size of a simulation step.
        internal Vector3 Sample(float age,int life,float random,ref ushort cursor)
        {
            if (!(age>=0 && age<2147483648f) || !Due((int)age,Interval)) return Vector3.Zero;
            var scale=amplitude;
            if (curve!=null)
            {
                var (x,y,z)=curve.At(age,life,random);
                scale=new Vector3(x,y,z);
            }
            var value=Sample(cursor)*scale;
            cursor=unchecked((ushort)(cursor+1));
            return value;
        }
    }
}
