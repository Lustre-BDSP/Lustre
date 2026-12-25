// PC platform layer: cube-probe maths for the arena probe (PcSceneProbe).
// Kept free of UnityEngine so the player checks can run it.
using System;
using System.Numerics;

namespace PcConvert
{
    internal static class SceneProbeMath
    {
        // The direction through texel (x,y) of a cube face as Cubemap.GetPixels/SetPixels lay it out (faces +X -X +Y -Y +Z -Z,
        // rows top to bottom, the Direct3D face orientation).
        internal static Vector3 Direction(int face,int x,int y,int size)
        {
            float u=(2f*(x+.5f)/size)-1f, v=(2f*(y+.5f)/size)-1f;
            var d=face switch
            {
                0 => new Vector3(1,-v,-u),
                1 => new Vector3(-1,-v,u),
                2 => new Vector3(u,1,v),
                3 => new Vector3(u,-1,-v),
                4 => new Vector3(u,-v,1),
                5 => new Vector3(-u,-v,-1),
                _ => throw new ArgumentOutOfRangeException(nameof(face)),
            };
            return Vector3.Normalize(d);
        }

        // Solid angle of texel (x,y) of a size x size face.
        internal static float TexelAngle(int x,int y,int size)
        {
            float u=(2f*(x+.5f)/size)-1f, v=(2f*(y+.5f)/size)-1f, s=2f/size;
            return s*s/MathF.Pow(1f+u*u+v*v,1.5f);
        }

        static void Basis(Vector3 d,Span<float> b)
        {
            b[0]=.282095f;
            b[1]=.488603f*d.Y; b[2]=.488603f*d.Z; b[3]=.488603f*d.X;
            b[4]=1.092548f*d.X*d.Y; b[5]=1.092548f*d.Y*d.Z; b[6]=.315392f*(3f*d.Z*d.Z-1f);
            b[7]=1.092548f*d.X*d.Z; b[8]=.546274f*(d.X*d.X-d.Y*d.Y);
        }

        // Order-2 spherical harmonics of the radiance on a cube: faces[f][(y*size+x)] linear RGB.
        internal static Vector3[] Project(Vector3[][] faces,int size)
        {
            var sh=new Vector3[9];
            Span<float> b=stackalloc float[9];
            for (int f=0;f<6;f++)
                for (int y=0;y<size;y++)
                    for (int x=0;x<size;x++)
                    {
                        Basis(Direction(f,x,y,size),b);
                        var c=faces[f][y*size+x]*TexelAngle(x,y,size);
                        for (int i=0;i<9;i++) sh[i]+=c*b[i];
                    }
            return sh;
        }

        // Irradiance / pi toward n from the radiance harmonics (cosine lobe bands pi, 2pi/3, pi/4).
        internal static Vector3 DiffuseAt(Vector3[] sh,Vector3 n)
        {
            Span<float> b=stackalloc float[9];
            Basis(Vector3.Normalize(n),b);
            var e=Vector3.Zero;
            for (int i=0;i<9;i++) e+=sh[i]*(b[i]*(i==0 ? MathF.PI : i<4 ? 2f*MathF.PI/3f : MathF.PI/4f));
            return Vector3.Max(e/MathF.PI,Vector3.Zero);
        }

        // The mean of DiffuseAt over the six axes / pi: the arena's ambient term that the converted effect program's probeGain()
        // divides by, so the program's indirect weight is 1 for a probe that already carries the arena's level.
        internal static Vector3 Ambient(Vector3[] sh)
        {
            var sum=Vector3.Zero;
            foreach (var axis in new[]{Vector3.UnitX,-Vector3.UnitX,Vector3.UnitY,-Vector3.UnitY,Vector3.UnitZ,-Vector3.UnitZ})
                sum+=DiffuseAt(sh,axis);
            return sum/(6f*MathF.PI);
        }

        // sRGB-encoded display value to linear light.
        internal static float Linear(float c) => c<=.04045f ? c/12.92f : MathF.Pow((c+.055f)/1.055f,2.4f);
    }
}
