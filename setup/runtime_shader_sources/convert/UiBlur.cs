// Lustre in-player shader converter: the UI blur programs, written for Lustre from what the game's blur does. The UI blur shader grabbed the screen twice: blurX drew a horizontal 9-tap blur over it and blurY blurred that
// vertically. URP has no grab: both passes read _PcScreenGrab, the picture under the UI that PcUrpCameras publishes. So blurX
// draws nothing and blurY draws the whole 2D blur (9 x 9 taps, the same weights). Taps sit at 0, +-3, +-6, +-9, +-12 x _Size x
// the grab's texel x the vertex alpha / clip w; the colour is the blur times the vertex colour's rgb, its alpha the blur's.
// Nothing is drawn at radius 0 or when the grab is not the picture under this UI (_PcScreenGrabUnderUI 0: overlay UI such as
// the Poketch app, which URP draws after every camera).
using System;
using Lustre.ShaderCompiler;
using Lustre.Shaders;

namespace Lustre.ShaderConvert
{
    public static class UiBlur
    {
        /// <summary>The game's UI blur shader, by the SHA-256 of its name (no game text in this source).</summary>
        static readonly System.Collections.Generic.HashSet<string> Name = ShaderNames.Set("de64279d6e921a5fcc408df8dd320af255351fd9cd6b860d48aafa447f67cf1e");
        public static bool Is(string shaderName) => ShaderNames.Is(Name, shaderName);
        const string Label = "UI blur";

        const string Vertex = @"#version 460 core
layout (set = 1, binding = 1, std140) uniform VGlobalsLustreBlur
{
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;
} g;
layout (location = 0) in vec4 in_position;
layout (location = 1) in vec4 in_color;
layout (location = 0) out vec4 out_clip;
layout (location = 1) out vec4 out_color;
void main()
{
    vec4 clip = g.unity_MatrixVP * (g.unity_ObjectToWorld * vec4(in_position.xyz, 1.0));
    out_clip = clip;
    out_color = in_color;
    gl_Position = clip;
    gl_Position.y = -gl_Position.y;
}
";
        const string Fragment = @"#version 460 core
layout (set = 1, binding = 0, std140) uniform PGlobalsLustreBlur
{
    vec4 _PcScreenGrab_TexelSize;
    float _Size;
    float _PcScreenGrabUnderUI;
} f;
layout (set = 0, binding = 0) uniform sampler2D _PcScreenGrab;
layout (location = 0) in vec4 in_clip;
layout (location = 1) in vec4 in_color;
layout (location = 0) out vec4 out_color;
const float weight[5] = float[5](0.18, 0.15, 0.12, 0.09, 0.05);
void main()
{
    vec2 step = f._Size * f._PcScreenGrab_TexelSize.xy * in_color.w;
    if (f._PcScreenGrabUnderUI < 0.5 || step.y == 0.0) discard;
    step *= 3.0 / in_clip.w;
    vec2 uv = in_clip.xy / in_clip.w * 0.5 + 0.5;
    vec4 sum = vec4(0.0);
    for (int y = -4; y <= 4; y++)
    {
        vec4 row = vec4(0.0);
        for (int x = -4; x <= 4; x++)
            row += texture(_PcScreenGrab, uv + vec2(float(x), float(y)) * step) * weight[abs(x)];
        sum += row * weight[abs(y)];
    }
    out_color = vec4(sum.rgb * in_color.rgb, sum.a);
}
";
        const string Nothing = @"#version 460 core
layout (location = 0) out vec4 out_color;
void main() { discard; }
";

        static BuiltProgram blur, none;
        static readonly object gate = new object();

        static ParameterVariable Vector(string name, uint offset, uint dim) => new ParameterVariable { Name = name, Offset = offset, Shape = dim };

        /// <summary>The program of a UI blur pass by its name: blurY draws the blur, blurX nothing.</summary>
        public static BuiltProgram Program(string passName, GlslCompiler compiler)
        {
            lock (gate)
            {
                bool draws = passName == "blurY";
                if (!draws && passName != "blurX") throw new InvalidOperationException(Label + ": unknown pass " + passName);
                if (draws ? blur != null : none != null) return draws ? blur : none;
                var p = new Unity7Parameters();
                var vb = new ParameterBuffer { Name = "VGlobalsLustreBlur", ByteSize = 128 };
                vb.Matrices.Add(Vector("unity_MatrixVP", 64, 4));
                vb.Matrices.Add(Vector("unity_ObjectToWorld", 0, 4));
                if (draws)
                {
                    var pb = new ParameterBuffer { Name = "PGlobalsLustreBlur", ByteSize = 24 };
                    pb.Vectors.Add(Vector("_PcScreenGrabUnderUI", 20, 1));
                    pb.Vectors.Add(Vector("_PcScreenGrab_TexelSize", 0, 4));
                    pb.Vectors.Add(Vector("_Size", 16, 1));
                    p.ConstantBuffers.Add(pb);
                    p.ConstantBindings.Add(new ParameterConstantBinding { Name = pb.Name, Binding = new ResourceBinding { Encoded = 0x00010201u, Slot = 0 } });
                    p.Textures.Add(new ParameterTexture
                    {
                        Name = "_PcScreenGrab", Flags = 4,
                        Binding = new ResourceBinding { Encoded = 0x30010200u, Slot = 0 },
                        SamplerBinding = new ResourceBinding { Encoded = 0x90000000u, Slot = 0xFFFFFFFFu },
                    });
                }
                p.ConstantBuffers.Add(vb);
                p.ConstantBindings.Add(new ParameterConstantBinding { Name = vb.Name, Binding = new ResourceBinding { Encoded = 0x00010101u, Slot = 1 } });
                var built = ProgramBuilder.Assemble(compiler, Label, Vertex, draws ? Fragment : Nothing, p.Write(),
                    new[] { (0, 13), (3, 14) }, 1 << 0 | 1 << 3, Array.Empty<string>());
                return draws ? (blur = built) : (none = built);
            }
        }
    }
}
