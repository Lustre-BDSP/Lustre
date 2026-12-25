// setup/tests/AnchorGuardChecks.cs: graft's AnchorGuard (Assets/Scripts/_Ours/Player/Graft/AnchorGuard.cs) on small compiled shapes.
// test_anchor_guard.py compiles AnchorGuardShapes (below, as its own assembly, optimized and not) and this checker, then runs it on
// both. A before_call hook goes where the anchor call's own arguments start (Patch.ArgStart); the guard must refuse that site when
// the call is a later operand of && / || / ?: in its statement, and pass it where the call starts its statement.
using System;
using System.Linq;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.PE.DotNet.Cil;

static class AnchorGuardChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    // Patch.ArgStart without its refusals: back over the instructions that push the call's arguments, in one straight run
    static int ArgStart(CilMethodBody body, int at)
    {
        var ins = body.Instructions;
        int deficit = ins[at].GetStackPopCount(body), k = at - 1, start = at;
        while (deficit > 0 && k >= 0 && ins[k].OpCode.FlowControl is CilFlowControl.Next or CilFlowControl.Call)
        {
            deficit += ins[k].GetStackPopCount(body) - ins[k].GetStackPushCount();
            start = k--;
        }
        return start;
    }

    static string Guard(ModuleDefinition module, string method, string callee)
    {
        var m = module.GetAllTypes().Where(t => t.Name == "AnchorGuardShapes").SelectMany(t => t.Methods).Single(x => x.Name == method);
        var body = m.CilMethodBody!;
        var ins = body.Instructions;
        int at = Enumerable.Range(0, ins.Count).First(i => ins[i].Operand is IMethodDescriptor d && d.Name == callee);
        return Lustre.Graft.AnchorGuard.ShortCircuit(body, ArgStart(body, at), ins[at]);
    }

    static int Main(string[] args)
    {
        foreach (var path in args)
        {
            var module = ModuleDefinition.FromFile(path);
            var tag = System.IO.Path.GetFileNameWithoutExtension(path) + ": ";
            Check(Guard(module, "And", "Later") != null, tag + "refused: the second operand of && (a && F(x))");
            Check(Guard(module, "Or", "Later") != null, tag + "refused: the second operand of || (a || F(x))");
            Check(Guard(module, "Ternary", "Value") != null, tag + "refused: an arm of ?: (a ? F(x) : 2)");
            Check(Guard(module, "Coalesce", "Text") != null, tag + "refused: the right operand of ?? (s ?? F())");
            Check(Guard(module, "AfterReturn", "Later") == null, tag + "passed: the first statement after an early return (the fix's shape)");
            Check(Guard(module, "FirstOperand", "Later") == null, tag + "passed: the first operand of && (F(x) && a)");
            Check(Guard(module, "ThenPart", "Later") == null, tag + "passed: a call statement in an if's then-part");
            Check(Guard(module, "ValueThenTest", "Value") == null, tag + "passed: a value stored, then tested by its own if");
            Check(Guard(module, "IfElseStore", "Value") != null, tag + "refused: the else arm of an if / else store (falls through to the join)");
            Check(Guard(module, "IfElseStoreMirror", "Value") != null, tag + "refused: the then arm of an if / else store (the other arm falls through)");
            Check(Guard(module, "EarlyReturnBare", "Value") == null, tag + "passed: a return right after an early return");
            Check(Guard(module, "EarlyReturnFirst", "Value") == null, tag + "passed: a return after an early return and a call statement");
            Check(Guard(module, "EarlyReturnStore", "Value") == null, tag + "passed: a return after an early return and a store statement");
        }
        Console.WriteLine(failures == 0 ? "anchor guard checks: all passed" : $"anchor guard checks: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}
