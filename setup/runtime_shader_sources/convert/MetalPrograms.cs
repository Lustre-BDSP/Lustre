// Lustre in-player shader converter: one Unity 7 Metal program pair and its parameter blobs, from the same GLSL and parameters the
// Vulkan programs are made of. Owned code.
//
// Unity 7 keeps Metal programs in a bundle as source text, one program per stage, compiled on the Mac (measured on bundles 7000.0.0b2
// built, 2026-12-23): platform 14, program types 23 (vertex) and 24 (fragment); a 12-word header, the function's name, the source.
// Slots are per stage: buffers (constant buffers, then storage buffers) and textures count from 0, a texture's sampler has its number.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Lustre.ShaderCompiler;
using Lustre.Shaders;

namespace Lustre.ShaderConvert
{
    /// <summary>What the converter writes shaders for. Set before a conversion starts, for the whole process.</summary>
    public static class ShaderTarget
    {
        /// <summary>Metal (macOS) instead of Vulkan (Linux, Windows).</summary>
        public static bool Metal;
    }

    public static class MetalPrograms
    {
        public const int Platform = 14;
        public const uint VertexType = 23, FragmentType = 24;
        const string Entry = "xlatMtlMain";
        const int MostSamplers = 16, MostBuffers = 31, MostTextures = 128;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        // Vulkan's clip space has y down, Metal's up as the Switch's: the flip every vertex program of ours ends with goes
        static readonly Regex Flip = new Regex(@"gl_Position\.y\s*=\s*-\s*gl_Position\.y\s*;", RegexOptions.CultureInvariant);
        // Sword and Shield's fullscreen passes flip the place they hand to the game's own program instead (GalarGlarePrograms)
        static readonly Regex FlipBefore = new Regex(@"\bin_attr0\s*=\s*vec4\(clip\.x,\s*-clip\.y,\s*clip\.zw\);", RegexOptions.CultureInvariant);
        static readonly Regex Colour = new Regex(@"^\s*(?:float|half|int|uint)([234]?) \w+ \[\[color\((\d)\)", RegexOptions.CultureInvariant | RegexOptions.Multiline);

        // A whole number the game's program takes out of its constants. SPIRV-Cross declares them all as float4 and turns the bits round after
        // the load; a small whole number's bits are a denormal there, which a GPU may read as 0. So those are loaded as what they are.
        // (its place is a number, or worked out: the effects of Legends Arceus and others look a value up as data[i >> 2][i & 3])
        const string Index = @"\[(?>[^\[\]]+|\[(?<deep>)|\](?<-deep>))*(?(deep)(?!))\]";
        static readonly Regex WholeNumber = new Regex($@"as_type<(?<type>u?int)[234]?>\((?<block>\w+_c\d+)\.data(?<at>{Index}(?:\.[xyzw]+|{Index})?)\)", RegexOptions.CultureInvariant);

        /// <summary>SPIRV-Cross's text for programs that count on what the Switch and Vulkan do with a number that is none: min, max and
        /// clamp drop it ("fast::" may not), and whole numbers in the constants are read as such. With the program's NoFastMath mark.</summary>
        public static string Exact(string source)
        {
            for (string before = null; before != source;)                                            // (a place can itself come out of the constants)
                source = WholeNumber.Replace(before = source, "((constant ${type}4*)${block}.data)${at}");
            source = source.Replace("fast::", "");
            source = Using.Replace(source, "$0\n" + ExactMaths, 1);
            var left = Regex.Match(source, @"as_type<u?int\d?>\(\w+_c\d+\.data.{0,60}");
            if (left.Success) throw Bad("whole numbers out of the constants in a form this converter does not know: " + left.Value);
            return source;
        }

