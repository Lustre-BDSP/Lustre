// Lustre.Graft: PatchFieldType.cs - the field_type descriptor (a game field gets another type).
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lustre.Graft;

// field_type <Type::field> - <new type>: our change of a game field's type (BattlePokemonEntity._renderObjectMasks: generated
// Dictionary<int,int> keyed by the obsolete GetInstanceID(), ours Dictionary<GameObject,int>). Sound only when CONTAINED:
// (all of these hold)
//   - every generated method that uses the field is replaced whole by a hook of ours (`replace`), except a constructor whose only
//     use is storing its initializer `new Old()` (no arguments): graft makes that `new New()`;
//   - the field is used by no other type's generated code.
// Then the field definition is retyped (merged hooks bind to the definition by name, so ours see the new type). Otherwise the
// descriptor is refused AND every hook whose body uses the field is left out (it was compiled against the new type), with the
// generated methods that block it named. `augment` retypes the field in the reference the hooks compile against, unconditionally.
// The new type is written as C# with full names (`System.Collections.Generic.Dictionary<UnityEngine.GameObject,int>`), resolved
// against the types the module defines or references.
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;
using AsmResolver.PE.DotNet.Metadata.Tables;

static class PatchFieldType
{
    public static (TypeDefinition type, FieldDefinition field) Find(Dictionary<string, TypeDefinition> types, string target)
    {
        var cut = target.LastIndexOf("::", StringComparison.Ordinal);
        if (cut < 0 || !types.TryGetValue(target[..cut], out var t)) return (null, null);
        return (t, t.Fields.FirstOrDefault(f => f.Name == target[(cut + 2)..]));
    }

    static readonly Dictionary<string, ElementType> Aliases = new()
    {
        ["bool"] = ElementType.Boolean, ["System.Boolean"] = ElementType.Boolean, ["byte"] = ElementType.U1, ["System.Byte"] = ElementType.U1,
        ["sbyte"] = ElementType.I1, ["System.SByte"] = ElementType.I1, ["short"] = ElementType.I2, ["System.Int16"] = ElementType.I2,
        ["ushort"] = ElementType.U2, ["System.UInt16"] = ElementType.U2, ["int"] = ElementType.I4, ["System.Int32"] = ElementType.I4,
        ["uint"] = ElementType.U4, ["System.UInt32"] = ElementType.U4, ["long"] = ElementType.I8, ["System.Int64"] = ElementType.I8,
        ["ulong"] = ElementType.U8, ["System.UInt64"] = ElementType.U8, ["float"] = ElementType.R4, ["System.Single"] = ElementType.R4,
        ["double"] = ElementType.R8, ["System.Double"] = ElementType.R8, ["string"] = ElementType.String, ["System.String"] = ElementType.String,
        ["object"] = ElementType.Object, ["System.Object"] = ElementType.Object, ["char"] = ElementType.Char, ["System.Char"] = ElementType.Char,
    };

    // C# type text -> a signature over the module's own definitions / references
    public static TypeSignature Parse(ModuleDefinition m, string text)
    {
        text = text.Replace("global::", "").Replace(" ", "");
        if (text.EndsWith("[]")) return new SzArrayTypeSignature(Parse(m, text[..^2]));
        if (Aliases.TryGetValue(text, out var et)) return m.CorLibTypeFactory.FromElementType(et)!;
        var lt = text.IndexOf('<');
        if (lt < 0) return Named(m, text, 0).ToTypeSignature(IsValueType(Named(m, text, 0)));
        if (text[^1] != '>') throw new InvalidOperationException($"type {text}: the generic argument list does not end in '>'");
        var args = new List<string>(); int depth = 0, start = lt + 1;
        for (int i = lt + 1; i < text.Length - 1; i++)
        {
            if (text[i] == '<') depth++;
            else if (text[i] == '>' && --depth < 0) throw new InvalidOperationException($"type {text}: unbalanced '>'");
            else if (text[i] == ',' && depth == 0) { if (i == start) throw new InvalidOperationException($"type {text}: an empty generic argument"); args.Add(text[start..i]); start = i + 1; }
        }
        if (depth != 0 || start >= text.Length - 1) throw new InvalidOperationException($"type {text}: unbalanced '<' or an empty generic argument");
        args.Add(text[start..^1]);
        var gt = Named(m, text[..lt] + "`" + args.Count, args.Count);
        return new GenericInstanceTypeSignature(gt, IsValueType(gt), args.Select(a => Parse(m, a)).ToArray());
    }

