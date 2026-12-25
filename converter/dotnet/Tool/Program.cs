// Developer checks for the in-player converter.
//   roundtrip <AssetAssistant> [limit]  every object of every bundle read through its type tree and written back:
//                                        must be byte-identical; also archive + serialized file re-written and re-read
//   importmod <data> <mod .zip|folder> <converter dir> [for]  ModImport into <data>/mods (as the player does, Linux, RGBA)
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PcConvert;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length >= 6 && args[0] == "convert") return ConvertAll(args[1], args[2], args[3], args[4], args[5]);
        if (args.Length >= 4 && args[0] == "compare") return Compare(args[1], args[2], args[3]);
        if (args.Length >= 3 && args[0] == "astc") return AstcHashes(args[1], args[2]);
        if (args.Length >= 2 && args[0] == "md5") { foreach (var f in args.Skip(1)) { var a = UnityFs.Read(File.ReadAllBytes(f)); using var h = System.Security.Cryptography.MD5.Create(); foreach (var e in a.Entries) h.TransformBlock(e.Data, 0, e.Data.Length, null, 0); h.TransformFinalBlock(new byte[0], 0, 0); Console.WriteLine(BitConverter.ToString(h.Hash).Replace("-", "").ToLowerInvariant() + " " + f); } return 0; }
        if (args.Length >= 6 && args[0] == "etc")
        {
            var rgba = Etc.Decode(File.ReadAllBytes(args[2]), 0, int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[1]));
            File.WriteAllBytes(args[5], rgba);
            return 0;
        }
        if (args.Length >= 3 && args[0] == "findcab")
        {
            foreach (var f in Directory.EnumerateFiles(args[1], "*", SearchOption.AllDirectories))
            {
                try { foreach (var n in UnityFs.ReadDirectory(f)) if (n.Contains(args[2])) Console.WriteLine(f.Substring(args[1].Length) + " " + n); }
                catch (Exception) { }
            }
            return 0;
        }
        if (args.Length >= 3 && args[0] == "asmref")
        {
            using var fs = File.OpenRead(args[1]);
            using var pe = new System.Reflection.PortableExecutable.PEReader(fs);
            var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            foreach (var h in md.AssemblyReferences)
            {
                var a = md.GetAssemblyReference(h);
                if (md.GetString(a.Name).Contains(args[2])) Console.WriteLine(md.GetString(a.Name) + " " + a.Version + " token " + BitConverter.ToString(md.GetBlobBytes(a.PublicKeyOrToken)));
            }
            return 0;
        }
        if (args.Length >= 3 && args[0] == "refs")
        {
            using var fs = File.OpenRead(args[1]);
            using var pe = new System.Reflection.PortableExecutable.PEReader(fs);
            var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            foreach (var h in md.TypeReferences)
            {
                var t = md.GetTypeReference(h);
                string ns = md.GetString(t.Namespace);
                if (!ns.StartsWith(args[2])) continue;
                Console.WriteLine("type " + ns + "." + md.GetString(t.Name));
                foreach (var mh in md.MemberReferences)
                {
                    var m = md.GetMemberReference(mh);
                    if (m.Parent.Kind == System.Reflection.Metadata.HandleKind.TypeReference && (System.Reflection.Metadata.TypeReferenceHandle)m.Parent == h)
                        Console.WriteLine("  member " + md.GetString(m.Name));
                }
            }
            return 0;
        }
        if (args.Length >= 3 && args[0] == "unpack")
        {
            var sw0 = Stopwatch.StartNew(); long last = 0;
            var keep = Environment.GetEnvironmentVariable("KEEP_UNPACK") == "1";
            using (var src = ModSource.Open(args[1], out string pr, args[2], (d, t) => { if (sw0.ElapsedMilliseconds - last > 5000) { last = sw0.ElapsedMilliseconds; Console.WriteLine($"{sw0.Elapsed.TotalSeconds:F0} s: {d} of {t}"); } }, () => sw0.Elapsed.TotalSeconds > (args.Length > 3 ? double.Parse(args[3]) : 1e9)))
            {
                Console.WriteLine(src == null ? "failed: " + pr : $"done in {sw0.Elapsed.TotalSeconds:F1} s: {src.Files.Count} files, title {src.Title}");
                if (keep && src != null) { foreach (var d in Directory.GetDirectories(args[2], ".unpack-*")) Directory.Move(d, Path.Combine(args[2], "kept")); }
                if (src == null) return 1;
            }
            return 0;
        }
        if (args.Length >= 4 && args[0] == "importmod") return ImportMod(args[1], args[2], args[3], args.Length > 4 ? args[4] : "vanilla");
        if (args.Length >= 2 && args[0] == "roundtrip") return RoundTrip(args[1], args.Length > 2 ? int.Parse(args[2]) : int.MaxValue);
        Console.Error.WriteLine("usage: roundtrip <AssetAssistant> [limit]");
        return 2;
    }

    static readonly System.Collections.Generic.Dictionary<int, (int, int)> AstcFormats = new System.Collections.Generic.Dictionary<int, (int, int)>
    {
        { 48, (4, 4) }, { 49, (5, 5) }, { 50, (6, 6) }, { 51, (8, 8) }, { 52, (10, 10) }, { 53, (12, 12) },
        { 54, (4, 4) }, { 55, (5, 5) }, { 56, (6, 6) }, { 57, (8, 8) }, { 58, (10, 10) }, { 59, (12, 12) },
    };

    /// <summary>MD5 of the RGBA32 decode (all levels, all images) of every ASTC texture: bundle, path ID, format, md5.</summary>
    static int AstcHashes(string aa, string outPath)
    {
        var files = Directory.EnumerateFiles(aa, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "Dpr.bin").ToList();
        var lines = new ConcurrentBag<string>();
        var sw = Stopwatch.StartNew();
        long texels = 0;
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 12 }, path =>
        {
            var a = UnityFs.Read(File.ReadAllBytes(path));
            foreach (var e in a.Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                foreach (var o in sf.Objects.Values)
                {
                    if (o.ClassId != 28 && o.ClassId != 89) continue;
                    System.Collections.Generic.Dictionary<string, object> t;
                    try { t = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { t = x.Value; }
                    int fmt = Convert.ToInt32(t["m_TextureFormat"]);
                    if (!AstcFormats.TryGetValue(fmt, out var blk)) continue;
                    int w = Convert.ToInt32(t["m_Width"]), h = Convert.ToInt32(t["m_Height"]), mips = Convert.ToInt32(t["m_MipCount"]);
                    int images = t.TryGetValue("m_ImageCount", out var ic) ? Math.Max(1, Convert.ToInt32(ic)) : 1;
                    byte[] data = (byte[])t["image data"];
                    var sd = (System.Collections.Generic.Dictionary<string, object>)t["m_StreamData"];
                    long size = Convert.ToInt64(sd["size"]);
                    if (size > 0)
                    {
                        string sp = (string)sd["path"]; sp = sp.Substring(sp.LastIndexOf('/') + 1);
                        var res = a.Entries.First(x => x.Name == sp);
                        long off = Convert.ToInt64(sd["offset"]);
                        data = new byte[size]; Buffer.BlockCopy(res.Data, (int)off, data, 0, (int)size);
                    }
                    using var md5 = System.Security.Cryptography.MD5.Create();
                    int pos = 0;
                    for (int img = 0; img < images; img++)
                        for (int m = 0; m < mips; m++)
                        {
                            int lw = Math.Max(1, w >> m), lh = Math.Max(1, h >> m);
                            var rgba = Astc.Decode(data, pos, lw, lh, blk.Item1, blk.Item2);
                            md5.TransformBlock(rgba, 0, rgba.Length, null, 0);
                            Interlocked.Add(ref texels, (long)lw * lh);
                            pos += ((lw + blk.Item1 - 1) / blk.Item1) * ((lh + blk.Item2 - 1) / blk.Item2) * 16;
                        }
                    md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    lines.Add($"{Path.GetRelativePath(aa, path)}\t{o.PathId}\t{fmt}\t{Convert.ToHexString(md5.Hash).ToLowerInvariant()}");
                }
            }
        });
        File.WriteAllLines(outPath, lines.OrderBy(l => l, StringComparer.Ordinal));
        Console.WriteLine($"{lines.Count} ASTC textures, {texels / 1e6:F0} M texels in {sw.Elapsed.TotalSeconds:F0} s");
        return 0;
    }

    /// <summary>The whole list through the C# converter: switch AA -> out AA (desktop policy: ASTC decoded).</summary>
    static int ConvertAll(string sw, string outAa, string shaderPack, string scriptPack, string listFile)
    {
        var rels = File.ReadAllLines(listFile).Where(l => l.Length > 0).ToList();
        var total = Stopwatch.StartNew();
        var ctx = new ConvertContext { Platform = 24, Shaders = new ShaderPack(File.ReadAllBytes(shaderPack)), Scripts = new ScriptPack(File.ReadAllBytes(scriptPack)) };
        // shader names of the Switch shader containers, MonoScripts of every bundle
        foreach (var c in new[] { "Dpr/shaders", "Effects/fxparticle" })
            foreach (var e in UnityFs.Read(File.ReadAllBytes(Path.Combine(sw, c))).Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                var names = new System.Collections.Generic.Dictionary<long, string>();
                foreach (var o in sf.TableOrder) if (o.ClassId == 48) names[o.PathId] = ShaderPack.ShaderName(o);
                ctx.ShaderNames[e.Name] = names;
            }
        var index = new ConcurrentDictionary<(string, long), (string, string)>();
        Parallel.ForEach(rels, new ParallelOptions { MaxDegreeOfParallelism = 12 }, rel =>
        {
            foreach (var e in UnityFs.Read(File.ReadAllBytes(Path.Combine(sw, rel))).Entries)
                if (!e.IsStream) foreach (var kv in ScriptPack.MonoScripts(SerializedFile.Read(e.Data, e.Name))) index[kv.Key] = kv.Value;
        });
        foreach (var kv in index) ctx.ScriptIndex[kv.Key] = kv.Value;
        Console.WriteLine($"{index.Count} MonoScripts indexed in {total.Elapsed.TotalSeconds:F0} s");
        var sw2 = Stopwatch.StartNew();
        var tot = new ConcurrentDictionary<string, int>();
        var errs = new ConcurrentBag<string>();
        Parallel.ForEach(rels.OrderByDescending(r => new FileInfo(Path.Combine(sw, r)).Length), new ParallelOptions { MaxDegreeOfParallelism = 12 }, rel =>
        {
            try
            {
                var stats = new System.Collections.Generic.Dictionary<string, int>();
                var outb = BundleConverter.ConvertBundle(File.ReadAllBytes(Path.Combine(sw, rel)), rel, ctx, stats);
                var dst = Path.Combine(outAa, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, outb);
                foreach (var kv in stats) tot.AddOrUpdate(kv.Key, kv.Value, (k, v) => v + kv.Value);
            }
            catch (Exception x) { errs.Add($"{rel}: {x.GetType().Name}: {x.Message}"); }
        });
        Console.WriteLine($"converted {rels.Count - errs.Count} of {rels.Count} in {sw2.Elapsed.TotalSeconds:F0} s (total {total.Elapsed.TotalSeconds:F0} s), errors {errs.Count}");
        foreach (var kv in tot.OrderBy(k => k.Key)) Console.WriteLine($"  {kv.Key}: {kv.Value}");
        foreach (var e in errs.Take(20)) Console.WriteLine("  ERR " + e);
        return errs.IsEmpty ? 0 : 1;
    }

    /// <summary>Two converted trees, entry by entry (decompressed): identical / differing serialized files and streams.</summary>
    static int Compare(string a, string b, string listFile)
    {
        var rels = File.ReadAllLines(listFile).Where(l => l.Length > 0).ToList();
        var diff = new ConcurrentDictionary<string, int>();
        var ex = new ConcurrentDictionary<string, string>();
        int same = 0;
        var differing = new System.Collections.Generic.List<string>();
        Parallel.ForEach(rels, new ParallelOptions { MaxDegreeOfParallelism = 12 }, rel =>
        {
            var x = UnityFs.Read(File.ReadAllBytes(Path.Combine(a, rel)));
            var y = UnityFs.Read(File.ReadAllBytes(Path.Combine(b, rel)));
            bool all = x.Entries.Count == y.Entries.Count;
            int n = Math.Min(x.Entries.Count, y.Entries.Count);
            for (int i = 0; i < n; i++)
            {
                var ex1 = x.Entries[i]; var ey = y.Entries[i];
                if (ex1.Name != ey.Name) { all = false; break; }
                if (ex1.Data.AsSpan().SequenceEqual(ey.Data)) continue;
                all = false;
                string what = ex1.IsStream ? "stream" : "serialized";
                string detail = "";
                if (!ex1.IsStream)
                {
                    var sa = SerializedFile.Read(ex1.Data, ex1.Name); var sb = SerializedFile.Read(ey.Data, ey.Name);
                    var types = new System.Collections.Generic.SortedSet<string>();
                    foreach (var o in sa.Objects.Values)
                        if (!sb.Objects.TryGetValue(o.PathId, out var p) || !p.Data.AsSpan().SequenceEqual(o.Data)) types.Add(o.Type.Tree?.Type ?? o.ClassId.ToString());
                    if (sa.Objects.Count != sb.Objects.Count) types.Add("object count");
                    if (types.Count == 0) types.Add("metadata only");
                    detail = string.Join(",", types);
                }
                string k = what + " " + detail;
                diff.AddOrUpdate(k, 1, (kk, v) => v + 1);
                ex.TryAdd(k, rel);
            }
            if (all) Interlocked.Increment(ref same);
            else lock (differing) differing.Add(rel);
        });
        Console.WriteLine($"{same} of {rels.Count} bundles identical");
        foreach (var kv in diff.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Value,6}  {kv.Key}   e.g. {ex[kv.Key]}");
        File.WriteAllLines(listFile + ".differing", differing.OrderBy(s => s, StringComparer.Ordinal));
        return 0;
    }

    static int RoundTrip(string aa, int limit)
    {
        var files = Directory.EnumerateFiles(aa, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "Dpr.bin").OrderBy(f => f, StringComparer.Ordinal).Take(limit).ToList();
        var sw = Stopwatch.StartNew();
        long objects = 0, bytes = 0;
        int bundles = 0;
        var fails = new ConcurrentDictionary<string, int>();
        var examples = new ConcurrentDictionary<string, string>();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 12 }, path =>
        {
            string rel = Path.GetRelativePath(aa, path);
            try
            {
                var raw = File.ReadAllBytes(path);
                var a = UnityFs.Read(raw);
                var again = UnityFs.Read(a.Write());                    // archive writer/reader agree
                if (again.Entries.Count != a.Entries.Count) throw new ConvertException("archive re-read: entry count");
                for (int i = 0; i < a.Entries.Count; i++)
                    if (!a.Entries[i].Data.AsSpan().SequenceEqual(again.Entries[i].Data)) throw new ConvertException("archive re-read: data");
                foreach (var e in a.Entries)
                {
                    if (e.IsStream) continue;
                    var sf = SerializedFile.Read(e.Data, e.Name);
                    var sf2 = SerializedFile.Read(sf.Write(), e.Name);     // serialized writer/reader agree
                    if (sf2.Objects.Count != sf.Objects.Count) throw new ConvertException("serialized re-read: object count");
                    foreach (var o in sf.Objects.Values)
                    {
                        Interlocked.Increment(ref objects);
                        Interlocked.Add(ref bytes, o.Data.Length);
                        if (!sf2.Objects[o.PathId].Data.AsSpan().SequenceEqual(o.Data)) throw new ConvertException("serialized re-read: object data");
                        string tn = o.Type.Tree?.Type ?? $"class{o.ClassId}";
                        byte[] back;
                        try { back = TypeValue.WriteObject(TypeValue.ReadObject(o), o.Type.Tree, sf.BigEndianData); }
                        catch (TrailingBytesException t)
                        {
                            fails.AddOrUpdate("trailing bytes " + tn, 1, (k, v) => v + 1);
                            examples.TryAdd("trailing bytes " + tn, $"{rel} {o.PathId} {t.Message}");
                            continue;
                        }
                        catch (Exception x)
                        {
                            string k = $"read/write {tn}: {x.Message}";
                            fails.AddOrUpdate(k, 1, (kk, v) => v + 1);
                            examples.TryAdd(k, $"{rel} {o.PathId}");
                            continue;
                        }
                        if (!back.AsSpan().SequenceEqual(o.Data))
                        {
                            int at = 0; while (at < back.Length && at < o.Data.Length && back[at] == o.Data[at]) at++;
                            string k = $"differs {tn}";
                            fails.AddOrUpdate(k, 1, (kk, v) => v + 1);
                            examples.TryAdd(k, $"{rel} {o.PathId}: {back.Length} vs {o.Data.Length} bytes, first difference at {at}");
                        }
                    }
                }
                Interlocked.Increment(ref bundles);
            }
            catch (Exception x)
            {
                string k = "bundle: " + x.Message;
                fails.AddOrUpdate(k, 1, (kk, v) => v + 1);
                examples.TryAdd(k, rel);
            }
        });
        Console.WriteLine($"{bundles} of {files.Count} bundles, {objects} objects, {bytes / 1e9:F2} GB in {sw.Elapsed.TotalSeconds:F0} s");
        foreach (var kv in fails.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Value,6}  {kv.Key}   e.g. {examples[kv.Key]}");
        return fails.IsEmpty ? 0 : 1;
    }

    static int ImportMod(string data, string source, string convDir, string forBase)
    {
        var imp = new ModImport
        {
            DataRoot = data, ForBase = forBase, Platform = 24, GpuHasAstc = false, WwisePlatform = "Windows",
            Workers = Math.Max(1, Environment.ProcessorCount - 1),
            Shaders = new ShaderPack(File.ReadAllBytes(Path.Combine(convDir, "shaders.pack"))),
            Scripts = new ScriptPack(File.ReadAllBytes(Path.Combine(convDir, "scripts.pack"))),
            Log = s => Console.WriteLine("[import] " + s),
        };
        if (forBase != "vanilla") imp.BaseLayers = new[] { Path.Combine(data, "mods", forBase) };
        var sw = Stopwatch.StartNew();
        imp.Run(source);
        Console.WriteLine($"{imp.Now} in {sw.Elapsed.TotalSeconds:F1} s: {imp.Id} '{imp.Title}' code {imp.Code ?? "-"} for {imp.Base}");
        foreach (var w in imp.Warnings) Console.WriteLine("  warning: " + w);
        foreach (var e in imp.Errors) Console.WriteLine("  error: " + e);
        return imp.Now == ModImport.Phase.Done ? 0 : 1;
    }
}
