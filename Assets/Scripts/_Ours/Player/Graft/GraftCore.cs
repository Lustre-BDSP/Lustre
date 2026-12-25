// Lustre.Graft: GraftCore.cs - splices generated method bodies into another assembly.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Collections;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;
using AsmResolver.PE.DotNet.Metadata.Tables;

namespace Lustre.Graft;

sealed class GraftException(string status, string message) : Exception(message)
{
    public string Status { get; } = status;
}

// the player's Managed folder: every type by full name, the game assembly's own first
sealed class Universe
{
    public ModuleDefinition Target { get; }
    // <PrivateImplementationDetails> static data the recovered bodies use (array initializers), copied into the player once
    public readonly Dictionary<FieldDefinition, FieldDefinition> PrivateData = new();
    public readonly Dictionary<uint, TypeDefinition> PrivateSizes = new();
    public TypeDefinition? PrivateHolder;
    public MethodDefinition? StringHash;
    public readonly Dictionary<string, MethodDefinition> StringCreators = new();
    private readonly Dictionary<string, TypeDefinition> _types = new();
    private readonly Dictionary<string, TypeDefinition> _targetTypes = new();

    public Universe(string targetPath, string managedDir)
    {
        Target = Modules.Load(targetPath);
        foreach (var type in Target.GetAllTypes())
        {
            _targetTypes[type.FullName] = type;
            _types[type.FullName] = type;
        }

        var files = Directory.GetFiles(managedDir, "*.dll")
            .Where(f => Path.GetFileName(f) != Path.GetFileName(targetPath))
            .OrderBy(f => Path.GetFileName(f) == "System.Private.CoreLib.dll" ? 0 : 1).ThenBy(f => f, StringComparer.Ordinal);
        foreach (var file in files)
        {
            ModuleDefinition module;
            try { module = Modules.Load(file); }
            catch { continue; }
            foreach (var type in module.GetAllTypes())
                if (!_types.TryGetValue(type.FullName, out var known) || !IsVisible(known) && IsVisible(type))
                    _types[type.FullName] = type;
        }
    }

    private static bool IsVisible(TypeDefinition type) => type.IsPublic || type.IsNestedPublic;

    // compiler-generated members matched by shape (Generated.cs), set once the source module is known
    public GeneratedMap Generated { get; private set; }
    private HashSet<string> _sourceGenerated = new();

    // (2026-12-02) source methods that must be spliced together or not at all (closures mapped onto one the player's compiler
    // merged: their lambdas read the fields where our parent put them, through the added links), source method -> group;
    // a group whose player side creates the merged closure in a method none of ours replaces is refused whole (Refused)
    public readonly Dictionary<MethodDefinition, string> Groups = new();
    public readonly Dictionary<string, string> Refused = new();

    void MergedGroups(ModuleDefinition source)
    {
        if (Generated.Merged.Count == 0) return;
        var byType = Generated.Merged.ToDictionary(p => p.Key.FullName, p => p.Value.FullName);
        string? GroupOfType(string? name) => name != null && byType.TryGetValue(name, out var g) ? g : null;
        string? GroupOfSig(TypeSignature? sig) => sig switch
        {
            null => null,
            GenericInstanceTypeSignature gi => GroupOfType(gi.GenericType.FullName) ?? gi.TypeArguments.Select(GroupOfSig).FirstOrDefault(x => x != null),
            _ => GroupOfType(sig.GetUnderlyingTypeDefOrRef()?.FullName),
        };
        string? GroupOf(object? operand) => operand switch
        {
            IFieldDescriptor f => GroupOfType(f.DeclaringType?.FullName) ?? GroupOfSig(f.Signature?.FieldType),
            IMethodDescriptor m => GroupOfType(m.DeclaringType?.FullName),
            ITypeDefOrRef t => GroupOfType(t.FullName),
            _ => null,
        };
        // a method using closures of several groups joins them (union-find over the groups' player closures)
        var parent = new Dictionary<string, string>();
        string Find(string g) => parent.TryGetValue(g, out var p) && p != g ? parent[g] = Find(p) : g;
        var uses = new Dictionary<MethodDefinition, List<string>>();
        foreach (var type in source.GetAllTypes())
            foreach (var method in type.Methods)
            {
                var found = new List<string?> { GroupOfType(type.FullName) };
                if (method.CilMethodBody is { } body)
                {
                    found.AddRange(body.Instructions.Select(i => GroupOf(i.Operand)));
                    found.AddRange(body.LocalVariables.Select(v => GroupOfSig(v.VariableType)));
                }
                var groups = found.Where(g => g != null).Select(g => g!).Distinct().ToList();
                if (groups.Count == 0) continue;
                uses[method] = groups;
                foreach (var g in groups.Skip(1)) parent[Find(g)] = Find(groups[0]);
            }
        foreach (var (method, groups) in uses) Groups[method] = Find(groups[0]);
        // the player's methods that use a merged closure must all be replaced by members of its group
        var replaced = Groups.Keys.Select(FindTargetMethod).Where(m => m != null).ToHashSet();
        foreach (var merged in Generated.Merged.Values.Distinct())
            foreach (var t in Target.GetAllTypes())
                foreach (var m in t.Methods)
                    if (m.DeclaringType != merged && m.CilMethodBody is { } body && !replaced.Contains(m)
                        && body.Instructions.Any(i => i.Operand is IMemberDescriptor d && (d.DeclaringType?.FullName == merged.FullName
                            || d is ITypeDefOrRef r && r.FullName == merged.FullName)))
                        Refused[Find(merged.FullName)] = $"the player uses the merged closure {merged.Name} in {Keys.Of(m)}, which no generated method replaces";
    }

    public void MapGenerated(ModuleDefinition source)
    {
        Generated = new GeneratedMap(source, Target);
        _sourceGenerated = source.GetAllTypes().Where(t => t.FullName.Contains('<')).Select(t => t.FullName).ToHashSet();
        MergedGroups(source);
        Console.Error.WriteLine($"generated members: {Generated.TypesMatched} types, {Generated.MethodsMatched} methods matched, {Generated.Ambiguous} ambiguous");
    }