        /// <summary>The bedroom's television (Delphis/Map/LineUVScroll) switched off. The game does that with a blink time of 0, which the vertex
        /// program divides the time by: on the Switch and with Vulkan its colour is then no number and the screen stays black. On an M1 such a
        /// colour came out of the next stage as 2.8e38, a white box. So with a blink time of 0 the colour is black here from the start.
        /// (Delphis/Map/PhotoFrame, the other televisions, has the same program; nothing in the game sets its blink time to 0.)</summary>
        public static string SwitchedOff(string vertex, Unity7Parameters parameters)
        {
            for (int b = 0; b < parameters.ConstantBindings.Count; b++)
            {
                var cycle = parameters.ConstantBuffers.First(c => c.Name == parameters.ConstantBindings[b].Name).Vectors.FirstOrDefault(v => v.Name == "_BlinkCycle");
                if (cycle == null) continue;
                var block = Regex.Match(vertex, $@"constant _(\w+)& \1 \[\[buffer\({parameters.ConstantBindings[b].Binding.Slot}\)\]\]");
                string read = $"{block.Groups[1].Value}.data[{cycle.Offset / 16}].{"xyzw"[(int)(cycle.Offset % 16 / 4)]}";
                if (!block.Success || !vertex.Contains("(1.0 / " + read + ")") || !vertex.Contains("out_attr1.x = fma(") || !Return.IsMatch(vertex)) throw Bad("the television's program is not the known one");
                return Return.Replace(vertex, $"    if ({read} == 0.0) out.out_attr1.xyz = float3(0.0);\n    return out;");
            }
            return vertex;
        }
        static readonly Regex Return = new Regex(@"^    return out;$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

        /// <summary>Unity writes a vector of three into a Metal constant buffer as the 16 bytes Metal has for it (its own Metal programs leave
        /// that room), with Vulkan as 12. The Switch's layouts put a further setting into the last four: on a Mac it would be overwritten with
        /// 0 (seen on an M1: _BlendUVIndex behind _WindDirection, and the towns' ground lost its soft borders). Such a setting moves
        /// to the end of its buffer, in the parameters and in the program's text.</summary>
        public static string RoomForVectors(string source, Unity7Parameters parameters)
        {
            for (int b = 0; b < parameters.ConstantBindings.Count; b++)
            {
                int at = parameters.ConstantBuffers.FindIndex(c => c.Name == parameters.ConstantBindings[b].Name);
                var buffer = parameters.ConstantBuffers[at] = Copy(parameters.ConstantBuffers[at]);
                if (buffer.Structs.Count > 0 && buffer.Structs.Any(s => s.Vectors.Any(v => v.Dimension == 3))) throw Bad("a vector of three in a structure");
                var block = Regex.Match(source, $@"constant _(\w+)& \1 \[\[buffer\({parameters.ConstantBindings[b].Binding.Slot}\)\]\]");
                uint end = buffer.ByteSize;
                foreach (var three in buffer.Vectors.Where(v => v.Dimension == 3).ToArray())
                {
                    uint spare = three.Offset + 16 * Math.Max(1, three.ArraySize) - 4;
                    if (spare % 4 != 0) throw Bad("a vector of three that begins between two numbers");
                    end = Math.Max(end, spare + 4);
                    if (buffer.Matrices.Any(m => m.Offset < spare + 4 && m.Offset + 16 * m.Dimension * Math.Max(1, m.ArraySize) > spare)) throw Bad($"{three.Name} reaches into a matrix");
                    foreach (var other in buffer.Vectors.Where(v => v != three && v.Offset < spare + 4 && v.Offset + Bytes(v) > spare).ToArray())
                    {
                        if (other.Dimension != 1 || other.ArraySize > 1) throw Bad($"{three.Name} reaches into {other.Name}");
                        uint to = (end + 3) & ~3u;
                        source = Moved(source, block.Success ? block.Groups[1].Value : null, other.Offset, to);
                        other.Offset = to;
                        end = to + 4;
                    }
                }
                if (end <= buffer.ByteSize) continue;
                buffer.ByteSize = end;
                if (block.Success)
                    source = Regex.Replace(source, $@"(struct _{block.Groups[1].Value}\n\{{\n    float4 data\[)(\d+)(\];)", m => m.Groups[1].Value +
                        Math.Max(uint.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), (end + 15) / 16) + m.Groups[3].Value);
            }
            return source;
        }

        static uint Bytes(ParameterVariable v) => v.ArraySize > 1 ? 16 * v.ArraySize : 4 * v.Dimension;

