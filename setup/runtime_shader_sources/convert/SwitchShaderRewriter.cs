// Lustre in-player shader converter: converts every Switch Shader object of a serialized file to Unity 7 Vulkan programs
// (the IShaderRewriter the bundle converter calls). Owned code.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lustre.ShaderCompiler;
using PcConvert;

namespace Lustre.ShaderConvert
{
    public sealed partial class SwitchShaderRewriter : IShaderRewriter, IDisposable
    {
        /// <summary>Mod imports: what does not convert is left out and listed in Failures, and the rest converts. A stage program
        /// that fails costs the variants that use it (Unity then draws the nearest variant); a pass with none left, and every pass
        /// of a shader that fails as a whole, stays in place with no programs (pass indices are kept for Blit / SetPass). Off
        /// (the default) for the game itself: there every failure is a converter bug and fails the bundle.</summary>
        public bool LeaveOutFailures { get; set; }
        readonly ConcurrentQueue<string> failures = new ConcurrentQueue<string>();
        /// <summary>In LeaveOutFailures mode, one line per shader pass, stage and reason that cost variants: bundle, shader, pass,
        /// stage, reason, the stage programs hit and how many variants were left out.</summary>
        public IReadOnlyList<string> Failures => failures.ToArray();
        /// <summary>Mod imports: the converted game's AssetAssistant folder. A mod shader that fails as a whole or loses a pass is
        /// replaced by the game's converted shader of the same name in the bundle of the same path, when there is one.</summary>
        public string BaseData { get; set; }
        readonly ConcurrentDictionary<string, Dictionary<string, Dictionary<string, object>>> baseShaders =
            new ConcurrentDictionary<string, Dictionary<string, Dictionary<string, object>>>(StringComparer.Ordinal);

        /// <summary>The game's converted Shader object of this name in BaseData/container, or null. Its references to other
        /// objects (dependencies, non-modifiable textures) point into the game's file: the mod shader's own (mine, its source
        /// value) take their place.</summary>
        Dictionary<string, object> BaseShader(string container, string name, Dictionary<string, object> mine)
        {
            if (string.IsNullOrEmpty(BaseData) || string.IsNullOrEmpty(container)) return null;
            var byName = baseShaders.GetOrAdd(container, c =>
            {
                var d = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
                var path = System.IO.Path.Combine(BaseData, c.Replace('/', System.IO.Path.DirectorySeparatorChar));
                if (!PackFiles.Exists(path)) return d;                 // (the game is one data file)
                try
                {
                    foreach (var e in UnityFs.Read(PackFiles.ReadAllBytes(path)).Entries)
                    {
                        if (e.IsStream || !SerializedFile.LooksSerialized(e.Data)) continue;
                        foreach (var o in SerializedFile.Read(e.Data, e.Name).TableOrder.Where(o => o.ClassId == 48))
                        {
                            if (o.Type.OldTypeHash == null || !o.Type.OldTypeHash.SequenceEqual(Unity7ShaderWriter.TypeHash)) continue;
                            var v = TypeValue.ReadObject(o);
                            if ((v["m_ParsedForm"] as Dictionary<string, object>)?["m_Name"] is string n && !d.ContainsKey(n)) d[n] = v;
                        }
                    }
                }
                catch (Exception) { d.Clear(); }      // (an unreadable game bundle: no substitute, the fallback draws)
                return d;
            });
            if (!byName.TryGetValue(name, out var game)) return null;
            var copy = new Dictionary<string, object>(game);
            foreach (var field in new[] { "m_Dependencies", "m_NonModifiableTextures" })
                if (copy.ContainsKey(field))
                    copy[field] = Unity7ShaderWriter.Conform(mine != null && mine.TryGetValue(field, out var own) ? own : null, Unity7ShaderWriter.Tree.Child(field));
            return copy;
        }

        /// <summary>Tests only (tools/shader_convert faulttest): (shader name, stage program): a reason to fail it.</summary>
        internal Func<string, SwitchProgram, string> Fault;

        readonly ThreadLocal<GlslCompiler> compilers = new ThreadLocal<GlslCompiler>(() => new GlslCompiler(), true);
        readonly int workers;
        public SwitchShaderRewriter(int workers = 0) { this.workers = workers > 0 ? workers : Math.Max(1, Environment.ProcessorCount - 2); }