    // a source type name: a compiler-generated one only through its match (a same-named player type may be another closure)
    public TypeDefinition Find(string fullName)
    {
        if (Generated?.TypeNames.TryGetValue(fullName, out var renamed) == true)
            return _types.GetValueOrDefault(renamed);
        if (_sourceGenerated.Contains(fullName))
            return null;
        return _types.GetValueOrDefault(fullName);
    }

    public static bool IsGeneratedLambda(string name) => name.StartsWith('<') && name.IndexOf('>') is var c and > 0 && c + 1 < name.Length && name[c + 1] is 'b' or 'g';

    // the player's method a source method stands for: same declaring type (in the game assembly), name and signature - or, for a
    // compiler-generated one, its match
    public MethodDefinition FindTargetMethod(MethodDefinition source)
    {
        if (Generated?.Methods.TryGetValue(source, out var matched) == true)
            return matched;
        var typeName = Generated?.TypeNames.GetValueOrDefault(source.DeclaringType!.FullName) ?? source.DeclaringType!.FullName;
        if (_sourceGenerated.Contains(source.DeclaringType!.FullName) && Generated?.TypeNames.ContainsKey(source.DeclaringType.FullName) != true)
            return null;
        if (IsGeneratedLambda(source.Name!) || !_targetTypes.TryGetValue(typeName, out var type))
            return null;
        return Lookup.Method(type, source.Name, source.Signature!, source.GenericParameters.Count);
    }
}

/// <summary>What a graft leaves in static fields: the source module, the instructions it rewrapped, the field accessors it made.
/// Dropped once the game assembly is built: the first start converts the game's data next, and each full collection there
/// would walk those module graphs again (2026-12-12: 450 MB live after the graft made 723 collections take 147 s).</summary>
public static class GraftStatics
{
    public static void Release()
    {
        Lookup.SourceModule = null;
        Lookup.Rename = new();
        Patch.ReleaseStatics();
        GeneratedMap.ReleaseStatics();
    }
}

static class Lookup
{
    // a canonical text for a type signature: the same type reads the same from any module
    // compiler-generated source type names -> the player's (GeneratedMap), so signatures naming a closure compare equal
    public static Dictionary<string, string> Rename = new();
    // (2026-12-01) only the SOURCE module's names are renamed: a player closure may carry the same name as a different source
    // closure (player <>c__DisplayClass280_0 vs source 280_0 -> player 272_0)
    public static ModuleDefinition? SourceModule;
    static string Name(ITypeDescriptor t) => SourceModule != null && t is IModuleProvider { ContextModule: { } m } && !ReferenceEquals(m, SourceModule)
        ? t.FullName : Rename.GetValueOrDefault(t.FullName) ?? t.FullName;

    public static string Key(TypeSignature s) => s switch
    {
        CorLibTypeSignature c => c.FullName,
        GenericInstanceTypeSignature g => Name(g.GenericType) + "<" + string.Join(",", g.TypeArguments.Select(Key)) + ">",
        SzArrayTypeSignature a => Key(a.BaseType) + "[]",
        ArrayTypeSignature a => Key(a.BaseType) + "[" + a.Dimensions.Count + "]",
        ByReferenceTypeSignature r => Key(r.BaseType) + "&",
        PointerTypeSignature p => Key(p.BaseType) + "*",
        PinnedTypeSignature p => Key(p.BaseType),
        CustomModifierTypeSignature m => Key(m.BaseType),
        GenericParameterSignature gp => (gp.ParameterType == GenericParameterType.Type ? "!" : "!!") + gp.Index,
        TypeDefOrRefSignature t => Name(t.Type),
        _ => s.FullName,
    };

    public static bool Same(MethodSignature a, MethodSignature b) =>
        a.HasThis == b.HasThis && a.ParameterTypes.Count == b.ParameterTypes.Count && Key(a.ReturnType) == Key(b.ReturnType)
        && a.ParameterTypes.Zip(b.ParameterTypes).All(p => Key(p.First) == Key(p.Second));

    // (an explicit interface implementation: uDPR's source writes `global::IObjectPoolInstance.GetGameObject()`, and Roslyn keeps
    // the global:: in the method's name; Cpp2IL names it IObjectPoolInstance.GetGameObject - the same method)
    public static string PlainName(string name) => name.Replace("global::", "");

    public static MethodDefinition Method(TypeDefinition type, string name, MethodSignature signature, int genericCount) =>
        type.Methods.FirstOrDefault(m => m.Name == name && m.GenericParameters.Count == genericCount && Same(m.Signature!, signature))
        ?? type.Methods.FirstOrDefault(m => PlainName(m.Name!) == PlainName(name) && m.GenericParameters.Count == genericCount && Same(m.Signature!, signature));
}

// one source body rewritten against the player's assemblies
sealed class Mapper(Universe universe, MethodDefinition source, MethodDefinition target)
{
    private ModuleDefinition Module => universe.Target;

