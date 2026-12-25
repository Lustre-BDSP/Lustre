// Lustre.Graft.GeneratedCanonical (2026-12-05): the generator's output made reproducible before its hashes are checked.
//
// The Cpp2IL fork names the temporaries of its argument-aggregate pass from ONE process-wide counter (AGGHEAP_<n>,
// AGGBASE_<n>, AGGVAL_<n>, AGGFIELD_<n>: ArgumentAggregateAssembly, Interlocked.Increment over all worker threads), and such a
// name reaches the text of a generator marker (`ldstr "Unmanaged memory store: [v25 @ AGGHEAP_87_v1 ...]"`) - so two runs of the same
// generator on the same dump can differ in a marker's text (seen: RecodeMatching.StartRecodeTradeFlow, AGGHEAP_87 vs AGGHEAP_109),
// which the profile's hashes and the edit layer's result hash cannot allow. Here every such number is renumbered per method, in
// order of appearance (AGGHEAP_1, AGGHEAP_2, ...: the method's own numbering), and the assembly written again with its metadata
// tokens and max-stack values kept - all but the user-string and GUID heaps, rebuilt (their old layout holds the old texts / module id). Behaviour is unchanged (marker texts only). An assembly without such a name is not touched.
// Remove once the generator numbers these per method.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Builder;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

public static class GeneratedCanonical
{
    static readonly Regex Name = new Regex(@"\b(AGGHEAP|AGGBASE|AGGVAL|AGGFIELD)_(\d+)(?!\d)", RegexOptions.CultureInvariant);

    /// <summary>Renumbers the generator's process-wide temporary names in <paramref name="path"/>'s strings; true when it rewrote the file.</summary>
    public static bool Run(string path)
    {
        var module = Modules.Load(path);
        int found = 0;
        foreach (var type in module.GetAllTypes())
            foreach (var method in type.Methods)
            {
                var body = method.CilMethodBody;
                if (body == null) continue;
                Dictionary<string, int> map = null;
                foreach (var i in body.Instructions)
                {
                    if (i.OpCode.Code != CilCode.Ldstr || i.Operand is not string s || !Name.IsMatch(s)) continue;
                    map ??= new Dictionary<string, int>();
                    var t = Name.Replace(s, m =>
                    {
                        if (!map.TryGetValue(m.Value, out var n)) map[m.Value] = n = map.Count + 1;
                        return m.Groups[1].Value + "_" + n;
                    });
                    i.Operand = t; found++;
                }
            }
        if (found == 0) return false;   // (any such name: always written, so the file never depends on the numbers it had)
        foreach (var type in module.GetAllTypes())
            foreach (var method in type.Methods)
                if (method.CilMethodBody is { } b) b.ComputeMaxStackOnBuild = false;   // (a few generated bodies do not balance)
        // the module id: the generator derives it from the content (whose marker texts just changed) - here from the canonical
        // content itself (written once with a fixed placeholder id - an empty one gets a random id on write - and hashed)
        var builder = new ManagedPEImageBuilder(new DotNetDirectoryFactory(MetadataBuilderFlags.PreserveAll & ~MetadataBuilderFlags.PreserveUserStringIndices & ~MetadataBuilderFlags.PreserveGuidIndices));
        module.Mvid = new Guid("4c757374-7265-4361-6e6f-6e6963616c00");
        using (var ms = new MemoryStream())
        {
            module.Write(ms, builder);
            using var sha = System.Security.Cryptography.SHA256.Create();
            module.Mvid = new Guid(sha.ComputeHash(ms.ToArray()).Take(16).ToArray());
        }
        var temp = path + ".canonical";
        module.Write(temp, builder);
        File.Move(temp, path, true);
        return true;
    }
}
