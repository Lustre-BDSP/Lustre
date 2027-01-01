// Lustre.Graft: PatchRetarget.cs - references to moved types point at the AOT assembly.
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

// graft patch retarget <generated dll> <aot dll> <out dll>: the generated assembly's own copies of types another assembly defines
// (the game's Wwise integration, which Lustre compiles as the AOT assembly AkWwise) are dropped, and every reference to them - and
// to their members - points at the AOT assembly instead. On phones the interpreted game assembly then carries none of Wwise's
// P/Invokes (HybridCLR cannot bridge them); on desktops there is one Wwise layer instead of two. A member the AOT copy lacks is
// reported (the two Wwise versions differ there) and the run fails; writing the module proves no reference to a dropped type is left.
static class Retarget
{
    const string LegacyAnimation = "DG.Tweening.DOTweenAnimation";
    const string SceneTween = "Lustre.Animation.SceneTween";
    // These are links observed in game-owned callers. The replacement uses Lustre's own API.
    static readonly Dictionary<string, string> SceneControls = new Dictionary<string, string>
    {
        { "DOComplete", "Complete" }, { "DOKill", "Stop" }, { "DOPlayBackwards", "Reverse" },
        { "DOPlayForward", "Play" }, { "DORestart", "Restart" }, { "DORewind", "Rewind" },
    };

    static bool LegacyAssembly(string name) =>
        name is "DOTweenPro" or "DOTweenPro.Scripts" or "DemiLib" or "DemiEditor";