    public CilMethodBody Body()
    {
        var from = source.CilMethodBody!;
        var body = new CilMethodBody { InitializeLocals = from.InitializeLocals };
        var locals = new Dictionary<CilLocalVariable, CilLocalVariable>();
        foreach (var local in from.LocalVariables)
        {
            var copy = new CilLocalVariable(Sig(local.VariableType));
            body.LocalVariables.Add(copy);
            locals[local] = copy;
        }

        var instructions = new Dictionary<CilInstruction, CilInstruction>();
        foreach (var instruction in from.Instructions)
        {
            var copy = new CilInstruction(instruction.OpCode);
            body.Instructions.Add(copy);
            instructions[instruction] = copy;
        }

        ICilLabel Label(ICilLabel label) => label is CilInstructionLabel { Instruction: { } at } && instructions.TryGetValue(at, out var mapped)
            ? new CilInstructionLabel(mapped)
            : throw new GraftException("label", "a branch to no instruction");

        ZeroStores(from, instructions);
        foreach (var (instruction, copy) in instructions)
            if (copy.Operand == null) copy.Operand = instruction.Operand switch
            {
                null => null,
                string or sbyte or byte or short or int or long or float or double => instruction.Operand,
                ICilLabel label => Label(label),
                IList<ICilLabel> labels => labels.Select(Label).ToList(),
                CilLocalVariable local => locals[local],
                Parameter parameter => parameter.Index < 0 ? target.Parameters.ThisParameter : target.Parameters[parameter.Index],
                MemberReference { IsField: true } field => Field(field),
                MemberReference method => Method(method),
                IFieldDescriptor field => Field(field),
                IMethodDescriptor method => Method(method),
                ITypeDefOrRef type => Type(type),
                var other => throw new GraftException("operand", "operand " + other.GetType().Name),
            };

        foreach (var handler in from.ExceptionHandlers)
            body.ExceptionHandlers.Add(new CilExceptionHandler
            {
                HandlerType = handler.HandlerType,
                TryStart = Label(handler.TryStart!),
                TryEnd = Label(handler.TryEnd!),
                HandlerStart = Label(handler.HandlerStart!),
                HandlerEnd = Label(handler.HandlerEnd!),
                FilterStart = handler.FilterStart == null ? null : Label(handler.FilterStart),
                ExceptionType = handler.ExceptionType == null ? null : Type(handler.ExceptionType),
            });
        Devirtualized(body, target.CilMethodBody, Module.RuntimeContext);
        return body;
    }

    // (2026-12-02) a struct field whose type the engine changed (RaycastHit.m_Collider int -> EntityId, FaceInfo.m_PointSize
    // int -> float) can still take the one value both types share, zero: `ldc.i4 0; stfld F` (IL2CPP's inlined `= default`)
    // becomes `ldflda F'; initobj T'` - the same address operand, the field zeroed whatever its type. Only an integer zero
    // directly before the store, no branch into the store (the value on another path is unknown), a value-type field in the
    // player on a non-generic owner; every other use of such a field still refuses.
    private void ZeroStores(CilMethodBody from, Dictionary<CilInstruction, CilInstruction> instructions)
    {
        var targets = new HashSet<CilInstruction>();
        foreach (var i in from.Instructions)
            switch (i.Operand)
            {
                case CilInstructionLabel { Instruction: { } at }: targets.Add(at); break;
                case IList<ICilLabel> labels: foreach (var l in labels) if (l is CilInstructionLabel { Instruction: { } a }) targets.Add(a); break;
            }
        foreach (var h in from.ExceptionHandlers)
            foreach (var l in new[] { h.TryStart, h.HandlerStart, h.FilterStart })
                if (l is CilInstructionLabel { Instruction: { } at }) targets.Add(at);
        var list = from.Instructions;
        for (var n = 1; n < list.Count; n++)
        {
            var store = list[n]; var zero = list[n - 1];
            if (store.OpCode.Code != CilCode.Stfld || store.Operand is not IFieldDescriptor field || field.DeclaringType is TypeSpecification
                || targets.Contains(store) || !zero.IsLdcI4() || zero.GetLdcI4Constant() != 0)
                continue;
            IFieldDescriptor? loose;
            try { loose = Field(field, sameType: false); } catch (GraftException) { continue; }   // refused again by the operand pass
            if (loose is not { Signature.FieldType: { } playerType } mapped
                || Lookup.Key(playerType) == Lookup.Key(field.Signature!.FieldType) || !playerType.IsValueType
                || playerType is GenericParameterSignature || field.Signature!.FieldType is not CorLibTypeSignature)
                continue;
            var (ldflda, initobj) = (instructions[zero], instructions[store]);
            ldflda.OpCode = CilOpCodes.Ldflda; ldflda.Operand = mapped;
            initobj.OpCode = CilOpCodes.Initobj; initobj.Operand = Module.DefaultImporter.ImportType(playerType.ToTypeDefOrRef());
        }
    }

    // (2026-12-01) IL2CPP devirtualizes calls it can prove (sealed receivers, exact types) into direct calls. Where the
    // player's own body calls that method ONLY virtually (callvirt, never a plain `call` = no base.M() in the source), the
    // direct call is such a devirtualization: callvirt dispatches to the same implementation (and keeps it right if the
    // recovered target was a base declaration). A method the player also calls non-virtually is left alone.
    internal static void Devirtualized(CilMethodBody body, CilMethodBody? player, RuntimeContext? context)
    {
        if (player == null || context == null) return;
        // the full method: declaring type, name and signature (generic instantiation included) - another overload is no evidence
        static string? Name(CilInstruction i) => i.Operand is IMethodDescriptor d ? d.FullName : null;
        var virtualOnly = player.Instructions.Where(i => i.OpCode.Code == CilCode.Callvirt).Select(Name).Where(n => n != null).ToHashSet();
        virtualOnly.ExceptWith(player.Instructions.Where(i => i.OpCode.Code == CilCode.Call).Select(Name).Where(n => n != null));
        foreach (var instruction in body.Instructions)
            if (instruction.OpCode.Code == CilCode.Call && instruction.Operand is IMethodDescriptor { Signature.HasThis: true } method
                && Name(instruction) is { } name && virtualOnly.Contains(name)
                && method.TryResolve(context, out var definition) && definition is { IsVirtual: true, DeclaringType.IsValueType: false })
                instruction.OpCode = CilOpCodes.Callvirt;
    }

    private TypeDefinition Definition(ITypeDescriptor type)
    {
        var name = type is TypeSpecification { Signature: GenericInstanceTypeSignature g } ? g.GenericType.FullName : type.FullName;
        return universe.Find(name) ?? throw new GraftException("type", "the player has no type " + name);
    }

    public ITypeDefOrRef Type(ITypeDefOrRef type)
    {
        if (type is TypeSpecification specification)
            return new TypeSpecification(Sig(specification.Signature!));
        var definition = Definition(type);
        return definition.DeclaringModule == Module ? definition : Module.DefaultImporter.ImportType(definition);
    }

