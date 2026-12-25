// Lustre.Graft: AnchorGuard.cs - refuses hook anchors that lie behind a short-circuit branch.
// Older descriptors carried such anchors; the edit layer's descriptors have
// them fixed (tools/editlayer/ported/hooks/descriptors).
using System.Collections.Generic;
using System.Linq;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.PE.DotNet.Cil;

namespace Lustre.Graft;

// A before_call / before_call_skip hook goes where the anchor's statement begins as graft can see it: the start of the anchor's own
// argument evaluation (Patch.ArgStart). When the anchor is a later operand of && / || / ?: , that point lies past the branch on the
// earlier operand, so the hook runs only when that operand let evaluation reach the call. Hook 0357 (2026-12-13) was anchored in
// `!IsMenuOpen && !GetSysFlag(...)` and ran only while no menu was open; 0331, 0231, 0230 and 0242 had the same fault.
//
// Short-circuit operands leave a shape in the generated code, which this guard looks for.
// First, the block the hook lands in must hang from exactly one conditional branch G (directly, or through straight code and
// unconditional jumps). Then the anchor's value is followed forward (through the stack, locals and calls), and the anchor is refused
// when:
//   && / || : the first branch that tests the value has a successor that is G's other successor: both operands jump to the same
//             place, as `if (a && F(x))` compiles;
//   ?:      : the value is stored to a local T and the run then reaches a join J, while G's other side also stores T and reaches J
//             (by a jump or by falling through, in either arm: `if (a) v = 2; else v = F(x);`; the generated code keeps every value
//             in a local), or
//   a join  : the value reaches an instruction two paths meet at while it is still on the evaluation stack (a C# compiler's ?:, ??,
//             or && / || as a value: statement-level code never carries a value across a join).
// Not refused: `return c ? b : F(x)` in the generated (or an optimizing compiler's) code. It compiles exactly like `if (c) return b;
// return F(x);` (two `ret`s, or both arms storing the return local for the shared `ldloc T; ret`), and hooks 0030 and 0363 sit
// after such early returns; telling them apart needs the source. (A compiler's unoptimized ?: return keeps the value on the stack
// at the join, and is refused below.)
// Two source shapes compile like the first two: a nested `if (a) { if (F(x)) ... }` that ends its block, and `if (a) T = F(x); else
// T = b;` (IL2CPP also merges the identical tail calls of an if / else into one call fed by such a local: hook m147).
// Where the source really has one of those, or the hook is meant to run only when the earlier operand holds, the descriptor says so
// by ending the anchor with `~in_condition`, and the guard lets it through.
static class AnchorGuard
{
    public const string Marker = "~in_condition";

    // null when no earlier operand of the anchor's statement guards the hook site; otherwise why the hook would run only when it holds
    public static string ShortCircuit(CilMethodBody body, int site, CilInstruction anchor)
    {
        var ins = body.Instructions;
        var index = new Dictionary<CilInstruction, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < ins.Count; i++) index[ins[i]] = i;
        if (site < 0 || site >= ins.Count || !index.TryGetValue(anchor, out int a)) return null;
        int Target(ICilLabel l) => l is CilInstructionLabel il && il.Instruction != null && index.TryGetValue(il.Instruction, out var t) ? t : -1;
        bool Straight(CilInstruction x) => x.OpCode.FlowControl is CilFlowControl.Next or CilFlowControl.Call or CilFlowControl.Meta or CilFlowControl.Break;
        bool Br(CilInstruction x) => x.OpCode.Code is CilCode.Br or CilCode.Br_S;
        IEnumerable<int> Successors(int i)
        {
            var x = ins[i];
            if (x.Operand is ICilLabel l) yield return Target(l);
            if (x.Operand is IList<ICilLabel> ls) foreach (var t in ls) yield return Target(t);
            if (Straight(x) || x.OpCode.FlowControl == CilFlowControl.ConditionalBranch) yield return i + 1;
        }
        var preds = new List<int>[ins.Count + 1];
        for (int i = 0; i <= ins.Count; i++) preds[i] = new List<int>();
        for (int i = 0; i < ins.Count; i++)
            foreach (var t in Successors(i))
                if (t >= 0 && t <= ins.Count) preds[t].Add(i);
        // entered from outside the method's own flow: the entry and the handlers (a guard is never assumed across them)
        var entries = new HashSet<int> { 0 };
        foreach (var eh in body.ExceptionHandlers)
            foreach (var l in new[] { eh.TryStart, eh.HandlerStart, eh.FilterStart })
                if (l != null && Target(l) >= 0) entries.Add(Target(l));
        int Leader(int i)
        {
            while (i > 0 && !entries.Contains(i) && preds[i].Count == 1 && preds[i][0] == i - 1 && Straight(ins[i - 1])) i--;
            return i;
        }
        int Resolve(int i)
        {
            for (int hop = 0; hop < 64 && i >= 0 && i < ins.Count && Br(ins[i]); hop++) i = Target((ICilLabel)ins[i].Operand!);
            return i;
        }

