// Offline authored regression host. This file is never selected into the shipping translator.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

sealed class RegressionContext : AssemblyLoadContext
{
    readonly AssemblyDependencyResolver resolver;
    public RegressionContext(string path) : base("owned-compiler-regression", true) { resolver = new(path); }
    protected override Assembly Load(AssemblyName name)
    {
        string path = resolver.ResolveAssemblyToPath(name);
        return path == null ? null : LoadFromAssemblyPath(path);
    }
}

static class RegressionHost
{
    static void Need(bool ok, string why) { if (!ok) throw new Exception(why); }
    static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    static int Main(string[] args)
    {
        try
        {
            Need(args.Length == 4, "library/hash/role/mode required");
            string path = Path.GetFullPath(args[0]), expected = args[1], role = args[2], mode = args[3];
            Need(role is "shipping" or "authored", "explicit assembly role");
            Need(mode is "candidate" or "baseline", "explicit regression mode");
            Need(Hash(path) == expected, "actual assembly bytes before load");
            var context = new RegressionContext(path);
            Assembly library = context.LoadFromAssemblyPath(path);
            Need(library.Location == path && AssemblyLoadContext.GetLoadContext(library) == context && Hash(library.Location) == expected, "exact isolated loaded assembly identity");
            string[] names = library.GetTypes().Select(t => t.FullName).ToArray();
            string[] forbidden = { "CpuMemoryObserver", "AstMotionDiagnostics", "DeclaredC2PredicateMoveRetry", "PackedHighIsolation", "MetadataGpuAccessor", "NvnProgramMetadataReader" };
            Need(!names.Any(n => forbidden.Any(f => n.Contains(f, StringComparison.Ordinal))), "private research/accessor/rule types leaked into generic library");
            Type ast = library.GetType("Ryujinx.Graphics.Shader.StructuredIr.AstSnapshotCpuTests", false);
            Type calls = library.GetType("Ryujinx.Graphics.Shader.Translation.CallSummaryCpuTests", false);
            Type helper = library.GetType("Ryujinx.Graphics.Shader.Translation.RawCallSummaries", false);
            if (role == "shipping")
            {
                Need(ast == null && calls == null, "authored test classes must not ship");
                Need((helper != null) == (mode == "candidate"), "generic helper matches requested shipping package");
                Console.WriteLine(JsonSerializer.Serialize(new { Status = "SHIPPING_GENERIC_COMPILER_TYPES_VERIFIED_NOT_RUNTIME", Library = path, Sha256 = expected, library.FullName, Types = names.Length, NoAuthoredTests = true, NoPrivateRulesOrObservers = true, HasRawCallSummaries = helper != null }));
            }
            else
            {
                Need(ast != null && calls != null && helper != null, "explicit authored-only fixtures must exist");
                string a = (string)ast.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { mode });
                string c = (string)calls.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { mode });
                Need(mode == "candidate" ? a == "CANDIDATE_ACTUAL_AST_SNAPSHOT_PASS checks=57 narrow=3f119944,3f115566" : a == "BASELINE_ACTUAL_AST_LATE_LOAD_REPRODUCED 3f115566", "exact AST red/green verdict");
                Need(mode == "candidate" ? c == "CANDIDATE_TRANSITIVE_REGISTER_SUMMARIES_PASS checks=77" : c == "BASELINE_NESTED_REGISTER_OUTPUT_LOST actual=00000000 checks=2", "exact register-summary red/green verdict");
                Console.WriteLine(JsonSerializer.Serialize(new { Status = "AUTHORED_ACTUAL_COMPILER_PASSES_NOT_SHADER_OR_GPU", Library = path, Sha256 = expected, library.FullName, Mode = mode, Ast = a, Calls = c, ShippingTestClasses = false }));
            }
            Need(Hash(path) == expected, "actual library bytes after controls");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
