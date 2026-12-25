// Lustre in-player shader converter: the Universal Render Pipeline rules (formerly setup/stages/shaders.py, applied to the uDPR
// shader sources) as edits on the converted shader: pass tags, a DepthOnly copy and motion-vector pass per ShadowCaster, URP's
// names for the screen-space shadow texture and keyword, the grab textures, the per-renderer receive-shadows bit and the
// texture LOD bias. Owned code.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PcConvert;

namespace Lustre.ShaderConvert
{
    public sealed class UrpRules : IProgramEdits, IPassEdits
    {
        public const string ScreenShadow = "_ScreenSpaceShadowmapTexture", ScreenGrab = "_PcScreenGrab", OpaqueTexture = "_CameraOpaqueTexture";

        // Shaders named by the SHA-256 of their name (ShaderNames.Is): no game text in this source.
        // full-screen effects over the finished picture (the two battle-encounter wipes and the UI blur): their grab was the
        // screen (PcUrpCameras publishes _PcScreenGrab)
        static readonly HashSet<string> FullscreenGrab = ShaderNames.Set("ee48470aaf1570d7b8f9b1e811b8a1a30c526c052439c6a18150492fdff648f9", "fda694eba148200d5e635b1b3179612b620a108dddddfaff350107b9800ce9a7", "de64279d6e921a5fcc408df8dd320af255351fd9cd6b860d48aafa447f67cf1e");
        // the Pokemon's own shaders (standard, bump, petrify, petrify fire): no ShadowCaster pass, motion vectors after the
        // forward pass
        static readonly HashSet<string> MotionAfterForward = ShaderNames.Set("ced868d4dd1337b2e589c13cb59750017735efa893bf1481c10e40caa30d61c5", "89311c6a014f16d393c19d3a0919fd50dc3be5eeb085959a66712a3ff46a5793", "2e7205a43740213573e90dac6abdab23cfdd5eb0d9f84c5f9952b56d99d60a98", "60c72274dd06a392edaf14655cda168ee14145f01d797afb61fef859bf2d04de");

        readonly string shader;
        readonly Func<Lustre.ShaderCompiler.GlslCompiler> compiler;
        public UrpRules(string shaderName, Func<Lustre.ShaderCompiler.GlslCompiler> compiler) { shader = shaderName; this.compiler = compiler; }

        // ---------------------------------------------------------------- names

        public string Keyword(string name) => name == "SHADOWS_SCREEN" ? "_MAIN_LIGHT_SHADOWS_SCREEN" : name;

        public string TextureName(string name)
        {
            if (name == "_ShadowMapTexture") return ScreenShadow;
            if (name == "_BackgroundTexture" || name == "_GrabTexture") return ShaderNames.Is(FullscreenGrab, shader) ? ScreenGrab : OpaqueTexture;
            return name;
        }

        // ---------------------------------------------------------------- GLSL

