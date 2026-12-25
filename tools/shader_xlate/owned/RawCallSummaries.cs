// Lustre owned compiler fix: infer raw NVN call effects before caller context creation.
using Ryujinx.Graphics.Shader.IntermediateRepresentation;
using System;
using System.Collections.Generic;

namespace Ryujinx.Graphics.Shader.Translation
{
    static class RawCallSummaries
    {
        // This pass precedes HFM-generated calls and SSA. No graph mutation occurs
        // until every raw ID/arity and the entire acyclic call graph are checked.
        internal static RegisterUsage.FunctionRegisterUsage[] Prepare(ControlFlowGraph[] cfgs)
        {
            if (cfgs == null || cfgs.Length == 0 || cfgs.Length > 4096)
                throw new InvalidOperationException("RawCallGraphFunctionLimit");
            var edges = new List<int>[cfgs.Length];
            int calls = 0;
            for (int id = 0; id < cfgs.Length; id++)
            {
                if (cfgs[id] == null) throw new InvalidOperationException("RawCallGraphMissingCfg");
                edges[id] = new List<int>();
                foreach (var block in cfgs[id].Blocks)
                foreach (var node in block.Operations)
                {
                    if (!(node is Operation op) || op.Inst != Instruction.Call) continue;
                    if (++calls > 1_000_000) throw new InvalidOperationException("RawCallGraphEdgeLimit");
                    if (op.SourcesCount != 1 || op.DestsCount != 0 || op.GetSource(0).Type != OperandType.Constant)
                        throw new InvalidOperationException("RawCallGraphNonRawCall");
                    int target = op.GetSource(0).Value;
                    if (target <= 0 || target >= cfgs.Length)
                        throw new InvalidOperationException("RawCallGraphTarget");
                    edges[id].Add(target);
                }
            }

            var state = new byte[cfgs.Length];
            var order = new List<int>(cfgs.Length);
            var pending = new Stack<(int Id, int Next)>();
            for (int root = 0; root < cfgs.Length; root++)
            {
                if (state[root] != 0) continue;
                state[root] = 1; pending.Push((root, 0));
                while (pending.Count != 0)
                {
                    var frame = pending.Pop();
                    if (frame.Next == edges[frame.Id].Count)
                    {
                        state[frame.Id] = 2; order.Add(frame.Id); continue;
                    }
                    pending.Push((frame.Id, frame.Next + 1));
                    int child = edges[frame.Id][frame.Next];
                    if (state[child] == 1) throw new InvalidOperationException("RawCallGraphCycle");
                    if (state[child] == 0) { state[child] = 1; pending.Push((child, 0)); }
                }
            }

            var summaries = new RegisterUsage.FunctionRegisterUsage[cfgs.Length];
            foreach (int id in order)
            {
                RegisterUsage.FixupCalls(cfgs[id].Blocks, summaries);
                if (id != 0) summaries[id] = RegisterUsage.RunPass(cfgs[id]);
            }
            return summaries;
        }
    }
}
