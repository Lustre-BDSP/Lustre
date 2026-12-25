#nullable enable
using System;
using System.IO;
using System.Runtime.CompilerServices;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Serialized;

namespace Lustre.Graft;

/// <summary>
/// Every module the graft steps read, with references that resolve the same on every machine: from the module's own folder and
/// the search directories a caller adds, never from the machine. AsmResolver's default context for a .NET Framework module (the
/// game's code is one) also probes the .NET Framework install and the GAC on Windows, and Mono's on Linux and macOS. On a
/// Windows first start Patch.Relax resolved System.Core from the GAC, and resolving it again under another identity threw
/// "Assembly 'System.Core, ...' is already present in this context". Even where nothing throws, what resolves from the machine
/// changes which members Relax and the graft find, so the game assembly would differ from the hash the player was built with.
/// A machine without those installs (the Linux build machine) resolved exactly this already, so its results are unchanged.
/// </summary>
public static class Modules
{
    /// <summary>The resolver a loaded module's context gets (tests swap it to show what a machine's GAC would change).</summary>
    internal static Func<ModuleReaderParameters, IAssemblyResolver> Resolver = p => new LocalAssemblyResolver(p);

    public static ModuleDefinition Load(string path)
    {
        path = Path.GetFullPath(path);
        var parameters = new ModuleReaderParameters(Path.GetDirectoryName(path)!);
        // read once without a context, for its target runtime and core library; then registered in its own context
        return InContext(ModuleDefinition.FromFile(path, parameters, false), parameters, path);
    }

    /// <summary>A module from memory (a step's own output read back): no folder, so only the search directories resolve.</summary>
    public static ModuleDefinition Load(byte[] image)
    {
        var parameters = new ModuleReaderParameters();
        return InContext(ModuleDefinition.FromBytes(image, parameters, false), parameters, "the module image");
    }

    static ModuleDefinition InContext(ModuleDefinition module, ModuleReaderParameters parameters, string what)
    {
        var assembly = module.Assembly ?? throw new BadImageFormatException("no assembly in " + what);
        var corLib = module.CorLibTypeFactory.CorLibScope.GetAssembly() ?? assembly;
        new RuntimeContext(module.OriginalTargetRuntime, Resolver(parameters), corLib, parameters).AddAssembly(assembly);
        return assembly.ManifestModule == module ? module : throw new BadImageFormatException("no manifest module in " + what);
    }

    static readonly ConditionalWeakTable<ModuleDefinition, RuntimeContext> kinds = new();

    /// <summary>Folders to tell a referenced type's kind from (value type or class: PatchFieldType) when the module's own folder
    /// does not hold its assembly - in the player the edit layer patches a copy beside a few game assemblies only, without the
    /// core library or Unity's modules (EditLayer: the generated folder). A context of its own: the module's own resolution, and
    /// so everything else the graft resolves, stays as it is.</summary>
    public static void KindsFrom(ModuleDefinition module, params string[] directories)
    {
        if (directories.Length == 0) return;
        var parameters = new ModuleReaderParameters(Path.GetFullPath(directories[0]));
        var resolver = new LocalAssemblyResolver(parameters);
        foreach (var directory in directories) resolver.SearchDirectories.Add(Path.GetFullPath(directory));
        var corLib = module.CorLibTypeFactory.CorLibScope.GetAssembly() ?? module.Assembly
                     ?? throw new BadImageFormatException("no assembly in " + module.Name);
        kinds.AddOrUpdate(module, new RuntimeContext(module.OriginalTargetRuntime, resolver, corLib, parameters));
    }

    /// <summary>The definition of a type the module references: through the module's own context, else the folders
    /// <see cref="KindsFrom"/> gave it; null when neither has its assembly.</summary>
    public static TypeDefinition? Definition(ITypeDefOrRef type)
    {
        if (type is TypeDefinition definition) return definition;
        var module = type.ContextModule;
        foreach (var context in new[] { module?.RuntimeContext, module != null && kinds.TryGetValue(module, out var k) ? k : null })
        {
            if (context == null) continue;
            try { if (type.Resolve(context) is { } found) return found; }
            catch (Exception) { }      // (an assembly that does not load counts as one that is not there)
        }
        return null;
    }
}

/// <summary>Resolves an assembly from the folder of the module that references it, then from <see cref="AssemblyResolverBase.SearchDirectories"/>;
/// nothing else (no GAC, no .NET Framework, Mono or .NET install).</summary>
public sealed class LocalAssemblyResolver : AssemblyResolverBase
{
    public LocalAssemblyResolver(ModuleReaderParameters parameters) : base(parameters) { }

    public override string? ProbeAssemblyFilePath(AssemblyDescriptor assembly, ModuleDefinition? originModule)
    {
        if (originModule?.FilePath is { Length: > 0 } file && Path.GetDirectoryName(file) is { Length: > 0 } dir
            && ProbeDirectory(assembly, dir) is { } found)
            return found;
        foreach (var directory in SearchDirectories)
            if (ProbeDirectory(assembly, directory) is { } path)
                return path;
        return null;
    }
}