        public string Glsl(string glsl, bool vertex, StageEditContext c)
        {
            if (ShaderNames.Is(EmissionMaskVal, shader)) glsl = EmissionEdit(glsl, c);
            if (vertex && shader.StartsWith("TextMeshPro/", StringComparison.Ordinal)) glsl = TmpVertexLayout(glsl, c);
            if (vertex) return glsl;
            // the grab texture's texel was one screen pixel: 1 / _ScreenParams.xy = _ScreenParams.zw - 1
            if (ShaderNames.Is(FullscreenGrab, shader))
            {
                // the full-screen grab's size is published with it (PcUrpCameras: _PcScreenGrab_TexelSize)
                foreach (var name in new[] { "_GrabTexture_TexelSize", "_BackgroundTexture_TexelSize" })
                {
                    var g = c.FindGlobal(name);
                    if (g == null) continue;
                    if (g.Value.Component != 0) throw new InvalidOperationException("texel size not at a vector start");
                    glsl = ReplaceExact(glsl, g.Value.Vector, c.AddGlobal("_PcScreenGrab_TexelSize", 4));
                }
            }
            // the grab's texel was one screen pixel: (1 / width, 1 / height, width, height) = _ScreenParams.zw - 1, _ScreenParams.xy
            if (!ShaderNames.Is(FullscreenGrab, shader))
                foreach (var name in new[] { "_BackgroundTexture_TexelSize", "_GrabTexture_TexelSize" })
                {
                    var texel = c.FindGlobal(name);
                    if (texel == null) continue;
                    if (texel.Value.Component != 0) throw new InvalidOperationException("texel size not at a vector start");
                    string sp = c.AddGlobal("_ScreenParams", 4), at = texel.Value.Vector;
                    glsl = ReplaceMember(glsl, at, "x", $"({sp}.z - 1.0)");
                    glsl = ReplaceMember(glsl, at, "y", $"({sp}.w - 1.0)");
                    glsl = ReplaceMember(glsl, at, "z", $"{sp}.x");
                    glsl = ReplaceMember(glsl, at, "w", $"{sp}.y");
                    if (glsl.Contains(at)) throw new InvalidOperationException(name + " read other than by single components");
                }
            c.TextureVariables.TryGetValue(ScreenShadow, out var shadowVar);
            c.TextureVariables.TryGetValue(ScreenGrab, out var grabVar);
            string layer = shadowVar != null ? c.AddGlobal("unity_RenderingLayer", 4) : null;
            string bias = c.AddGlobal("_PcMipBias", 1) + ".x";
            var types = new Dictionary<string, string>(StringComparer.Ordinal);   // (each sampler's declaration, looked up once)
            return EditSamples(glsl, (fn, sampler, args) =>
            {
                if (Query.Contains(fn)) return fn + "(" + string.Join(", ", args) + ")";   // (sizes and levels: nothing to change)
                string type = null;
                if (sampler != null && !types.TryGetValue(sampler, out type)) types[sampler] = type = SamplerType(glsl, sampler);
                if (sampler == grabVar && grabVar != null)
                {
                    // the grab was stored the other way up: v flips (sampler2D lookups with a vec2 coordinate), and so do a
                    // texel offset's y and the y of explicit gradients; a gather would also swap its rows, so it has no rule
                    if (type != "sampler2D" || fn.StartsWith("texel", StringComparison.Ordinal) || fn.Contains("Proj") ||
                        fn.StartsWith("textureGather", StringComparison.Ordinal))
                        throw new InvalidOperationException($"{fn} on the screen grab ({type}) has no flip rule");
                    args[1] = $"vec2(({args[1]}).x, 1.0 - ({args[1]}).y)";
                    if (fn.Contains("Offset"))
                    {
                        int o = fn == "textureOffset" ? 2 : fn == "textureLodOffset" ? 3 : fn == "textureGradOffset" ? 4 :
                            throw new InvalidOperationException($"{fn} on the screen grab has no flip rule");
                        args[o] = $"ivec2(({args[o]}).x, -({args[o]}).y)";
                    }
                    if (fn.StartsWith("textureGrad", StringComparison.Ordinal))
                        for (int g = 2; g <= 3; g++) args[g] = $"vec2(({args[g]}).x, -({args[g]}).y)";
                }
                // (GLSL has no bias form for 2D-array and cube-array shadow lookups)
                if (fn == "texture" && args.Count == 2 && type != "sampler2DArrayShadow" && type != "samplerCubeArrayShadow") args.Add(bias);
                string call = fn + "(" + string.Join(", ", args) + ")";
                if (sampler == shadowVar && shadowVar != null)
                {
                    // fully lit: a float from shadow-sampler lookups, a vec4 from gathers and colour lookups
                    bool scalar = type != null && type.EndsWith("Shadow", StringComparison.Ordinal) && !fn.StartsWith("textureGather", StringComparison.Ordinal);
                    call = $"((floatBitsToUint({layer}.x) & 0x80000000u) != 0u ? {(scalar ? "1.0" : "vec4(1.0)")} : {call})";
                }
                return call;
            });
        }

        const int TexCoord0 = 4, TexCoord1 = 5;   // Unity vertex channels

