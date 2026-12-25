// Lustre in-player shader converter: URP's per-object motion-vector pass for the converted shaders, written here (the maths of
// URP's ObjectMotionVectors: current non-jittered and previous clip positions, NDC difference / 2, y flipped, none when the
// renderer forces no motion; skinned meshes' previous positions from TEXCOORD4). Owned code.
using System;
using System.Collections.Generic;
using Lustre.ShaderCompiler;
using Lustre.Shaders;

namespace Lustre.ShaderConvert
{
    public static class MotionPass
    {
        public const string Name = "MotionVectors";

        const string Vertex = @"#version 460 core
layout (set = 1, binding = 1, std140) uniform VGlobalsLustreMotion
{
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixPreviousM;
    mat4 unity_MatrixVP;
    mat4 _NonJitteredViewProjMatrix;
    mat4 _PrevViewProjMatrix;
    vec4 unity_MotionVectorsParams;
} g;
layout (location = 0) in vec4 in_position;
layout (location = 1) in vec4 in_previous;
layout (location = 0) out vec4 out_current;
layout (location = 1) out vec4 out_before;
void main()
{
    vec4 world = g.unity_ObjectToWorld * vec4(in_position.xyz, 1.0);
    gl_Position = g.unity_MatrixVP * world;
    out_current = g._NonJitteredViewProjMatrix * world;
    vec4 before = g.unity_MotionVectorsParams.x == 1.0 ? vec4(in_previous.xyz, 1.0) : vec4(in_position.xyz, 1.0);
    out_before = g._PrevViewProjMatrix * (g.unity_MatrixPreviousM * before);
    gl_Position.y = -gl_Position.y;
}
";
        const string Fragment = @"#version 460 core
layout (set = 1, binding = 0, std140) uniform PGlobalsLustreMotion
{
    vec4 unity_MotionVectorsParams;
} f;
layout (location = 0) in vec4 in_current;
layout (location = 1) in vec4 in_before;
layout (location = 0) out vec4 out_motion;
void main()
{
    if (f.unity_MotionVectorsParams.y == 0.0) { out_motion = vec4(0.0); return; }
    vec2 v = in_current.xy / in_current.w - in_before.xy / in_before.w;
    v.y = -v.y;
    out_motion = vec4(v * 0.5, 0.0, 0.0);
}
";

        static BuiltProgram built;
        static readonly object gate = new object();

        static ParameterVariable Matrix(string name, uint offset) => new ParameterVariable { Name = name, Offset = offset, Shape = 4 };
        static ParameterVariable Vector(string name, uint offset) => new ParameterVariable { Name = name, Offset = offset, Shape = 4 };

        public static BuiltProgram Program(GlslCompiler compiler)
        {
            lock (gate)
            {
                if (built != null) return built;
                var p = new Unity7Parameters();
                var pb = new ParameterBuffer { Name = "PGlobalsLustreMotion", ByteSize = 16 };
                pb.Vectors.Add(Vector("unity_MotionVectorsParams", 0));
                var vb = new ParameterBuffer { Name = "VGlobalsLustreMotion", ByteSize = 336 };
                vb.Matrices.Add(Matrix("_NonJitteredViewProjMatrix", 192));
                vb.Matrices.Add(Matrix("_PrevViewProjMatrix", 256));
                vb.Matrices.Add(Matrix("unity_MatrixPreviousM", 64));
                vb.Matrices.Add(Matrix("unity_MatrixVP", 128));
                vb.Matrices.Add(Matrix("unity_ObjectToWorld", 0));
                vb.Vectors.Add(Vector("unity_MotionVectorsParams", 320));
                p.ConstantBuffers.Add(pb);
                p.ConstantBuffers.Add(vb);
                p.ConstantBindings.Add(new ParameterConstantBinding { Name = pb.Name, Binding = new ResourceBinding { Encoded = 0x00010201u, Slot = 0 } });
                p.ConstantBindings.Add(new ParameterConstantBinding { Name = vb.Name, Binding = new ResourceBinding { Encoded = 0x00010101u, Slot = 1 } });
                // Unity vertex channels: 0 position, 8 TEXCOORD4 (previous skinned position)
                return built = ProgramBuilder.Assemble(compiler, "Lustre/MotionVectors", Vertex, Fragment, p.Write(),
                    new[] { (0, 13), (8, 14) }, 1 << 0 | 1 << 8, Array.Empty<string>());
            }
        }
    }
}
