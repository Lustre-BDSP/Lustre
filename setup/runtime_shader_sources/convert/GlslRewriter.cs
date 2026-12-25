// Lustre in-player shader converter: text edits that turn the translator's Vulkan GLSL into what Unity 7's Vulkan backend binds.
// Owned code. Each edit matches the translator's fixed output forms and fails loudly when a form is not there.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Lustre.ShaderConvert
{
    /// <summary>Where one stage's resources go in the combined program (Unity's sets: textures 0, constant buffers 1).</summary>
    public sealed class StageBindings
    {
        /// <summary>Maxwell constant-buffer slot -> (binding in set 1, vec4 count of the Unity buffer).</summary>
        public Dictionary<int, (int Binding, int Vectors)> Buffers = new Dictionary<int, (int, int)>();
        /// <summary>Translator texture binding -> binding in set 0.</summary>
        public Dictionary<int, int> Textures = new Dictionary<int, int>();
        /// <summary>Translator storage-buffer binding (set 3) -> binding in set 0.</summary>
        public Dictionary<int, int> Storage = new Dictionary<int, int>();
    }

    public static class GlslRewriter
    {
        static readonly Regex SupportBuffer = new Regex(
            @"layout \(set = 0, binding = 0, std140\) uniform _support_buffer\n\{\n(?:[^\n}]*\n)*\} support_buffer;\n", RegexOptions.CultureInvariant);
        static readonly Regex ConstantBuffer = new Regex(
            @"layout \(set = 1, binding = (\d+), std140\) uniform _(vp|fp)_c(\d+)\n\{\n    precise vec4 data\[4096\];\n\} (vp|fp)_c(\d+);",
            RegexOptions.CultureInvariant);
        static readonly Regex Storage = new Regex(@"layout \(set = 3, binding = (\d+), std430\) buffer ", RegexOptions.CultureInvariant);
        static readonly Regex Texture = new Regex(@"layout \(binding = (\d+), set = 2\) uniform (sampler\w+) ((?:vp|fp)_t_\w+);", RegexOptions.CultureInvariant);
        static readonly Regex Main = new Regex(@"\nvoid main\(\)\n\{", RegexOptions.CultureInvariant);
        static readonly Regex ConstantIndex = new Regex(@"\b(vp|fp)_c(\d+)\.data\[(\d+)\]", RegexOptions.CultureInvariant);

        public const int HandleSlot = 2;

        static Exception Bad(string what) => new InvalidOperationException("translated GLSL: " + what);

        /// <summary>The translator's GLSL with "\n" line ends on every platform (it writes Environment.NewLine, "\r\n" on Windows;
        /// the edits here and in ProgramBuilder match "\n").</summary>
        public static string Lines(string glsl) => glsl.IndexOf('\r') < 0 ? glsl : glsl.Replace("\r\n", "\n").Replace('\r', '\n');

        public static string Rewrite(string glsl, bool vertex, StageBindings b)
        {
            string prefix = vertex ? "vp" : "fp";
            int n = 0;
            glsl = SupportBuffer.Replace(glsl, _ => { n++; return ""; });
            if (n != 1) throw Bad("support buffer declaration");
            if (glsl.Contains("support_buffer")) throw Bad("program reads the support buffer");

            // c2 holds NVN's texture/sampler handles. A few programs read handle words into the high half of a packed half
            // whose low half alone is used (unpackHalf2x16(...).x): the read is dead; it becomes 0, the buffer goes.
            if (!b.Buffers.ContainsKey(HandleSlot))
            {
                glsl = Regex.Replace(glsl, $@"layout \(set = 1, binding = {HandleSlot}, std140\) uniform _{prefix}_c{HandleSlot}\n\{{\n    precise vec4 data\[4096\];\n\}} {prefix}_c{HandleSlot};\n?", "");
                glsl = Regex.Replace(glsl, $@"\b{prefix}_c{HandleSlot}\.data\[\d+\]\.[xyzw]\b", "0.0");
                if (glsl.Contains(prefix + "_c" + HandleSlot)) throw Bad("texture handle buffer read in another form");
            }

            var seen = new HashSet<int>();
            glsl = ConstantBuffer.Replace(glsl, m =>
            {
                int slot = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                if (m.Groups[2].Value != prefix || m.Groups[4].Value != prefix || m.Groups[5].Value != m.Groups[3].Value ||
                    m.Groups[1].Value != m.Groups[3].Value) throw Bad("constant buffer naming");
                if (!b.Buffers.TryGetValue(slot, out var cb)) throw Bad("constant buffer c" + slot + " has no Unity buffer");
                seen.Add(slot);
                return $"layout (set = 1, binding = {cb.Binding}, std140) uniform _{prefix}_c{slot}\n{{\n    precise vec4 data[{Math.Max(1, cb.Vectors)}];\n}} {prefix}_c{slot};";
            });
            foreach (Match m in ConstantIndex.Matches(glsl))
            {
                int slot = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), index = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                if (!seen.Contains(slot)) throw Bad("read of undeclared c" + slot);
                if (index >= b.Buffers[slot].Vectors) throw Bad($"c{slot}[{index}] outside the buffer ({b.Buffers[slot].Vectors} vectors)");
            }

            glsl = Texture.Replace(glsl, m =>
            {
                int binding = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (!b.Textures.TryGetValue(binding, out var target)) throw Bad("texture binding " + binding + " unmapped");
                return $"layout (set = 0, binding = {target}) uniform {m.Groups[2].Value} {m.Groups[3].Value};";
            });
            if (glsl.Contains("set = 2)") || glsl.Contains("set = 2,")) throw Bad("resource left in the translator's texture set");
            glsl = Storage.Replace(glsl, m =>
            {
                int binding = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (!b.Storage.TryGetValue(binding, out var target)) throw Bad("storage buffer binding " + binding + " unmapped");
                return $"layout (set = 0, binding = {target}, std430) buffer ";
            });
            if (glsl.Contains("set = 3,")) throw Bad("resource left in the translator's storage set");

            // Unity's Vulkan programs see no base instance in gl_InstanceIndex (firstInstance is 0; Unity adds unity_BaseInstanceID).
            glsl = glsl.Replace("gl_BaseInstanceARB", "0");

            if (vertex)
            {
                // NVN's clip space has y up; Unity's Vulkan programs flip it at the end of the vertex program.
                int mains = 0;
                glsl = Main.Replace(glsl, _ => { mains++; return "\nvoid main_nvn()\n{"; });
                if (mains != 1) throw Bad("vertex entry point");
                glsl += "\nvoid main()\n{\n    main_nvn();\n    gl_Position.y = -gl_Position.y;\n}\n";
            }
            return glsl;
        }

        /// <summary>The highest constant vec4 index each constant buffer slot reads (sizes a buffer the metadata does not list).</summary>
        public static Dictionary<int, int> ConstantReads(string glsl)
        {
            var r = new Dictionary<int, int>();
            foreach (Match m in ConstantIndex.Matches(glsl))
            {
                int slot = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), index = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                r[slot] = Math.Max(r.TryGetValue(slot, out var v) ? v : 0, index);
            }
            return r;
        }
    }
}
