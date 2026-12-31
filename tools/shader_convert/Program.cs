// Developer host for the in-player shader converter. Not shipped.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Lustre.ShaderConvert;
using PcConvert;

sealed class Hybrid : IShaderRewriter
{
    public ShaderPack Pack; public SwitchShaderRewriter Ours; public HashSet<string> Only;
    public int Apply(SerializedFile f, string container, Dictionary<string, int> stats)
    {
        var mine = new Dictionary<long, Dictionary<string, object>>();
        foreach (var o in f.TableOrder.Where(o => o.ClassId == 48))
        {
            var s = SwitchShader.Read(o);
            if (Only.Contains(s.Name)) { mine[o.PathId] = Ours.Convert(s, out _); Console.WriteLine("ours: " + s.Name); }
        }
        int n = Pack.Apply(f, container, stats);
        foreach (var kv in mine) f.Objects[kv.Key].Data = TypeValue.WriteObject(kv.Value, Unity7ShaderWriter.Tree, f.BigEndianData);
        return n;
    }
}

static class ShaderConvertDev
{
    static IEnumerable<SerializedFile> Files(string bundlePath)
    {
        var fs = UnityFs.Read(File.ReadAllBytes(bundlePath));
        foreach (var e in fs.Entries)
            if (!e.IsStream && SerializedFile.LooksSerialized(e.Data)) yield return SerializedFile.Read(e.Data, e.Name);
    }

