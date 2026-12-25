// Lustre in-player shader converter: the plain URP program a mod's pass gets when none of its own programs converted and the
// game has no converted shader of that name (SwitchShaderRewriter.LeaveOutFailures). It draws the geometry with the shader's
// main texture (_MainTex, _BaseMap or its first 2D texture, with its _ST) times its colour (_Color or _BaseColor), alpha-tested
// against _Cutoff when the shader has one; lit passes (LightMode ForwardBase / UniversalForward) add URP's main light as a
// Lambert term over a fixed ambient. One program, no keywords: Unity takes it for every keyword state. Owned code.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Lustre.ShaderCompiler;
using Lustre.Shaders;

namespace Lustre.ShaderConvert
{
    public static class FallbackPass
    {
        /// <summary>What the fallback draws for a shader: its texture, colour and cutoff property names (null: none).</summary>
        public sealed class Inputs
        {
            public string Texture, Color, Cutoff;
            public override string ToString() => $"texture {Texture ?? "none"}, colour {Color ?? "none"}{(Cutoff == null ? "" : ", cutoff " + Cutoff)}";
        }

        /// <summary>The shader's main texture, colour and cutoff from its properties (Unity: 0 colour, 2 float, 3 range, 4 texture).</summary>
        public static Inputs For(SwitchShader s)
        {
            var props = new List<(string Name, int Type, int Dim)>();
            var pf = s.Value["m_ParsedForm"] as Dictionary<string, object>;
            if (pf?["m_PropInfo"] is Dictionary<string, object> pi && pi["m_Props"] is List<object> list)
                foreach (Dictionary<string, object> p in list)
                {
                    int dim = p.TryGetValue("m_DefTexture", out var dt) && dt is Dictionary<string, object> d ? Convert.ToInt32(d["m_TexDim"]) : 0;
                    props.Add(((string)p["m_Name"], Convert.ToInt32(p["m_Type"]), dim));
                }
            string Find(int type, params string[] names) => names.FirstOrDefault(n => props.Any(p => p.Name == n && p.Type == type && (type != 4 || p.Dim == 2)));
            return new Inputs
            {
                // (Unity's _Name convention: a GLSL identifier that is neither a keyword nor gl_)
                Texture = Find(4, "_MainTex", "_BaseMap") ?? props.Where(p => p.Type == 4 && p.Dim == 2 && Identifier.IsMatch(p.Name)).Select(p => p.Name).FirstOrDefault(),
                Color = Find(0, "_Color", "_BaseColor"),
                Cutoff = props.Where(p => p.Name == "_Cutoff" && (p.Type == 2 || p.Type == 3)).Select(p => p.Name).FirstOrDefault(),
            };
        }

        static readonly System.Text.RegularExpressions.Regex Identifier = new System.Text.RegularExpressions.Regex("^_[A-Za-z0-9]+(_[A-Za-z0-9]+)*$");

