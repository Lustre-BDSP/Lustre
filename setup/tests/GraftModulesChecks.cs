// Checks for Assets/Scripts/_Ours/Player/Graft/Modules.cs (run by run_graft_modules.py): a module's references resolve from its own
// folder and the resolver's search directories only, never from anywhere else on the machine (on Windows AsmResolver's default
// context for a .NET Framework module also probes the GAC: a Windows first start threw in Patch.Relax, "Assembly 'System.Core,
// ...' is already present in this context"). Optional third argument: a Mono prefix (<...>/lib/mono, with 4.5/ and gac/) to show
// that the same resolution through a .NET Framework resolver with a GAC does reach the machine. field_type (PatchFieldType.Parse)
// classifies a referenced type through the module's folder or the folders Modules.KindsFrom gives it (the player patches a copy
// without the core library beside it), and stops when neither has it - never a class signature for a value type.
using System;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;
using Lustre.Graft;

static class GraftModulesChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static TypeReference DepType(ModuleDefinition module) =>
        module.GetImportedTypeReferences().OfType<TypeReference>().Single(t => t.FullName == "Dep.Thing");

    static bool Resolves(ModuleDefinition module) => DepType(module).TryResolve(module.RuntimeContext!, out TypeDefinition _);

    static int Main(string[] args)
    {
        string app = args[0], elsewhere = args[1];
        string appDll = Path.Combine(app, "App.dll"), dep = Path.Combine(elsewhere, "Dep.dll");

        var module = Modules.Load(appDll);
        Check(module.RuntimeContext?.AssemblyResolver is LocalAssemblyResolver, "a loaded module's context resolves with LocalAssemblyResolver");
        Check(!Resolves(module), "a reference that is only in another folder does not resolve");

        var fromMemory = Modules.Load(File.ReadAllBytes(appDll));
        Check(fromMemory.RuntimeContext?.AssemblyResolver is LocalAssemblyResolver, "a module read from memory gets LocalAssemblyResolver too");
        Check(!Resolves(fromMemory), "a module read from memory resolves nothing outside its search directories");

        var withSearch = Modules.Resolver;
        Modules.Resolver = p => { var r = new LocalAssemblyResolver(p); r.SearchDirectories.Add(elsewhere); return r; };
        Check(Resolves(Modules.Load(appDll)), "a search directory the caller adds resolves");
        Modules.Resolver = withSearch;

        File.Copy(dep, Path.Combine(app, "Dep.dll"));
        Check(Resolves(Modules.Load(appDll)), "a reference beside the module resolves");
        var beside = Modules.Load(appDll);
        Check(PatchFieldType.Parse(beside, "Dep.Value") is TypeDefOrRefSignature { IsValueType: true }, "field_type: a value type beside the module is one");
        File.Delete(Path.Combine(app, "Dep.dll"));

        // field_type: the referenced type's kind
        var alone = Modules.Load(appDll);
        string? stopped = null;
        try { PatchFieldType.Parse(alone, "Dep.Value"); } catch (InvalidOperationException e) { stopped = e.Message; }
        Check(stopped != null && stopped.Contains("Dep.Value"), "field_type: a type whose assembly is not found stops the step (no class guess)");
        try { PatchFieldType.Parse(alone, "Dep.Thing"); stopped = null; } catch (InvalidOperationException e) { stopped = e.Message; }
        Check(stopped != null, "field_type: ...for a class too (a class is not assumed either)");
        Modules.KindsFrom(alone, elsewhere);
        Check(PatchFieldType.Parse(alone, "Dep.Value") is TypeDefOrRefSignature { IsValueType: true }, "field_type: a value type in a KindsFrom folder is one");
        Check(PatchFieldType.Parse(alone, "Dep.Thing") is TypeDefOrRefSignature { IsValueType: false }, "field_type: a class in a KindsFrom folder is a class");
        Check(PatchFieldType.Parse(alone, "Dep.Value[]") is SzArrayTypeSignature { BaseType: TypeDefOrRefSignature { IsValueType: true } },
              "field_type: an array of it keeps the value type");
        Check(!Resolves(alone), "KindsFrom leaves the module's own resolution as it was");

        if (args.Length > 2)
        {
            // what the default resolver of a .NET Framework module does on a machine with a GAC: System.Core comes from the machine
            string mono = args[2];
            var gac = new DotNetFxAssemblyResolver(new DotNetFxInstallation(new Version(4, 0), Path.Combine(mono, "4.5"),
                Path.Combine(mono, "4.5", "Facades"), new[] { new GacDirectory(Path.Combine(mono, "gac"), "") }, Array.Empty<GacDirectory>()),
                new AsmResolver.DotNet.Serialized.ModuleReaderParameters());
            var core = new AssemblyReference("System.Core", new Version(4, 0, 0, 0)) { PublicKeyOrToken = new byte[] { 0xb7, 0x7a, 0x5c, 0x56, 0x19, 0x34, 0xe0, 0x89 } };
            Check(gac.ProbeAssemblyFilePath(core, module) != null, "(contrast) a .NET Framework resolver with a GAC finds System.Core on the machine");
            Check(new LocalAssemblyResolver(new AsmResolver.DotNet.Serialized.ModuleReaderParameters()).ProbeAssemblyFilePath(core, module) == null,
                  "LocalAssemblyResolver does not, on the same machine");
        }
        Console.WriteLine(failures == 0 ? "graft modules: all checks passed" : "graft modules: " + failures + " failed");
        return failures == 0 ? 0 : 1;
    }
}