        public int Apply(SerializedFile file, string container, Dictionary<string, int> stats)
        {
            var shaders = file.TableOrder.Where(o => o.ClassId == 48).ToList();
            if (shaders.Count == 0) return 0;
            int converted = 0;
            foreach (var o in shaders)
            {
                var failed = LeaveOutFailures ? new List<string>() : null;
                SwitchShader s;
                Dictionary<string, object> r = null;
                int programs;
                try { s = SwitchShader.Read(o); }
                catch (Exception e) when (failed != null)
                {
                    // the shader does not read (a malformed program table): only the game's converted shader can stand in
                    var v = TypeValue.ReadObject(o);
                    string name = (v["m_ParsedForm"] as Dictionary<string, object>)?["m_Name"] as string;
                    r = name == null ? null : BaseShader(container, name, v);
                    if (r == null) throw;
                    s = null;
                    failed.Add($"{container}: {name}: {e.GetType().Name}: {e.Message}");
                    failed.Add($"{container}: {name}: drawn with the game's converted {name} ({container})");
                }
                if (s != null) r = Convert(s, container, out programs, failed);
                else programs = 0;
                o.Data = TypeValue.WriteObject(r, Unity7ShaderWriter.Tree, file.BigEndianData);
                if (failed?.Count > 0)
                {
                    foreach (var f in failed) failures.Enqueue(f);
                    Stats.Add(stats, "shader_failures");          // (shaders with a part left out)
                }
                Stats.Add(stats, "shaders_converted");
                Stats.Add(stats, "shader_programs", programs);
                converted++;
            }
            int ti = shaders[0].TypeIndex;
            if (shaders.Any(o => o.TypeIndex != ti)) throw new ConvertException($"{container}: Shader objects under more than one type entry");
            var st = file.Types[ti];
            st.Tree = Unity7ShaderWriter.Tree;
            st.OldTypeHash = Unity7ShaderWriter.TypeHash;
            st.TypeDependencies = Array.Empty<int>();
            return converted;
        }

        public Dictionary<string, object> Convert(SwitchShader s, out int programs) => Convert(s, null, out programs, null);

        /// <summary>failed: null converts strictly; a list takes the failure lines of the parts left out. A shader that fails
        /// as a whole or loses every program of a pass is replaced by the game's converted shader of its name (BaseData), else
        /// such passes get the plain URP fallback (FallbackPass); a pass that keeps no programs is the last resort.</summary>
        internal Dictionary<string, object> Convert(SwitchShader s, string container, out int programs, List<string> failed)
        {
            var rules = new UrpRules(s.Name, () => compilers.Value);
            var builder = new ProgramBuilder(s.Name, rules, () => compilers.Value) { Fault = Fault };
            string where = (container == null ? "" : container + ": ") + s.Name;
            var mine = failed == null ? null : new List<string>();
            var built = new Dictionary<SwitchPass, List<BuiltProgram>>();
            var lost = new List<SwitchPass>();
            List<BuiltProgram> Real(SwitchPass pass)
            {
                if (!built.TryGetValue(pass, out var b)) built[pass] = b = PassPrograms(pass, builder, rules, mine, lost);
                return b;
            }
            Unity7ShaderWriter.Result r = null;
            Exception whole = null;
            try { r = Unity7ShaderWriter.Write(s, Real, rules.Keyword, rules); }
            catch (Exception e) when (failed != null) { whole = e; }
            if (whole != null || lost.Count > 0)
            {
                if (whole != null) { mine.Clear(); mine.Add($": {whole.GetType().Name}: {whole.Message}"); }
                var game = BaseShader(container, s.Name, s.Value);
                if (game != null)
                {
                    mine.Add($": drawn with the game's converted {s.Name} ({container})");
                    failed.AddRange(mine.Select(m => where + m));
                    programs = 0;
                    return game;
                }
                var inputs = FallbackPass.For(s);
                var fallback = new List<string>();
                List<BuiltProgram> Fallback(SwitchPass pass)
                {
                    if (whole == null && !lost.Contains(pass)) return Real(pass);
                    bool lit = FallbackPass.IsLit(pass);
                    fallback.Add($"{pass.Index} ({pass.StateName}, {(lit ? "lit" : "unlit")})");
                    return new List<BuiltProgram> { FallbackPass.Program(inputs, lit, compilers.Value) };
                }
                try
                {
                    rules = new UrpRules(s.Name, () => compilers.Value);
                    r = Unity7ShaderWriter.Write(s, Fallback, rules.Keyword, rules);
                    mine.Add($": drawn with the plain URP fallback in pass{(fallback.Count > 1 ? "es" : "")} {string.Join(", ", fallback)}: {inputs}");
                }
                catch (Exception e)
                {
                    // the lost passes keep no programs, the others theirs; a shader that failed as a whole fails here
                    // again (its failure is not in the programs), and then fails its bundle like the game's own data would
                    if (whole != null) throw new ConvertException($"{where}: {whole.Message}; the URP fallback failed too: {e.Message}");
                    mine.Add($": the URP fallback failed too ({e.GetType().Name}: {e.Message}); pass{(lost.Count > 1 ? "es" : "")} {string.Join(", ", lost.Select(x => x.Index))} left without programs");
                    rules = new UrpRules(s.Name, () => compilers.Value);
                    r = Unity7ShaderWriter.Write(s, pass => lost.Contains(pass) ? new List<BuiltProgram>() : Real(pass), rules.Keyword, rules);
                }
            }
            if (mine != null) failed.AddRange(mine.Select(m => where + m));
            programs = r.Programs;
            return r.Value;
        }