        static ParameterBuffer Copy(ParameterBuffer b) => new ParameterBuffer
        {
            Name = b.Name, ByteSize = b.ByteSize, Matrices = b.Matrices, Structs = b.Structs,
            Vectors = b.Vectors.Select(v => new ParameterVariable { Name = v.Name, Shape = v.Shape, ArraySize = v.ArraySize, Offset = v.Offset }).ToList(),
        };

        // the program's reads of the number at `from` read it at `to`
        static string Moved(string source, string block, uint from, uint to)
        {
            if (block == null) return source;                                                       // (the program does not use the buffer)
            if (Regex.IsMatch(source, $@"\b{block}\.data\)?\[(?!\d+\])")) throw Bad("a setting moves in a buffer that is read at places worked out");
            string part = "xyzw".Substring((int)(from % 16 / 4), 1), next = "xyzw".Substring((int)(to % 16 / 4), 1);
            return Regex.Replace(source, $@"(\(\(constant u?int4\*\){block}\.data\)|\b{block}\.data)\[{from / 16}\](?:\.([xyzw]+))?", m =>
            {
                string read = m.Groups[2].Value;
                if (read == part) return m.Groups[1].Value + "[" + to / 16 + "]." + next;
                if (read.Length == 0 || read.Contains(part)) throw Bad("a setting that moves is read together with others");
                return m.Value;
            });
        }

