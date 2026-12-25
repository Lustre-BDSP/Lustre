// Lustre in-player shader converter: one Unity 7 Vulkan program (vertex + fragment) and its parameter blob from a Switch
// vertex/fragment pair. Owned code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Lustre.ShaderCompiler;
using Lustre.Shaders;
using File=PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory=PcConvert.PackFolders;

namespace Lustre.ShaderConvert
{
    public sealed class BuiltProgram
    {
        public string[] Keywords;
        public byte[] Program, Parameters;
        /// <summary>Metal only (MetalPrograms): the fragment stage's own program and parameters; Program and Parameters are the vertex stage's.</summary>
        public byte[] FragmentProgram, FragmentParameters;
    }

    /// <summary>Per-shader edits on top of the general conversion (the URP rules, our own fixes).</summary>
    public interface IProgramEdits
    {
        string TextureName(string name);
        string Keyword(string name);
        /// <summary>Edits a stage's GLSL after the binding rewrite; may add variables to the stage's $Globals.</summary>
        string Glsl(string glsl, bool vertex, StageEditContext context);
    }

    public sealed class StageEditContext
    {
        public string ShaderName;
        public IReadOnlyCollection<string> Keywords;
        /// <summary>The program's GLSL texture variable for each texture name of this stage.</summary>
        public Dictionary<string, string> TextureVariables = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>$Globals variables of this stage: name -> GLSL expression for the vec4 holding it and its component offset.</summary>
        public Func<string, (string Vector, int Component)?> FindGlobal;
        /// <summary>Adds a float vector to this stage's $Globals; returns the GLSL expression of the vec4 holding it.</summary>
        public Func<string, int, string> AddGlobal;
        /// <summary>Vertex stage only: the program's inputs as (Unity vertex channel, location of in_attrN).</summary>
        public IReadOnlyList<(int Source, int Target)> Channels = Array.Empty<(int, int)>();
        /// <summary>Adds a read-only storage buffer of this stage (set 0, after the textures); returns its binding. The edit declares it.</summary>
        public Func<string, int> AddStorage;
    }

    public sealed class ProgramBuilder
    {
        public const uint ProgramType = 25;
        public const long Requirements = 1101803;
        const int SlotBase = 3;   // Maxwell constant-buffer slot of Unity buffer index 0

        readonly string shaderName;
        public string ShaderName => shaderName;
        readonly IProgramEdits edits;
        readonly Func<GlslCompiler> compiler;
        readonly Dictionary<SwitchProgram, object> translated = new Dictionary<SwitchProgram, object>();   // a TranslatedStage, or why it failed

        public ProgramBuilder(string shaderName, IProgramEdits edits, Func<GlslCompiler> compiler)
        {
            this.shaderName = shaderName; this.edits = edits; this.compiler = compiler;
        }

        static Exception Bad(string what) => new InvalidDataException("program: " + what);

        /// <summary>Tests only (tools/shader_convert faulttest): (shader name, stage program): a reason to fail it as if it did not translate.</summary>
        internal Func<string, SwitchProgram, string> Fault;

        internal static string StageName(int stage) => stage == 0 ? "vertex" : "fragment";

        TranslatedStage Translate(SwitchProgram p)
        {
            object r;
            lock (translated)
                if (translated.TryGetValue(p, out r)) return r as TranslatedStage ?? throw Bad((string)r);
            try
            {
                var fault = Fault?.Invoke(shaderName, p);
                if (fault != null) throw new NotSupportedException("translator: " + fault);
                r = StageTranslator.Translate(p);
            }
            catch (Exception e) { r = $"{StageName(p.Stage)} stage (blob {p.BlobIndex}) does not translate: {e.Message}"; }
            lock (translated) translated[p] = r;      // (a failure too: every variant that uses the program fails the same way)
            return r as TranslatedStage ?? throw Bad((string)r);
        }

