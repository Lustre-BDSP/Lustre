// Authored bundle-integrity controls against an actual compiled independent player, without Unity or game code execution.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;

static class EditLayerPhaseManifestChecks
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static int Main(string[] args)
    {
        string player = Path.GetFullPath(args[0]), managed = Path.GetFullPath(args[1]), work = args[2];
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (var directory in new[] { Path.GetDirectoryName(player), managed })
            {
                string file = Path.Combine(directory, name.Name + ".dll");
                if (File.Exists(file)) return context.LoadFromAssemblyPath(file);
            }
            return null;
        };
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(player);
        var editLayer = assembly.GetType("Lustre.Graft.EditLayer", true);
        var bundleType = editLayer.GetNestedType("Bundle");
        var apply = editLayer.GetMethod("Apply");
        foreach (string name in new[] { "missing-record", "missing-hash", "tampered-record", "valid-record" })
        {
            string directory = Path.Combine(work, name); Directory.CreateDirectory(directory);
            string record = Path.Combine(directory, "runtime_initializers.tsv");
            var bundle = Activator.CreateInstance(bundleType);
            bundleType.GetField("Dir").SetValue(bundle, directory);
            var manifest = (IDictionary)bundleType.GetField("Manifest").GetValue(bundle);
            if (name != "missing-record") File.WriteAllText(record, "# Authored empty startup override record\n");
            if (name == "tampered-record") manifest["sha256:runtime_initializers.tsv"] = new string('0', 64);
            if (name == "valid-record") manifest["sha256:runtime_initializers.tsv"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(record))).ToLowerInvariant();
            string output = Path.Combine(directory, "output");
            var result = apply.Invoke(null, new object[] { bundle, Path.Combine(directory, "absent-generated"), managed, output, null });
            Need(!(bool)result.GetType().GetField("Ok").GetValue(result), "Incomplete authored bundle succeeded");
            string problem = (string)result.GetType().GetField("Problem").GetValue(result);
            string expected = name == "missing-record" ? "runtime_initializers.tsv" :
                name == "valid-record" ? "Assembly-CSharp.dll is missing" : "startup phase record differs from its manifest";
            Need(problem.Contains(expected, StringComparison.Ordinal), name + " failed at the wrong boundary: " + problem);
            Need(!File.Exists(Path.Combine(output, "Assembly-CSharp.dll")), "Rejected bundle produced game output");
        }
        Console.WriteLine("EDITLAYER_PHASE_MANIFEST_PASS actual Apply rejects missing/unpinned/tampered records before generation access; valid hash reaches normal input validation");
        return 0;
    }
}
