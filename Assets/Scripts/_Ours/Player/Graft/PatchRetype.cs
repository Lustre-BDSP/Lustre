// Lustre.Graft: PatchRetype.cs - the retype descriptor.
// retype <method key> <old type> <new type>: inside ONE generated method, the old type becomes the new one where the method only
// makes and tests objects of it - `newobj Old::.ctor(...)` (the same constructor of New), `isinst` / `castclass Old`, and locals of
// type Old. Used for Camera.CameraCallback (obsolete in Unity 7) -> Action<Camera> in GameManager.Initialize, whose
// `Camera.onPreCull -= / += OnCameraPreCull` already go to ApiRetarget (api_retarget.tsv). Sound only when CONTAINED, so it is
// refused (nothing changed) when:
//   - any other instruction names Old (a call of its Invoke, a field of it, box / ldtoken / newarr, a signature with it in it),
//     the method's own signature or an exception handler names it, or a local's type has it inside (Old[], List<Old>);
//   - New has no constructor with the same parameter types;
//   - New is a delegate and a constructor's function is not pushed right before it by ldftn / ldvirtftn of a method whose
//     parameters and return type are New.Invoke's (the object would be called with the wrong signature);
//   - nothing in the method names Old (a stale row).
// The types are written as C# with full names (PatchFieldType.Parse for New; Old as its full name, nested with / or +).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

static class PatchRetype
{
    static string Norm(string name) => name.Replace('/', '+').Replace(" ", "");

    // a full name or signature text that has the old type's name in it, as a whole name (not Old2 or Ns.OldX; spaces kept: they
    // separate a return type from the member's name)
    static bool Mentions(string text, string old) => text != null
        && Regex.IsMatch(text.Replace('/', '+'), "(^|[^A-Za-z0-9_.+`])" + Regex.Escape(old) + "($|[^A-Za-z0-9_`])");

    /// <summary>Changes the method (see the file's comment) and returns the number of instructions and locals changed; throws
    /// InvalidOperationException with the reason when the descriptor is refused - then nothing has changed.</summary>
    public static int Apply(MethodDefinition method, string oldType, TypeSignature to)
    {
        var old = Norm(oldType);
        if (method.CilMethodBody is not { } body) throw new InvalidOperationException("the method has no IL body");
        if (Mentions(method.Signature?.ToString(), old)) throw new InvalidOperationException("the method's own signature names " + old);
        foreach (var h in body.ExceptionHandlers)
            if (h.ExceptionType != null && Mentions(h.ExceptionType.FullName, old)) throw new InvalidOperationException("an exception handler catches " + old);

        var ins = body.Instructions;
        var ctors = new List<int>(); var tests = new List<CilInstruction>();
        for (int k = 0; k < ins.Count; k++)
        {
            var i = ins[k];
            if (i.OpCode.Code == CilCode.Newobj && i.Operand is IMethodDescriptor c && c.DeclaringType is { } dt && Norm(dt.FullName) == old)
            { ctors.Add(k); continue; }
            if (i.OpCode.Code is CilCode.Isinst or CilCode.Castclass && i.Operand is ITypeDefOrRef t && Norm(t.FullName) == old)
            { tests.Add(i); continue; }
            string named = i.Operand switch
            {
                IMethodDescriptor md => md.FullName, IFieldDescriptor fd => fd.FullName, ITypeDefOrRef td => td.FullName,
                StandAloneSignature ss => ss.Signature?.ToString(), _ => null,
            };
            if (Mentions(named, old)) throw new InvalidOperationException($"not contained: {i} names {old}");
        }
        var locals = new List<CilLocalVariable>();
        foreach (var v in body.LocalVariables)
        {
            if (Norm(v.VariableType.FullName) == old) locals.Add(v);
            else if (Mentions(v.VariableType.FullName, old)) throw new InvalidOperationException($"not contained: local V_{v.Index} is {v.VariableType.FullName}");
        }
        if (ctors.Count + tests.Count + locals.Count == 0) throw new InvalidOperationException("nothing in the method names " + old);

        // the new type's definition: its constructors, and Invoke when it is a delegate
        var generic = to as GenericInstanceTypeSignature;
        var definition = Modules.Definition(generic != null ? generic.GenericType : to.ToTypeDefOrRef())
            ?? throw new InvalidOperationException($"type {to.FullName}: its definition is not found (its assembly is not beside the module)");
        var invoke = definition.BaseType?.FullName == "System.MulticastDelegate" ? definition.Methods.FirstOrDefault(m => m.Name == "Invoke") : null;
        var invokeSig = invoke?.Signature is { } isig && generic != null ? isig.InstantiateGenericTypes(new GenericContext(generic, null)) : invoke?.Signature;
        var made = new List<(CilInstruction at, MemberReference ctor)>();
        foreach (var k in ctors)
        {
            var c = (IMethodDescriptor)ins[k].Operand!;
            var pars = c.Signature!.ParameterTypes.Select(p => p.FullName).ToList();
            if (!definition.Methods.Any(m => m.IsConstructor && !m.IsStatic && m.Signature!.ParameterTypes.Select(p => p.FullName).SequenceEqual(pars)))
                throw new InvalidOperationException($"type {to.FullName} has no constructor ({string.Join(", ", pars)})");
            if (invokeSig != null)
            {
                if (k == 0 || ins[k - 1].OpCode.Code is not (CilCode.Ldftn or CilCode.Ldvirtftn) || ins[k - 1].Operand is not IMethodDescriptor fn)
                    throw new InvalidOperationException($"{ins[k]}: the delegate's function is not pushed right before it (ldftn / ldvirtftn)");
                var fs = fn.Signature!;
                if (fs.ReturnType.FullName != invokeSig.ReturnType.FullName
                    || !fs.ParameterTypes.Select(p => p.FullName).SequenceEqual(invokeSig.ParameterTypes.Select(p => p.FullName)))
                    throw new InvalidOperationException($"{ins[k]}: {fn.FullName} does not match {to.FullName}.Invoke {invokeSig}");
            }
            made.Add((ins[k], new MemberReference(to.ToTypeDefOrRef(), ".ctor",
                MethodSignature.CreateInstance(c.Signature.ReturnType, c.Signature.ParameterTypes))));
        }

        // decided: change
        foreach (var (at, ctor) in made) at.Operand = ctor;
        foreach (var i in tests) i.Operand = to.ToTypeDefOrRef();
        foreach (var v in locals) v.VariableType = to;
        return made.Count + tests.Count + locals.Count;
    }
}