        /// <summary>The game's TextMeshPro programs read TMP 2's vertex layout: the SDF scale (and bold sign) in TEXCOORD1.y and the
        /// face-texture UV packed into TEXCOORD1.x. TextMeshPro in ugui 2.0 sends the scale in TEXCOORD0.w and the face UV unpacked
        /// in TEXCOORD1.xy, so the reads move: TEXCOORD1.y -> TEXCOORD0.w, TEXCOORD1.x -> the UV re-packed as TMP 2's PackUV did
        /// ((int)(x * 511) * 4096 + (int)(y * 511)). Everything after the input reads is unchanged.</summary>
        static string TmpVertexLayout(string glsl, StageEditContext c)
        {
            int Location(int channel) { foreach (var ch in c.Channels) if (ch.Source == channel) return ch.Target; return -1; }
            int uv0 = Location(TexCoord0), uv1 = Location(TexCoord1);
            if (uv1 < 0) return glsl;   // (no TEXCOORD1 read: nothing to move)
            if (uv0 < 0) throw new InvalidOperationException("TextMeshPro vertex program reads TEXCOORD1 but not TEXCOORD0");
            string a0 = "in_attr" + uv0, a1 = "in_attr" + uv1;
            if (!glsl.Contains($"layout (location = {uv0}) in vec4 {a0};") || !glsl.Contains($"layout (location = {uv1}) in vec4 {a1};"))
                throw new InvalidOperationException("TextMeshPro vertex inputs are not vec4 in_attrN declarations");
            const string Mark = "\u0001";
            string body = ReplaceMember(glsl, a1, "x", Mark + "X");
            body = ReplaceMember(body, a1, "y", Mark + "Y");
            foreach (var m in new[] { "z", "w" })
                if (ReplaceMember(body, a1, m, "") != body) throw new InvalidOperationException("TextMeshPro vertex program reads TEXCOORD1." + m);
            int decl = body.IndexOf($"in vec4 {a1};", StringComparison.Ordinal);
            if (System.Text.RegularExpressions.Regex.IsMatch(body.Substring(decl + 8 + a1.Length), $@"\b{a1}\b"))
                throw new InvalidOperationException("TEXCOORD1 read other than by single components");
            return body.Replace(Mark + "X", $"(trunc({a1}.x * 511.0) * 4096.0 + trunc({a1}.y * 511.0))").Replace(Mark + "Y", a0 + ".w");
        }

        static readonly HashSet<string> Query = new HashSet<string>(StringComparer.Ordinal)
            { "textureSize", "textureQueryLod", "textureQueryLevels", "textureSamples" };