    public TypeSignature Sig(TypeSignature signature) => signature switch
    {
        CorLibTypeSignature c => Module.CorLibTypeFactory.FromElementType(c.ElementType)!,
        GenericInstanceTypeSignature g => Type(g.GenericType).MakeGenericInstanceType(Definition(g.GenericType).IsValueType, g.TypeArguments.Select(Sig).ToArray()),
        SzArrayTypeSignature a => Sig(a.BaseType).MakeSzArrayType(),
        ArrayTypeSignature a => new ArrayTypeSignature(Sig(a.BaseType), a.Dimensions.ToArray()),
        ByReferenceTypeSignature r => Sig(r.BaseType).MakeByReferenceType(),
        PointerTypeSignature p => Sig(p.BaseType).MakePointerType(),
        PinnedTypeSignature p => Sig(p.BaseType).MakePinnedType(),
        CustomModifierTypeSignature m => new CustomModifierTypeSignature(Type(m.ModifierType), m.IsRequired, Sig(m.BaseType)),
        GenericParameterSignature gp => new GenericParameterSignature(Module, gp.ParameterType, gp.Index),
        TypeDefOrRefSignature t => TypeSig(t.Type),
        _ => throw new GraftException("type", "type signature " + signature.GetType().Name),
    };

    private TypeSignature TypeSig(ITypeDefOrRef type)
    {
        var definition = Definition(type);
        var imported = definition.DeclaringModule == Module ? (ITypeDefOrRef)definition : Module.DefaultImporter.ImportType(definition);
        return imported.ToTypeSignature(definition.IsValueType);
    }

    public IMethodDescriptor Method(IMethodDescriptor method)
    {
        // (2026-12-01) a string switch's <PrivateImplementationDetails>.ComputeStringHash: the player's compiler made none, so an
        // identical copy (Roslyn's FNV-1a over the UTF-16 chars) is built into <GraftPrivateImplementationDetails>
        if (method.DeclaringType?.FullName == "<PrivateImplementationDetails>" && method.Name == "ComputeStringHash"
            && method.Signature is { ParameterTypes.Count: 1 } hashSignature && hashSignature.ParameterTypes[0].FullName == "System.String")
            return StringHash();
        // (2026-12-02) Mono implements `new string(char*)` (and every string constructor) as an instance method CreateString with
        // the constructor's parameters, called on a null `this`: IL2CPP's code is `ldnull; <args>; call String::CreateString`.
        // .NET has the constructors only, so a static twin taking the null first builds the string with the same-parameter one
        if (method.DeclaringType?.FullName == "System.String" && method.Name == "CreateString" && method.Signature is { HasThis: true } create
            && create.ReturnType.FullName == "System.String" && create.GenericParameterCount == 0)
            return StringCreator(create);
        if (method is MethodSpecification specification)
        {
            var generic = (IMethodDefOrRef)Method(specification.Method!);
            return new MethodSpecification(generic, new GenericInstanceMethodSignature(specification.Signature!.TypeArguments.Select(Sig).ToArray()));
        }

        if (method is MethodDefinition sourceDefinition && universe.Generated?.Methods.TryGetValue(sourceDefinition, out var matched) == true)
            return matched.DeclaringModule == Module ? matched : Module.DefaultImporter.ImportMethod(matched);
        // (2026-12-02) a lambda of a generic closure is named through its instantiation (<>c__DisplayClass9_0<!0>::<Find>b__0, a
        // member reference on a type specification): the lambda definition it names - one, by name and signature - pairs through
        // the generated map like a plain reference, on the player's closure instantiated with the mapped type arguments
        if (Universe.IsGeneratedLambda(method.Name!) && method is MemberReference { Parent: TypeSpecification { Signature: GenericInstanceTypeSignature instance } spec }
            && instance.GenericType is TypeDefinition sourceClosure)
        {
            var named = sourceClosure.Methods.Where(m => m.Name == method.Name
                && new SignatureComparer().Equals(m.Signature, method.Signature)).ToList();
            if (named.Count == 1 && universe.Generated?.Methods.TryGetValue(named[0], out var lambda) == true)
                return new MemberReference(Type(spec), lambda.Name, Module.DefaultImporter.ImportMethodSignature(lambda.Signature!));
        }
        if (Universe.IsGeneratedLambda(method.Name!))
            throw new GraftException("member", $"no match for the compiler-generated {method.DeclaringType?.FullName}::{method.Name}");
        var declaring = method.DeclaringType ?? throw new GraftException("member", "a method without a declaring type");
        // a multi-dimensional array's runtime-provided members (new T[a, b] = newobj T[,]::.ctor(int32, int32);
        // Get / Set / Address): no definition to look up - the same member on the player's own array type
        if (declaring is TypeSpecification { Signature: ArrayTypeSignature } && method.Signature is { } arraySignature)
            return new MemberReference(Type((ITypeDefOrRef)declaring), method.Name,
                new MethodSignature(arraySignature.Attributes, Sig(arraySignature.ReturnType), arraySignature.ParameterTypes.Select(Sig)));
        var owner = Definition(declaring);
        var genericCount = method is MethodDefinition md ? md.GenericParameters.Count : method.Signature!.GenericParameterCount;
        var found = Lookup.Method(owner, method.Name!, method.Signature!, genericCount);
        if (found == null)
        {
            // declared on a base class (a non-generic one: the reference can name it directly)
            for (var current = Base(owner); current != null && found == null; current = Base(current))
            {
                found = Lookup.Method(current, method.Name!, method.Signature!, genericCount);
                if (found != null && current.GenericParameters.Count > 0)
                    throw new GraftException("member", $"{owner.FullName}::{method.Name} is on a generic base class");
                if (found != null)
                    return found.DeclaringModule == Module ? found : Module.DefaultImporter.ImportMethod(found);
            }

            throw new GraftException("member", $"the player has no {owner.FullName}::{method.Name}({string.Join(",", method.Signature!.ParameterTypes.Select(Lookup.Key))})");
        }

        if (declaring is TypeSpecification)
            return new MemberReference(Type((ITypeDefOrRef)declaring), found.Name, Module.DefaultImporter.ImportMethodSignature(found.Signature!));
        return found.DeclaringModule == Module ? found : Module.DefaultImporter.ImportMethod(found);
    }

