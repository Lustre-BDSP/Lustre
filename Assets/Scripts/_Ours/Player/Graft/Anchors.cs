// Lustre.Graft: Anchors.cs - where a compiler-generated member comes from.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

// (2026-12-04) Where a compiler-generated member comes from: its ANCHOR is the ordinary method whose body creates it, by full key
// (Keys.Of: type, name, parameter types - so two overloads differ), followed by the path down to it. A closure or iterator class
// is created where its constructor is called (newobj; a struct closure: initobj / a local of its type); a lambda or local
// function where it is referenced (ldftn / ldvirtftn / call); a member of a generated class comes from that class:
//   Dpr.UI.PokemonStatusWazaItem::Setup(WazaNo,Boolean,Boolean)                       <>c__DisplayClass16_0 (game) / 14_0 (player)
//   Dpr.UI.PokemonStatusWazaItem::Setup(WazaNo,Boolean,Boolean)»<Setup>b               its lambda <Setup>b__0
// The names in it survive the two compilers' renumbering, so a source and a player member with the same anchor are the same
// source construct, and two with different anchors (whose creating methods both modules have) are not. Unknown (null) where the
// creator is not one method: created in several places, or nowhere (a marker body the generator could not recover).
sealed class Anchors
{
    const string Separator = "»";
    readonly HashSet<TypeDefinition> _types;
    readonly Dictionary<TypeDefinition, HashSet<MethodDefinition>> _creators = new();
    readonly Dictionary<MethodDefinition, HashSet<MethodDefinition>> _referrers = new();
    readonly Dictionary<IMemberDefinition, string?> _cache = new();
    readonly HashSet<IMemberDefinition> _busy = new();
    // the keys of the module's ordinary methods (outside generated types)
    public readonly HashSet<string> OrdinaryKeys = new();

    public Anchors(ModuleDefinition module)
    {
        _types = module.GetAllTypes().ToHashSet();
        foreach (var type in _types)
            foreach (var method in type.Methods)
            {
                if (!InGenerated(method)) OrdinaryKeys.Add(CreatorKey(method));
                foreach (var (created, _) in Creates(method))
                    switch (created)
                    {
                        case TypeDefinition t: Add(_creators, t, method); break;
                        case MethodDefinition m: Add(_referrers, m, method); break;
                    }
            }
    }

    static void Add<T>(Dictionary<T, HashSet<MethodDefinition>> map, T key, MethodDefinition value) where T : notnull
    {
        if (!map.TryGetValue(key, out var set)) map[key] = set = new();
        set.Add(value);
    }

    public static bool IsGeneratedName(string name) => name.Contains('<');

    // an ordinary method's key as a creator: Keys.Of, plus what it leaves out of a parameter - generic arguments and array rank -
    // when some parameter has them, so Setup(List<int>) and Setup(List<string>) are two creators (unchanged for every other method)
    static string CreatorKey(MethodDefinition method)
    {
        var details = method.Signature!.ParameterTypes.Select(Detail).ToList();
        return Keys.Of(method) + (details.Any(d => d.Length > 0) ? "{" + string.Join("|", details) + "}" : "");
    }

    static string Detail(TypeSignature s) => s switch
    {
        GenericInstanceTypeSignature g => "<" + string.Join(",", g.TypeArguments.Select(a => a.FullName)) + ">",
        ArrayTypeSignature a => "[" + a.Rank + "]" + Detail(a.BaseType),
        TypeSpecificationSignature t => Detail(t.BaseType),
        _ => "",
    };

    public static bool InGenerated(MethodDefinition method)
    {
        if (IsGeneratedName(method.Name!)) return true;
        for (var t = method.DeclaringType; t != null; t = t.DeclaringType)
            if (IsGeneratedName(t.Name!)) return true;
        return false;
    }

    static bool InGenerated(TypeDefinition type)
    {
        for (var t = type; t != null; t = t.DeclaringType)
            if (IsGeneratedName(t.Name!)) return true;
        return false;
    }

    TypeDefinition? Own(ITypeDescriptor? type) => type switch
    {
        TypeDefinition d => _types.Contains(d) ? d : null,
        TypeSpecification s => Own(s.Signature?.GetUnderlyingTypeDefOrRef()),
        TypeSignature sig => Own(sig.GetUnderlyingTypeDefOrRef()),
        _ => null,
    };

    MethodDefinition? Own(IMethodDescriptor? method)
    {
        switch (method)
        {
            case MethodDefinition d: return Own(d.DeclaringType) != null ? d : null;
            case MethodSpecification s: return Own(s.Method);
            case MemberReference r when Own(r.DeclaringType) is { } owner:
                // generated members' names are unique within their type (lambdas, local functions); else by parameter count
                var named = owner.Methods.Where(m => m.Name == r.Name).ToList();
                if (named.Count == 1) return named[0];
                return r.Signature is MethodSignature sig && named.Where(m => m.Signature!.ParameterTypes.Count == sig.ParameterTypes.Count).ToList() is { Count: 1 } one
                    ? one[0] : null;
            default: return null;
        }
    }

