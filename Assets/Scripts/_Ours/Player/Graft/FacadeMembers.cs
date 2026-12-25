// Lustre.Graft: FacadeMembers.cs - adds the members the generated code calls to a facade assembly.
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
using AsmResolver.PE.DotNet.Metadata.Tables;

namespace Lustre.Graft;

// graft facademembers <facade dll> <behaviour tsv> <out listing tsv> <dll>...: the members the generated / patched code calls on a
// facade's shell types (UnityEngine.SwitchModule: Switch API calls IL2CPP inlined into game bodies, which uDPR's PC code had
// replaced) are added to the facade, each with the behaviour of the uDPR PC body it stands for:
//   behaviour tsv: member key (Type::Name(argc)) <tab> noop | return <int / true / false / null> <tab> the uDPR body it mirrors
//   no row: refused (listed as "no behaviour" - the call keeps failing as before) so nothing is invented silently
//   members are told apart by their full signature; an arity row (argc) only covers a member whose name and arity no other missing
//   overload shares - otherwise each overload needs its own row, keyed Type::Name(param type, ...)
// Constructors called with newobj get an empty constructor; fields stay absent. The listing names every member, its callers and
// the behaviour given. The facade is rewritten in place.
static class FacadeMembers
{
    public static void Run(string facadePath, string behaviourPath, string listing, string[] dlls)
    {
        var facade = Modules.Load(facadePath);
        var asmName = facade.Assembly!.Name!.ToString();
        var types = facade.GetAllTypes().ToDictionary(t => t.FullName);
        var behaviour = File.Exists(behaviourPath) ? File.ReadAllLines(behaviourPath).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t')).ToDictionary(c => c[0], c => (what: c[1], source: c.Length > 2 ? c[2] : "")) : new();
        static string Outer(ITypeDefOrRef t) { var s = t.Scope; while (s is ITypeDefOrRef o) s = o.Scope; return s?.Name; }
        // a signature by its types' names (scopes differ between the facade and the calling assemblies)
        static string SigText(MethodSignature s) => (s.HasThis ? "" : "static ") + s.ReturnType.FullName + " (" +
            string.Join(", ", s.ParameterTypes.Select(p => p.FullName)) + ")" + (s.GenericParameterCount > 0 ? "`" + s.GenericParameterCount : "");
        static string FullKey(ITypeDescriptor dt, IMethodDescriptor m) =>
            $"{dt.FullName}::{m.Name}({string.Join(", ", m.Signature!.ParameterTypes.Select(p => p.FullName))})";
        var calls = new Dictionary<string, (IMethodDescriptor m, SortedSet<string> callers)>();
        foreach (var path in dlls)
        {
            var m = Modules.Load(path);
            foreach (var t in m.GetAllTypes())
                foreach (var md in t.Methods)
                    if (md.CilMethodBody is { } body)
                        foreach (var ins in body.Instructions)
                            if (ins.Operand is IMethodDescriptor callee && callee.DeclaringType is ITypeDefOrRef dt && Outer(dt) == asmName)
                            {
                                var key = $"{dt.FullName}::{callee.Name}{SigText(callee.Signature!)}";
                                if (!calls.TryGetValue(key, out var e)) calls[key] = e = (callee, new SortedSet<string>());
                                e.callers.Add($"{t.FullName}::{md.Name}");
                            }
        }
        using var w = new StreamWriter(listing);
        w.WriteLine("member\tbehaviour\tuDPR body it mirrors\tcallers");
        static string ArityKey(IMethodDescriptor m) => $"{m.DeclaringType!.FullName}::{m.Name}({m.Signature!.ParameterTypes.Count})";
        bool Present(IMethodDescriptor m) => types.TryGetValue(m.DeclaringType!.FullName, out var t)
            && t.Methods.Any(x => x.Name == m.Name && SigText(x.Signature!) == SigText(m.Signature!));
        // arity keys several missing overloads share: a row by arity alone does not say which one it is for
        var shared = calls.Values.Where(c => !Present(c.m)).GroupBy(c => ArityKey(c.m)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        int added = 0;
        foreach (var (_, (callee, callers)) in calls.OrderBy(p => p.Key))
        {
            var dt = callee.DeclaringType!;
            var full = FullKey(dt, callee);
            var key = behaviour.ContainsKey(full) || shared.Contains(ArityKey(callee)) ? full : ArityKey(callee);
            if (!types.TryGetValue(dt.FullName, out var td)) { w.WriteLine($"{key}\tno shell type\t\t{string.Join(", ", callers)}"); continue; }
            var sig = (MethodSignature)facade.DefaultImporter.ImportMethodSignature(callee.Signature!);
            if (Present(callee)) continue;
            bool ctor = callee.Name == ".ctor";
            if (!ctor && !behaviour.ContainsKey(key))
            {
                var why = behaviour.ContainsKey(ArityKey(callee)) ? "arity row is ambiguous between overloads: give this one its own row (still fails)" : "no behaviour (still fails)";
                w.WriteLine($"{key}\t{why}\t\t{string.Join(", ", callers)}"); continue;
            }
            // a constructor runs its base type's: a shell class derives from System.Object (FacadeTool), a struct has none to run
            bool valueTypeShell = td.BaseType?.FullName is "System.ValueType" or "System.Enum";
            if (ctor && !valueTypeShell && td.BaseType?.FullName != "System.Object")
            { w.WriteLine($"{key}\tconstructor on a shell derived from {td.BaseType?.FullName ?? "nothing"} (still fails)\t\t{string.Join(", ", callers)}"); continue; }
            var attrs = MethodAttributes.Public | MethodAttributes.HideBySig | (sig.HasThis ? 0 : MethodAttributes.Static)
                | (ctor ? MethodAttributes.SpecialName | MethodAttributes.RuntimeSpecialName : 0);
            var def = new MethodDefinition(callee.Name, attrs, sig);
            var body = new CilMethodBody();
            var (what, source) = ctor ? ("empty constructor", "") : behaviour[key];
            if (ctor)
            {
                if (!valueTypeShell)                                   // (a struct's constructor runs no base one: just ret)
                {
                    body.Instructions.Add(CilOpCodes.Ldarg_0);
                    body.Instructions.Add(CilOpCodes.Call, facade.DefaultImporter.ImportMethod(typeof(object).GetConstructor(Type.EmptyTypes)!));
                }
            }
            else if (what == "noop" && sig.ReturnType.ElementType != ElementType.Void)
            {   // a call whose value the code receives: the zero value (false / 0 / null) - listed as such
                var rt = sig.ReturnType;
                if (rt.ElementType is ElementType.R4) body.Instructions.Add(CilOpCodes.Ldc_R4, 0f);
                else if (rt.ElementType is ElementType.R8) body.Instructions.Add(CilOpCodes.Ldc_R8, 0d);
                else if (rt.ElementType is ElementType.I8 or ElementType.U8) { body.Instructions.Add(CilOpCodes.Ldc_I4_0); body.Instructions.Add(CilOpCodes.Conv_I8); }
                else if (rt.IsValueType && rt.ElementType is not (ElementType.Boolean or ElementType.Char or ElementType.I1 or ElementType.U1 or ElementType.I2 or ElementType.U2 or ElementType.I4 or ElementType.U4 or ElementType.I or ElementType.U))
                    throw new InvalidDataException($"{key}: noop returning a struct ({rt.FullName}) - give it a behaviour");
                else if (rt.IsValueType) body.Instructions.Add(CilOpCodes.Ldc_I4_0);
                else body.Instructions.Add(CilOpCodes.Ldnull);
                what += " (returns the zero value)";
            }
            else if (what != "noop")
            {
                var rt = sig.ReturnType;
                var v = what.StartsWith("return ") ? what[7..].Trim() : throw new InvalidDataException($"{key}: behaviour '{what}'");
                if (rt.ElementType == ElementType.Void) throw new InvalidDataException($"{key}: a void member returns {v}");
                if (v == "null")
                {
                    if (rt.IsValueType) throw new InvalidDataException($"{key}: 'return null' needs a reference return type, not {rt.FullName}");
                    body.Instructions.Add(CilOpCodes.Ldnull);
                }
                else if (v is "true" or "false") body.Instructions.Add(v == "true" ? CilOpCodes.Ldc_I4_1 : CilOpCodes.Ldc_I4_0);
                else if (rt.ElementType == ElementType.R4) body.Instructions.Add(CilOpCodes.Ldc_R4, float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                else if (rt.ElementType == ElementType.R8) body.Instructions.Add(CilOpCodes.Ldc_R8, double.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                else if (rt.ElementType is ElementType.I8 or ElementType.U8) { body.Instructions.Add(CilOpCodes.Ldc_I4, int.Parse(v)); body.Instructions.Add(CilOpCodes.Conv_I8); }
                else body.Instructions.Add(CilOpCodes.Ldc_I4, int.Parse(v));
            }
            body.Instructions.Add(CilOpCodes.Ret);
            def.CilMethodBody = body;
            td.Methods.Add(def);
            added++;
            w.WriteLine($"{key}\t{what}\t{source}\t{string.Join(", ", callers)}");
        }
        facade.Write(facadePath);
        Console.WriteLine($"facade members: {calls.Count} called, {added} added -> {listing}");
    }
}
