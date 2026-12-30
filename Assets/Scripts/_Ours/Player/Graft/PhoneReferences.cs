// PC platform layer: the game's code for a phone, where it is interpreted (HybridCLR).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Cloning;

namespace Lustre.Graft;

/// <summary>
/// On the desktops the runtime follows a reference to System.Runtime or UnityEngine to the assembly that really has the type. A phone's player has no
/// such forwarding assemblies: IL2CPP leaves them out. So each reference is pointed at the defining assembly here, once, while the game is prepared.
/// The few Switch types the game names (UnityEngine.SwitchModule, our own stand-ins, which no Unity player has) go into the game assembly.
/// </summary>
public static class PhoneReferences
{
    static readonly string[] StandIns = { "UnityEngine.SwitchModule" };

    sealed class Known { public readonly HashSet<string> Types = new HashSet<string>(); public readonly Dictionary<string, string> Forwards = new Dictionary<string, string>(); public AssemblyDefinition Assembly; }

    public sealed class Result { public int Moved, Own, TakenIn; public readonly SortedSet<string> Missing = new SortedSet<string>(StringComparer.Ordinal); }

    /// <summary>Rewrites the game assembly. <paramref name="managed"/>: the desktop player's assemblies, forwarders included.</summary>
    public static Result Run(string game, string output, string managed)
    {
        var result = new Result();
        var known = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        Known Of(string assembly)
        {
            if (known.TryGetValue(assembly, out var k)) return k;
            var file = Path.Combine(managed, assembly + ".dll");
            if (!File.Exists(file)) return known[assembly] = null;
            k = known[assembly] = new Known();
            var module = Modules.Load(file);
            k.Assembly = module.Assembly;
            foreach (var type in module.TopLevelTypes) k.Types.Add(type.FullName);
            foreach (var type in module.ExportedTypes)
                if (type.Implementation is AssemblyReference to) k.Forwards[type.FullName] = to.Name!.ToString();
            return k;
        }
        string Defining(string assembly, string type)
        {
            for (int hops = 0; hops < 8 && Of(assembly) is { } k; hops++)
            {
                if (k.Types.Contains(type)) return assembly;
                if (!k.Forwards.TryGetValue(type, out assembly)) return null;
            }
            return null;
        }

        var main = Modules.Load(game);
        string self = main.Assembly!.Name!.ToString();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in StandIns)
        {
            var file = Path.Combine(managed, name + ".dll");
            if (!File.Exists(file)) continue;
            var have = main.TopLevelTypes.Select(t => t.FullName).ToHashSet();
            var cloner = new MemberCloner(main);
            // (what the C# compiler adds to every assembly for itself stays behind)
            foreach (var type in Modules.Load(file).TopLevelTypes.Where(t => t.Name != "<Module>" && !have.Contains(t.FullName) &&
                                                                            t.Namespace != "Microsoft.CodeAnalysis" && t.Namespace != "System.Runtime.CompilerServices"))
                cloner.Include(type, recursive: true);
            foreach (var type in cloner.Clone().ClonedTopLevelTypes)
            {
                main.TopLevelTypes.Add(type);
                result.TakenIn++;
            }
            taken.Add(name);
        }
        if (result.TakenIn != 0)       // (the clones' references are listed only once written: Merge.Flatten)
            using (var stream = new MemoryStream()) { main.Write(stream); main = Modules.Load(stream.ToArray()); }

        var own = main.TopLevelTypes.Select(t => t.FullName).ToHashSet();
        var scopes = new Dictionary<string, AssemblyReference>();
        foreach (var type in main.GetImportedTypeReferences().ToList())
        {
            if (type.Scope is not AssemblyReference scope) continue;      // (nested: through the type around it)
            string from = scope.Name!.ToString(), name = type.FullName;
            if (from == self || taken.Contains(from))
            {
                if (own.Contains(name)) { type.Scope = main; result.Own++; }
                else result.Missing.Add(from + ": " + name);
                continue;
            }
            string to = Defining(from, name);
            if (to == null)
            {
                if (own.Contains(name)) { type.Scope = main; result.Own++; }
                else result.Missing.Add(from + ": " + name);
                continue;
            }
            if (to == from) continue;
            if (!scopes.TryGetValue(to, out var reference))
                scopes[to] = reference = (AssemblyReference)main.DefaultImporter.ImportScope(new AssemblyReference(Of(to).Assembly));
            type.Scope = reference;
            result.Moved++;
        }
        main.Write(output);
        return result;
    }
}