    // the generated classes a body creates and the generated methods it references, in this module (with the instruction index;
    // -1 for a struct closure held in a local)
    public IEnumerable<(IMemberDefinition member, int at)> Creates(MethodDefinition method)
    {
        if (method.CilMethodBody is not { } body) yield break;
        foreach (var local in body.LocalVariables)
            if (Own(local.VariableType) is { IsValueType: true } t && InGenerated(t) && t != method.DeclaringType)
                yield return (t, -1);
        var code = body.Instructions;
        for (var i = 0; i < code.Count; i++)
        {
            var x = code[i];
            switch (x.OpCode.Code)
            {
                case CilCode.Newobj when x.Operand is IMethodDescriptor ctor && Own(ctor.DeclaringType) is { } t && InGenerated(t) && t != method.DeclaringType:
                    yield return (t, i); break;
                case CilCode.Initobj when Own(x.Operand as ITypeDefOrRef) is { } t && InGenerated(t) && t != method.DeclaringType:
                    yield return (t, i); break;
                case CilCode.Ldftn or CilCode.Ldvirtftn or CilCode.Call or CilCode.Callvirt
                    when Own(x.Operand as IMethodDescriptor) is { } m && m != method && IsGeneratedName(m.Name!) && !m.IsConstructor:
                    yield return (m, i); break;
            }
        }
    }

    public static string Local(string name)
    {
        // "<Setup>b__12_0" -> "<Setup>b", "<Outer>g__Local|5_0" -> "<Outer>g__Local", "MoveNext" -> "MoveNext"
        if (!name.StartsWith('<')) return name;
        var bar = name.IndexOf('|');
        if (bar > 0) return name[..bar];
        var close = name.LastIndexOf('>');
        return close > 0 && close + 1 < name.Length ? name[..(close + 2)] : name;
    }

    public static string Root(string anchor) => anchor.Split(Separator)[0];

    // the ordinary method a generated name says it belongs to: "<Setup>b__0" / "<<Setup>g__Delay|0>d" -> "Setup"; "<>c.." -> null
    public static string? OwnerName(string name)
    {
        var inner = name.TrimStart('<');
        var close = inner.IndexOf('>');
        return close > 0 ? inner[..close] : null;
    }

    // the owner names a generated class carries: an iterator's own, a closure's lambdas' (none: nothing says)
    static HashSet<string> OwnerNames(TypeDefinition type)
    {
        var names = new HashSet<string>();
        if (OwnerName(type.Name!) is { } own) names.Add(own);
        foreach (var m in type.Methods)
            if (IsGeneratedName(m.Name!) && OwnerName(m.Name!) is { } owner) names.Add(owner);
        return names;
    }

    // (2026-12-04) an ordinary method creating a generated member whose name says it belongs to another method is IL2CPP's
    // inlined copy of that method (the dump's DigStoneBoxResult.OnUpdate creates <ChangeStep>b__24_4: ChangeStep inlined), no
    // creator to compare by
    static bool Plausible(MethodDefinition creator, IEnumerable<string> owners) =>
        InGenerated(creator) || !owners.Any() || owners.Contains(Lookup.PlainName(creator.Name!));

    public string? Of(TypeDefinition type)
    {
        if (!InGenerated(type)) return null;
        if (_cache.TryGetValue(type, out var known)) return known;
        if (!_busy.Add(type)) return null;
        string? result = null;
        if (_creators.TryGetValue(type, out var creators))
        {
            // its own members (an iterator's GetEnumerator) and its nested types do not create it in the first place
            // (a struct closure is also a local of the local functions it is passed to: uses below another creator do not count)
            var owners = OwnerNames(type);
            var outside = creators.Where(c => !Within(c.DeclaringType, type) && Plausible(c, owners)).Select(Of).Distinct().ToList();
            outside = outside.Where(a => a == null || !outside.Any(b => b != null && b != a && a.StartsWith(b + Separator, StringComparison.Ordinal))).ToList();
            if (outside.Count == 1) result = outside[0];
        }
        _busy.Remove(type);
        return _cache[type] = result;
    }

    static bool Within(TypeDefinition? inner, TypeDefinition outer)
    {
        for (var t = inner; t != null; t = t.DeclaringType)
            if (t == outer) return true;
        return false;
    }

    public string? Of(IMemberDefinition member) => member switch { TypeDefinition t => Of(t), MethodDefinition m => Of(m), _ => null };

    public string? Of(MethodDefinition method)
    {
        if (!InGenerated(method)) return CreatorKey(method);
        if (_cache.TryGetValue(method, out var known)) return known;
        if (!_busy.Add(method)) return null;
        string? result = null;
        if (IsGeneratedName(method.Name!) && _referrers.TryGetValue(method, out var referrers)
            && referrers.Where(r => r != method && Plausible(r, OwnerName(method.Name!) is { } owner ? [owner] : [])).Select(Of).Distinct().ToList() is { Count: > 0 } anchors)
            result = anchors.Count == 1 && anchors[0] != null ? anchors[0] + Separator + Local(method.Name!) : null;
        else if (method.DeclaringType is { } owner && InGenerated(owner) && Of(owner) is { } outer)
            result = outer + Separator + Local(method.Name!);
        _busy.Remove(method);
        return _cache[method] = result;
    }
}

enum Provenance { Unknown, Same, Different }