    // a Mono corlib field the IL2CPP build inlined -> the .NET field with the identical meaning and encoding
    private static readonly Dictionary<string, string> CorlibFieldAlias = new()
    {
        ["System.DateTime.dateData"] = "_dateData",   // ticks | kind << 62, both from the reference source
        ["System.String.m_stringLength"] = "_stringLength",   // the character count (Mono / .NET), read-only from game code
        ["System.Diagnostics.Stopwatch.is_running"] = "_isRunning",   // the running flag (Mono is_running / .NET _isRunning)
        // (2026-12-02) a foreach over a List<T> / a Nullable<T> test inlined: the same state under .NET's names and types
        ["System.Collections.Generic.List`1+Enumerator.current"] = "_current",   // the element MoveNext stored (T)
        ["System.Collections.Generic.List`1+Enumerator.index"] = "_index",   // the next index (int)
        ["System.Nullable`1.has_value"] = "hasValue",   // bool
        ["System.Net.IPEndPoint.m_Address"] = "_address",   // IPAddress
        ["System.Net.IPEndPoint.m_Port"] = "_port",   // int
    };

    private TypeDefinition PrivateHolder()
    {
        if (universe.PrivateHolder is { } existing) return existing;
        var holder = new TypeDefinition(null, "<GraftPrivateImplementationDetails>",
            TypeAttributes.NotPublic | TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.Class, Module.CorLibTypeFactory.Object.Type);
        Module.TopLevelTypes.Add(holder);
        universe.PrivateHolder = holder;
        return holder;
    }

    private MethodDefinition StringCreator(MethodSignature create)
    {
        var parameters = create.ParameterTypes.Select(Sig).ToArray();
        var key = string.Join(",", parameters.Select(p => p.FullName));
        if (universe.StringCreators.TryGetValue(key, out var made)) return made;
        var f = Module.CorLibTypeFactory;
        var ctor = new MemberReference(f.String.Type, ".ctor", MethodSignature.CreateInstance(f.Void, parameters));
        if (Module.RuntimeContext is not { } context || !f.String.Type.TryResolve(context, out var stringType) || !stringType.Methods.Any(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == parameters.Length
                && m.Signature!.ParameterTypes.Select(t => t.FullName).SequenceEqual(parameters.Select(t => t.FullName))))
            throw new GraftException("member", $"the player has no string constructor ({key}) for String::CreateString");
        var method = new MethodDefinition("CreateString" + universe.StringCreators.Count, MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig,
            MethodSignature.CreateStatic(f.String, new TypeSignature[] { f.String }.Concat(parameters)));
        var body = new CilMethodBody();
        for (var i = 1; i <= parameters.Length; i++) body.Instructions.Add(CilOpCodes.Ldarg, method.Parameters[i]);
        body.Instructions.Add(CilOpCodes.Newobj, ctor);
        body.Instructions.Add(CilOpCodes.Ret);
        method.CilMethodBody = body;
        PrivateHolder().Methods.Add(method);
        universe.StringCreators[key] = method;
        return method;
    }

    // uint ComputeStringHash(string s) { uint h = 0; if (s != null) { h = 2166136261; for (int i = 0; i < s.Length; i++) h = (s[i] ^ h) * 16777619; } return h; }
    private MethodDefinition StringHash()
    {
        if (universe.StringHash is { } made) return made;
        var f = Module.CorLibTypeFactory;
        var method = new MethodDefinition("ComputeStringHash", MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig,
            MethodSignature.CreateStatic(f.UInt32, new TypeSignature[] { f.String }));
        var body = new CilMethodBody { InitializeLocals = true };
        body.LocalVariables.Add(new CilLocalVariable(f.UInt32));
        body.LocalVariables.Add(new CilLocalVariable(f.Int32));
        var getChars = new MemberReference(f.String.Type, "get_Chars", MethodSignature.CreateInstance(f.Char, new TypeSignature[] { f.Int32 }));
        var getLength = new MemberReference(f.String.Type, "get_Length", MethodSignature.CreateInstance(f.Int32, System.Array.Empty<TypeSignature>()));
        var il = body.Instructions;
        var isNull = new CilInstructionLabel(); var loop = new CilInstructionLabel(); var condition = new CilInstructionLabel();
        il.Add(CilOpCodes.Ldarg_0); il.Add(CilOpCodes.Brfalse, isNull);
        il.Add(CilOpCodes.Ldc_I4, unchecked((int)2166136261u)); il.Add(CilOpCodes.Stloc_0);
        il.Add(CilOpCodes.Ldc_I4_0); il.Add(CilOpCodes.Stloc_1); il.Add(CilOpCodes.Br, condition);
        var loopStart = il.Add(CilOpCodes.Ldarg_0); loop.Instruction = loopStart;
        il.Add(CilOpCodes.Ldloc_1); il.Add(CilOpCodes.Callvirt, getChars); il.Add(CilOpCodes.Ldloc_0); il.Add(CilOpCodes.Xor);
        il.Add(CilOpCodes.Ldc_I4, 16777619); il.Add(CilOpCodes.Mul); il.Add(CilOpCodes.Stloc_0);
        il.Add(CilOpCodes.Ldloc_1); il.Add(CilOpCodes.Ldc_I4_1); il.Add(CilOpCodes.Add); il.Add(CilOpCodes.Stloc_1);
        var test = il.Add(CilOpCodes.Ldloc_1); condition.Instruction = test;
        il.Add(CilOpCodes.Ldarg_0); il.Add(CilOpCodes.Callvirt, getLength); il.Add(CilOpCodes.Blt, loop);
        il.Add(CilOpCodes.Ldloc_0); il.Add(CilOpCodes.Ret);
        var nullReturn = il.Add(CilOpCodes.Ldc_I4_0); isNull.Instruction = nullReturn;
        il.Add(CilOpCodes.Ret);
        method.CilMethodBody = body;
        PrivateHolder().Methods.Add(method);
        universe.StringHash = method;
        return method;
    }

