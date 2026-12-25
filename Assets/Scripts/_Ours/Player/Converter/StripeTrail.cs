// PC platform layer: the history strip one particle leaves behind (EP02 Stripe, EP03 SuperStripe).
using System;
using System.Numerics;

namespace PcConvert
{
    internal sealed partial class TrinityParticles
    {
        /// <summary>One particle's strip, as Shield keeps it (Violet's is the
        /// same code): a ring of points, newest first, with its own colour, clock and length. Every strip draws with its own
        /// parameter block, so two particles of one emitter need two of these.</summary>
        internal sealed class StripeTrail
        {
            internal struct Point { internal Vector3 Position,Tangent,Axis; internal float Width; }
            internal struct Vertex { internal Vector3 Position,Tangent,Axis; internal float Width,Along,Texture0,Texture1,Texture2; }

            readonly StripeProfile profile;
            readonly Point[] ring;
            int head;
            Vector3 heading;

            internal readonly int Seed,Start;
            internal int Count { get; private set; }
            internal bool Released { get; private set; }
            // The particle's own values, frozen when it dies.
            internal Vector4 Color0,Color1,Random;
            internal float Time;
            internal int Life;

            internal StripeTrail(StripeProfile profile,int seed,int start)
            {
                this.profile=profile; Seed=seed; Start=start;
                ring=new Point[profile.History];
            }

            internal ref Point this[int back] => ref ring[(head+back)%ring.Length];

            /// <summary>The point of one game frame. frame: false moves the newest point only (a tick between two frames).</summary>
            internal void Push(Vector3 position,Vector3 axis,float width,bool frame)
            {
                bool first=Count==0;
                if (first || frame)
                {
                    head=(head+ring.Length-1)%ring.Length;
                    ring[head]=new Point { Tangent=axis };
                    // A SuperStripe keeps one point fewer.
                    Count=Math.Min(Count+1,profile.Extended ? Math.Max(2,ring.Length-1) : ring.Length);
                }
                ref var newest=ref this[0];
                newest.Position=position; newest.Axis=axis; newest.Width=width;
                if (Count<2) return;
                ref var before=ref this[1];
                var step=position-before.Position;
                if (profile.Follow>0)
                {
                    // The direction trails the motion by the authored share; the first frames take it whole.
                    var direction=step.LengthSquared()>0 ? Vector3.Normalize(step) : Vector3.Zero;
                    var mixed=Time>=2 ? Vector3.Lerp(heading,direction,profile.Follow) : direction;
                    if (mixed.LengthSquared()>0) mixed=Vector3.Normalize(mixed);
                    if (frame) heading=mixed;
                    step=mixed;
                }
                newest.Tangent=step;
                if (Count==2) before.Tangent=step;
            }

            /// <summary>The particle is gone: the strip loses its oldest point every game frame.</summary>
            internal void Release(bool frame)
            {
                Released=true;
                if (frame && Count>0) Count--;
            }

            /// <summary>Vertex pairs of the strip now; an EP02 strip needs three points.</summary>
            internal int Length => Count<(profile.Extended ? 2 : 3) ? 0 : (Count-1)*(profile.Divisions+1)+1;

            internal Vertex Sample(int index)
            {
                int parts=profile.Divisions+1, at=index/parts;
                float t=(float)(index%parts)/parts;
                ref var a=ref this[at];
                var result=new Vertex { Position=a.Position,Tangent=a.Tangent,Axis=a.Axis,Width=a.Width,Along=index };
                if (index%parts!=0)
                {
                    ref var b=ref this[at+1];
                    // Hermite between the points, with half-chord slopes; the two ends take the authored quarter forms.
                    Vector3 before=at>0 ? this[at-1].Position : default, after=at+2<Count ? this[at+2].Position : default;
                    var chord=b.Position-a.Position;
                    var from=at>0 ? (b.Position-before)*.5f : at+2<Count ? (chord+(b.Position-after))*.25f : chord;
                    var to=at+2<Count ? (after-a.Position)*.5f : at>0 ? (chord+(before-a.Position))*.25f : chord;
                    float t2=t*t, t3=t2*t;
                    result.Position=a.Position*(2*t3-3*t2+1)+from*(t3-2*t2+t)+b.Position*(3*t2-2*t3)+to*(t3-t2);
                    result.Tangent=Vector3.Lerp(a.Tangent,b.Tangent,t);
                    result.Axis=Vector3.Lerp(a.Axis,b.Axis,t);
                }
                if (profile.Divisions>0 && result.Axis.LengthSquared()>0) result.Axis=Vector3.Normalize(result.Axis);
                float now=index/(float)Math.Max(1,Length-1);
                float whole=Math.Min(1,index/(float)((profile.History-1)*parts));
                if (profile.Extended)
                {
                    result.Texture0=profile.FixedTexture(0) ? whole : now;
                    result.Texture1=profile.FixedTexture(1) ? whole : now;
                    result.Texture2=profile.FixedTexture(2) ? whole : now;
                }
                else result.Texture0=result.Texture1=result.Texture2=profile.FixedTexture(0) ?
                    index/(float)(profile.History-1+(Count-1)*profile.Divisions) : now;
                return result;
            }
        }
    }
}