        static string Key(IEnumerable<string> keywords) => string.Join(" ", keywords.OrderBy(k => k, StringComparer.Ordinal));

        /// <summary>The stage's program for a keyword set: the one with the most of the wanted keywords and none other (a stage's
        /// program lists only the keywords that change it); a program with keywords outside the set is never taken.</summary>
        static SwitchProgram Best(HashSet<string> wanted, List<(SwitchProgram Program, HashSet<string> Keywords)> list)
        {
            SwitchProgram best = null; int score = -1;
            foreach (var (p, have) in list)
            {
                if (!have.IsSubsetOf(wanted)) continue;
                if (have.Count > score) { score = have.Count; best = p; }
            }
            return best ?? throw new ConvertException("no program for keywords " + Key(wanted));
        }

        /// <summary>The variants no single program lists. A stage's program lists only the keywords that change it, so a
        /// vertex keyword and a fragment keyword can meet in a variant neither stage lists. Each union of a vertex and a fragment
        /// set counts if both are still the best match for it and it joins no two keywords of one multi_compile group: keywords
        /// one stage lists, each in some program, but no program lists together.</summary>
        public static List<HashSet<string>> Unions(List<HashSet<string>> vsets, List<HashSet<string>> fsets)
        {
            // a bit for each keyword, so that every test below is on whole words: the game's particle shader has 3,988 sets in each stage
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var k in vsets.Concat(fsets)) foreach (var x in k) if (!index.ContainsKey(x)) index.Add(x, index.Count);
            int n = index.Count, words = (n + 63) / 64;
            ulong[] Bits(HashSet<string> k)
            {
                var b = new ulong[words];
                foreach (var x in k) b[index[x] >> 6] |= 1UL << (index[x] & 63);
                return b;
            }
            bool Has(ulong[] b, int i) => (b[i >> 6] >> (i & 63) & 1) != 0;
            bool Inside(ulong[] a, ulong[] b)
            {
                for (int w = 0; w < words; w++) if ((a[w] & ~b[w]) != 0) return false;
                return true;
            }
            var vbits = vsets.Select(Bits).ToArray();
            var fbits = fsets.Select(Bits).ToArray();
            ulong[] vseen = new ulong[words], fseen = new ulong[words];
            foreach (var b in vbits) for (int w = 0; w < words; w++) vseen[w] |= b[w];
            foreach (var b in fbits) for (int w = 0; w < words; w++) fseen[w] |= b[w];
            // by keyword: those of the same stage that no program has together with it
            var group = new ulong[n][];
            for (int i = 0; i < n; i++)
            {
                var together = new ulong[words];
                foreach (var b in vbits.Concat(fbits)) if (Has(b, i)) for (int w = 0; w < words; w++) together[w] |= b[w];
                group[i] = new ulong[words];
                for (int w = 0; w < words; w++) group[i][w] = ((Has(vseen, i) ? vseen[w] : 0) | (Has(fseen, i) ? fseen[w] : 0)) & ~together[w];
            }
            bool Allowed(ulong[] u)
            {
                for (int i = 0; i < n; i++) if (Has(u, i)) for (int w = 0; w < words; w++) if ((group[i][w] & u[w]) != 0) return false;
                return true;
            }
            bool Larger(List<HashSet<string>> sets, ulong[][] bits, int than, ulong[] u)
            {
                for (int i = 0; i < bits.Length; i++) if (sets[i].Count > sets[than].Count && Inside(bits[i], u)) return true;
                return false;
            }
            var listed = new HashSet<string>(vsets.Concat(fsets).Select(Key), StringComparer.Ordinal);
            var result = new List<HashSet<string>>();
            var both = new ulong[words];
            for (int v = 0; v < vbits.Length; v++)
                for (int f = 0; f < fbits.Length; f++)
                {
                    if (Inside(fbits[f], vbits[v]) || Inside(vbits[v], fbits[f])) continue;
                    for (int w = 0; w < words; w++) both[w] = vbits[v][w] | fbits[f][w];
                    if (!Allowed(both) || Larger(vsets, vbits, v, both) || Larger(fsets, fbits, f, both)) continue;
                    var u = new HashSet<string>(vsets[v], StringComparer.Ordinal); u.UnionWith(fsets[f]);
                    if (listed.Add(Key(u))) result.Add(u);
                }
            return result;
        }