    // ldtoken of a <PrivateImplementationDetails> RVA field (RuntimeHelpers.InitializeArray): the player's own copy has other
    // names, so the bytes are copied into <GraftPrivateImplementationDetails> in the player (one field per source field)
    private IFieldDescriptor? PrivateData(IFieldDescriptor field)
    {
        if (field.DeclaringType?.FullName != "<PrivateImplementationDetails>" || field.ContextModule?.RuntimeContext is not { } fieldContext || !field.TryResolve(fieldContext, out var source)
            || !source.IsStatic || source.FieldRva is not AsmResolver.IReadableSegment data) return null;
        if (universe.PrivateData.TryGetValue(source, out var copied)) return copied;
        var bytes = data.ToArray();
        var holder = universe.PrivateHolder;
        if (holder == null)
        {
            holder = new TypeDefinition(null, "<GraftPrivateImplementationDetails>",
                TypeAttributes.NotPublic | TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.Class, Module.CorLibTypeFactory.Object.Type);
            Module.TopLevelTypes.Add(holder);
            universe.PrivateHolder = holder;
        }
        TypeSignature fieldType;
        if (source.Signature!.FieldType is CorLibTypeSignature primitive)
            fieldType = Module.CorLibTypeFactory.FromElementType(primitive.ElementType)!;
        else
        {
            var size = (uint)bytes.Length;
            if (!universe.PrivateSizes.TryGetValue(size, out var sized))
            {
                var valueType = new TypeReference(Module, Module.CorLibTypeFactory.CorLibScope, "System", "ValueType");
                sized = new TypeDefinition(null, "__StaticArrayInitTypeSize=" + size,
                    TypeAttributes.NestedPrivate | TypeAttributes.ExplicitLayout | TypeAttributes.Sealed | TypeAttributes.AnsiClass, valueType)
                { ClassLayout = new ClassLayout(1, size) };
                holder.NestedTypes.Add(sized);
                universe.PrivateSizes[size] = sized;
            }
            fieldType = sized.ToTypeSignature(true);
        }
        var copy = new FieldDefinition("data" + universe.PrivateData.Count, FieldAttributes.Assembly | FieldAttributes.Static
            | FieldAttributes.InitOnly | FieldAttributes.HasFieldRva, fieldType) { FieldRva = new AsmResolver.DataSegment(bytes) };
        holder.Fields.Add(copy);
        universe.PrivateData[source] = copy;
        return copy;
    }

    public IFieldDescriptor Field(IFieldDescriptor field) => Field(field, sameType: true);

    private IFieldDescriptor Field(IFieldDescriptor field, bool sameType)
    {
        if (PrivateData(field) is { } privateData) return privateData;
        var declaring = field.DeclaringType ?? throw new GraftException("member", "a field without a declaring type");
        var owner = Definition(declaring);
        FieldDefinition found = null;
        // (2026-12-01) a <>c cached-delegate field renumbered in the player
        var fieldName = universe.Generated != null && universe.Generated.FieldRenames.TryGetValue((declaring.FullName, (string)field.Name!.ToString()), out var renamed)
            ? renamed : (string)field.Name!.ToString();
        for (var current = owner; current != null && found == null; current = Base(current))
            found = current.Fields.FirstOrDefault(f => f.Name == fieldName);
        if (found == null && CorlibFieldAlias.TryGetValue(owner.FullName + "." + field.Name, out var alias))
            found = owner.Fields.FirstOrDefault(f => f.Name == alias);
        // (2026-12-02) a public field the player's library turned into a property over a renamed field (TMP_Asset.material ->
        // property material over m_Material): the field the property's trivial getter returns - and its setter, if any, stores
        // to nothing else - is the same storage
        if (found == null)
            found = PropertyBacking(owner, fieldName);
        // (2026-12-02) a closure the player's compiler merged (GeneratedMap.Merged): our closures' link to their enclosing closure
        // (CS$<>8__locals1), their cached delegates (<>9__N), and an iterator's hoisted closure (<>8__2) of a merged one are
        // fields only our spliced code uses - added to the player's type (the merged group is spliced whole: Universe.Groups)
        if (found == null && universe.Generated is { } generated && field.ContextModule?.RuntimeContext is { } fieldContext
            && field.TryResolve(fieldContext, out var sourceField) && !sourceField.IsStatic
            && (generated.Merged.ContainsValue(owner) && (fieldName.StartsWith("CS$<>8__locals") || fieldName.StartsWith("<>9__"))
                || fieldName.StartsWith("<>8__") && owner.FullName.Contains('<')
                   && generated.Merged.Keys.Any(k => k.FullName == sourceField.Signature!.FieldType.FullName)))
        {
            found = new FieldDefinition(fieldName, FieldAttributes.Public, Sig(sourceField.Signature!.FieldType));
            owner.Fields.Add(found);
        }
        if (found == null)
            throw new GraftException("member", $"the player has no field {owner.FullName}.{field.Name}");
        if (sameType && Lookup.Key(found.Signature!.FieldType) != Lookup.Key(field.Signature!.FieldType))
            throw new GraftException("member", $"field {owner.FullName}.{field.Name} is {Lookup.Key(found.Signature.FieldType)} in the player, {Lookup.Key(field.Signature.FieldType)} here");
        if (declaring is TypeSpecification)
            return new MemberReference(Type((ITypeDefOrRef)declaring), found.Name, Module.DefaultImporter.ImportFieldSignature(found.Signature));
        if (found.DeclaringType != owner && found.DeclaringType!.GenericParameters.Count > 0)
            throw new GraftException("member", $"{owner.FullName}.{field.Name} is on a generic base class");
        return found.DeclaringModule == Module ? found : Module.DefaultImporter.ImportField(found);
    }