        /// <summary>The declared sampler type of a uniform ("sampler2D", "sampler2DShadow"...), null when not declared.</summary>
        static string SamplerType(string glsl, string variable)
        {
            if (variable == null) return null;
            var m = System.Text.RegularExpressions.Regex.Match(glsl, @"uniform\s+(\w+)\s+" + System.Text.RegularExpressions.Regex.Escape(variable) + @"\s*;");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string ReplaceExact(string glsl, string find, string with) => glsl.Replace(find, with);   // "x.data[5]" cannot match "x.data[50]"

        static string ReplaceMember(string glsl, string vector, string member, string with)
        {
            string find = vector + "." + member;
            var sb = new StringBuilder();
            int i = 0;
            while (true)
            {
                int j = glsl.IndexOf(find, i, StringComparison.Ordinal);
                if (j < 0) break;
                int end = j + find.Length;
                bool word = end >= glsl.Length || !(char.IsLetterOrDigit(glsl[end]) || glsl[end] == '_');
                sb.Append(glsl, i, j - i).Append(word ? with : find);
                i = end;
            }
            return sb.Append(glsl, i, glsl.Length - i).ToString();
        }

        static readonly System.Text.RegularExpressions.Regex SampleCall =
            new System.Text.RegularExpressions.Regex(@"\b(texture\w*|texel\w*)\(", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Rewrites every texture function call: edit(function, sampler variable, arguments) returns the replacement.</summary>
        public static string EditSamples(string glsl, Func<string, string, List<string>, string> edit)
        {
            var sb = new StringBuilder(glsl.Length + 1024);
            int i = 0;
            while (i < glsl.Length)
            {
                var m = SampleCall.Match(glsl, i);
                int best = m.Success ? m.Index : -1;
                string fn = m.Success ? m.Groups[1].Value : null;
                if (best < 0) break;
                int open = best + fn.Length, depth = 0, start = open + 1, k = open;
                var args = new List<string>();
                for (; k < glsl.Length; k++)
                {
                    char ch = glsl[k];
                    if (ch == '(') depth++;
                    else if (ch == ')') { depth--; if (depth == 0) break; }
                    else if (ch == ',' && depth == 1) { args.Add(glsl.Substring(start, k - start).Trim()); start = k + 1; }
                }
                if (k >= glsl.Length) throw new InvalidOperationException("unbalanced texture call");
                args.Add(glsl.Substring(start, k - start).Trim());
                // the arguments may hold texture calls themselves
                for (int a = 0; a < args.Count; a++) args[a] = EditSamples(args[a], edit);
                sb.Append(glsl, i, best - i).Append(edit(fn, args[0], args));
                i = k + 1;
            }
            return sb.Append(glsl, i, glsl.Length - i).ToString();
        }

        // ---------------------------------------------------------------- passes

        static Dictionary<string, object> State(Dictionary<string, object> pass) => (Dictionary<string, object>)pass["m_State"];

        static List<object> Tags(Dictionary<string, object> pass) => (List<object>)((Dictionary<string, object>)State(pass)["m_Tags"])["tags"];

        internal static string LightMode(Dictionary<string, object> pass)
        {
            foreach (object[] t in Tags(pass)) if (string.Equals((string)t[0], "LightMode", StringComparison.OrdinalIgnoreCase)) return (string)t[1];
            return null;
        }

        static void SetLightMode(Dictionary<string, object> pass, string value)
        {
            foreach (object[] t in Tags(pass)) if (string.Equals((string)t[0], "LightMode", StringComparison.OrdinalIgnoreCase)) { t[0] = "LightMode"; t[1] = value; }
        }

        static Dictionary<string, object> UsePass(Dictionary<string, object> like, string name)
        {
            var p = (Dictionary<string, object>)Unity7ShaderWriter.Conform(null, PassNode);
            p["m_Type"] = 1;
            p["m_UseName"] = name;
            State(p)["conservative"] = new Dictionary<string, object> { ["val"] = 0f, ["name"] = "<noninit>" };
            return p;
        }

        static TypeNode passNode;
        static TypeNode PassNode => passNode ?? (passNode = Unity7ShaderWriter.Tree.Child("m_ParsedForm").Child("m_SubShaders").Children[0].Children[1]
            .Child("m_Passes").Children[0].Children[1]);

        static Dictionary<string, object> Copy(Dictionary<string, object> d)
        {
            var r = new Dictionary<string, object>(d.Count);
            foreach (var kv in d) r[kv.Key] = CopyValue(kv.Value);
            return r;
        }

        static object CopyValue(object v)
        {
            switch (v)
            {
                case Dictionary<string, object> d: return Copy(d);
                case object[] pair: return pair.Select(CopyValue).ToArray();
                case List<object> l: return l.Select(CopyValue).ToList();
                default: return v;   // strings, primitives and typed arrays are not edited in place
            }
        }

        static void SetFloat(Dictionary<string, object> state, string field, float value)
        {
            var f = (Dictionary<string, object>)state[field];
            f["val"] = value;
            f["name"] = "<noninit>";
        }

        // The glow (2026-11-26, user: replicate Pokemon HOME's look): the Mitake bump shader and its petrify twin scale the emission
        // mask by _EmissionScale (always 1 on BDSP's materials) and never read _EmissionMaskVal, which every material carries and
        // the EmissionMaskVal nodes animate; HOME's and BDSP's other shaders multiply by it. So the emission is scaled by both.
        static readonly HashSet<string> EmissionMaskVal = ShaderNames.Set("ced868d4dd1337b2e589c13cb59750017735efa893bf1481c10e40caa30d61c5", "2e7205a43740213573e90dac6abdab23cfdd5eb0d9f84c5f9952b56d99d60a98");   // (the bump shader and its petrify twin)

        static string EmissionEdit(string glsl, StageEditContext c)
        {
            var scale = c.FindGlobal("_EmissionScale");
            if (scale == null) return glsl;
            string member = scale.Value.Vector + "." + "xyzw"[scale.Value.Component];
            string val = c.AddGlobal("_EmissionMaskVal", 1) + ".x";
            int n = 0;
            var sb = new StringBuilder();
            int i = 0;
            for (int j; (j = glsl.IndexOf(member, i, StringComparison.Ordinal)) >= 0; i = j + member.Length)
            {
                int end = j + member.Length;
                bool word = end >= glsl.Length || !(char.IsLetterOrDigit(glsl[end]) || glsl[end] == '_');
                sb.Append(glsl, i, j - i).Append(word ? $"({member} * {val})" : member);
                if (word) n++;
            }
            if (n == 0) throw new InvalidOperationException("_EmissionScale declared but never read");
            return sb.Append(glsl, i, glsl.Length - i).ToString();
        }

        public void EditProperties(string shaderName, List<object> properties, Func<Dictionary<string, object>> newProperty)
        {
            if (!ShaderNames.Is(EmissionMaskVal, shaderName)) return;
            if (properties.Any(p => (string)((Dictionary<string, object>)p)["m_Name"] == "_EmissionMaskVal")) return;
            int at = properties.FindIndex(p => (string)((Dictionary<string, object>)p)["m_Name"] == "_EmissionScale");
            if (at < 0) return;   // (the shipped shaders declare their textures only; material floats reach the buffers by name)
            var scale = (Dictionary<string, object>)properties[at];
            var copy = Copy(scale);
            scale["m_Description"] = "EmissionScale";
            copy["m_Name"] = "_EmissionMaskVal";
            copy["m_Description"] = "EmissionMaskVal";
            properties.Insert(at + 1, copy);
        }

        /// <summary>Our motion-vector pass (MotionPass) with the render state of the pass it follows: depth test and write on,
        /// no blending, red and green written.</summary>
        Dictionary<string, object> Motion(Dictionary<string, object> like,
            Func<List<BuiltProgram>, (Dictionary<string, object> Vertex, Dictionary<string, object> Fragment)> programs)
        {
            var p = Copy(like);
            var st = State(p);
            st["m_Name"] = MotionPass.Name;
            SetLightMode(p, MotionPass.Name);
            SetFloat(st, "zWrite", 1f);
            SetFloat(st, "zTest", 4f);   // LEqual
            var rt = (Dictionary<string, object>)st["rtBlend0"];
            SetFloat(rt, "srcBlend", 1f); SetFloat(rt, "destBlend", 0f);
            SetFloat(rt, "srcBlendAlpha", 1f); SetFloat(rt, "destBlendAlpha", 0f);
            SetFloat(rt, "colMask", 12f);   // ColorMask RG
            var (vp, fp) = programs(new List<BuiltProgram> { MotionPass.Program(compiler()) });
            p["progVertex"] = vp;
            p["progFragment"] = fp;
            return p;
        }

        public IEnumerable<Dictionary<string, object>> Expand(string shaderName, Dictionary<string, object> pass,
            Func<List<BuiltProgram>, (Dictionary<string, object> Vertex, Dictionary<string, object> Fragment)> programs)
        {
            int type = Convert.ToInt32(pass["m_Type"]);
            if (type == 2) yield break;   // GrabPass: none in URP (the grab textures are renamed above)
            if (type != 0) { yield return pass; yield break; }
            string mode = LightMode(pass);
            if (string.Equals(mode, "FORWARDBASE", StringComparison.OrdinalIgnoreCase)) SetLightMode(pass, mode = "UniversalForward");
            if (string.Equals(mode, "SHADOWCASTER", StringComparison.OrdinalIgnoreCase)) SetLightMode(pass, mode = "ShadowCaster");
            if (UiBlur.Is(shaderName))
            {
                // our own UI blur programs (UiBlur), the game's render state
                var (vp, fp) = programs(new List<BuiltProgram> { UiBlur.Program((string)State(pass)["m_Name"], compiler()) });
                pass["progVertex"] = vp;
                pass["progFragment"] = fp;
            }
            yield return pass;
            if (mode == "UniversalForward" && ShaderNames.Is(MotionAfterForward, shaderName)) yield return Motion(pass, programs);
            if (mode == "ShadowCaster")
            {
                // URP draws the camera depth with DepthOnly passes; the built-in pipeline used the ShadowCaster pass
                var depth = Copy(pass);
                var st = State(depth);
                st["m_Name"] = "DepthOnly";
                SetLightMode(depth, "DepthOnly");
                SetFloat(st, "zWrite", 1f);
                SetFloat((Dictionary<string, object>)st["rtBlend0"], "colMask", 8f);   // ColorMask R
                // the copy shares the programs (same blob entries) - only the state differs
                depth["progVertex"] = pass["progVertex"];
                depth["progFragment"] = pass["progFragment"];
                yield return depth;
                yield return Motion(pass, programs);
            }
        }
    }
}

namespace Lustre.ShaderConvert
{
    /// <summary>Game shaders the rules single out, kept as the SHA-256 (lowercase hex, UTF-8) of their name.</summary>
    public static class ShaderNames
    {
        public static HashSet<string> Set(params string[] sha256) => new HashSet<string>(sha256, StringComparer.Ordinal);

        public static bool Is(HashSet<string> set, string name) => name != null && set.Contains(Sha256(name));

        public static string Sha256(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(64);
                foreach (var b in hash) sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
