// Authored control for OpenGenericMembers: a compiler's correct references are opened the way the generated code has them, then corrected.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Signatures;
using Lustre.Graft;

public class Base { public long pad = 1; }
public class Holder<T> : Base where T : struct
{
    public Action<T> last = _ => { };
    public T a, b;
    public void Clear() { last = null; }
    public Holder<T> Self() => From(this);
    static Holder<T> From(object o) => o is Holder<T> h ? h.Again() : null;
    Holder<T> Again() => Pick<string>("x") == "x" ? this : null;
    U Pick<U>(U u) => u;
    public class Inner { public T Read(Holder<T> h) => h.a; }
    public static Type Open() => typeof(Holder<>);
}

static class OpenGenericChecks
{
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static string Bodies(ModuleDefinition m) => string.Join("\n", m.GetAllTypes().SelectMany(t => t.Methods)
        .Select(v => v.FullName + "|" + (v.CilMethodBody == null ? "-" : string.Join(";", v.CilMethodBody.Instructions.Select(i => i.ToString())))));

    static int Main(string[] args)
    {
        string self = typeof(OpenGenericChecks).Assembly.Location, opened = Path.Combine(args[0], "opened.dll"), fixedFile = Path.Combine(args[0], "corrected.dll");
        var module = ModuleDefinition.FromFile(self);
        string right = Bodies(module);
        Need(OpenGenericMembers.Apply(module) == 0 && Bodies(module) == right, "Changed what a compiler wrote");

        // every reference of Holder<T> to itself on the open definition
        int open = 0;
        var holder = module.GetAllTypes().Single(t => t.Name == "Holder`1");
        foreach (var method in holder.Methods.Concat(holder.NestedTypes.SelectMany(t => t.Methods)))
            foreach (var i in method.CilMethodBody.Instructions)
            {
                object Definition(object o) => o switch
                {
                    MemberReference r when r.DeclaringType is TypeSpecification { Signature: GenericInstanceTypeSignature g } && g.GenericType == holder =>
                        r.IsField ? holder.Fields.Single(f => f.Name == r.Name) : holder.Methods.Single(m => m.Name == r.Name),
                    MethodSpecification s when Definition(s.Method) is MethodDefinition m => new MethodSpecification(m, s.Signature),
                    TypeSpecification { Signature: GenericInstanceTypeSignature g } when g.GenericType == holder => holder,
                    _ => null,
                };
                if (Definition(i.Operand) is { } d) { i.Operand = d; open++; }
            }
        module.Write(opened);
        Need(open >= 7, "The control opened only " + open + " references");

        module = ModuleDefinition.FromFile(opened);
        Need(Bodies(module) != right, "The control changed nothing");
        Need(OpenGenericMembers.Apply(module) == open, "Not every open reference corrected");
        Need(OpenGenericMembers.Apply(module) == 0, "A second pass changed something");
        module.Write(fixedFile);
        Need(Bodies(ModuleDefinition.FromFile(fixedFile)) == right, "Not what the compiler wrote");

        // and it runs: the field is cleared, the others stay
        var type = Assembly.LoadFile(fixedFile).GetType("Holder`1").MakeGenericType(typeof(float));
        object h = Activator.CreateInstance(type);
        type.GetField("a").SetValue(h, 1f); type.GetField("b").SetValue(h, 2f);
        type.GetMethod("Clear").Invoke(h, null);
        Need(type.GetField("last").GetValue(h) == null && (float)type.GetField("a").GetValue(h) == 1f && (float)type.GetField("b").GetValue(h) == 2f, "Wrong field cleared");
        Need(type.GetMethod("Self").Invoke(h, null) == h, "Methods no longer work");
        Console.WriteLine("OPEN_GENERIC_PASS " + open + " references opened and corrected (fields, methods, generic methods, types, a nested type), compiler output untouched, second pass a no-op");
        return 0;
    }
}