        // 1. the one conditional branch G the hook site hangs from
        int cur = Leader(site), g = -1, other = -1;
        for (int hop = 0; hop < 64; hop++)
        {
            if (entries.Contains(cur) || preds[cur].Count != 1) return null;
            int p = preds[cur][0];
            var px = ins[p];
            if (px.OpCode.FlowControl == CilFlowControl.ConditionalBranch && px.Operand is ICilLabel gl)
            {
                int taken = Target(gl);
                if (taken == p + 1) return null;
                g = p; other = Resolve(taken == cur ? p + 1 : taken);
                break;
            }
            // straight code that ends in `br` (in the generated code an operand often loads a field, then jumps): the same path
            if (Br(px)) { cur = Leader(p); continue; }
            return null;                                           // a switch, a leave, a handler: not a two-way guard
        }
        if (g < 0 || other < 0) return null;

        // 2. the anchor's value, followed forward to the first branch that tests it
        var tainted = new HashSet<int>();
        var stack = new List<bool>();
        bool Pop() { if (stack.Count == 0) return false; bool t = stack[^1]; stack.RemoveAt(stack.Count - 1); return t; }
        int Local(CilInstruction x) => x.GetLocalVariable(body.LocalVariables).Index;
        for (int k = anchor.GetStackPushCount(); k > 0; k--) stack.Add(true);
        if (stack.Count == 0) return null;   // a statement-level call or store: its value tests nothing
        int lastStore = -1, h = -1;
        var joins = new List<(int Local, int Join)>();
        int j = a + 1;
        for (int step = 0; step < 512 && j >= 0 && j < ins.Count; step++)
        {
            if (preds[j].Count > 1 && stack.Contains(true))
                return $"the anchor's value reaches a join (instruction {j}) still on the evaluation stack: it is an arm of ?: / ?? or an "
                    + "operand of a && / || value, and the hook would run only on its path";
            // a join after the value went to a local, reached by falling through (a jump records its own below)
            if (preds[j].Count > 1 && lastStore >= 0) joins.Add((lastStore, Resolve(j)));
            var x = ins[j];
            if (x.IsLdloc()) { stack.Add(tainted.Contains(Local(x))); j++; continue; }
            if (x.OpCode.Code is CilCode.Ldloca or CilCode.Ldloca_S) { stack.Add(tainted.Contains(Local(x))); j++; continue; }
            if (x.IsStloc())
            {
                int v = Local(x);
                if (Pop()) { tainted.Add(v); lastStore = v; } else tainted.Remove(v);
                j++; continue;
            }
            if (x.OpCode.FlowControl == CilFlowControl.ConditionalBranch)
            {
                bool t = false;
                for (int k = x.GetStackPopCount(body); k > 0; k--) t |= Pop();
                if (t) h = j;
                break;
            }
            if (Br(x))
            {
                int to = Target((ICilLabel)x.Operand!);
                if (lastStore >= 0) joins.Add((lastStore, Resolve(to)));
                j = to; continue;
            }
            if (!Straight(x)) break;   // ret, throw, leave, switch: the value is not tested here
            if (x.OpCode.Code == CilCode.Dup) { bool d = stack.Count > 0 && stack[^1]; stack.Add(d); j++; continue; }
            bool any = false;
            for (int k = x.GetStackPopCount(body); k > 0; k--) any |= Pop();
            for (int k = x.GetStackPushCount(); k > 0; k--) stack.Add(any);
            j++;
        }

        // 3. && / ||: that branch and G share a successor
        if (h >= 0 && ins[h].Operand is ICilLabel hl && (Resolve(Target(hl)) == other || Resolve(h + 1) == other))
            return $"the anchor is a later operand of && / || (the branch testing its value, instruction {h}, joins the branch on an "
                + $"earlier operand, instruction {g}): the hook would run only when that operand holds";
        // ?: : G's other side stores the same local and joins at the same place
        foreach (var (v, join) in joins)
        {
            // a join that only returns the local is the method's own exit: `if (c) return b; ... return F(x);` stores the return
            // value on both paths, statements apart (see the header: a ?: return is not told apart from it)
            if (join >= 0 && join + 1 < ins.Count && ins[join].IsLdloc() && Local(ins[join]) == v && ins[join + 1].OpCode.Code == CilCode.Ret)
                continue;
            bool stored = false;
            int k = other;
            for (int step = 0; step < 256 && k >= 0 && k < ins.Count; step++)
            {
                if (k == join)
                {
                    // reached by a jump or by falling through: after a store to the same local, the arms of one choice
                    if (stored)
                        return $"the anchor is an arm of ?: (its value and the other arm's both go to local V_{v}, joined at instruction {join}; "
                            + $"the choice is instruction {g}): the hook would run only on its arm";
                    break;
                }
                var x = ins[k];
                if (x.IsStloc() && Local(x) == v) stored = true;
                if (Br(x)) { k = Target((ICilLabel)x.Operand!); continue; }
                if (!Straight(x)) break;
                k++;
            }
        }
        return null;
    }
}