    private static FieldDefinition? PropertyBacking(TypeDefinition owner, string name)
    {
        var getter = owner.Methods.Where(m => m.Name == "get_" + name && m.Parameters.Count == 0 && m.GenericParameters.Count == 0).ToList();
        if (getter.Count != 1 || getter[0].CilMethodBody?.Instructions is not { } get) return null;
        var isStatic = getter[0].IsStatic;
        var code = get.Where(i => i.OpCode.Code != CilCode.Nop).ToList();
        var read = isStatic
            ? code.Count == 2 && code[0].OpCode.Code == CilCode.Ldsfld && code[1].OpCode.Code == CilCode.Ret ? code[0].Operand : null
            : code.Count == 3 && code[0].OpCode.Code == CilCode.Ldarg_0 && code[1].OpCode.Code == CilCode.Ldfld && code[2].OpCode.Code == CilCode.Ret ? code[1].Operand : null;
        if (read is not FieldDefinition backing || backing.DeclaringType != owner || backing.IsStatic != isStatic) return null;
        var setters = owner.Methods.Where(m => m.Name == "set_" + name).ToList();
        if (setters.Count > 1) return null;
        if (setters.Count == 1)
        {
            var set = setters[0].CilMethodBody?.Instructions.Where(i => i.OpCode.Code != CilCode.Nop).ToList();
            var ok = set != null && (isStatic
                ? set.Count == 3 && set[0].OpCode.Code == CilCode.Ldarg_0 && set[1].OpCode.Code == CilCode.Stsfld && set[1].Operand == backing && set[2].OpCode.Code == CilCode.Ret
                : set.Count == 4 && set[0].OpCode.Code == CilCode.Ldarg_0 && set[1].OpCode.Code == CilCode.Ldarg_1 && set[2].OpCode.Code == CilCode.Stfld
                  && set[2].Operand == backing && set[3].OpCode.Code == CilCode.Ret);
            if (!ok) return null;
        }
        return backing;
    }

    private TypeDefinition Base(TypeDefinition type) => type.BaseType == null ? null : universe.Find(
        type.BaseType is TypeSpecification { Signature: GenericInstanceTypeSignature g } ? g.GenericType.FullName : type.BaseType.FullName);
}

// method keys: Namespace.Outer.Inner::Name(ParamType,...) with types by their last name
public static class Keys
{
    public static string Of(MethodDefinition method)
    {
        var types = new List<string>();
        for (var type = method.DeclaringType; type != null; type = type.DeclaringType)
            types.Insert(0, type.Name!);
        var outer = method.DeclaringType!;
        while (outer.DeclaringType != null)
            outer = outer.DeclaringType;
        var prefix = string.IsNullOrEmpty(outer.Namespace) ? "" : outer.Namespace.ToString() + ".";
        string name = Lookup.PlainName(method.Name!);
        if (method.GenericParameters.Count > 0)
            name += "`" + method.GenericParameters.Count;
        var accessor = method.IsSpecialName && (name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("add_") || name.StartsWith("remove_"));
        var parameters = method.Signature!.ParameterTypes.Select(p => Last(p, method));
        string signature;
        if (accessor && name.EndsWith("_Item"))
            signature = "(" + string.Join(",", name.StartsWith("set_") ? parameters.SkipLast(1) : parameters) + ")";
        else
            signature = accessor ? "" : "(" + string.Join(",", parameters) + ")";
        return prefix + string.Join(".", types) + "::" + name + signature;
    }

    private static string Last(TypeSignature s, MethodDefinition context) => s switch
    {
        CorLibTypeSignature c => c.Name!,
        GenericInstanceTypeSignature g => g.GenericType.Name!,
        SzArrayTypeSignature a => Last(a.BaseType, context) + "[]",
        ArrayTypeSignature a => Last(a.BaseType, context) + "[]",
        ByReferenceTypeSignature r => Last(r.BaseType, context) + "&",
        PointerTypeSignature p => Last(p.BaseType, context) + "*",
        CustomModifierTypeSignature m => Last(m.BaseType, context),
        GenericParameterSignature gp => gp.ParameterType == GenericParameterType.Method
            ? context.GenericParameters.ElementAtOrDefault(gp.Index)?.Name?.ToString() ?? "!!" + gp.Index
            : AllTypeParameters(context.DeclaringType!).ElementAtOrDefault(gp.Index)?.Name?.ToString() ?? "!" + gp.Index,
        TypeDefOrRefSignature t => t.Type.Name!,
        _ => s.Name!,
    };

    private static IList<GenericParameter> AllTypeParameters(TypeDefinition type) => type.GenericParameters;

    // the user method a compiler-generated one belongs to: <Name>d__5.MoveNext, <>c__DisplayClass3_0.<Name>b__0, <Name>g__Local|2_0
    public static string GeneratedParent(MethodDefinition method)
    {
        string Inner(string s) => s.StartsWith('<') && s.IndexOf('>') > 1 ? s[1..s.IndexOf('>')] : null;
        var userType = method.DeclaringType!;
        string name = Inner(method.Name!);
        while (userType.Name!.ToString().StartsWith('<'))
        {
            name ??= Inner(userType.Name);
            userType = userType.DeclaringType!;
            if (userType == null)
                return null;
        }
        if (name == null)
            return null;
        var outer = userType;
        var types = new List<string>();
        for (var type = userType; type != null; type = type.DeclaringType)
        {
            types.Insert(0, type.Name!);
            outer = type;
        }
        var prefix = string.IsNullOrEmpty(outer.Namespace) ? "" : outer.Namespace.ToString() + ".";
        return prefix + string.Join(".", types) + "::" + name;
    }
}