        // The program header's mark asks Unity for exact maths; this asks Apple's compiler itself (macOS 15 and later, where it goes before any
        // setting of the app; an earlier one passes it by).
        const string ExactMaths = "#pragma METAL fp math_mode(safe)";
        static readonly Regex Using = new Regex(@"^using namespace metal;$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

        static Exception Bad(string what) => new InvalidDataException("Metal program: " + what);

        /// <summary>The vertex GLSL without the y flip of the Vulkan programs.</summary>
        public static string Unflipped(string vertex)
        {
            if (Flip.Matches(vertex).Count + FlipBefore.Matches(vertex).Count != 1) throw Bad("the vertex program does not flip y exactly once");
            return FlipBefore.Replace(Flip.Replace(vertex, ""), "in_attr0=clip;");
        }

        public static BuiltProgram Assemble(byte[] vertex, byte[] fragment, byte[] paramBytes, IEnumerable<(int Source, int Target)> channels,
            int sourceMap, IEnumerable<string> keywords)
        {
            var words = keywords.ToArray();
            var all = Unity7Parameters.Read(paramBytes);
            var stages = new[] { vertex, fragment }.Select((spirv, stage) =>
            {
                var slots = new List<MetalTranslator.Slot>();
                var parameters = StageParameters(all, stage, slots);
                string source = Exact(MetalTranslator.Translate(spirv, stage == 0 ? GlslStage.Vertex : GlslStage.Fragment, Entry, slots));
                source = RoomForVectors(stage == 0 ? SwitchedOff(source, parameters) : source, parameters);
                return (Program: Program(stage, source, words, stage == 0 ? channels.ToArray() : Array.Empty<(int, int)>(), stage == 0 ? sourceMap : 0), Parameters: parameters.Write());
            }).ToArray();
            return new BuiltProgram
            {
                Keywords = words, Program = stages[0].Program, Parameters = stages[0].Parameters,
                FragmentProgram = stages[1].Program, FragmentParameters = stages[1].Parameters,
            };
        }

        /// <summary>The part of a program's parameters one stage uses, with that stage's Metal slots; slots takes where each resource
        /// of the SPIR-V (Unity's Vulkan sets: textures and storage 0, constant buffers 1) goes.</summary>
        static Unity7Parameters StageParameters(Unity7Parameters all, int stage, List<MetalTranslator.Slot> slots)
        {
            uint bit = 0x100u << stage;
            if (all.Uavs.Count > 0 || all.Samplers.Count > 0) throw Bad("UAVs or sampler states of their own");
            var mine = new Unity7Parameters();
            uint buffer = 0, texture = 0;
            foreach (var b in all.ConstantBindings.Where(b => (b.Binding.Encoded & bit) != 0))
            {
                mine.ConstantBuffers.Add(all.ConstantBuffers.First(c => c.Name == b.Name));
                mine.ConstantBindings.Add(new ParameterConstantBinding { Name = b.Name, Binding = new ResourceBinding { Encoded = 0x00010000u | bit, Slot = buffer } });
                slots.Add(new MetalTranslator.Slot { Set = 1, Binding = b.Binding.Slot, Buffer = buffer++, Texture = MetalTranslator.None, Sampler = MetalTranslator.None });
            }
            foreach (var s in all.StorageBindings.Where(s => (s.Binding.Encoded & bit) != 0))
            {
                mine.StorageBindings.Add(new ParameterStorageBinding { Name = s.Name, ArraySize = s.ArraySize, Binding = new ResourceBinding { Encoded = 0x10010000u | bit, Slot = buffer } });
                slots.Add(new MetalTranslator.Slot { Set = 0, Binding = s.Binding.Slot, Buffer = buffer++, Texture = MetalTranslator.None, Sampler = MetalTranslator.None });
            }
            foreach (var t in all.Textures.Where(t => (t.Binding.Encoded & bit) != 0))
            {
                mine.Textures.Add(new ParameterTexture
                {
                    Name = t.Name, Flags = t.Flags,
                    Binding = new ResourceBinding { Encoded = 0x40010000u | bit, Slot = texture },
                    SamplerBinding = new ResourceBinding { Encoded = 0x50010000u | bit, Slot = texture },
                });
                slots.Add(new MetalTranslator.Slot { Set = 0, Binding = t.Binding.Slot, Buffer = MetalTranslator.None, Texture = texture, Sampler = texture });
                texture++;
            }
            if (buffer > MostBuffers || texture > Math.Min(MostSamplers, MostTextures))
                throw Bad($"{ProgramBuilder.StageName(stage)} stage uses {buffer} buffers and {texture} textures; Metal has {MostBuffers} and {MostSamplers} samplers");
            return mine;
        }

        static byte[] Program(int stage, string source, string[] keywords, (int Source, int Target)[] channels, int sourceMap)
        {
            var name = Utf8.GetBytes(Entry + "\0");
            var text = Utf8.GetBytes(source);
            var code = new MemoryStream();
            using (var w = new BinaryWriter(code, Utf8, true))
            {
                // (0x80: what "#pragma disable_fastmath" sets - Unity then has the Mac compile the text with exact rules)
                const uint Header = 48, Flags = 0x425, NoFastMath = 0x80;
                foreach (uint v in new[] { 0xF00DCAFEu, Header, 7u, Header + (uint)name.Length, 0u, 0u, 0u, 0u, 0u, Flags | NoFastMath, stage == 0 ? 0xFFFFFFFFu : WriteMask(source), 0u })
                    w.Write(v);
                w.Write(name);
                w.Write(text);
            }
            var o = new MemoryStream();
            using (var w = new BinaryWriter(o, Utf8, true))
            {
                void Align() { while ((o.Position & 3) != 0) w.Write((byte)0); }
                w.Write(Unity7Parameters.FormatVersion);
                w.Write(stage == 0 ? VertexType : FragmentType);
                for (int i = 0; i < 4; i++) w.Write(0u);
                w.Write((uint)keywords.Length);
                foreach (var k in keywords) { var b = Utf8.GetBytes(k); w.Write((uint)b.Length); w.Write(b); Align(); }
                w.Write((uint)code.Length);
                w.Write(code.ToArray());
                Align();
                w.Write((uint)sourceMap);
                w.Write((uint)channels.Length);
                foreach (var c in channels) { w.Write((uint)c.Source); w.Write((uint)c.Target); }
            }
            return o.ToArray();
        }

        /// <summary>Which components of each of the eight colour targets the fragment program writes, four bits each; all for a target
        /// it does not name (as Unity's compiler records it).</summary>
        static uint WriteMask(string source)
        {
            uint mask = 0xFFFFFFFF;
            foreach (Match m in Colour.Matches(source))
            {
                int target = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), parts = m.Groups[1].Value.Length == 0 ? 1 : m.Groups[1].Value[0] - '0';
                mask = mask & ~(0xFu << 4 * target) | ((1u << parts) - 1) << 4 * target;
            }
            return mask;
        }
    }
}