    public static int Run(string generatedPath, string aotPath, string output, bool sceneTweens = false)
    {
        var module = Modules.Load(generatedPath);
        var aot = Modules.Load(aotPath);
        var aotTypes = aot.GetAllTypes().ToDictionary(t => t.FullName, t => t);
        if (sceneTweens && !aotTypes.TryGetValue(SceneTween, out _))
            throw new InvalidDataException(aotPath + " has no " + SceneTween);
        if (sceneTweens)
        {
            aotTypes = new Dictionary<string, TypeDefinition> { { LegacyAnimation, aotTypes[SceneTween] } };
        }
        var drop = module.TopLevelTypes.Where(t => !t.Name!.ToString().StartsWith("<") && aotTypes.ContainsKey(t.FullName)).ToList();
        if (sceneTweens)
            drop.AddRange(module.TopLevelTypes.Where(t => t.FullName is
                "DG.Tweening.DOTweenProShortcuts" or "DG.Tweening.DOTweenAnimationExtensions"));
        var dropped = drop.SelectMany(Nested).ToHashSet();
        var importer = module.DefaultImporter;
        var typeMap = new Dictionary<TypeDefinition, ITypeDefOrRef>();
        foreach (var t in dropped)
            if (aotTypes.TryGetValue(t.FullName, out var a)) typeMap[t] = importer.ImportType(a);
        var missing = new SortedSet<string>();
        var methodMap = new Dictionary<MethodDefinition, IMethodDefOrRef>();
        var fieldMap = new Dictionary<FieldDefinition, IFieldDescriptor>();
        foreach (var t in dropped)
        {
            if (!aotTypes.TryGetValue(t.FullName, out var a)) continue;
            foreach (var m in t.Methods)
            {
                string destination = m.Name?.ToString() ?? "";
                if (sceneTweens && !SceneControls.TryGetValue(destination, out destination)) continue;
                var am = a.Methods.FirstOrDefault(x => x.Name == destination && x.GenericParameters.Count == m.GenericParameters.Count && Lookup.Same(x.Signature!, m.Signature!));
                if (am != null) methodMap[m] = (IMethodDefOrRef)importer.ImportMethod(am);
            }
            if (sceneTweens) continue;
            foreach (var f in t.Fields)
            {
                var af = a?.Fields.FirstOrDefault(x => x.Name == f.Name);
                if (af != null) fieldMap[f] = importer.ImportField(af);
            }
        }

        string Where = "";
        ITypeDefOrRef T(ITypeDefOrRef t)
        {
            switch (t)
            {
                case TypeDefinition d when dropped.Contains(d):
                    if (typeMap.TryGetValue(d, out var r)) return r;
                    missing.Add("type " + d.FullName + " (in " + Where + ")"); return d;
                case TypeSpecification s:
                    var sig = S(s.Signature!);
                    return ReferenceEquals(sig, s.Signature) ? s : new TypeSpecification(sig);
                default: return t;
            }
        }
        TypeSignature S(TypeSignature s)
        {
            switch (s)
            {
                case TypeDefOrRefSignature d:
                { var n = T(d.Type); return ReferenceEquals(n, d.Type) ? s : n.ToTypeSignature(d.IsValueType); }
                case GenericInstanceTypeSignature g:
                {
                    var gt = T(g.GenericType); var args = g.TypeArguments.Select(S).ToList();
                    if (ReferenceEquals(gt, g.GenericType) && args.Zip(g.TypeArguments).All(p => ReferenceEquals(p.First, p.Second))) return s;
                    return new GenericInstanceTypeSignature(gt, g.IsValueType, args.ToArray());
                }
                case SzArrayTypeSignature a: { var b = S(a.BaseType); return ReferenceEquals(b, a.BaseType) ? s : new SzArrayTypeSignature(b); }
                case ArrayTypeSignature a:
                {
                    var b = S(a.BaseType); if (ReferenceEquals(b, a.BaseType)) return s;
                    var n = new ArrayTypeSignature(b); foreach (var d in a.Dimensions) n.Dimensions.Add(d); return n;
                }
                case ByReferenceTypeSignature r: { var b = S(r.BaseType); return ReferenceEquals(b, r.BaseType) ? s : new ByReferenceTypeSignature(b); }
                case PointerTypeSignature p: { var b = S(p.BaseType); return ReferenceEquals(b, p.BaseType) ? s : new PointerTypeSignature(b); }
                case PinnedTypeSignature p: { var b = S(p.BaseType); return ReferenceEquals(b, p.BaseType) ? s : new PinnedTypeSignature(b); }
                case CustomModifierTypeSignature c:
                {
                    var b = S(c.BaseType); var m = T(c.ModifierType);
                    return ReferenceEquals(b, c.BaseType) && ReferenceEquals(m, c.ModifierType) ? s : new CustomModifierTypeSignature(m, c.IsRequired, b);
                }
                case FunctionPointerTypeSignature f: { var m = MS(f.Signature); return ReferenceEquals(m, f.Signature) ? s : new FunctionPointerTypeSignature(m); }
                default: return s;
            }
        }
        MethodSignature MS(MethodSignature m)
        {
            var r = S(m.ReturnType); var ps = m.ParameterTypes.Select(S).ToList();
            if (ReferenceEquals(r, m.ReturnType) && ps.Zip(m.ParameterTypes).All(p => ReferenceEquals(p.First, p.Second))) return m;
            var n = new MethodSignature(m.Attributes, r, ps) { GenericParameterCount = m.GenericParameterCount };
            foreach (var x in m.SentinelParameterTypes) n.SentinelParameterTypes.Add(S(x));
            return n;
        }
        IMethodDescriptor M(IMethodDescriptor m)
        {
            switch (m)
            {
                case MethodDefinition d when dropped.Contains(d.DeclaringType!):
                    if (methodMap.TryGetValue(d, out var r)) return r;
                    missing.Add("method " + d.FullName + " (in " + Where + ")"); return d;
                case MemberReference mr when mr.Parent is ITypeDefOrRef p:
                {
                    var np = T(p); var sig = MS((MethodSignature)mr.Signature!);
                    if (ReferenceEquals(np, p) && ReferenceEquals(sig, mr.Signature)) return m;
                    // a member of a generic instance over a dropped type, or of a dropped generic type
                    return new MemberReference(np, mr.Name, sig);
                }
                case MethodSpecification ms:
                {
                    var bm = (IMethodDefOrRef)M(ms.Method!); var args = ms.Signature!.TypeArguments.Select(S).ToList();
                    if (ReferenceEquals(bm, ms.Method) && args.Zip(ms.Signature.TypeArguments).All(p => ReferenceEquals(p.First, p.Second))) return m;
                    return new MethodSpecification(bm, new GenericInstanceMethodSignature(args));
                }
                default: return m;
            }
        }
        IFieldDescriptor F(IFieldDescriptor f)
        {
            switch (f)
            {
                case FieldDefinition d when dropped.Contains(d.DeclaringType!):
                    if (fieldMap.TryGetValue(d, out var r)) return r;
                    missing.Add("field " + d.FullName + " (in " + Where + ")"); return d;
                case MemberReference mr when mr.Parent is ITypeDefOrRef p:
                {
                    var np = T(p); var fs = (FieldSignature)mr.Signature!; var ft = S(fs.FieldType);
                    if (ReferenceEquals(np, p) && ReferenceEquals(ft, fs.FieldType)) return f;
                    return new MemberReference(np, mr.Name, new FieldSignature(ft));
                }
                default: return f;
            }
        }
        void Attributes(IHasCustomAttribute owner)
        {
            foreach (var ca in owner.CustomAttributes)
            {
                if (ca.Constructor is IMethodDescriptor c && M(c) is ICustomAttributeType nc && !ReferenceEquals(nc, c)) ca.Constructor = nc;
                if (ca.Signature == null) continue;
                foreach (var arg in ca.Signature.FixedArguments.Concat(ca.Signature.NamedArguments.Select(n => n.Argument)))
                {
                    arg.ArgumentType = S(arg.ArgumentType);
                    for (int i = 0; i < arg.Elements.Count; i++)
                        if (arg.Elements[i] is TypeSignature ts) arg.Elements[i] = S(ts);
                }
            }
        }

        int rewritten = 0;
        foreach (var t in module.GetAllTypes().Where(t => !dropped.Contains(t)).ToList())
        {
            Where = t.FullName;
            if (t.BaseType != null) t.BaseType = T(t.BaseType);
            foreach (var i in t.Interfaces) i.Interface = T(i.Interface!);
            foreach (var gp in t.GenericParameters) foreach (var c in gp.Constraints) c.Constraint = T(c.Constraint!);
            Attributes(t);
            foreach (var f in t.Fields) { f.Signature = new FieldSignature(f.Signature!.Attributes, S(f.Signature.FieldType)); Attributes(f); }
            foreach (var p in t.Properties) { p.Signature = new PropertySignature(p.Signature!.Attributes, S(p.Signature.ReturnType), p.Signature.ParameterTypes.Select(S)); Attributes(p); }
            foreach (var e in t.Events) e.EventType = T(e.EventType!);
            foreach (var mi in t.MethodImplementations.ToList())
            {
                var nb = M(mi.Body!); var nd = M(mi.Declaration!);
                if (!ReferenceEquals(nb, mi.Body) || !ReferenceEquals(nd, mi.Declaration))
                { t.MethodImplementations.Remove(mi); t.MethodImplementations.Add(new MethodImplementation((IMethodDefOrRef)nd, (IMethodDefOrRef)nb)); }
            }
            foreach (var m in t.Methods)
            {
                Where = t.FullName + "::" + m.Name;
                m.Signature = MS(m.Signature!);
                foreach (var gp in m.GenericParameters) foreach (var c in gp.Constraints) c.Constraint = T(c.Constraint!);
                Attributes(m);
                foreach (var pd in m.ParameterDefinitions) Attributes(pd);
                if (m.CilMethodBody is not { } body) continue;
                // the generated body's own max stack stays (a few generated bodies do not balance - not this step's business)
                body.ComputeMaxStackOnBuild = false;
                foreach (var l in body.LocalVariables) l.VariableType = S(l.VariableType);
                foreach (var h in body.ExceptionHandlers) if (h.ExceptionType != null) h.ExceptionType = T(h.ExceptionType);
                foreach (var ins in body.Instructions)
                {
                    var before = ins.Operand;
                    if (sceneTweens && ins.OpCode == CilOpCodes.Ldfld && before is IFieldDescriptor field &&
                        field.DeclaringType?.FullName == LegacyAnimation &&
                        field.Signature?.FieldType.FullName == "System.Single")
                    {
                        string getter = field.Name?.ToString() switch
                        {
                            "delay" => "get_Delay",
                            "duration" => "get_Duration",
                            _ => "",
                        };
                        if (getter.Length != 0)
                        {
                            var replacement = aotTypes[LegacyAnimation].Methods.Single(x => x.Name == getter);
                            ins.OpCode = CilOpCodes.Callvirt;
                            ins.Operand = importer.ImportMethod(replacement);
                            rewritten++;
                            continue;
                        }
                    }
                    ins.Operand = ins.Operand switch
                    {
                        MemberReference { IsField: true } fr => F(fr),
                        IMethodDescriptor md => M(md),
                        IFieldDescriptor fd => F(fd),
                        ITypeDefOrRef td => T(td),
                        StandAloneSignature { Signature: MethodSignature cs } sa => new StandAloneSignature(MS(cs)),
                        var o => o,
                    };
                    if (!ReferenceEquals(before, ins.Operand)) rewritten++;
                }
            }
        }
        foreach (var t in drop) module.TopLevelTypes.Remove(t);
        foreach (var m in missing) Console.Error.WriteLine("missing in " + Path.GetFileName(aotPath) + ": " + m);
        if (missing.Count > 0) { Console.Error.WriteLine($"{missing.Count} members the AOT copy lacks - not written"); return 1; }
        if (sceneTweens)
        {
            // Serialized type reference scopes are lazy AssemblyRef lookups. Resolve them before
            // removing any assembly rows so the remaining scopes are not interpreted at shifted indices.
            foreach (var type in module.GetImportedTypeReferences()) _ = type.Scope;
            foreach (var reference in module.AssemblyReferences.Where(a => LegacyAssembly(a.Name?.ToString())).ToList())
                module.AssemblyReferences.Remove(reference);
            using var image = new MemoryStream();
            module.Write(image);
            var rebuilt = Modules.Load(image.ToArray());
            var legacy = rebuilt.AssemblyReferences.FirstOrDefault(a => LegacyAssembly(a.Name?.ToString()));
            if (legacy != null)
            {
                Console.Error.WriteLine("scene tween migration leaves a reference to " + legacy.Name);
                return 1;
            }
            File.WriteAllBytes(output, image.ToArray());
        }
        else module.Write(output);
        Console.WriteLine($"retargeted {drop.Count} types ({dropped.Count} with nested) to {aot.Assembly!.Name}: {rewritten} operands -> {output}");
        return 0;
    }

    static IEnumerable<TypeDefinition> Nested(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(Nested));
}
