// setup/tests/PatchRetypeChecks.cs: graft's retype descriptor (Assets/Scripts/_Ours/Player/Graft/PatchRetype.cs) on RetypeShapes.
// test_patch_retype.py compiles the shapes (optimized and debug) and this checker with Modules.cs / PatchFieldType.cs /
// PatchRetype.cs, then runs it with the shapes and the reference pack folder. It retypes Shapes.OldCallback -> Action<Holder> in the
// three subscribe methods, checks what is refused (and that a refused method is unchanged), that every store into a retyped local
// takes a value of the new type, writes the module (AsmResolver recomputes the stack: an unbalanced body throws), then loads the
// written assembly and runs it: the stored delegate is an Action<Holder>, it fires each handler once, -= removes one.
using System;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;
using Lustre.Graft;

static class PatchRetypeChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static string Refusal(MethodDefinition m, string old, TypeSignature to)
    {
        var before = string.Join("\n", m.CilMethodBody!.Instructions.Select(i => i.ToString())) + string.Join(",", m.CilMethodBody.LocalVariables.Select(v => v.VariableType.FullName));
        try { PatchRetype.Apply(m, old, to); return null; }
        catch (InvalidOperationException e)
        {
            var after = string.Join("\n", m.CilMethodBody!.Instructions.Select(i => i.ToString())) + string.Join(",", m.CilMethodBody.LocalVariables.Select(v => v.VariableType.FullName));
            Console.WriteLine("     (" + m.Name + ": " + e.Message + ")");
            if (before != after) throw new Exception("Refusal changed " + m.Name, e);
            return e.Message;
        }
    }

    // every stloc into a local of the new type stores a value of that type (or null): newobj of it, isinst / castclass to it, a call
    // returning it, a load of a local of it
    public static string Stores(CilMethodBody body, string type)
    {
        var ins = body.Instructions;
        for (int k = 1; k < ins.Count; k++)
        {
            if (!ins[k].IsStloc() || ins[k].GetLocalVariable(body.LocalVariables).VariableType.FullName != type) continue;
            var p = ins[k - 1];
            bool ok = p.OpCode.Code == CilCode.Ldnull
                || p.OpCode.Code == CilCode.Newobj && p.Operand is IMethodDescriptor c && c.DeclaringType!.FullName == type
                || p.OpCode.Code is CilCode.Isinst or CilCode.Castclass && p.Operand is ITypeDefOrRef t && t.FullName == type
                || p.OpCode.Code is CilCode.Call or CilCode.Callvirt && p.Operand is IMethodDescriptor r && r.Signature!.ReturnType.FullName == type
                || p.IsLdloc() && p.GetLocalVariable(body.LocalVariables).VariableType.FullName == type;
            if (!ok) return $"{ins[k]} stores the value of {p}";
        }
        return null;
    }

    static int Main(string[] args)
    {
        string pack = args[^1];
        foreach (var path in args[..^1])
        {
            var tag = Path.GetFileNameWithoutExtension(path) + ": ";
            var module = Modules.Load(path);
            Modules.KindsFrom(module, pack);
            var holder = module.GetAllTypes().Single(t => t.FullName == "Shapes.Holder");
            MethodDefinition M(string name) => holder.Methods.Single(m => m.Name == name);
            var to = PatchFieldType.Parse(module, "System.Action<Shapes.Holder>");
            const string Old = "Shapes.OldCallback";

            Check(Refusal(M("CallsInvoke"), Old, to) is { } r1 && r1.Contains("not contained") && r1.Contains("Invoke"), tag + "refused, unchanged: a call of Old's Invoke");
            Check(Refusal(M("Returns"), Old, to) is { } r2 && r2.Contains("own signature"), tag + "refused, unchanged: the method returns Old");
            Check(Refusal(M("InArray"), Old, to) is { } r3 && r3.Contains("not contained"), tag + "refused, unchanged: an array of Old");
            Check(Refusal(M("Nothing"), Old, to) is { } r4 && r4.Contains("nothing in the method"), tag + "refused: a method that names no Old (stale row)");
            Check(Refusal(M("MakesOther"), "Shapes.OtherCallback", to) is { } r5 && r5.Contains("does not match"), tag + "refused, unchanged: a delegate whose function does not fit Action<Holder>.Invoke");
            Check(Refusal(M("Subscribe"), Old, PatchFieldType.Parse(module, "Shapes.Holder")) is { } r6 && r6.Contains("no constructor"), tag + "refused, unchanged: a new type without the constructor");

            foreach (var name in new[] { "Subscribe", "Unsubscribe", "SubscribeInstance" })
            {
                int n = PatchRetype.Apply(M(name), Old, to);
                var body = M(name).CilMethodBody!;
                bool left = body.Instructions.Any(i => i.Operand?.ToString()?.Contains("OldCallback") == true) || body.LocalVariables.Any(v => v.VariableType.FullName.Contains("OldCallback"));
                Check(n > 0 && !left, tag + $"{name}: retyped ({n} sites), no OldCallback left");
                Check(Stores(body, to.FullName) == null, tag + $"{name}: every store into a retyped local takes an {to.FullName} ({Stores(body, to.FullName) ?? "ok"})");
            }
            var written = Path.Combine(Path.GetDirectoryName(path)!, "patched_" + Path.GetFileName(path));
            string error = null;
            try { module.Write(written); } catch (Exception e) { error = e.Message; }
            Check(error == null, tag + "the patched module is written (stack heights computed) " + (error ?? ""));
            if (error != null) continue;

            var asm = System.Reflection.Assembly.LoadFile(written);
            var h = asm.GetType("Shapes.Holder")!;
            var action = typeof(Action<>).MakeGenericType(h);
            void Call(string name, object self = null) => h.GetMethod(name)!.Invoke(self, null);
            Call("Subscribe"); Call("Subscribe"); Call("SubscribeInstance", Activator.CreateInstance(h));
            var stored = (Delegate)h.GetMethod("Get")!.Invoke(null, null)!;
            Check(stored.GetType() == action && stored.GetInvocationList().Length == 3, tag + $"run: += stores an Action<Holder> with 3 handlers ({stored.GetType().Name}, {stored.GetInvocationList().Length})");
            stored.DynamicInvoke(new object[] { null });
            Check((int)h.GetField("Calls")!.GetValue(null)! == 12, tag + "run: it fires each handler once (1 + 1 + 10)");
            Call("Unsubscribe");
            stored = (Delegate)h.GetMethod("Get")!.Invoke(null, null)!;
            Check(stored.GetType() == action && stored.GetInvocationList().Length == 2, tag + "run: -= removes one static handler, the rest stays an Action<Holder>");
        }
        Console.WriteLine(failures == 0 ? "retype checks: all passed" : $"retype checks: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}
