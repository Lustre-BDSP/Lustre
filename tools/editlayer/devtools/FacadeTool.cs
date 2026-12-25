// Lustre.DevTools FacadeTool (from the Cpp2IL harness's genproject/gentool `facade`, 2026-12-05): an engine module the generated code was built
// against but this Unity lacks (UnityEngine.SwitchModule in Unity 7): every type the dlls reference from it becomes an empty shell
// - a class, a struct, or (a value type the code compares or converts like an int) an int32 enum - with nesting kept. Its members
// come from switch_facade.tsv (graft facademembers). Only engine API names: nothing of the game.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Metadata.Tables;

namespace Lustre.DevTools;

static class FacadeTool
{
    internal static int Facade(string asmName, string outDir, string[] dlls)
    {
        var refs = new Dictionary<string, (TypeReference r, bool valueType)>();
        AsmResolver.DotNet.AssemblyReference version = null;
        string Outer(TypeReference r) { var s = r.Scope; while (s is TypeReference o) s = o.Scope; return s?.Name; }
        foreach (var path in dlls)
        {
            var m = ModuleDefinition.FromFile(path);
            foreach (var ar in m.AssemblyReferences.Where(a => a.Name == asmName)) version ??= ar;
            foreach (var r in m.GetImportedTypeReferences().OfType<TypeReference>().Where(r => Outer(r) == asmName))
                if (!refs.ContainsKey(r.FullName)) refs[r.FullName] = (r, false);
            // value-type-ness lives in the signatures that use the type
            void Sig(TypeSignature sig)
            {
                switch (sig)
                {
                    case TypeDefOrRefSignature t when t.Type is TypeReference tr && Outer(tr) == asmName && t.IsValueType:
                        refs[tr.FullName] = (tr, true); break;
                    case GenericInstanceTypeSignature g:
                        if (g.GenericType is TypeReference gr && Outer(gr) == asmName && g.IsValueType) refs[gr.FullName] = (gr, true);
                        foreach (var a in g.TypeArguments) Sig(a); break;
                    case TypeSpecificationSignature ts: Sig(ts.BaseType); break;
                }
            }
            foreach (var t in m.GetAllTypes())
            {
                foreach (var f in t.Fields) Sig(f.Signature!.FieldType);
                foreach (var md in t.Methods)
                {
                    Sig(md.Signature!.ReturnType); foreach (var p in md.Signature.ParameterTypes) Sig(p);
                    if (md.CilMethodBody is { } body)
                    {
                        foreach (var l in body.LocalVariables) Sig(l.VariableType);
                        foreach (var ins in body.Instructions)
                            switch (ins.Operand)
                            {
                                case IMethodDescriptor im when im.Signature != null:
                                    Sig(im.Signature.ReturnType); foreach (var p in im.Signature.ParameterTypes) Sig(p);
                                    if (im.DeclaringType is TypeSpecification dts) Sig(dts.Signature!); break;
                                case IFieldDescriptor fd when fd.Signature != null: Sig(fd.Signature.FieldType); break;
                                case TypeSpecification ts2: Sig(ts2.Signature!); break;
                            }
                    }
                }
            }
        }
        if (refs.Count == 0) { Console.Error.WriteLine($"no references to {asmName}"); return 1; }
        var asm = new AssemblyDefinition(asmName, version?.Version ?? new Version(0, 0, 0, 0));
        var mod = new ModuleDefinition(asmName + ".dll", KnownCorLibs.MsCorLib_v4_0_0_0);
        asm.Modules.Add(mod);
        var corlib = mod.CorLibTypeFactory;
        var valueType = new TypeReference(mod, corlib.CorLibScope, "System", "ValueType");
        var enumType = new TypeReference(mod, corlib.CorLibScope, "System", "Enum");
        // the enum heuristic: a value type nested or top-level whose name is not a known struct shape - we cannot tell; a shell
        // struct of size 1 would break code that stores it as an int, so value types become int32 enums unless they are used
        // with fields of their own (member references to a field of the type mark it a struct)
        var structs = new HashSet<string>();
        foreach (var path in dlls)
            foreach (var mr in ModuleDefinition.FromFile(path).GetImportedMemberReferences().Where(x => x.IsField && x.DeclaringType is TypeReference dt && Outer(dt) == asmName))
                structs.Add(mr.DeclaringType!.FullName);
        var made = new Dictionary<string, TypeDefinition>();
        TypeDefinition Make(TypeReference r)
        {
            if (made.TryGetValue(r.FullName, out var done)) return done;
            var (_, vt) = refs.TryGetValue(r.FullName, out var e) ? e : (r, false);
            var nested = r.Scope is TypeReference;
            var attrs = (nested ? TypeAttributes.NestedPublic : TypeAttributes.Public);
            TypeDefinition td;
            if (vt && !structs.Contains(r.FullName))
            {
                td = new TypeDefinition(nested ? null : r.Namespace, r.Name, attrs | TypeAttributes.Sealed, enumType);
                td.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RuntimeSpecialName, new FieldSignature(corlib.Int32)));
            }
            else if (vt)
                td = new TypeDefinition(nested ? null : r.Namespace, r.Name, attrs | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, valueType);
            else
                td = new TypeDefinition(nested ? null : r.Namespace, r.Name, attrs | TypeAttributes.BeforeFieldInit, corlib.Object.Type);
            made[r.FullName] = td;
            if (r.Scope is TypeReference outer) Make(outer).NestedTypes.Add(td); else mod.TopLevelTypes.Add(td);
            return td;
        }
        foreach (var (_, (r, _)) in refs.OrderBy(p => p.Key)) Make(r);
        Directory.CreateDirectory(outDir);
        var outPath = Path.Combine(outDir, asmName + ".dll");
        asm.Write(outPath);
        Console.WriteLine($"facade {asmName} {asm.Version}: {made.Count} types ({made.Values.Count(t => t.IsEnum)} enums, " +
            $"{made.Values.Count(t => t.IsValueType && !t.IsEnum)} structs, {made.Values.Count(t => !t.IsValueType)} classes) -> {outPath}");
        foreach (var t in made.Values.OrderBy(t => t.FullName)) Console.WriteLine($"  {(t.IsEnum ? "enum" : t.IsValueType ? "struct" : "class")} {t.FullName}");
        return 0;
    }
}