        sealed class Buffer
        {
            public string Name;
            public int Binding, Mask, Size;
            public CbLayout Layout;
            public List<CbVariable> Extra = new List<CbVariable>();
            public HashSet<string> Removed = new HashSet<string>(StringComparer.Ordinal);   // variables moved to another buffer
        }

        internal static ulong Fnv(string s)   // 64-bit, so two layouts across the game and its mods do not share a name
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }

        public BuiltProgram Build(SwitchProgram vs, SwitchProgram fs, IReadOnlyCollection<string> keywords)
        {
            if (vs.UavCount != 0 || fs.UavCount != 0) throw Bad("UAVs");
            if (vs.Samplers.Count != 0 || fs.Samplers.Count != 0) throw Bad("inline sampler states");
            var tv = Translate(vs);
            var tf = Translate(fs);

            // constant buffers: fragment first, then vertex; one binding per name in set 1
            var buffers = new List<Buffer>();
            var stageSlots = new[] { new Dictionary<int, Buffer>(), new Dictionary<int, Buffer>() };
            foreach (var (prog, stage) in new[] { (fs, 1), (vs, 0) })
                foreach (var kv in prog.BufferBindings.OrderBy(x => x.Value))
                {
                    var layout = prog.Buffers.FirstOrDefault(b => b.Name == kv.Key) ?? throw Bad("binding without layout " + kv.Key);
                    string name = kv.Key;   // ($Globals: PGlobals / VGlobals in the Switch programs; renamed by layout below)
                    var buf = buffers.FirstOrDefault(b => b.Name == name);
                    if (buf != null && buf.Size != layout.Size) throw Bad($"buffer {name} has two sizes");
                    if (buf == null) buffers.Add(buf = new Buffer { Name = name, Binding = buffers.Count, Size = layout.Size, Layout = layout });
                    else if (buf.Layout.Key != layout.Key) buf.Layout = Merge(buf.Layout, layout);
                    buf.Mask |= 1 << stage;
                    stageSlots[stage][kv.Value + SlotBase] = buf;
                }

            // textures: fragment first (by index), then vertex; one binding per name in set 0
            var textures = new List<(string Name, int Binding, int Mask, TextureSlot Slot)>();
            var stageTextures = new[] { new StageBindings(), new StageBindings() };
            var contexts = new[] { new StageEditContext { ShaderName = shaderName, Keywords = keywords, Channels = vs.Channels },
                                   new StageEditContext { ShaderName = shaderName, Keywords = keywords } };
            foreach (var (t, stage) in new[] { (tf, 1), (tv, 0) })
                foreach (var kv in t.TextureByBinding.OrderBy(x => x.Value.Index))
                {
                    string name = edits.TextureName(kv.Value.Name);
                    int i = textures.FindIndex(x => x.Name == name);
                    if (i < 0) { textures.Add((name, textures.Count, 1 << stage, kv.Value)); i = textures.Count - 1; }
                    else
                    {
                        if (textures[i].Slot.Dim != kv.Value.Dim) throw Bad("texture " + name + " with two shapes");
                        textures[i] = (name, textures[i].Binding, textures[i].Mask | 1 << stage, textures[i].Slot);
                    }
                    stageTextures[stage].Textures[kv.Key] = textures[i].Binding;
                    var decl = System.Text.RegularExpressions.Regex.Match(t.Glsl,
                        @"layout \(binding = " + kv.Key + @", set = 2\) uniform (sampler\w+) ((?:vp|fp)_t_\w+);");
                    if (!decl.Success) continue;
                    // one Unity name, two translator variables in one stage: they share one set-0 binding, so the declared types
                    // must agree; and the URP edits (shadow wrap, grab flip) follow one variable per name
                    if (contexts[stage].TextureVariables.TryGetValue(name, out var other) && other != decl.Groups[2].Value)
                    {
                        var otherType = System.Text.RegularExpressions.Regex.Match(t.Glsl, @"uniform (sampler\w+) " + other + ";").Groups[1].Value;
                        if (otherType != decl.Groups[1].Value) throw Bad("texture " + name + " as both " + otherType + " and " + decl.Groups[1].Value);
                        if (name == UrpRules.ScreenShadow || name == UrpRules.ScreenGrab) throw Bad("texture " + name + " in two variables");
                    }
                    contexts[stage].TextureVariables[name] = decl.Groups[2].Value;
                }

            // storage buffers (read-only structured buffers, e.g. particle instance data): set 0 after the textures
            var storage = new List<(string Name, int Binding, int Mask)>();
            foreach (var (t, stage) in new[] { (tf, 1), (tv, 0) })
                foreach (var kv in t.StorageByBinding.OrderBy(x => x.Key))
                {
                    int i = storage.FindIndex(x => x.Name == kv.Value);
                    if (i < 0) { storage.Add((kv.Value, textures.Count + storage.Count, 1 << stage)); i = storage.Count - 1; }
                    else storage[i] = (storage[i].Name, storage[i].Binding, storage[i].Mask | 1 << stage);
                    stageTextures[stage].Storage[kv.Key] = storage[i].Binding;
                }

            // GLSL: bindings, then the per-shader edits (which may add $Globals variables)
            var glsl = new string[2];
            foreach (var (t, stage) in new[] { (tv, 0), (tf, 1) })
            {
                var sb = stageTextures[stage];
                foreach (var kv in stageSlots[stage]) sb.Buffers[kv.Key] = (kv.Value.Binding, (kv.Value.Size + 15) / 16);
                var reads = GlslRewriter.ConstantReads(t.Glsl);
                foreach (var r in reads) if (r.Key != GlslRewriter.HandleSlot && !sb.Buffers.ContainsKey(r.Key)) throw Bad($"{StageName(stage)} stage reads c{r.Key}, which no Unity buffer names");
                string text = GlslRewriter.Rewrite(t.Glsl, stage == 0, sb);
                text = MoveBaseInstance(text, buffers, stageSlots[stage], stage);
                var ctx = contexts[stage];
                int st = stage;
                var grown = new Dictionary<int, Buffer>();
                ctx.FindGlobal = name => FindGlobal(stageSlots[st], name, st);
                ctx.AddGlobal = (name, dim) => AddGlobal(buffers, stageSlots[st], grown, name, dim, st);
                ctx.AddStorage = name =>
                {
                    int i = storage.FindIndex(x => x.Name == name);
                    if (i < 0) { storage.Add((name, textures.Count + storage.Count, 1 << st)); return storage[storage.Count - 1].Binding; }
                    storage[i] = (storage[i].Name, storage[i].Binding, storage[i].Mask | 1 << st);
                    return storage[i].Binding;
                };
                glsl[stage] = Declare(edits.Glsl(text, stage == 0, ctx), grown, st);
            }

            // $Globals buffers are named by their final layout, as Unity's compiler does ("PGlobals" + layout hash): the Switch
            // programs call every one plain PGlobals / VGlobals, and Unity's player keys constant buffers by name, so equal
            // names with different layouts must not reach it.
            foreach (var b in buffers)
            {
                string kind = b.Name.StartsWith("VGlobals", StringComparison.Ordinal) ? "VGlobals"
                            : b.Name.StartsWith("PGlobals", StringComparison.Ordinal) ? "PGlobals" : null;
                if (kind == null) continue;
                var key = new StringBuilder().Append(b.Size);
                foreach (var v in b.Layout.Variables.Concat(b.Extra).Where(x => !b.Removed.Contains(x.Name)).OrderBy(x => x.Name, StringComparer.Ordinal))
                    key.Append('|').Append(v.Name).Append(',').Append(v.Offset).Append(',').Append(v.ArraySize).Append(',').Append(v.Type).Append(',').Append(v.Dim).Append(',').Append(v.Matrix);
                foreach (var st in b.Layout.Structs.OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    key.Append("|struct ").Append(st.Name).Append(',').Append(st.Offset).Append(',').Append(st.ArraySize).Append(',').Append(st.StructSize);
                    foreach (var v in st.Members.OrderBy(x => x.Name, StringComparer.Ordinal))
                        key.Append(';').Append(v.Name).Append(',').Append(v.Offset).Append(',').Append(v.ArraySize).Append(',').Append(v.Type).Append(',').Append(v.Dim).Append(',').Append(v.Matrix);
                }
                b.Name = kind + Fnv(key.ToString()).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (buffers.Select(b => b.Name).Distinct(StringComparer.Ordinal).Count() != buffers.Count) throw Bad("two constant buffers with one name");

            // parameters
            var parameters = new Unity7Parameters();
            foreach (var b in buffers.OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                var pb = new ParameterBuffer { Name = b.Name, ByteSize = (uint)b.Size };
                foreach (var v in b.Layout.Variables.Concat(b.Extra).Where(x => !b.Removed.Contains(x.Name)).OrderBy(x => x.Name, StringComparer.Ordinal))
                    (v.Matrix ? pb.Matrices : pb.Vectors).Add(Var(v));
                foreach (var s in b.Layout.Structs.OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    var ps = new ParameterStruct { Name = s.Name, Offset = (uint)s.Offset, ArraySize = (uint)s.ArraySize, ByteSize = (uint)s.StructSize };
                    foreach (var v in s.Members.OrderBy(x => x.Name, StringComparer.Ordinal)) (v.Matrix ? ps.Matrices : ps.Vectors).Add(Var(v));
                    pb.Structs.Add(ps);
                }
                parameters.ConstantBuffers.Add(pb);
                parameters.ConstantBindings.Add(new ParameterConstantBinding
                {
                    Name = b.Name, Binding = new ResourceBinding { Encoded = 0x00010001u | (uint)b.Mask << 8, Slot = (uint)b.Binding },
                });
            }
            foreach (var t in textures.OrderBy(x => x.Name, StringComparer.Ordinal))
                parameters.Textures.Add(new ParameterTexture
                {
                    Name = t.Name, Flags = (uint)(t.Slot.Dim << 1 | (t.Slot.Multisampled ? 1 : 0)),
                    Binding = new ResourceBinding { Encoded = 0x30010000u | (uint)t.Mask << 8, Slot = (uint)t.Binding },
                    SamplerBinding = new ResourceBinding { Encoded = 0x90000000u, Slot = 0xFFFFFFFFu },
                });
            foreach (var t in storage.OrderBy(x => x.Name, StringComparer.Ordinal))
                parameters.StorageBindings.Add(new ParameterStorageBinding
                {
                    Name = t.Name, ArraySize = 1,
                    Binding = new ResourceBinding { Encoded = 0x10010000u | (uint)t.Mask << 8, Slot = (uint)t.Binding },
                });
            byte[] paramBytes = parameters.Write();

            var channels = vs.Channels.Select(c => (c.Source, 13 + c.Target)).ToList();
            return Assemble(compiler(), shaderName, glsl[0], glsl[1], paramBytes, channels, vs.SourceMap, keywords);
        }

        /// <summary>Compiles a vertex/fragment GLSL pair and packs it as a Unity 7 Vulkan program (channels: Unity vertex channel,
        /// Unity target 13 + location).</summary>
        public static BuiltProgram Assemble(GlslCompiler gc, string name, string vertex, string fragment, byte[] paramBytes,
            IEnumerable<(int Source, int Target)> channels, int sourceMap, IEnumerable<string> keywords)
        {
            var spirv = new byte[2][];
            var glsl = new[] { ShaderTarget.Metal ? MetalPrograms.Unflipped(vertex) : vertex, fragment };
            for (int stage = 0; stage < 2; stage++)
            {
                try { spirv[stage] = gc.Compile(glsl[stage], stage == 0 ? GlslStage.Vertex : GlslStage.Fragment, name).CopyBytes(); }
                catch (GlslCompilationException e)
                {
                    var dump = Environment.GetEnvironmentVariable("LUSTRE_SHADER_FAILED_DIR");   // developer: keep the failing source
                    if (!string.IsNullOrEmpty(dump))
                    {
                        Directory.CreateDirectory(dump);
                        var file = new string(name.Select(ch => Array.IndexOf(Path.GetInvalidFileNameChars(), ch) >= 0 || ch == ':' || ch == '\\' ? '_' : ch).ToArray());
                        File.WriteAllText(Path.Combine(dump, $"{file}_{stage}_{glsl[stage].GetHashCode():x8}.glsl"), glsl[stage]);
                    }
                    throw Bad($"{StageName(stage)} stage does not compile: {First(e.Diagnostics ?? e.Message)}");
                }
            }
            if (ShaderTarget.Metal) return MetalPrograms.Assemble(spirv[0], spirv[1], paramBytes, channels, sourceMap, keywords);
            var program = new Unity7Program { FlagsWithVersion = 0x02000060u | (Ops(spirv[1]).Contains(252) ? 1u : 0u), Control = 1, SourceMap = (uint)sourceMap };
            program.Keywords.AddRange(keywords);
            foreach (var c in channels) program.Channels.Add(new VertexChannel { Source = (uint)c.Source, Target = (uint)c.Target });
            for (int stage = 0; stage < 2; stage++)
            {
                var ops = Ops(spirv[stage]);
                uint metadata = (ops.Contains(203) ? 1u : 0u) | (Extensions(spirv[stage]).Contains("SPV_KHR_non_semantic_info") ? 2u : 0u);
                program.StageMetadata[stage] = metadata;
                program.Stages[stage].Code = Smolv.Encode(spirv[stage]);
                using (var h = SHA256.Create())
                {
                    var m = new MemoryStream();
                    using (var w = new BinaryWriter(m, Encoding.UTF8, true))
                    {
                        w.Write("Lustre.ShaderConvert.CacheKey.V1"); w.Write(stage); w.Write(metadata);
                        w.Write(spirv[stage].Length); w.Write(spirv[stage]); w.Write(paramBytes.Length); w.Write(paramBytes);
                    }
                    program.Stages[stage].CacheKey = h.ComputeHash(m.ToArray()).Take(16).ToArray();
                }
            }
            program.StageOrder.Add(1); program.StageOrder.Add(0);
            return new BuiltProgram { Keywords = keywords.ToArray(), Program = program.Write(), Parameters = paramBytes };
        }

        static string First(string diagnostics)
        {
            var all = (diagnostics ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var errors = all.Where(l => l.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0).Take(3).ToList();
            return string.Join(" | ", errors.Count > 0 ? errors : all.Take(3));
        }

        static ParameterVariable Var(CbVariable v) => new ParameterVariable
        {
            Name = v.Name, Offset = (uint)v.Offset, ArraySize = (uint)v.ArraySize, Shape = (uint)(v.Type << 16 | v.Dim),
        };

        static CbLayout Merge(CbLayout a, CbLayout b)
        {
            var r = new CbLayout { Name = a.Name, Size = a.Size };
            r.Variables.AddRange(a.Variables);
            MergeVariables(r.Variables, b.Variables, a.Name);
            // each stage's reflection lists the members it uses: a struct both name gets the members of both
            r.Structs.AddRange(a.Structs);
            foreach (var s in b.Structs)
            {
                int i = r.Structs.FindIndex(x => x.Name == s.Name);
                if (i < 0) { r.Structs.Add(s); continue; }
                var have = r.Structs[i];
                var merged = new CbStruct { Name = have.Name, Offset = have.Offset, ArraySize = have.ArraySize, StructSize = have.StructSize };
                merged.Members.AddRange(have.Members);
                MergeVariables(merged.Members, s.Members, a.Name + "." + s.Name);
                merged.Members.Sort((x, y) => x.Offset.CompareTo(y.Offset));
                r.Structs[i] = merged;
            }
            r.Variables.Sort((x, y) => x.Offset.CompareTo(y.Offset));
            return r;
        }

        /// <summary>Adds b's variables to list (a's); one name at two places stops the conversion; of two array sizes the
        /// larger is kept (a copy: the stages' own layouts stay as they are).</summary>
        static void MergeVariables(List<CbVariable> list, List<CbVariable> b, string where)
        {
            foreach (var v in b)
            {
                int i = list.FindIndex(x => x.Name == v.Name);
                if (i < 0) { list.Add(v); continue; }
                var same = list[i];
                if (same.Offset != v.Offset || same.Dim != v.Dim || same.Matrix != v.Matrix) throw Bad("buffer " + where + " places " + v.Name + " twice");
                if (v.ArraySize > same.ArraySize)
                    list[i] = new CbVariable { Name = same.Name, Offset = same.Offset, ArraySize = v.ArraySize, Type = same.Type, Dim = same.Dim, Matrix = same.Matrix };
            }
        }

        static (string, int)? FindGlobal(Dictionary<int, Buffer> slots, string name, int stage)
        {
            foreach (var kv in slots)
            {
                if (!kv.Value.Name.StartsWith(stage == 0 ? "VGlobals" : "PGlobals", StringComparison.Ordinal)) continue;
                var v = kv.Value.Layout.Variables.Concat(kv.Value.Extra).FirstOrDefault(x => x.Name == name);
                if (v != null) return ($"{(stage == 0 ? "vp" : "fp")}_c{kv.Key}.data[{v.Offset / 16}]", v.Offset % 16 / 4);
            }
            return null;
        }

        /// <summary>Appends a float vector (dim 1..4, own 16-byte row) to the stage's $Globals, creating the buffer if the stage has none.
        /// The GLSL declarations follow in Declare once the edits are done.</summary>
        static string AddGlobal(List<Buffer> buffers, Dictionary<int, Buffer> slots, Dictionary<int, Buffer> grown, string name, int dim, int stage)
        {
            string prefix = stage == 0 ? "vp" : "fp", kind = stage == 0 ? "VGlobals" : "PGlobals";
            var found = FindGlobal(slots, name, stage);
            // an existing variable not at a row start: a swizzle whose .x is its first component
            if (found != null) return found.Value.Item2 == 0 ? found.Value.Item1 : found.Value.Item1 + "." + "xyzwxyz".Substring(found.Value.Item2, 4);
            var kv = slots.FirstOrDefault(x => x.Value.Name.StartsWith(kind, StringComparison.Ordinal));
            Buffer buf = kv.Value;
            int slot = kv.Key;
            if (buf == null)
            {
                slot = Enumerable.Range(SlotBase, 14).First(s => !slots.ContainsKey(s));
                buf = new Buffer { Name = kind + "Lustre", Binding = buffers.Count, Size = 0, Mask = 1 << stage, Layout = new CbLayout { Name = "$Globals" } };
                buffers.Add(buf);
                slots[slot] = buf;
            }
            int offset = (buf.Size + 15) / 16 * 16;
            buf.Extra.Add(new CbVariable { Name = name, Offset = offset, Type = 0, Dim = dim });
            buf.Size = offset + 16;
            grown[slot] = buf;
            return $"{prefix}_c{slot}.data[{offset / 16}]";
        }

        public const string DrawCallBuffer = "UnityDrawCallInfo", BaseInstance = "unity_BaseInstanceID";

        /// <summary>The Switch programs read unity_BaseInstanceID from $Globals; Unity's Vulkan player sets it per draw only in its
        /// UnityDrawCallInfo buffer (draws start at instance 0, the shader adds the base), so the read moves to that buffer.</summary>
        static string MoveBaseInstance(string glsl, List<Buffer> buffers, Dictionary<int, Buffer> slots, int stage)
        {
            var found = FindGlobal(slots, BaseInstance, stage);
            if (found == null) return glsl;
            string member = found.Value.Item1 + "." + "xyzw"[found.Value.Item2];
            string read = "floatBitsToInt(" + member + ")";
            int n = 0, at = 0;
            while ((at = glsl.IndexOf(read, at, StringComparison.Ordinal)) >= 0) { n++; at += read.Length; }
            glsl = glsl.Replace(read, "unity_DrawCallInfo." + BaseInstance);
            for (at = 0; (at = glsl.IndexOf(member, at, StringComparison.Ordinal)) >= 0; at += member.Length)
            {
                int end = at + member.Length;
                if (end >= glsl.Length || !(char.IsLetterOrDigit(glsl[end]) || glsl[end] == '_')) throw Bad(BaseInstance + " read other than as an int");
            }
            if (n == 0) return glsl;
            foreach (var b in slots.Values)
                if (b.Name.StartsWith(stage == 0 ? "VGlobals" : "PGlobals", StringComparison.Ordinal)) b.Removed.Add(BaseInstance);
            var dc = buffers.FirstOrDefault(b => b.Name == DrawCallBuffer);
            if (dc == null)
            {
                var layout = new CbLayout { Name = DrawCallBuffer, Size = 8 };
                layout.Variables.Add(new CbVariable { Name = BaseInstance, Offset = 0, Type = 1, Dim = 1 });
                buffers.Add(dc = new Buffer { Name = DrawCallBuffer, Binding = buffers.Count, Size = 8, Layout = layout });
            }
            dc.Mask |= 1 << stage;
            return glsl.Insert(FirstFunction(glsl), $"\nlayout (set = 1, binding = {dc.Binding}, std140) uniform {DrawCallBuffer}\n{{\n    int {BaseInstance};\n    int unity_InstanceCount;\n}} unity_DrawCallInfo;\n");
        }

        // a function definition at the start of a line: "<type> <name>(...)" then "{" on the next line (Ryujinx's layout)
        static readonly System.Text.RegularExpressions.Regex FunctionStart = new System.Text.RegularExpressions.Regex(
            @"\n(?:precise\s+)?[A-Za-z_]\w*\s+[A-Za-z_]\w*\([^;{}]*\)\s*\n\{", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Where a new global declaration goes: before the first function (helpers come before main and may read it).</summary>
        static int FirstFunction(string glsl)
        {
            var m = FunctionStart.Match(glsl);
            if (!m.Success) throw Bad("no function to declare a buffer before");
            return m.Index;
        }

        static string Declare(string glsl, Dictionary<int, Buffer> grown, int stage)
        {
            string prefix = stage == 0 ? "vp" : "fp";
            foreach (var kv in grown)
            {
                int vectors = kv.Value.Size / 16, n = 0;
                glsl = System.Text.RegularExpressions.Regex.Replace(glsl, $@"(uniform _{prefix}_c{kv.Key}\n\{{\n    precise vec4 data\[)(\d+)(\];)",
                    m => { n++; return m.Groups[1].Value + vectors + m.Groups[3].Value; });
                if (n == 0)
                {
                    glsl = glsl.Insert(FirstFunction(glsl), $"\nlayout (set = 1, binding = {kv.Value.Binding}, std140) uniform _{prefix}_c{kv.Key}\n{{\n    precise vec4 data[{vectors}];\n}} {prefix}_c{kv.Key};\n");
                }
            }
            return glsl;
        }

        internal static HashSet<uint> Ops(byte[] spv)
        {
            var s = new HashSet<uint>();
            for (int p = 20; p + 4 <= spv.Length;) { uint w = BitConverter.ToUInt32(spv, p); s.Add(w & 0xffff); p += Math.Max(1, (int)(w >> 16)) * 4; }
            return s;
        }

        static HashSet<string> Extensions(byte[] spv)
        {
            var s = new HashSet<string>();
            for (int p = 20; p + 4 <= spv.Length;)
            {
                uint w = BitConverter.ToUInt32(spv, p); int n = Math.Max(1, (int)(w >> 16));
                if ((w & 0xffff) == 10) s.Add(Encoding.UTF8.GetString(spv, p + 4, (n - 1) * 4).TrimEnd('\0'));
                p += n * 4;
            }
            return s;
        }
    }
}