static class Access
{
    // protected virtual methods whose slot the game assembly itself introduces (newslot in a game type), with every override of them in
    // game types: protected -> protected internal together (an override must not be less accessible than what it overrides). Slots an
    // engine / BCL type introduces keep their access (their overrides must match the external declaration).
    static void RelaxVirtualFamily(ModuleDefinition module)
    {
        // slots compared by name and parameter count (a generic base declares them over its type parameters: BUIButtonBase`1's
        // OnChangeState(!0) is overridden by BUIActionSelectButton's OnChangeState(BUIActionSelectButton))
        static string Key(MethodDefinition m) => m.Name + "/" + m.Signature!.ParameterTypes.Count;
        const MethodAttributes Mask = MethodAttributes.MemberAccessMask;
        var types = module.GetAllTypes().ToList();
        var byFull = types.GroupBy(t => t.FullName).ToDictionary(g => g.Key, g => g.First());
        IEnumerable<TypeDefinition> GameBases(TypeDefinition t)
        {
            for (var b = t.BaseType; b != null; )
            {
                var name = (b is TypeSpecification ts ? ts.Signature?.GetUnderlyingTypeDefOrRef() : b)?.FullName;
                if (name == null || !byFull.TryGetValue(name, out var bt)) yield break;
                yield return bt; b = bt.BaseType;
            }
        }
        int n = 0;
        // 1. slots a game type introduces (newslot)
        foreach (var t in types)
            foreach (var m in t.Methods.Where(m => m.IsVirtual && m.IsNewSlot && (m.Attributes & Mask) == MethodAttributes.Family))
            { m.Attributes = (m.Attributes & ~Mask) | MethodAttributes.FamilyOrAssembly; n++; }
        // 2. their overrides in game types, down the hierarchy until nothing changes
        for (bool changed = true; changed; )
        {
            changed = false;
            foreach (var t in types)
                foreach (var m in t.Methods.Where(m => m.IsVirtual && !m.IsNewSlot && (m.Attributes & Mask) == MethodAttributes.Family))
                {
                    var k = Key(m);
                    var bm = GameBases(t).SelectMany(b => b.Methods).FirstOrDefault(x => x.IsVirtual && Key(x) == k);
                    if (bm == null || (bm.Attributes & Mask) != MethodAttributes.FamilyOrAssembly) continue;
                    m.Attributes = (m.Attributes & ~Mask) | MethodAttributes.FamilyOrAssembly; n++; changed = true;
                }
        }
        Console.WriteLine($"relax (internal only): {n} protected virtual methods of game-introduced slots -> protected internal");
    }

    // non-public members of the game assembly become internal (protected ones protected internal); virtual methods keep theirs
    // (an override must match). Then the assembly ignores access checks to every assembly it references (CoreCLR honours
    // System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute declared by the accessing assembly).
    public static void Relax(ModuleDefinition module, Universe universe)
    {
        foreach (var type in module.GetAllTypes())
        {
            if (type.IsNestedPrivate || type.IsNestedFamilyAndAssembly)
                type.Attributes = (type.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedAssembly;
            else if (type.IsNestedFamily)
                type.Attributes = (type.Attributes & ~TypeAttributes.VisibilityMask) | TypeAttributes.NestedFamilyOrAssembly;
            foreach (var field in type.Fields)
            {
                var access = field.Attributes & FieldAttributes.FieldAccessMask;
                if (access is FieldAttributes.Private or FieldAttributes.FamilyAndAssembly or FieldAttributes.PrivateScope)
                    field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.Assembly;
                else if (access == FieldAttributes.Family)
                    field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.FamilyOrAssembly;
            }
            foreach (var method in type.Methods)
            {
                if (method.IsVirtual)
                    continue;
                var access = method.Attributes & MethodAttributes.MemberAccessMask;
                if (access is MethodAttributes.Private or MethodAttributes.FamilyAndAssembly)
                    method.Attributes = (method.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.Assembly;
                else if (access == MethodAttributes.Family)
                    method.Attributes = (method.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAttributes.FamilyOrAssembly;
            }
        }

        // GRAFT_RELAX_INTERNAL_ONLY=1 (editlayer e2e_player.sh, E2E_IACT=0): only the game assembly's own members - the generated code
        // calls members another game type made protected / private (IL2CPP inlined the public wrapper: TaskManager..ctor -> Task.Clear()),
        // which one game assembly may do; no IgnoresAccessChecksTo to the engine / BCL (the shippable access rules)
        if (Environment.GetEnvironmentVariable("GRAFT_RELAX_INTERNAL_ONLY") == "1") { RelaxVirtualFamily(module); return; }
        var attribute = module.TopLevelTypes.FirstOrDefault(t => t.FullName == "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute");
        if (attribute == null)
        {
            var baseType = module.DefaultImporter.ImportType(universe.Find("System.Attribute")!);
            attribute = new TypeDefinition("System.Runtime.CompilerServices", "IgnoresAccessChecksToAttribute",
                TypeAttributes.NotPublic | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, baseType);
            var constructor = new MethodDefinition(".ctor",
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RuntimeSpecialName,
                MethodSignature.CreateInstance(module.CorLibTypeFactory.Void, new TypeSignature[] { module.CorLibTypeFactory.String }));
            var baseConstructor = new MemberReference(baseType, ".ctor", MethodSignature.CreateInstance(module.CorLibTypeFactory.Void));
            var body = new CilMethodBody();
            body.Instructions.Add(CilOpCodes.Ldarg_0);
            body.Instructions.Add(CilOpCodes.Call, baseConstructor);
            body.Instructions.Add(CilOpCodes.Ret);
            constructor.CilMethodBody = body;
            attribute.Methods.Add(constructor);
            module.TopLevelTypes.Add(attribute);
        }

        var ctor = attribute.Methods.First(m => m.Name == ".ctor");
        // (gap-classmeta 2026-12-03) CoreCLR honours the attribute only for the assembly that DEFINES the member: the generated code
        // reaches List`1._size through the "mscorlib" facade, which forwards to System.Private.CoreLib, so naming the references alone
        // left FieldAccessException (gapwork/classmeta/iactest: "System.Runtime" / "System.Collections" fail, "System.Private.CoreLib"
        // works). Every assembly a referenced type resolves to (after forwarding) is named as well.
        var defining = module.GetImportedTypeReferences()
            .Select(t => universe.Find(t.FullName)?.DeclaringModule?.Assembly?.Name?.ToString())
            .Where(n => !string.IsNullOrEmpty(n)).Select(n => n!);
        var names = module.AssemblyReferences.Select(r => r.Name!.ToString()).Append(module.Assembly!.Name!.ToString())
            .Concat(defining).Distinct().ToList();
        var already = module.Assembly.CustomAttributes.Where(a => a.Constructor?.DeclaringType?.FullName == attribute.FullName)
            .Select(a => a.Signature?.FixedArguments.FirstOrDefault()?.Element?.ToString()).ToHashSet();
        foreach (var name in names.Where(n => !already.Contains(n)))
            module.Assembly.CustomAttributes.Add(new CustomAttribute(ctor,
                new CustomAttributeSignature(new CustomAttributeArgument(module.CorLibTypeFactory.String, name))));
    }
}

