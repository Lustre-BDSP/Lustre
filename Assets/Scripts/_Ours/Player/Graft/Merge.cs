// Lustre.Graft: Merge.cs - merges one assembly into another.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver.PE.DotNet.Metadata.Tables;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Cloning;

namespace Lustre.Graft;

// graft merge <main dll> <out dll> <other dll>...: the types of the other recovered assemblies cloned into a copy of the main one.
// uDPR compiles ILCA's own SmartPoint.AssetAssistant library INTO Assembly-CSharp, while Cpp2IL recovers it as its own
// AssetAssistant.dll - merged, every graft mode (plan / apply / dual / diffscan / verify) sees those bodies too. References between
// cloned types point at the clones; references to the main assembly's types stay as they are (graft matches members by name).
// A type whose full name the main assembly already has (<PrivateImplementationDetails>, ...) is left out.
public static class Merge
{
    public static void Run(string mainPath, string outPath, string[] others)
    {
        var main = Modules.Load(mainPath);
        var have = main.GetAllTypes().Select(t => t.FullName).ToHashSet();
        foreach (var path in others)
        {
            var other = Modules.Load(path);
            var cloner = new MemberCloner(main);
            var taken = 0;
            foreach (var type in other.TopLevelTypes)
            {
                if (type.Name == "<Module>" || have.Contains(type.FullName)) continue;
                cloner.Include(type, recursive: true);
                taken++;
            }
            var result = cloner.Clone();
            foreach (var type in result.ClonedTopLevelTypes)
                main.TopLevelTypes.Add(type);
            Console.WriteLine($"merged {taken} top-level types ({result.ClonedMembers.Count} members) from {Path.GetFileName(path)}");
        }
        main.Write(outPath);
    }

    // graft flatten <main dll> <out dll> <player Managed dir> <other dll>...: ONE game assembly for a player whose Assembly-CSharp holds
    // the game, AssetAssistant and nn together (uDPR's layout, which the player's serialized scripts name): the others' types cloned into
    // the main one (a compiler-generated name both have, <PrivateImplementationDetails>, renamed in the other first), every reference to
    // an other's type pointed at the clone (scope = this module), and references to assemblies the player does not have
    // (DOTween.Modules / DOTweenPro.Scripts: the project's asmdefs) pointed at the player assembly that defines the type
    public static void Flatten(string mainPath, string outPath, string managed, string[] others)
    {
        var main = Modules.Load(mainPath);
        var otherNames = new HashSet<string>();
        foreach (var path in others)
        {
            var other = Modules.Load(path);
            otherNames.Add(other.Assembly!.Name!.ToString());
            var have = main.GetAllTypes().Select(t => t.FullName).ToHashSet();
            foreach (var type in other.TopLevelTypes.Where(t => t.Name != "<Module>" && have.Contains(t.FullName)))
                type.Name = type.Name + "_" + other.Assembly.Name!.ToString().Replace('.', '_');
            var cloner = new MemberCloner(main);
            foreach (var type in other.TopLevelTypes.Where(t => t.Name != "<Module>")) cloner.Include(type, recursive: true);
            var result = cloner.Clone();
            foreach (var type in result.ClonedTopLevelTypes) main.TopLevelTypes.Add(type);
            Console.WriteLine($"flattened {result.ClonedTopLevelTypes.Count} top-level types from {Path.GetFileName(path)}");
        }
        // written and read back: the clones' references are new objects that the module's reference table (GetImportedTypeReferences)
        // only lists once written - a reference of a flattened assembly to another (AssetAssistant -> DebugLog) would keep its old scope
        { using var ms = new MemoryStream(); main.Write(ms); main = Modules.Load(ms.ToArray()); }
        // the player's own assemblies: type full name -> assembly
        var playerTypes = new Dictionary<string, AssemblyDefinition>();
        var playerNames = new HashSet<string>();
        foreach (var f in Directory.GetFiles(managed, "*.dll"))
        {
            var n = Path.GetFileNameWithoutExtension(f);
            playerNames.Add(n);
            if (n.StartsWith("System") || n.StartsWith("Microsoft") || n is "mscorlib" or "netstandard" or "Assembly-CSharp") continue;
            try { var m = Modules.Load(f); foreach (var t in m.TopLevelTypes) playerTypes.TryAdd(t.FullName, m.Assembly!); } catch { }
        }
        int own = 0, moved = 0; var missing = new SortedSet<string>();
        var scopes = new Dictionary<string, AssemblyReference>();
        foreach (var tr in main.GetImportedTypeReferences().ToList())
        {
            if (tr.Scope is not AssemblyReference ar) continue;   // nested: through the declaring reference
            var an = ar.Name!.ToString();
            if (otherNames.Contains(an)) { tr.Scope = main; own++; continue; }
            if (playerNames.Contains(an) || an is "mscorlib" or "netstandard" || an.StartsWith("System")) continue;
            if (playerTypes.TryGetValue(tr.FullName, out var def))
            {
                if (!scopes.TryGetValue(def.Name!, out var nr)) scopes[def.Name!] = nr = (AssemblyReference)main.DefaultImporter.ImportScope(new AssemblyReference(def));
                tr.Scope = nr; moved++;
            }
            else missing.Add(an + ": " + tr.FullName);
        }
        // one assembly now, and the generated bodies come from native code, which has no access checks (a game type reads another's
        // private field: FontManager..ctor -> FontAssetLoader.loadTaskList): every private / family member and nested type becomes
        // at least assembly-visible (what graft patch does for the members its merged code names)
        int relaxed = 0;
        foreach (var t in main.GetAllTypes())
        {
            if (t.IsNested && (t.Attributes & TypeAttributes.VisibilityMask) is TypeAttributes.NestedPrivate or TypeAttributes.NestedFamily or TypeAttributes.NestedFamilyAndAssembly)
            { t.Attributes = (t.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedAssembly; relaxed++; }
            foreach (var f in t.Fields)
                if ((f.Attributes & FieldAttributes.FieldAccessMask) is FieldAttributes.Private or FieldAttributes.Family or FieldAttributes.FamilyAndAssembly)
                { f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | ((f.Attributes & FieldAttributes.FieldAccessMask) == FieldAttributes.Family ? FieldAttributes.FamilyOrAssembly : FieldAttributes.Assembly); relaxed++; }
            foreach (var m in t.Methods)
                if ((m.Attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Private or MethodAttributes.Family or MethodAttributes.FamilyAndAssembly or MethodAttributes.CompilerControlled
                    && !(m.IsVirtual && (m.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Family))
                { m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | ((m.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Family ? MethodAttributes.FamilyOrAssembly : MethodAttributes.Assembly); relaxed++; }
        }
        Console.WriteLine($"{relaxed} private / family members and nested types made assembly-visible");
        Console.WriteLine($"references: {own} to the flattened types, {moved} moved to the player's assemblies ({string.Join(", ", scopes.Keys)}), {missing.Count} not found");
        foreach (var m in missing.Take(20)) Console.WriteLine("  not in the player: " + m);
        // assemblies the result still references that the player's Managed folder lacks (the runtime may still resolve BCL facades)
        var used = main.GetImportedTypeReferences().Select(t => t.Scope).OfType<AssemblyReference>().Select(a => a.Name!.ToString()).Distinct();
        foreach (var a in used.Where(a => !playerNames.Contains(a) && !otherNames.Contains(a)).OrderBy(a => a)) Console.WriteLine("  referenced, not in Managed: " + a);
        main.Write(outPath);
    }
}