        /// <summary>A lit pass: its LightMode is the forward pass (the built-in pipeline's or URP's).</summary>
        public static bool IsLit(SwitchPass pass)
        {
            var mode = UrpRules.LightMode(pass.Value);
            return string.Equals(mode, "FORWARDBASE", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(mode, "UniversalForward", StringComparison.OrdinalIgnoreCase);
        }

        static readonly ConcurrentDictionary<string, BuiltProgram> made = new ConcurrentDictionary<string, BuiltProgram>(StringComparer.Ordinal);

        static ParameterVariable Var(string name, uint offset, uint dim) => new ParameterVariable { Name = name, Offset = offset, Shape = dim };

        /// <summary>A constant buffer's name from its layout, as ProgramBuilder names $Globals: Unity's player keys constant buffers
        /// by name, so two fallback layouts (other members, other offsets) must not share one.</summary>
        static string LayoutName(string kind, uint size, IEnumerable<(string Name, uint Offset, uint Dim, bool Matrix)> vars) =>
            kind + ProgramBuilder.Fnv(size + string.Concat(vars.OrderBy(v => v.Name, StringComparer.Ordinal)
                .Select(v => $"|{v.Name},{v.Offset},{v.Dim},{v.Matrix}"))).ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static BuiltProgram Program(Inputs a, bool lit, GlslCompiler compiler) =>
            made.GetOrAdd($"{a.Texture}|{a.Color}|{a.Cutoff}|{lit}", _ => Build(a, lit, compiler));

        static BuiltProgram Build(Inputs a, bool lit, GlslCompiler compiler)
        {
            bool tex = a.Texture != null;
            string st = tex ? a.Texture + "_ST" : null;
            uint vSize = tex ? 144u : 128u;
            var vVars = new List<(string Name, uint Offset, uint Dim, bool Matrix)> { ("unity_ObjectToWorld", 0, 4, true), ("unity_MatrixVP", 64, 4, true) };
            if (tex) vVars.Add((st, 128, 4, false));
            string vName = LayoutName("VGlobalsLustreFallback", vSize, vVars);
            var vertex = $@"#version 460 core
layout (set = 1, binding = 1, std140) uniform {vName}
{{
    mat4 unity_ObjectToWorld;
    mat4 unity_MatrixVP;{(tex ? $"\n    vec4 {st};" : "")}
}} g;
layout (location = 0) in vec4 in_position;
layout (location = 1) in vec3 in_normal;
layout (location = 2) in vec4 in_uv;
layout (location = 0) out vec2 out_uv;
layout (location = 1) out vec3 out_normal;
void main()
{{
    gl_Position = g.unity_MatrixVP * (g.unity_ObjectToWorld * vec4(in_position.xyz, 1.0));
    gl_Position.y = -gl_Position.y;
    out_uv = {(tex ? $"in_uv.xy * g.{st}.xy + g.{st}.zw" : "in_uv.xy")};
    out_normal = mat3(g.unity_ObjectToWorld) * in_normal;
}}
";
            // fragment constants, std140: the vec4s first, then the cutoff
            var vectors = new List<string>();
            if (lit) { vectors.Add("_MainLightColor"); vectors.Add("_MainLightPosition"); }
            if (a.Color != null) vectors.Add(a.Color);
            var members = vectors.Select(v => $"    vec4 {v};").ToList();
            if (a.Cutoff != null) members.Add($"    float {a.Cutoff};");
            uint pSize = (uint)(16 * vectors.Count + (a.Cutoff != null ? 4 : 0));
            var pVars = vectors.Select((v, i) => (Name: v, Offset: (uint)(16 * i), Dim: 4u, Matrix: false)).ToList();
            if (a.Cutoff != null) pVars.Add((a.Cutoff, (uint)(16 * vectors.Count), 1u, false));
            string pName = LayoutName("PGlobalsLustreFallback", pSize, pVars);
            string block = members.Count == 0 ? "" : $"layout (set = 1, binding = 0, std140) uniform {pName}\n{{\n" + string.Join("\n", members) + "\n} f;\n";
            var fragment = $@"#version 460 core
{block}{(tex ? $"layout (set = 0, binding = 0) uniform sampler2D {a.Texture};\n" : "")}layout (location = 0) in vec2 in_uv;
layout (location = 1) in vec3 in_normal;
layout (location = 0) out vec4 out_color;
void main()
{{
    vec4 c = {(tex ? $"texture({a.Texture}, in_uv)" : "vec4(1.0)")}{(a.Color != null ? $" * f.{a.Color}" : "")};
{(a.Cutoff != null ? $"    if (c.a < f.{a.Cutoff}) discard;\n" : "")}{(lit ? "    c.rgb *= 0.4 + 0.6 * max(dot(normalize(in_normal), f._MainLightPosition.xyz), 0.0) * f._MainLightColor.rgb;\n" : "")}    out_color = c;
}}
";
            var p = new Unity7Parameters();
            if (members.Count > 0)
            {
                var pb = new ParameterBuffer { Name = pName, ByteSize = pSize };
                foreach (var v in pVars.OrderBy(v => v.Name, StringComparer.Ordinal)) pb.Vectors.Add(Var(v.Name, v.Offset, v.Dim));
                p.ConstantBuffers.Add(pb);
                p.ConstantBindings.Add(new ParameterConstantBinding { Name = pb.Name, Binding = new ResourceBinding { Encoded = 0x00010201u, Slot = 0 } });
            }
            if (tex)
                p.Textures.Add(new ParameterTexture
                {
                    Name = a.Texture, Flags = 4,
                    Binding = new ResourceBinding { Encoded = 0x30010200u, Slot = 0 },
                    SamplerBinding = new ResourceBinding { Encoded = 0x90000000u, Slot = 0xFFFFFFFFu },
                });
            var vb = new ParameterBuffer { Name = vName, ByteSize = vSize };
            if (tex) vb.Vectors.Add(Var(st, 128, 4));
            vb.Matrices.Add(Var("unity_MatrixVP", 64, 4));
            vb.Matrices.Add(Var("unity_ObjectToWorld", 0, 4));
            p.ConstantBuffers.Add(vb);
            p.ConstantBindings.Add(new ParameterConstantBinding { Name = vb.Name, Binding = new ResourceBinding { Encoded = 0x00010101u, Slot = 1 } });
            // Unity vertex channels: 0 position, 1 normal, 4 TEXCOORD0
            return ProgramBuilder.Assemble(compiler, "Lustre/Fallback", vertex, fragment, p.Write(),
                new[] { (0, 13), (1, 14), (4, 15) }, 1 << 0 | 1 << 1 | 1 << 4, Array.Empty<string>());
        }
    }
}