        /// <summary>The pass's programs; with failed (LeaveOutFailures) the variants that do not build are left out and
        /// reported (none left: the pass goes on the lost list).</summary>
        List<BuiltProgram> PassPrograms(SwitchPass pass, ProgramBuilder builder, UrpRules rules, List<string> failed, List<SwitchPass> lost)
        {
            if (pass.Vertex.Count == 0 || pass.Fragment.Count == 0)
            {
                const string none = "pass without vertex or fragment programs";
                if (failed == null) throw new ConvertException(none);
                failed.Add($" pass {pass.Index} ({pass.StateName}): {none}");
                lost.Add(pass);
                return new List<BuiltProgram>();
            }
            if (UiBlur.Is(builder.ShaderName)) return new List<BuiltProgram>();   // (our own programs, UrpRules.Expand)
            int vt = pass.Vertex.Max(p => p.Tier), ft = pass.Fragment.Max(p => p.Tier);   // (each stage's highest tier)
            var vs = pass.Vertex.Where(p => p.Tier == vt).ToList();
            var fs = pass.Fragment.Where(p => p.Tier == ft).ToList();
            var sets = new List<string[]>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> Set(SwitchProgram p) => new HashSet<string>(p.Keywords.Select(rules.Keyword), StringComparer.Ordinal);
            void Add(IEnumerable<string> k)
            {
                var a = k.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
                if (seen.Add(Key(a))) sets.Add(a);
            }
            foreach (var p in vs.Concat(fs)) Add(Set(p));
            // programs that differ only outside their keywords repeat a set: one of each is enough for the unions
            List<HashSet<string>> Unique(List<SwitchProgram> list) => list.Select(Set).GroupBy(Key, StringComparer.Ordinal).Select(g => g.First()).ToList();
            foreach (var u in Unions(Unique(vs), Unique(fs))) Add(u);
            List<(SwitchProgram, HashSet<string>)> Keys(List<SwitchProgram> list) => list.Select(p => (p, Set(p))).ToList();
            var vkeys = Keys(vs); var fkeys = Keys(fs);
            var built = new BuiltProgram[sets.Count];
            var errors = new string[sets.Count];
            Parallel.For(0, sets.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
            {
                try
                {
                    var want = new HashSet<string>(sets[i], StringComparer.Ordinal);
                    built[i] = builder.Build(Best(want, vkeys), Best(want, fkeys), sets[i]);
                }
                catch (Exception e) { errors[i] = $"{e.GetType().Name}: {e.Message}"; }
            });
            var bad = Enumerable.Range(0, sets.Count).Where(i => errors[i] != null).ToList();
            if (bad.Count == 0) return built.ToList();
            string where = $" pass {pass.Index} ({pass.StateName})";
            if (failed == null) throw new ConvertException($"{builder.ShaderName}{where}: {errors[bad[0]]}");
            // one line per stage and reason: the stage programs it hit are listed after it
            var blob = new System.Text.RegularExpressions.Regex(@" \(blob (\d+)\)");
            foreach (var g in bad.GroupBy(i => blob.Replace(errors[i], "")))
            {
                var blobs = g.Select(i => blob.Match(errors[i])).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).Distinct().OrderBy(b => b).ToList();
                string which = blobs.Count == 0 ? "" : "blob" + (blobs.Count > 1 ? "s " : " ") + string.Join(", ", blobs.Take(8)) + (blobs.Count > 8 ? $" and {blobs.Count - 8} more" : "") + "; ";
                failed.Add($"{where}: {g.Key} ({which}{g.Count()} of {sets.Count} variants left out, e.g. [{Key(sets[g.First()])}])");
            }
            var kept = built.Where(b => b != null).ToList();
            if (kept.Count == 0) lost.Add(pass);
            return kept;
        }

        public void Dispose()
        {
            foreach (var c in compilers.Values) c.Dispose();
            compilers.Dispose();
        }
    }
}