    static string Safe(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));

    static int Glsl(string bundle, string outDir)
    {
        var jobs = new List<(string Shader, string Dir, string Tag, SwitchProgram Program)>();
        foreach (var f in Files(bundle))
            foreach (var o in f.Objects.Values.Where(o => o.ClassId == 48))
            {
                SwitchShader s;
                try { s = SwitchShader.Read(o); }
                catch (Exception e) { Console.WriteLine($"READ FAIL {o.PathId}: {e.Message}"); continue; }
                // one folder per shader object: its name made safe + a short hash of the file and path ID, so A/B and A_B (or
                // two shaders of one name) never write into the same folder
                var key = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(f.Name + "\n" + o.PathId + "\n" + s.Name));
                var dir = Safe(s.Name) + "_" + Convert.ToHexString(key, 0, 4).ToLowerInvariant();
                for (int si = 0; si < s.SubShaders.Count; si++)
                    foreach (var p in s.SubShaders[si])
                    {
                        int i = 0;
                        foreach (var vp in p.Vertex) jobs.Add((s.Name, dir, $"s{si}p{p.Index}_vs{i++}", vp));
                        i = 0;
                        foreach (var fp in p.Fragment) jobs.Add((s.Name, dir, $"s{si}p{p.Index}_fs{i++}", fp));
                    }
            }
        Console.WriteLine($"{jobs.Count} programs");
        var fails = new ConcurrentBag<string>();
        var msgs = new ConcurrentDictionary<string, int>();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 8 }, j =>
        {
            var dir = Path.Combine(outDir, j.Dir);
            Directory.CreateDirectory(dir);
            try
            {
                var t = StageTranslator.Translate(j.Program);
                File.WriteAllText(Path.Combine(dir, j.Tag + ".glsl"), t.Glsl);
                foreach (var m in t.Messages) msgs.AddOrUpdate(m.Length > 120 ? m.Substring(0, 120) : m, 1, (_, n) => n + 1);
            }
            catch (Exception e) { fails.Add($"{j.Shader} {j.Tag}: {e.GetType().Name}: {e.Message}"); }
        });
        foreach (var g in fails.GroupBy(x => x.Substring(x.IndexOf(": ") + 2)).OrderByDescending(g => g.Count()))
            Console.WriteLine($"FAIL x{g.Count()}: {g.Key}   e.g. {g.First().Split(':')[0]}");
        foreach (var m in msgs.OrderByDescending(m => m.Value).Take(20)) Console.WriteLine($"LOG x{m.Value}: {m.Key}");
        Console.WriteLine($"translated {jobs.Count - fails.Count}/{jobs.Count}");
        return fails.IsEmpty ? 0 : 1;
    }

    static string B(Lustre.Shaders.ResourceBinding b) => $"enc=0x{b.Encoded:x8} slot={b.Slot} extra={b.Extra}";
    static int Params(byte[] d)
    {
        var p = Lustre.Shaders.Unity7Parameters.Read(d);
        foreach (var c in p.ConstantBuffers)
        {
            Console.WriteLine($"CB {c.Name} size={c.ByteSize} vec={c.Vectors.Count} mat={c.Matrices.Count} struct={c.Structs.Count}");
            foreach (var v in c.Vectors.Concat(c.Matrices)) Console.WriteLine($"   {v.Name} off={v.Offset} type={v.Type} dim={v.Dimension} arr={v.ArraySize}");
        }
        foreach (var c in p.ConstantBindings) Console.WriteLine($"CBBIND {c.Name} {B(c.Binding)}");
        foreach (var t in p.Textures) Console.WriteLine($"TEX {t.Name} {B(t.Binding)} sampler[{B(t.SamplerBinding)}] flags={t.Flags}");
        foreach (var t in p.StorageBindings) Console.WriteLine($"SB {t.Name} {B(t.Binding)} arr={t.ArraySize}");
        foreach (var t in p.Samplers) Console.WriteLine($"SAMP state=0x{t.State:x} {B(t.Binding)}");
        Console.WriteLine($"UAV {p.Uavs.Count}");
        return 0;
    }
    // sbscan <dir of entries>: parameter blobs with storage buffers (one per distinct layout), and the programs' metadata
    static int SbScan(string dir)
    {
        var seen = new HashSet<string>();
        foreach (var f in Directory.GetFiles(dir).OrderBy(x => x))
        {
            var d = File.ReadAllBytes(f);
            Lustre.Shaders.Unity7Parameters p;
            try { p = Lustre.Shaders.Unity7Parameters.Read(d); } catch { continue; }
            if (p.StorageBindings.Count == 0) continue;
            var key = string.Join(";", p.StorageBindings.Select(t => $"{t.Name} {B(t.Binding)} arr={t.ArraySize}"));
            if (seen.Add(key)) { Console.WriteLine("== " + f); Params(d); }
        }
        return 0;
    }
    // reshade <first-start converted bundle> <dump (Switch) bundle> <out>: the converted bundle with only its Shader objects
    // replaced by ours (converted from the same path IDs of the dump bundle); everything else stays as the first start wrote it
    static int Reshade(string conv, string sw, string dst)
    {
        // the dump's shaders by (serialized file, path ID); a path ID alone is used only when no two files of the dump bundle
        // have a shader with it (then a converted file of another name still finds its shaders)
        var byFile = new Dictionary<(string, long), SwitchShader>();
        var byId = new Dictionary<long, SwitchShader>();
        var ambiguous = new HashSet<long>();
        foreach (var e in UnityFs.Read(File.ReadAllBytes(sw)).Entries)
        {
            if (e.IsStream) continue;
            var sf = SerializedFile.Read(e.Data, e.Name);
            foreach (var o in sf.TableOrder.Where(o => o.ClassId == 48))
            {
                var shader = SwitchShader.Read(o);
                byFile[(e.Name, o.PathId)] = shader;
                if (!byId.TryAdd(o.PathId, shader)) ambiguous.Add(o.PathId);
            }
        }
        foreach (var id in ambiguous) byId.Remove(id);
        var bundle = UnityFs.Read(File.ReadAllBytes(conv));
        int done = 0;
        // LUSTRE_FAULT=<shader>[@<fragment blob>]: mod mode with that shader's programs (or one fragment program) failing
        var fault = (Environment.GetEnvironmentVariable("LUSTRE_FAULT") ?? "").Split('@');
        var failed = fault[0].Length > 0 ? new List<string>() : null;
        // LUSTRE_BASE=<converted AssetAssistant>: with LUSTRE_FAULT, the game's converted shader of the name is the substitute
        string container = sw.Replace('\\', '/');
        int aa = container.LastIndexOf("/AssetAssistant/", StringComparison.Ordinal);
        container = aa < 0 ? Path.GetFileName(sw) : container.Substring(aa + "/AssetAssistant/".Length);
        using (var rw = new SwitchShaderRewriter { BaseData = Environment.GetEnvironmentVariable("LUSTRE_BASE"), Fault = failed == null ? null : (name, p) =>
                   name == fault[0] && (fault.Length == 1 || p.Stage == 1 && p.BlobIndex.ToString() == fault[1]) ? "injected fault" : null })
            foreach (var e in bundle.Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                var shaders = sf.TableOrder.Where(o => o.ClassId == 48).ToList();
                SwitchShader Dump(SerializedObject o) => byFile.TryGetValue((e.Name, o.PathId), out var x) || byId.TryGetValue(o.PathId, out x) ? x : null;
                // LUSTRE_RESHADE_ONLY=a,b / !a,!b: only (or all but) these shader names are replaced (bisecting on the GPU)
                var filter = (Environment.GetEnvironmentVariable("LUSTRE_RESHADE_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
                bool Wanted(string n) => filter.Length == 0 || (filter[0].StartsWith("!") ? !filter.Contains("!" + n) : filter.Contains(n));
                var ours = shaders.Where(o => Dump(o) != null && Wanted(ShaderPack.ShaderName(o))).ToList();
                if (ours.Count == 0) continue;
                foreach (var o in ours)
                {
                    o.Data = TypeValue.WriteObject(rw.Convert(Dump(o), container, out _, failed), Unity7ShaderWriter.Tree, sf.BigEndianData);
                    done++;
                }
                foreach (var o in shaders.Except(ours).Where(o => Dump(o) == null)) Console.WriteLine($"kept (not in the dump bundle): {ShaderPack.ShaderName(o)}");
                foreach (var ti in shaders.Select(o => o.TypeIndex).Distinct())
                {
                    var st = sf.Types[ti];
                    bool same = st.OldTypeHash != null && st.OldTypeHash.SequenceEqual(Unity7ShaderWriter.TypeHash);
                    if (!same && shaders.Any(o => o.TypeIndex == ti && !ours.Contains(o)))
                        throw new Exception("a kept shader shares a type entry whose tree differs from ours");
                    st.Tree = Unity7ShaderWriter.Tree; st.OldTypeHash = Unity7ShaderWriter.TypeHash; st.TypeDependencies = Array.Empty<int>();
                }
                e.Data = sf.Write();
            }
        File.WriteAllBytes(dst, bundle.Write());
        foreach (var f in failed ?? new List<string>()) Console.WriteLine("left out: " + f);
        Console.WriteLine($"reshaded {done} shaders");
        return 0;
    }
    static int Prog(byte[] d)
    {
        var p = Lustre.Shaders.Unity7Program.Read(d);
        Console.WriteLine($"stats={string.Join(",", p.Statistics)} kw={string.Join(" ", p.Keywords)} flags=0x{p.FlagsWithVersion:x} meta={string.Join(",", p.StageMetadata)} control={p.Control} order={string.Join(",", p.StageOrder)} srcmap=0x{p.SourceMap:x}");
        for (int i = 0; i < 6; i++) if (p.Stages[i].Code.Length > 0) Console.WriteLine($" stage{i} key={Convert.ToHexString(p.Stages[i].CacheKey)} smolv={p.Stages[i].Code.Length}");
        Console.WriteLine(" channels " + string.Join(" ", p.Channels.Select(c => $"{c.Source}->{c.Target}")));
        return 0;
    }

    static HashSet<uint> Ops(byte[] spv)
    {
        var s = new HashSet<uint>();
        for (int p = 20; p + 4 <= spv.Length;) { uint w = BitConverter.ToUInt32(spv, p); s.Add(w & 0xffff); p += Math.Max(1, (int)(w >> 16)) * 4; }
        return s;
    }
    static int OpScan(string dir)
    {
        var c = new Dictionary<string, int>();
        foreach (var f in Directory.GetFiles(dir))
        {
            var p = Lustre.Shaders.Unity7Program.Read(File.ReadAllBytes(f));
            var vs = Ops(Lustre.Shaders.Smolv.Decode(p.Stages[0].Code));
            var fs = p.Stages[1].Code.Length > 0 ? Ops(Lustre.Shaders.Smolv.Decode(p.Stages[1].Code)) : new HashSet<uint>();
            string k = $"flags=0x{p.FlagsWithVersion:x} kill={fs.Contains(252)} demote={fs.Contains(5380)} deriv={fs.Overlaps(new uint[]{207,208,209})} fragcoordish? half={vs.Contains(22)}";
            c[k] = c.TryGetValue(k, out var n) ? n + 1 : 1;
        }
        foreach (var kv in c.OrderBy(x => x.Key)) Console.WriteLine($"{kv.Value,6} {kv.Key}");
        return 0;
    }

    /// <summary>Feeds the product bundle converter a failing stage of one shader (SwitchShaderRewriter.Fault). Game mode must
    /// fail the bundle naming the shader and stage; mod mode (LeaveOutFailures) must convert it with only the variants of that
    /// program left out and report one line; with every program of the shader failing, draw it with the URP fallback, or with
    /// the game's converted shader of its name when the scratch folder (given) holds the converted bundle.</summary>
    static int FaultTest(string bundle, string shader, string scratch)
    {
        var src = File.ReadAllBytes(bundle);
        string container = Path.GetFileName(bundle);
        // the target: a top-tier fragment program that no other pass of the shader uses, in a normal pass with at least two
        // top-tier fragment programs, so failing it costs some of that pass's variants and not all (no name: the first shader
        // that has one)
        int? Target(SwitchShader x)
        {
            var passes = x.SubShaders.SelectMany(y => y).ToList();
            foreach (var p in passes.Where(p => p.Type == 0 && p.Vertex.Count > 0))
            {
                var top = p.Fragment.Where(q => q.Tier == p.Fragment.Max(r => r.Tier)).ToList();
                if (top.Count < 2) continue;
                foreach (var q in top)
                    if (passes.Count(o => o.Fragment.Any(r => r.BlobIndex == q.BlobIndex)) == 1) return q.BlobIndex;
            }
            return null;
        }
        var sh = Files(bundle).SelectMany(f => f.TableOrder.Where(o => o.ClassId == 48)).Select(o => SwitchShader.Read(o))
            .FirstOrDefault(x => (shader == null || x.Name == shader) && Target(x) != null)
            ?? throw new InvalidDataException("faulttest: no shader " + (shader ?? "") + " with a fragment program to fail in " + bundle);
        shader = sh.Name;
        int target = Target(sh).Value;
        Console.WriteLine($"faulttest: {shader}, fragment blob {target}");
        int fails = 0;
        void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
        (Dictionary<string, int> Stats, string Error, IReadOnlyList<string> Failures, byte[] Out) Run(bool mod, Func<string, SwitchProgram, string> fault, string baseData = null)
        {
            var stats = new Dictionary<string, int>();
            using (var rw = new SwitchShaderRewriter { LeaveOutFailures = mod, Fault = fault, BaseData = baseData })
            {
                try
                {
                    var outBytes = BundleConverter.ConvertBundle(src, container, new ConvertContext { Platform = 24, ShaderRewriter = rw }, stats);
                    return (stats, null, rw.Failures, outBytes);
                }
                catch (Exception e) { return (stats, e.Message, rw.Failures, null); }
            }
        }
        // the converted Shader object of this name in a converted bundle, as written
        byte[] ShaderBytes(byte[] converted, string name)
        {
            foreach (var e in UnityFs.Read(converted).Entries.Where(e => !e.IsStream && SerializedFile.LooksSerialized(e.Data)))
                foreach (var o in SerializedFile.Read(e.Data, e.Name).TableOrder.Where(o => o.ClassId == 48))
                {
                    var v = TypeValue.ReadObject(o);
                    if ((string)((Dictionary<string, object>)v["m_ParsedForm"])["m_Name"] == name) return o.Data;
                }
            return null;
        }
        int N(Dictionary<string, int> st, string k) => st.TryGetValue(k, out int v) ? v : 0;
        string One(string name, SwitchProgram p) => name == shader && p.Stage == 1 && p.BlobIndex == target ? "injected fault" : null;
        string All(string name, SwitchProgram p) => name == shader ? "injected fault" : null;
        int ProgramsOf(SwitchShader x, Func<string, SwitchProgram, string> fault)
        {
            using (var rw = new SwitchShaderRewriter { Fault = fault })
            {
                rw.Convert(x, "", out int n, fault == null ? null : new List<string>());
                return n;
            }
        }

        var clean = Run(false, null);
        Check(clean.Error == null && N(clean.Stats, "shader_failures") == 0, $"no fault: converts ({N(clean.Stats, "shaders_converted")} shaders, {N(clean.Stats, "shader_programs")} programs)");
        var game = Run(false, One);
        Check(game.Error != null && game.Error.Contains(shader) && game.Error.Contains("fragment stage") && game.Error.Contains("injected fault"),
            "game mode: the bundle fails naming the shader and stage: " + game.Error);
        Check(game.Failures.Count == 0, "game mode: nothing listed as left out");
        var mod = Run(true, One);
        Check(mod.Error == null, "mod mode: the bundle converts" + (mod.Error == null ? "" : ": " + mod.Error));
        Check(mod.Failures.Count == 1 && mod.Failures[0].StartsWith(container + ": " + shader + " pass ", StringComparison.Ordinal) &&
              mod.Failures[0].Contains("fragment stage does not translate") && mod.Failures[0].Contains("(blob " + target + "; "),
              "mod mode: one line names bundle, shader, pass, stage, program: " +
              string.Join(" | ", mod.Failures));
        Check(N(mod.Stats, "shader_failures") == 1, "mod mode: stats shader_failures = 1");
        var m = System.Text.RegularExpressions.Regex.Match(mod.Failures.FirstOrDefault() ?? "", @"; (\d+) of (\d+) variants left out");
        int left = m.Success ? int.Parse(m.Groups[1].Value) : -1;
        Check(left > 0 && N(mod.Stats, "shader_programs") == N(clean.Stats, "shader_programs") - left &&
              N(mod.Stats, "shaders_converted") == N(clean.Stats, "shaders_converted"),
            $"mod mode: only those {left} variants are left out ({N(mod.Stats, "shader_programs")} programs)");
        var whole = Run(true, All);
        int own = ProgramsOf(sh, null), rest = ProgramsOf(sh, All);   // (rest: the fallback's and the motion-vector passes' programs)
        Check(whole.Error == null && whole.Failures.Count > 0 && whole.Failures.All(f => f.StartsWith(container + ": " + shader + " ", StringComparison.Ordinal) || f.StartsWith(container + ": " + shader + ": ", StringComparison.Ordinal)),
            $"mod mode, every stage of the shader failing: converts, {whole.Failures.Count} lines, all for {shader}: " + string.Join(" | ", whole.Failures));
        Check(whole.Failures.Any(f => f.Contains(": drawn with the plain URP fallback in pass")), "mod mode, every stage failing, no game data: the URP fallback draws it");
        Check(N(whole.Stats, "shader_failures") == 1, "mod mode, every stage failing: stats shader_failures = 1 (one shader)");
        Check(rest > 0 && rest < own && N(whole.Stats, "shader_programs") == N(clean.Stats, "shader_programs") - own + rest &&
              N(whole.Stats, "shaders_converted") == N(clean.Stats, "shaders_converted"),
            $"mod mode, every stage failing: only {shader}'s programs change ({own} -> {rest}), the other shaders unchanged");
        if (clean.Out == null) Check(false, "the game's converted shader as the substitute: the clean conversion failed");
        else if (scratch == null) Console.WriteLine("SKIP the game's converted shader as the substitute (no scratch folder given)");
        else
        {
            // a folder of this run's own (never an existing one), removed again whatever happens
            var baseDir = Path.Combine(scratch, "faulttest_base_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(baseDir);
            try
            {
                File.WriteAllBytes(Path.Combine(baseDir, container), clean.Out);
                var sub = Run(true, All, baseDir);
                Check(sub.Error == null && sub.Failures.Any(f => f.Contains(": drawn with the game's converted " + shader)) && N(sub.Stats, "shader_failures") == 1,
                    "mod mode, every stage failing, game data given: the game's converted shader draws it: " + string.Join(" | ", sub.Failures.Where(f => !f.Contains("variants left out"))));
                var want = ShaderBytes(clean.Out, shader);
                var got = sub.Out == null ? null : ShaderBytes(sub.Out, shader);
                Check(want != null && got != null && want.AsSpan().SequenceEqual(got), "mod mode, game data given: the object is the game's converted one, with the mod's references");
            }
            finally { Directory.Delete(baseDir, true); }
        }
        Console.WriteLine(fails == 0 ? "faulttest: all passed" : $"faulttest: {fails} failed");
        return fails == 0 ? 0 : 1;
    }

    static int ConvertBundle(string src, string dst)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var stats = new Dictionary<string, int>();
        // LUSTRE_LEAVE_OUT=1: mod mode (SwitchShaderRewriter.LeaveOutFailures), what fails is left out and listed
        using (var rw = new SwitchShaderRewriter { LeaveOutFailures = Environment.GetEnvironmentVariable("LUSTRE_LEAVE_OUT") == "1" })
        {
            // developer bisection: LUSTRE_SHADER_PACK=<uDPR pack> + LUSTRE_SHADER_ONLY="a;b" converts only those, the rest from the pack
            IShaderRewriter w = rw;
            var packPath = Environment.GetEnvironmentVariable("LUSTRE_SHADER_PACK");
            if (!string.IsNullOrEmpty(packPath))
                w = new Hybrid { Pack = new ShaderPack(File.ReadAllBytes(packPath)), Ours = rw,
                    Only = new HashSet<string>((Environment.GetEnvironmentVariable("LUSTRE_SHADER_ONLY") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) };
            var outBytes = BundleConverter.ConvertBundle(File.ReadAllBytes(src), "Dpr/shaders", new ConvertContext { Platform = 24, ShaderRewriter = w }, stats,
                strictStreams: !rw.LeaveOutFailures);   // (as mod imports: mod tools leave replaced stream data behind)
            File.WriteAllBytes(dst, outBytes);
            foreach (var f in rw.Failures) Console.WriteLine("left out: " + f);
        }
        foreach (var kv in stats.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Key} {kv.Value}");
        Console.WriteLine($"{sw.Elapsed.TotalSeconds:F1} s");
        return 0;
    }

    static int Ls(string path)
    {
        var fs = UnityFs.Read(File.ReadAllBytes(path));
        Console.WriteLine($"UnityFS v{fs.Version} engine {fs.EngineVersion}");
        foreach (var e in fs.Entries)
        {
            Console.WriteLine($"entry {e.Name} {e.Data.Length}");
            if (e.IsStream || !SerializedFile.LooksSerialized(e.Data)) continue;
            var f = SerializedFile.Read(e.Data, e.Name);
            Console.WriteLine($"  format {f.Version} unity {f.UnityVersion} platform {f.TargetPlatform} externals {string.Join(",", f.Externals.Select(x => x.Path))}");
            foreach (var o in f.TableOrder)
            {
                string name = "";
                if (o.ClassId == 48) try { name = ShaderPack.ShaderName(o); } catch (Exception x) { name = "?" + x.Message; }
                Console.WriteLine($"  {o.PathId} class {o.ClassId} {o.Data.Length} {name}");
            }
        }
        return 0;
    }

    // flat <bundle|pack> <shader name> [pass index]: every field path = value (arrays shortened), for diffing two objects
    static int Flat(string path, string name, string onlyPass)
    {
        Dictionary<string, object> v = null;
        var bytes = File.ReadAllBytes(path);
        if (System.Text.Encoding.ASCII.GetString(bytes, 0, 8) == "UDPRSHP1")
        {
            var pack = new ShaderPack(bytes);
            var e = pack.Find("Dpr/shaders", name, out _);
            var tree = PackUtil.TreeOf(e.Nodes);
            v = (Dictionary<string, object>)TypeValue.Read(tree, new BinReader(pack.Raw(e)));
        }
        else
            foreach (var f in Files(path))
                foreach (var o in f.Objects.Values.Where(o => o.ClassId == 48))
                    if (ShaderPack.ShaderName(o) == name) v = TypeValue.ReadObject(o);
        if (v == null) { Console.WriteLine("not found"); return 1; }
        void Walk(string p, object x)
        {
            if (p.EndsWith("compressedBlob")) { Console.WriteLine($"{p} = <{((System.Collections.IList)x).Count} bytes>"); return; }
            switch (x)
            {
                case Dictionary<string, object> d: foreach (var kv in d) Walk(p + "/" + kv.Key, kv.Value); break;
                case object[] pair: Walk(p + "<0>", pair[0]); Walk(p + "<1>", pair[1]); break;
                case string s: Console.WriteLine($"{p} = \"{s}\""); break;
                case System.Collections.IList l:
                    if (l.Count > 0 && (l[0] is Dictionary<string, object> || l[0] is System.Collections.IList || l[0] is object[]))
                    {
                        Console.WriteLine($"{p} = [{l.Count}]");
                        for (int i = 0; i < (Environment.GetEnvironmentVariable("FLAT_ALL") != null ? l.Count : Math.Min(l.Count, 4)); i++) Walk($"{p}[{i}]", l[i]);
                    }
                    else Console.WriteLine($"{p} = [{l.Count}] {string.Join(",", l.Cast<object>().Take(12))}");
                    break;
                default: Console.WriteLine($"{p} = {x}"); break;
            }
        }
        Walk("", v);
        return 0;
    }

    // spv <bundle> <shader> <out dir>: every Vulkan entry of the shader: programs as <i>_vs.spv/<i>_fs.spv, parameter blobs as <i>.params
    static int Spv(string path, string name, string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Files(path))
            foreach (var o in f.Objects.Values.Where(o => o.ClassId == 48))
            {
                if (ShaderPack.ShaderName(o) != name) continue;
                var w = new Lustre.Shaders.ShaderObjectWriter(o.Data, o.Type.Tree);
                var entries = w.ReadVulkanEntries();
                for (int i = 0; i < entries.Count; i++)
                {
                    try
                    {
                        var p = Lustre.Shaders.Unity7Program.Read(entries[i]);
                        File.WriteAllBytes(Path.Combine(dir, $"{i}.prog"), entries[i]);
                        File.WriteAllBytes(Path.Combine(dir, $"{i}_vs.spv"), Lustre.Shaders.Smolv.Decode(p.Stages[0].Code));
                        if (p.Stages[1].Code.Length > 0) File.WriteAllBytes(Path.Combine(dir, $"{i}_fs.spv"), Lustre.Shaders.Smolv.Decode(p.Stages[1].Code));
                    }
                    catch { File.WriteAllBytes(Path.Combine(dir, $"{i}.params"), entries[i]); }
                }
                Console.WriteLine($"{entries.Count} entries");
            }
        return 0;
    }

    static int Main(string[] a)
    {
        switch (a.Length > 0 ? a[0] : "")
        {
            case "glsl": return Glsl(a[1], a[2]);
            case "params": return Params(File.ReadAllBytes(a[1]));
            case "prog": return Prog(File.ReadAllBytes(a[1]));
            case "opscan": return OpScan(a[1]);
            case "convert": return ConvertBundle(a[1], a[2]);
            case "ls": return Ls(a[1]);
            case "spv": return Spv(a[1], a[2], a[3]);
            case "sbscan": return SbScan(a[1]);
            case "reshade": return Reshade(a[1], a[2], a[3]);
            case "tex":   // tex <bundle>...: Texture2D name, format, size (finding the colour-grading LUTs)
                foreach (var path in a.Skip(1))
                    try
                    {
                        foreach (var f in Files(path))
                            foreach (var o in f.Objects.Values.Where(o => o.ClassId == 28))
                            {
                                var v = TypeValue.ReadObject(o);
                                Console.WriteLine($"{path}\t{v["m_Name"]}\tfmt={v["m_TextureFormat"]}\t{v["m_Width"]}x{v["m_Height"]}");
                            }
                    }
                    catch (Exception x) { Console.WriteLine($"{path}\t? {x.GetType().Name}"); }
                return 0;
            case "tree":   // tree <bundle>: the Shader type entry (hash + nodes), for comparing with Unity7ShaderWriter.Tree
            {
                void Dump(TypeNode n) { Console.WriteLine($"{new string(' ', n.Level * 2)}{n.Type} {n.Name} size={n.ByteSize} ver={n.Version} meta=0x{n.MetaFlag:x}"); foreach (var c in n.Children) Dump(c); }
                if (a[1] == "ours") { Console.WriteLine("hash " + Convert.ToHexString(Unity7ShaderWriter.TypeHash)); Dump(Unity7ShaderWriter.Tree); return 0; }
                foreach (var e in UnityFs.Read(File.ReadAllBytes(a[1])).Entries.Where(e => !e.IsStream))
                    foreach (var t in SerializedFile.Read(e.Data, e.Name).Types.Where(t => t.ClassId == 48))
                    { Console.WriteLine("hash " + Convert.ToHexString(t.OldTypeHash ?? new byte[0])); if (t.Tree != null) Dump(t.Tree); }
                return 0;
            }
            case "audit":   // audit <dump bundle>...: passes, programs, and keyword unions of a vertex and a fragment program
            {               // that no single program lists (the converter builds one variant per listed set)
                int passes = 0, progs = 0, gaps = 0;
                var byShader = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var path in a.Skip(1))
                    foreach (var f in Files(path))
                        foreach (var o in f.TableOrder.Where(o => o.ClassId == 48))
                        {
                            var sh = SwitchShader.Read(o);
                            foreach (var sub in sh.SubShaders)
                                foreach (var pass in sub.Where(p => p.Vertex.Count > 0 && p.Fragment.Count > 0))
                                {
                                    passes++;
                                    int vt = pass.Vertex.Max(p => p.Tier), ft = pass.Fragment.Max(p => p.Tier);
                                    var vs = pass.Vertex.Where(p => p.Tier == vt).Select(p => p.KeywordSet).ToList();
                                    var fs = pass.Fragment.Where(p => p.Tier == ft).Select(p => p.KeywordSet).ToList();
                                    progs += vs.Count + fs.Count;
                                    int n = SwitchShaderRewriter.Unions(vs.Select(k => new HashSet<string>(k, StringComparer.Ordinal)).ToList(),
                                        fs.Select(k => new HashSet<string>(k, StringComparer.Ordinal)).ToList()).Count;
                                    if (n > 0) { gaps += n; var key = sh.Name + " pass " + pass.Index; byShader[key] = byShader.GetValueOrDefault(key) + n; }
                                }
                        }
                foreach (var kv in byShader) Console.WriteLine($"GAP {kv.Key}: {kv.Value}");
                Console.WriteLine($"passes {passes}, programs {progs}, unlisted vertex+fragment unions {gaps}");
                return 0;
            }
            case "faulttest":   // faulttest <dump bundle> [shader|-] [scratch dir]: the rewriter with an injected failing stage
                return FaultTest(a[1], a.Length > 2 && a[2] != "-" ? a[2] : null, a.Length > 3 ? a[3] : null);
            case "shaderscan":   // shaderscan <folder>: the bundles under it that hold Shader objects, with their count and names
            {
                foreach (var path in Directory.EnumerateFiles(a[1], "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
                {
                    List<string> names;
                    try { names = Files(path).SelectMany(f => f.TableOrder.Where(o => o.ClassId == 48)).Select(o => SwitchShader.Read(o).Name).ToList(); }
                    catch (Exception e) { Console.WriteLine($"SKIP {path}: {e.GetType().Name}: {e.Message}"); continue; }
                    if (names.Count > 0) Console.WriteLine($"SHADERS {path}: {names.Count}: {string.Join(", ", names)}");
                }
                return 0;
            }
            case "treegen":   // treegen <bundle with a Unity 7 Shader> <out .g.cs> [unity version]: writes Unity7ShaderTree.g.cs from
            {                 // Unity's own Shader class layout as the bundle's type table carries it (no shader content is read). A
                              // converted bundle keeps the game's version string in its header: give the version then.
                TypeNode tree = null; byte[] hash = null; string unity = null;
                foreach (var e in UnityFs.Read(File.ReadAllBytes(a[1])).Entries.Where(e => !e.IsStream))
                {
                    var sf = SerializedFile.Read(e.Data, e.Name);
                    foreach (var t in sf.Types.Where(t => t.ClassId == 48 && t.Tree != null))
                    {
                        if (tree != null && Convert.ToHexString(t.OldTypeHash) != Convert.ToHexString(hash))
                            throw new InvalidDataException("treegen: the bundle's Shader types differ");
                        tree = t.Tree; hash = t.OldTypeHash; unity = sf.UnityVersion;
                    }
                }
                if (tree == null) throw new InvalidDataException("treegen: no Shader type with a type tree in " + a[1]);
                if (a.Length > 3) unity = a[3];
                var rows = new List<string>();
                void Row(TypeNode n)
                {
                    rows.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "            \"{0}|{1}|{2}|{3}|{4}|{5}|{6}\",",
                        n.Level, n.Type, n.Name, n.ByteSize, n.Version, n.TypeFlags, n.MetaFlag));
                    foreach (var c in n.Children) Row(c);
                }
                Row(tree);
                var src = "// GENERATED by tools/shader_convert (treegen) from Unity " + unity + "'s own Shader class layout. Do not edit.\n" +
                          "// Unity's serialization metadata only (field names and types); no shader content.\n" +
                          "namespace Lustre.ShaderConvert\n{\n    static class Unity7ShaderTree\n    {\n" +
                          "        public const string Unity = \"" + unity + "\";\n" +
                          "        public const string TypeHash = \"" + Convert.ToHexString(hash).ToLowerInvariant() + "\";\n" +
                          "        // level|type|name|byte size|version|type flags|meta flags, in pre-order\n" +
                          "        public static readonly string[] Nodes =\n        {\n" + string.Join("\n", rows) + "\n        };\n    }\n}\n";
                File.WriteAllText(a[2], src, new System.Text.UTF8Encoding(false));
                return 0;
            }
            case "convfile":   // convfile <serialized file>: converts its Shader objects (in memory) and lists them
            {
                var sf = SerializedFile.Read(File.ReadAllBytes(a[1]), Path.GetFileName(a[1]));
                if (a.Length > 2)   // a Switch bundle whose Shader type tree the file lacks (resources.assets keeps none)
                    foreach (var e in UnityFs.Read(File.ReadAllBytes(a[2])).Entries.Where(e => !e.IsStream))
                    {
                        var donor = SerializedFile.Read(e.Data, e.Name);
                        var tree = donor.Types.FirstOrDefault(t => t.ClassId == 48)?.Tree;
                        if (tree == null) continue;
                        foreach (var t in sf.Types.Where(t => t.ClassId == 48)) t.Tree = tree;
                        sf.HasTypeTree = true;
                    }
                foreach (var o in sf.TableOrder.Where(o => o.ClassId == 48)) Console.WriteLine("shader: " + ShaderPack.ShaderName(o));
                var stats = new Dictionary<string, int>();
                using (var rw = new SwitchShaderRewriter()) rw.Apply(sf, Path.GetFileName(a[1]), stats);
                foreach (var kv in stats) Console.WriteLine($"{kv.Key} {kv.Value}");
                return 0;
            }
            case "progsb":
                foreach (var f in Directory.GetFiles(a[1]).OrderBy(x => x))
                {
                    Lustre.Shaders.Unity7Program p;
                    try { p = Lustre.Shaders.Unity7Program.Read(File.ReadAllBytes(f)); } catch { continue; }
                    var spv = Lustre.Shaders.Smolv.Decode(p.Stages[0].Code);
                    bool sb = false;
                    for (int i = 5; i < spv.Length / 4;)
                    {
                        uint w = BitConverter.ToUInt32(spv, i * 4); int n = (int)(w >> 16), op = (int)(w & 0xffff);
                        if (n == 0) break;
                        if (op == 59 && BitConverter.ToUInt32(spv, (i + 3) * 4) == 12) sb = true;
                        if (op == 71 && BitConverter.ToUInt32(spv, (i + 2) * 4) == 3) sb = true;
                        i += n;
                    }
                    if (sb) { Console.WriteLine(f); File.WriteAllBytes(a[2] + "_0.spv", spv); return 0; }
                }
                return 1;
            case "progspv": { var p = Lustre.Shaders.Unity7Program.Read(File.ReadAllBytes(a[1]));
                for (int i = 0; i < 2; i++) if (p.Stages[i].Code.Length > 0) File.WriteAllBytes($"{a[2]}_{i}.spv", Lustre.Shaders.Smolv.Decode(p.Stages[i].Code)); return 0; }
            case "flat": return Flat(a[1], a[2], a.Length > 3 ? a[3] : null);
            default: Console.WriteLine("usage: glsl <switch shader bundle> <out dir>"); return 2;
        }
    }
}