    // a type whose definition is not found stops the step: guessing "class" would write a reference-type field where the game's
    // code expects a value type (Lustre: Modules.KindsFrom gives the patched module the folder its references are in)
    static bool IsValueType(ITypeDefOrRef t) => (Modules.Definition(t)
        ?? throw new InvalidOperationException($"type {t.FullName}: value type or class is unknown - {t.Scope?.Name ?? "its assembly"} "
                                               + "is not beside the module or in the folders given for it")).IsValueType;

    static ITypeDefOrRef Named(ModuleDefinition m, string name, int arity)
    {
        bool Match(ITypeDefOrRef t) => t.FullName == name || !name.Contains('.') && t.Name == name;
        var defs = m.GetAllTypes().Where(Match).Cast<ITypeDefOrRef>().ToList();
        if (defs.Count == 1) return defs[0];
        var refs = m.GetImportedTypeReferences().Where(Match).GroupBy(r => r.FullName).Select(g => (ITypeDefOrRef)g.First()).ToList();
        if (refs.Count == 1) return refs[0];
        throw new InvalidOperationException($"type {name}: {defs.Count + refs.Count} matches among the module's types and references");
    }

    public static bool Uses(MethodDefinition m, FieldDefinition f) => m.CilMethodBody is { } b && b.Instructions.Any(i => Is(i.Operand, f));
    // a reference counts by its declaring type's definition: one on a constructed generic type (Holder`1<int>::Value) is a use of
    // Holder`1's field
    static bool Is(object operand, FieldDefinition f) => operand is FieldDefinition fd ? fd == f
        : operand is MemberReference { Signature: FieldSignature } mr && mr.Name == f.Name && mr.Parent is ITypeDefOrRef p && OpenName(p) == f.DeclaringType!.FullName;
    static string OpenName(ITypeDefOrRef t) => t is TypeSpecification { Signature: GenericInstanceTypeSignature g } ? g.GenericType.FullName : t.FullName;

    // a constructor whose only use of f is `stfld f` of a fresh `newobj Old::.ctor()` (directly, or through one local stored once and
    // loaded once): the newobj instructions (and locals) to retype; null = another use
    public static List<(CilInstruction newobj, CilLocalVariable local)> InitOnly(MethodDefinition ctor, FieldDefinition f)
    {
        if (!ctor.IsConstructor || ctor.CilMethodBody is not { } body) return null;
        var ins = body.Instructions; var res = new List<(CilInstruction, CilLocalVariable)>();
        for (int i = 0; i < ins.Count; i++)
        {
            if (!Is(ins[i].Operand, f)) continue;
            // (a reference rather than the definition keeps its own signature, which Retype does not change)
            if (ins[i].OpCode.Code != CilCode.Stfld || i == 0 || ins[i].Operand is not FieldDefinition) return null;
            var prev = ins[i - 1];
            if (NewOld(prev, f)) { res.Add((prev, null)); continue; }
            if (!prev.IsLdloc()) return null;
            var v = prev.GetLocalVariable(body.LocalVariables);
            var stores = ins.Select((x, k) => (x, k)).Where(p => p.x.IsStloc() && p.x.GetLocalVariable(body.LocalVariables) == v).ToList();
            var loads = ins.Count(x => (x.IsLdloc() || x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) && x.GetLocalVariable(body.LocalVariables) == v);
            if (stores.Count != 1 || loads != 1 || stores[0].k == 0 || !NewOld(ins[stores[0].k - 1], f)) return null;
            res.Add((ins[stores[0].k - 1], v));
        }
        return res;
    }

    static bool NewOld(CilInstruction x, FieldDefinition f) => x.OpCode.Code == CilCode.Newobj && x.Operand is IMethodDescriptor c && c.Name == ".ctor"
        && c.Signature!.ParameterTypes.Count == 0 && c.DeclaringType is { } dt && dt.FullName == f.Signature!.FieldType.FullName;

    // retype f; the constructors' initializer `new Old()` -> `new New()`
    public static void Retype(ModuleDefinition m, FieldDefinition f, TypeSignature to, IEnumerable<(CilInstruction newobj, CilLocalVariable local)> inits)
    {
        var ctor = new MemberReference(new TypeSpecification(to), ".ctor", MethodSignature.CreateInstance(m.CorLibTypeFactory.Void));
        foreach (var (n, v) in inits) { n.Operand = ctor; if (v != null) v.VariableType = to; }
        f.Signature = new FieldSignature(to);
    }
}
