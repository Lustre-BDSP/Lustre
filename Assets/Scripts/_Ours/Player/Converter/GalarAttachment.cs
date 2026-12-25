// PC platform layer: Shield battler-follow controls.
using System;
using System.IO;
using System.Collections.Generic;

namespace PcConvert
{
    internal readonly struct GalarAttachment
    {
        internal enum Orientation { Independent, Actor, AnimatedJoint }
        internal readonly Orientation Rotation;
        internal readonly bool InheritScale;
        internal readonly (float x,float y,float z) Offset;

        // As in Shield, the name
        // replaces the node index. Only a named particle has isAnimRot.
        internal GalarAttachment(ReadOnlyMemory<byte> payload,bool named,bool particle)
        {
            int first=named ? 10 : 3;
            if (payload.Length!=4*(first+(named && particle ? 6 : 5)))
                throw new InvalidDataException("Invalid Galar attachment key");
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(4*i));
            float Distance(int i)
            {
                float v=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(v)) throw new InvalidDataException("Non-finite Galar attachment offset");
                return v*.01f;
            }
            Offset=(-Distance(first),Distance(first+1),Distance(first+2));
            InheritScale=Word(first+4)!=0;
            Rotation=named && particle && Word(first+5)!=0 ? Orientation.AnimatedJoint :
                Word(first+3)!=0 ? Orientation.Actor : Orientation.Independent;
        }
    }

    // As in Shield, for particles and models. Both write
    // absolute offset channels even when replacing an existing follow.
    internal readonly struct GalarModelAttachment
    {
        internal readonly bool Position,Rotation,OwnerScale,JointScale;
        internal readonly (float x,float y,float z) Offset,Angles;
        // ModelCreate arms a half-rate lifetime task. Its
        // callback releases only when the elapsed count exceeds
        // the duration, so the final pose is still visible for that tick.
        internal static int ReleaseAt(int start,int end)=>checked(NatDexMoveMedia.GalarTaskEnd(start,end)+2);

        // Shield sets the separate adjustment scale on model and
        // particle visuals. Only the latter still use centimetre units.
        internal static float VisualScale(bool particle,float adjustment)=>
            adjustment*(particle ? TrinityParticles.MoveUnit(true) : 1f);

        internal static float Turn(float from,float value,bool relative,float weight)=>
            from+(relative ? value : value-from)*weight;

        internal GalarModelAttachment(ReadOnlyMemory<byte> payload,bool particle)
        {
            if (payload.Length!=(particle ? 19 : 18)*4)
                throw new InvalidDataException("Invalid Galar model attachment");
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
            float F(int i)
            {
                float v=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(v)) throw new InvalidDataException("Non-finite Galar model attachment");
                return v;
            }
            Position=Word(9)!=0;
            Rotation=Word(10)!=0;
            JointScale=particle && Word(18)!=0;
            OwnerScale=!JointScale && Word(11)!=0;
            Offset=(-F(12)*.01f,F(13)*.01f,F(14)*.01f);
            Angles=(F(15),-F(16),-F(17));
        }
    }

    // Shield stores one replaceable link per object. A follow is
    // evaluated against the current frame's pose, not on its own clock.
    internal sealed class GalarFollows
    {
        readonly Dictionary<int,Action> models=new(),particles=new();
        internal void Set(int group,bool particle,Action apply)
        {
            var links=particle ? particles : models;
            if (apply==null) links.Remove(group);
            else links[group]=apply;
        }
        internal void Sample()
        {
            foreach (var apply in models.Values) apply();
            foreach (var apply in particles.Values) apply();
        }
    }

    internal sealed class GalarMotionRate
    {
        readonly Func<float> read;
        readonly Action<float> write;
        float? saved;
        internal GalarMotionRate(Func<float> read,Action<float> write)
        {
            this.read=read;
            this.write=write;
        }
        internal void Set(float speed)
        {
            saved??=read();
            write(speed);
        }
        internal void Restore()
        {
            if (saved is not float speed) return;
            saved=null;
            write(speed);
        }
    }
}
