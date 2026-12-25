// Lustre.Graft: GraftApi.cs - graft as a library.
// One copy for the player's first-run conversion (Lustre.Player) and the developers' edit layer tools
// (tools/editlayer): change it here, never in a second copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsmResolver;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

// graft as a library: the player's first-run conversion splices the generated bodies into its own game assembly in-process
// (the same code the `apply` command runs). Returns (spliced, failed).
public static class GraftApi
{
public static (int Done, int Failed) Apply(string targetPath, string managedDir, string sourcePath, IEnumerable<string> keys, string output,
    Action<string> log, string tracePath = null)
{
    var universe = new Universe(targetPath, managedDir);
    var target = universe.Target;
    var source = Modules.Load(sourcePath);
    universe.MapGenerated(source);
    var wanted = keys.Where(l => l.Length > 0).Select((k, i) => (k, i)).ToDictionary(p => p.k, p => p.i);
    IMethodDescriptor hit = null;
    if (tracePath != null)
    {
        var trace = Modules.Load(tracePath);
        var hitDef = trace.GetAllTypes().First(t => t.Name == "HarnessTrace").Methods.First(m => m.Name == "Hit");
        hit = target.DefaultImporter.ImportMethod(hitDef);
    }

    // (2026-12-02) merged-closure groups (Universe.Groups) go in whole: a group with a member not asked for, or refused, is left out
    var groupKeys = universe.Groups.Where(p => p.Key.CilMethodBody != null).GroupBy(p => p.Value)
        .ToDictionary(g => g.Key, g => g.Select(p => Keys.Of(p.Key)).ToHashSet());
    foreach (var (group, members) in groupKeys)
        if (members.Any(wanted.ContainsKey) && (universe.Refused.TryGetValue(group, out _) || !members.All(wanted.ContainsKey)))
        {
            var why = universe.Refused.GetValueOrDefault(group) ?? "not every member was asked for: " + members.First(k => !wanted.ContainsKey(k));
            foreach (var k in members.Where(wanted.ContainsKey).ToList()) { wanted.Remove(k); log?.Invoke($"not spliced: {k}: merged-closure group {group}: {why}"); }
        }
    var undo = new Dictionary<string, List<(MethodDefinition Method, CilMethodBody? Body)>>();
    var groupFailed = new HashSet<string>();
    int done = 0, failed = 0;
    var seen = new HashSet<string>();
    foreach (var type in source.GetAllTypes())
        foreach (var method in type.Methods)
        {
            if (method.CilMethodBody == null || !wanted.TryGetValue(Keys.Of(method), out var id) || !seen.Add(Keys.Of(method)))
                continue;
            try
            {
                var dst = universe.FindTargetMethod(method) ?? throw new GraftException("missing", "no such method in the player");
                universe.Groups.TryGetValue(method, out var memberOf);
                var body = new Mapper(universe, method, dst).Body();
                var original = dst.CilMethodBody;
                // (2026-12-02) a constructor keeps the player's initializers of PORT-ONLY fields (ones the game's class does not have:
                // the generated constructor never sets them - ctor_init_gate.py): they go first, as C# runs field initializers
                if (dst.IsConstructor && original != null)
                    foreach (var f in CarryPortInits(method, dst, original, body)) log?.Invoke($"init carried: {Keys.Of(method)}: {f}");
                dst.CilMethodBody = body;
                try { body.ComputeMaxStack(); }
                catch { dst.CilMethodBody = original; throw; }
                // (only a splice that went in: a failed one has its body back already and is counted once, below)
                if (memberOf != null)
                {
                    if (!undo.TryGetValue(memberOf, out var list)) undo[memberOf] = list = [];
                    list.Add((dst, original));
                }
                if (hit != null)
                {
                    body.Instructions.Insert(0, new CilInstruction(CilOpCodes.Call, hit));
                    body.Instructions.Insert(0, new CilInstruction(CilOpCodes.Ldc_I4, id));
                }
                done++;
            }
            catch (Exception e)
            {
                if (universe.Groups.TryGetValue(method, out var failedGroup)) groupFailed.Add(failedGroup);
                failed++;
                log?.Invoke($"not spliced: {Keys.Of(method)}: {e.Message}");
            }
        }
    // a group with a member that failed: its spliced members get their own bodies back
    foreach (var group in groupFailed)
        foreach (var (method, body) in Enumerable.Reverse(undo.GetValueOrDefault(group) ?? []))
        {
            method.CilMethodBody = body;
            done--; failed++;
            log?.Invoke($"not spliced: {Keys.Of(method)}: merged-closure group {group} has a member that failed");
        }
    foreach (var key in wanted.Keys.Where(k => !seen.Contains(k)).Take(20))
        log?.Invoke("no source method: " + key);

    Access.Relax(target, universe);
    target.Write(output);
    log?.Invoke($"spliced {done} of {wanted.Count} methods ({failed} failed) -> {output}");
    return (done, failed);
}

// the player's stores of port-only fields of the constructor's own type (stfld / stsfld of a field the generated type lacks), each
// a self-contained run (ldarg.0 for an instance field, then a value made of constants, strings, object / array creations, static
// reads and calls on what the run itself pushed - no other argument, no local, no branch) copied to the start of the spliced body.
// A store that is not such a run refuses the splice (the constructor stays the player's).
public static List<string> CarryPortInits(MethodDefinition source, MethodDefinition dst, CilMethodBody original, CilMethodBody body)
{
    var own = source.DeclaringType!.Fields.Select(f => f.Name!.ToString()).ToHashSet();
    var ins = original.Instructions;
    var targets = new HashSet<CilInstruction>(ReferenceEqualityComparer.Instance);
    foreach (var i in ins)
    {
        if (i.Operand is CilInstructionLabel l && l.Instruction != null) targets.Add(l.Instruction);
        if (i.Operand is IList<ICilLabel> ls) foreach (var x in ls.OfType<CilInstructionLabel>()) if (x.Instruction != null) targets.Add(x.Instruction);
    }
    foreach (var h in original.ExceptionHandlers)
        foreach (var l in new[] { h.TryStart, h.TryEnd, h.HandlerStart, h.HandlerEnd, h.FilterStart }.OfType<CilInstructionLabel>()) if (l.Instruction != null) targets.Add(l.Instruction);
    var runs = new List<List<CilInstruction>>(); var carried = new List<string>();
    for (int k = 0; k < ins.Count; k++)
    {
        var st = ins[k];
        if (st.OpCode.Code is not (CilCode.Stfld or CilCode.Stsfld) || st.Operand is not IFieldDescriptor fd) continue;
        if (fd.DeclaringType?.FullName != dst.DeclaringType!.FullName || own.Contains(fd.Name!)) continue;
        bool inst = st.OpCode.Code == CilCode.Stfld;
        int deficit = inst ? 2 : 1, j = k - 1, start = k;
        while (deficit > 0 && j >= 0)
        {
            var x = ins[j];
            if (x.OpCode.FlowControl is not (CilFlowControl.Next or CilFlowControl.Call) || targets.Contains(ins[j + 1]) && j + 1 < k) break;
            deficit -= x.GetStackPushCount();
            if (deficit < 0) break;
            deficit += x.GetStackPopCount(original);
            start = j; j--;
        }
        var run = ins.Skip(start).Take(k - start + 1).ToList();
        bool selfFirst = !inst || run[0].OpCode.Code == CilCode.Ldarg_0;
        bool plain = deficit == 0 && selfFirst && run.Skip(inst ? 1 : 0).Take(run.Count - 1 - (inst ? 1 : 0)).All(x =>
            !x.IsLdarg() && !x.IsLdloc() && !x.IsStloc() && x.OpCode.Code is not (CilCode.Ldarga or CilCode.Ldarga_S or CilCode.Ldloca or CilCode.Ldloca_S
                or CilCode.Ldfld or CilCode.Ldflda or CilCode.Stfld or CilCode.Stsfld or CilCode.Starg or CilCode.Starg_S));
        if (!plain) throw new GraftException("init", $"the player's constructor stores port-only field {fd.Name} from more than a self-contained initializer");
        runs.Add(run.Select(x => new CilInstruction(x.OpCode, x.Operand)).ToList()); carried.Add(fd.Name!);
    }
    int at = 0;
    foreach (var r in runs) { body.Instructions.InsertRange(at, r); at += r.Count; }
    return carried;
}

// the generated Assembly-CSharp with the other generated assemblies uDPR compiles into it (AssetAssistant): `graft merge`
public static void Merge(string assemblyCSharp, string output, params string[] extras) => global::Lustre.Graft.Merge.Run(assemblyCSharp, output, extras);
}
