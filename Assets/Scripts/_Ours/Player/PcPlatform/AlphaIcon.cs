// PC platform layer: the picture of the Alpha Mark on the summary's ribbon page. Our own drawing, made here in code: a dark medal with two
// glowing eyes. Pure C# on RGBA bytes, checked outside the game.
using System;

namespace PcPlatform
{
    public static class AlphaIcon
    {
        /// <summary>size x size texels, rows from the bottom, straight alpha.</summary>
        public static byte[] Draw(int size)
        {
            var p = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // -1..1, up is positive; the edges are blended over about one texel
                    float u = (x + .5f) * 2f / size - 1f, v = (y + .5f) * 2f / size - 1f, soft = 2.5f / size;
                    float r = (float)Math.Sqrt(u * u + v * v);
                    float disc = Step(.94f - r, soft), field = Step(.80f - r, soft);
                    float shade = .5f + .5f * v;
                    float red = Mix(Mix(150, 214, shade), Mix(38, 70, shade), field);
                    float green = Mix(Mix(104, 170, shade), Mix(10, 20, shade), field);
                    float blue = Mix(Mix(52, 96, shade), Mix(18, 30, shade), field);
                    // the eyes: a lens between two arcs, tilted down towards the middle
                    float side = Math.Abs(u) - .36f, tilt = .42f;
                    float a = side * (float)Math.Cos(tilt) + (v + .02f) * (float)Math.Sin(tilt);
                    float b = -side * (float)Math.Sin(tilt) + (v + .02f) * (float)Math.Cos(tilt);
                    float lens = .19f * (1f - a * a / (.30f * .30f)) - Math.Abs(b);
                    float eye = Math.Abs(a) < .30f ? Step(lens, soft) : 0f;
                    float glow = field * (float)Math.Exp(-(a * a * 9f + b * b * 22f)) * .75f;
                    float core = eye * Step(.055f - Math.Abs(a), .03f);     // the slit
                    red = Mix(Mix(red, 255, glow), Mix(255, 120, core), eye);
                    green = Mix(Mix(green, 40, glow), Mix(66, 0, core), eye);
                    blue = Mix(Mix(blue, 34, glow), Mix(48, 0, core), eye);
                    int i = (y * size + x) * 4;
                    p[i] = Byte(red); p[i + 1] = Byte(green); p[i + 2] = Byte(blue); p[i + 3] = Byte(255f * disc);
                }
            return p;
        }

        static float Step(float inside, float soft) => Math.Max(0f, Math.Min(1f, .5f + inside / soft));
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static byte Byte(float v) => (byte)Math.Max(0f, Math.Min(255f, v + .5f));
    }
}
