// PC platform layer: how far the battle camera steps back for a large battler. Our own code.
//
// Luminescent draws every Pokemon at its real size and has cameras for its own. A 12 m Dondozo or a 10 m Eternatus still
// fills the shots that look past the player's battler, or loses its head in them. Same idea as HisuiFraming, for the game's
// own shots: keep the view and its direction, and move the eye back along it until the body is whole or takes little room.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace PcConvert
{
    internal static class LargeFraming
    {
        /// <summary>Only bodies this large (metres) are looked after: everything else keeps exactly the shots it has.</summary>
        internal const float Height=2.9f,Length=5.5f;
        internal static bool Large(float height,float length) => height>=Height || length>=Length;

        /// <summary>The share of the picture a body may take while part of it is outside: in the views that show the battlers, and
        /// in a move's own shots, which go close on purpose.</summary>
        internal const float Field=.12f,Move=.7f;
        // The step grows in over this much more of the picture, so that a body gliding into a shot does not jerk the view.
        const float Onset=.18f;
        /// <summary>The furthest step, in metres. Only as much of it is walked as the arena has floor (Room, around the middle of
        /// the battle); the rest widens the lens, up to Widest (the tangent of half 60 degrees).</summary>
        internal const float Furthest=20,Room=18,Widest=.577f;
        const float Widen=.07f,Margin=1.03f,Lowest=.35f;

        internal readonly struct Lens
        {
            internal readonly Vector3 Eye,Right,Up,Forward;
            internal readonly float Slope,Aspect,Near;
            internal Lens(Vector3 eye,Vector3 right,Vector3 up,Vector3 forward,float slope,float aspect,float near)
            { Eye=eye; Right=right; Up=up; Forward=forward; Slope=slope; Aspect=aspect; Near=near; }
        }

        /// <summary>Where the battle stands: its middle on the floor, and the distance at which the view keeps its aim.</summary>
        internal readonly struct Stage
        {
            internal readonly Vector3 Middle;
            internal readonly float Aim;
            internal Stage(Vector3 middle,float aim) { Middle=middle; Aim=MathF.Max(1,aim); }
        }

        /// <summary>The view after a step back. The eye stays above the floor: a shot that looks up turns to what it looked at.</summary>
        internal static Lens Step(in Lens view,float pull,in Stage stage,out Quaternion turn)
        {
            turn=Quaternion.Identity;
            if (pull<=0) return view;
            float x=view.Eye.X-stage.Middle.X,z=view.Eye.Z-stage.Middle.Z,fx=-view.Forward.X,fz=-view.Forward.Z;
            float flat=fx*fx+fz*fz,room=Room;
            if (flat>1e-4f)
            {
                float along=x*fx+z*fz,inside=along*along-flat*(x*x+z*z-Room*Room);
                room=inside>0 ? MathF.Max(0,(MathF.Sqrt(inside)-along)/flat) : 0;
            }
            float back=MathF.Min(pull,room);
            var eye=view.Eye-view.Forward*back;
            float low=MathF.Min(view.Eye.Y,stage.Middle.Y+Lowest);
            var forward=view.Forward;
            if (eye.Y<low)
            {
                eye.Y=low;
                forward=Vector3.Normalize(view.Eye+view.Forward*stage.Aim-eye);
                turn=Quaternion.Normalize(new Quaternion(Vector3.Cross(view.Forward,forward),1+Vector3.Dot(view.Forward,forward)));
            }
            float slope=view.Slope>=Widest ? view.Slope : MathF.Min(Widest,view.Slope*(1+(pull-back)*Widen));
            return new Lens(eye,Vector3.Transform(view.Right,turn),Vector3.Transform(view.Up,turn),forward,slope,view.Aspect,view.Near);
        }

        /// <summary>How much of the picture a body takes: 0 when it is whole or not in the picture.</summary>
        internal static float Crowd(IReadOnlyList<Vector3> body,in Lens view)
        {
            float left=float.MaxValue,right=float.MinValue,bottom=float.MaxValue,top=float.MinValue,far=float.MinValue,close=float.MaxValue;
            for (int i=0;i<body.Count;i++)
            {
                var p=body[i]-view.Eye;
                float z=Vector3.Dot(p,view.Forward);
                far=MathF.Max(far,z);
                close=MathF.Min(close,z);
                z=MathF.Max(z,view.Near)*view.Slope;
                float x=Vector3.Dot(p,view.Right)/(z*view.Aspect),y=Vector3.Dot(p,view.Up)/z;
                left=MathF.Min(left,x); right=MathF.Max(right,x);
                bottom=MathF.Min(bottom,y); top=MathF.Max(top,y);
            }
            if (far<=view.Near || (left>=-Margin && right<=Margin && bottom>=-Margin && top<=Margin)) return 0;
            float wide=MathF.Min(1,right)-MathF.Max(-1,left),high=MathF.Min(1,top)-MathF.Max(-1,bottom);
            if (wide<=0 || high<=0) return 0;
            // A foe that reaches past the eye from behind is not what the shot shows: it counts once a good part is in front.
            float front=close>=0 ? 1 : Math.Clamp((far/(far-close)-.25f)/.15f,0,1);
            return wide*high*.25f*front;
        }

        static (float worst,float all) Crowds(IReadOnlyList<IReadOnlyList<Vector3>> bodies,in Lens view,float pull,in Stage stage)
        {
            var from=Step(view,pull,stage,out _);
            float worst=0,all=0;
            for (int i=0;i<bodies.Count;i++)
            {
                float crowd=Crowd(bodies[i],from);
                worst=MathF.Max(worst,crowd);
                all+=crowd;
            }
            return (worst,all);
        }

        /// <summary>The smallest step back that leaves every large body whole or no larger than the given share of the picture; when
        /// none does, the step that crowds the picture least. Just over the share it is only part of that. 0 keeps the shot.</summary>
        internal static float Pull(IReadOnlyList<IReadOnlyList<Vector3>> bodies,in Lens view,float share,in Stage stage)
        {
            if (bodies.Count==0 || !(view.Slope>0 && view.Aspect>0)) return 0;
            var (first,least)=Crowds(bodies,view,0,stage);
            if (first<=share) return 0;
            float weight=MathF.Min(1,(first-share)/Onset);
            weight*=weight*(3-2*weight);
            float before=0,best=0;
            for (float pull=.5f;pull<=Furthest;pull+=.5f)
            {
                var (worst,all)=Crowds(bodies,view,pull,stage);
                if (worst<=share)
                {
                    float after=pull;
                    for (int i=0;i<6;i++)
                    {
                        float middle=(before+after)*.5f;
                        if (Crowds(bodies,view,middle,stage).worst<=share) after=middle; else before=middle;
                    }
                    return after*weight;
                }
                if (all<least-.02f) { least=all; best=pull; }
                before=pull;
            }
            return best*weight;
        }

        /// <summary>The next step of a shot that goes on: the eye eases to its place. A cut takes it at once.</summary>
        internal static float Ease(float current,float wanted,float seconds)
            => wanted+(current-wanted)*MathF.Exp(-MathF.Max(0,seconds)/.3f);

        /// <summary>Whether two views in a row belong to different shots.</summary>
        internal static bool Cut(float metres,float degrees,float lens,float seconds)
            => metres>MathF.Max(.9f,30*seconds) || degrees>MathF.Max(12,400*seconds) || MathF.Abs(lens)>8;

        /// <summary>The points of a body that can touch the edge of a picture: the furthest one in each of 26 directions.</summary>
        internal static void Outline(IEnumerable<Vector3> body,Vector3[] extremes)
        {
            foreach (var p in body)
                for (int i=0;i<extremes.Length;i++)
                    if (float.IsNaN(extremes[i].X) || Vector3.Dot(p,Directions[i])>Vector3.Dot(extremes[i],Directions[i])) extremes[i]=p;
        }

        internal static readonly Vector3[] Directions=Rays();
        static Vector3[] Rays()
        {
            var rays=new List<Vector3>();
            for (int x=-1;x<=1;x++) for (int y=-1;y<=1;y++) for (int z=-1;z<=1;z++)
                if (x!=0 || y!=0 || z!=0) rays.Add(Vector3.Normalize(new Vector3(x,y,z)));
            return rays.ToArray();
        }
    }
}
