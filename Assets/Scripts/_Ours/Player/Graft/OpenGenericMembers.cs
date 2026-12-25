// PC platform layer: members of a generic type that its own code names on the open definition.
using System;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

/// <summary>
/// Inside Foo&lt;T&gt; the type's own fields and methods must be named on Foo&lt;T&gt;. The generated code names a few on the bare definition
/// Foo&lt;&gt; instead. Its layout is not that of the type that runs: .NET 10 put TaskValueControl&lt;float&gt;'s last field 16 bytes too far, past
/// the end of the object, so every finished float task of a battle cleared the header (lock, hash code) of the next object in memory.
/// </summary>
public static class OpenGenericMembers
{
    /// <summary>Names them on the type itself; how many were changed.</summary>
    public static int Apply(ModuleDefinition module)
    {
        int changed = 0;
        foreach (var type in module.GetAllTypes().Where(t => t.GenericParameters.Count != 0))
            foreach (var method in type.Methods)
            {
                if (method.CilMethodBody == null) continue;
                foreach (var instruction in method.CilMethodBody.Instructions)
                {
                    if (instruction.OpCode == CilOpCodes.Ldtoken) continue;      // (typeof(Foo<>) and the like mean the definition)
                    if (Closed(instruction.Operand, type) is not { } operand) continue;
                    instruction.Operand = operand;
                    changed++;
                }
            }
        return changed;
    }

    // the same member on the type itself, or null: nothing to change
    static object Closed(object operand, TypeDefinition user) => operand switch
    {
        FieldDefinition f when Own(f.DeclaringType, user) is { } t => new MemberReference(t, f.Name, f.Signature),
        MethodDefinition m when Own(m.DeclaringType, user) is { } t => new MemberReference(t, m.Name, m.Signature),
        MethodSpecification { Method: MethodDefinition m } s when Own(m.DeclaringType, user) is { } t =>
            new MethodSpecification(new MemberReference(t, m.Name, m.Signature), s.Signature),
        TypeDefinition d => Own(d, user),
        _ => null,
    };

    // Foo<T> for the definition Foo<> as the code of Foo<T>, or of a type nested in it (which has T as its first parameters), names it
    static ITypeDefOrRef Own(TypeDefinition type, TypeDefinition user)
    {
        if (type == null || type.GenericParameters.Count == 0) return null;
        for (var t = user; t != type; t = t.DeclaringType)
            if (t == null) return null;
        return new TypeSpecification(new GenericInstanceTypeSignature(type, type.IsValueType, Enumerable.Range(0, type.GenericParameters.Count)
            .Select(i => (TypeSignature)new GenericParameterSignature(GenericParameterType.Type, i)).ToArray()));
    }
}
