// Test-only: raw-call register summaries (CFG/RegisterUsage) checked against an independent shared-register reference model.
using Ryujinx.Graphics.Shader.Decoders;
using Ryujinx.Graphics.Shader.IntermediateRepresentation;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Ryujinx.Graphics.Shader.Translation
{
    public static class CallSummaryCpuTests
    {
        static int checks;
        static void Need(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        static Operand R(int id, RegisterType type = RegisterType.Gpr) => OperandHelper.Register(id, type);
        static Operation Copy(Operand dest, Operand source) => new(Instruction.Copy, dest, source);
        static Operation Call(int id) => new(Instruction.Call, null, OperandHelper.Const(id));
        static Operation Ret() => new(Instruction.Return, null);
        static ControlFlowGraph Cfg(params Operation[] ops) => ControlFlowGraph.Create(ops);
        static string Key(Register r) => r.Type + ":" + r.Index;
        static uint Read(Operand op, Dictionary<string, uint> regs, uint[] args)
        {
            if (op.Type == OperandType.Constant) return unchecked((uint)op.Value);
            if (op.Type == OperandType.Argument) return args[op.Value];
            if (op.Type == OperandType.Register) return regs.TryGetValue(Key(op.GetRegister()), out uint v) ? v : 0;
            throw new Exception("Unsupported fixture operand");
        }
        static void Write(Operand op, uint value, Dictionary<string, uint> regs, uint[] args)
        {
            if (op.Type == OperandType.Argument) args[op.Value] = value;
            else if (op.Type == OperandType.Register) regs[Key(op.GetRegister())] = value;
            else throw new Exception("Unsupported fixture destination");
        }
        // Logical NVN reference shares physical registers across calls. Lowered
        // interpretation gives each function private registers and explicit ABI args.
        static uint[] Execute(int id, ControlFlowGraph[] cfgs, RegisterUsage.FunctionRegisterUsage[] summaries,
            uint[] args, Dictionary<string, uint> logical = null, int depth = 0)
        {
            if (depth > 16) throw new Exception("Fixture call bound");
            var regs = logical ?? new Dictionary<string, uint>();
            var block = cfgs[id].Blocks[0]; int steps = 0;
            while (block != null)
            {
                if (++steps > 100) throw new Exception("Fixture control bound");
                BasicBlock next = block.Next;
                foreach (Operation op in block.Operations)
                {
                    if (op.Inst == Instruction.Copy) Write(op.Dest, Read(op.GetSource(0), regs, args), regs, args);
                    else if (op.Inst == Instruction.Call)
                    {
                        int target = op.GetSource(0).Value;
                        if (logical != null) Execute(target, cfgs, null, Array.Empty<uint>(), logical, depth + 1);
                        else
                        {
                            var summary = summaries[target]; var values = new uint[summary.InArguments.Length + summary.OutArguments.Length];
                            for (int i = 0; i < summary.InArguments.Length; i++) values[i] = Read(op.GetSource(i + 1), regs, args);
                            Execute(target, cfgs, summaries, values, null, depth + 1);
                            for (int i = 0; i < summary.OutArguments.Length; i++) Write(op.GetDest(i + 1), values[summary.InArguments.Length + i], regs, args);
                        }
                    }
                    else if (op.Inst == Instruction.BranchIfTrue)
                        next = Read(op.GetSource(0), regs, args) != 0 ? block.Branch : block.Next;
                    else if (op.Inst == Instruction.Return)
                    {
                        if (id == 0) return new[] { Read(R(5), regs, args), Read(R(6), regs, args), Read(R(1, RegisterType.Predicate), regs, args), Read(R(1, RegisterType.Flag), regs, args) };
                        return args;
                    }
                    else throw new Exception("Unsupported fixture opcode " + op.Inst);
                }
                block = next;
            }
            throw new Exception("Fixture fell through");
        }
        static RegisterUsage.FunctionRegisterUsage[] Legacy(ControlFlowGraph[] cfgs)
        {
            var summaries = new RegisterUsage.FunctionRegisterUsage[cfgs.Length];
            for (int i = 1; i < cfgs.Length; i++) summaries[i] = RegisterUsage.RunPass(cfgs[i]);
            foreach (var cfg in cfgs) RegisterUsage.FixupCalls(cfg.Blocks, summaries);
            return summaries;
        }
        static ControlFlowGraph[] Chain(int depth, bool reversed = false)
        {
            var cfgs = new ControlFlowGraph[depth + 1];
            int[] order = Enumerable.Range(1, depth).ToArray(); if (reversed) Array.Reverse(order);
            cfgs[0] = Cfg(Copy(R(4), OperandHelper.Const(0x3f400000)), Call(order[0]), Ret());
            for (int i = 0; i < depth; i++) cfgs[order[i]] = i == depth - 1 ? Cfg(Copy(R(5), R(4)), Ret()) : Cfg(Call(order[i + 1]), Ret());
            return cfgs;
        }
        static string Snapshot(ControlFlowGraph[] cfgs)
        {
            string Opnd(Operand v) => v == null ? "null" : v.Type == OperandType.Register ? Key(v.GetRegister()) : v.Type + ":" + v.Value;
            return string.Join("|", cfgs.Select((cfg, id) => id + ":" + string.Join(";", cfg.Blocks.SelectMany(b => b.Operations).Cast<Operation>().Select(o => o.Inst + "(" + string.Join(",", Enumerable.Range(0, o.DestsCount).Select(i => Opnd(o.GetDest(i)))) + ")(" + string.Join(",", Enumerable.Range(0, o.SourcesCount).Select(i => Opnd(o.GetSource(i)))) + ")"))));
        }
        static uint[] Check(Func<ControlFlowGraph[]> factory, string name)
        {
            var logical = Execute(0, factory(), null, Array.Empty<uint>(), new Dictionary<string, uint>());
            var cfgs = factory(); var summaries = RawCallSummaries.Prepare(cfgs);
            var actual = Execute(0, cfgs, summaries, Array.Empty<uint>());
            Need(actual.SequenceEqual(logical), name + " exact independent shared-register reference");
            foreach (var cfg in cfgs)
            foreach (var op in cfg.Blocks.SelectMany(b => b.Operations).OfType<Operation>().Where(o => o.Inst == Instruction.Call))
            {
                var summary = summaries[op.GetSource(0).Value];
                Need(op.SourcesCount == 1 + summary.InArguments.Length && op.DestsCount == 1 + summary.OutArguments.Length && op.GetDest(0) == null, name + " exact once-only call ABI");
            }
            return actual;
        }
        static void Reject(Func<ControlFlowGraph[]> factory, string expected)
        {
            var cfgs = factory(); string before = Snapshot(cfgs);
            try { RawCallSummaries.Prepare(cfgs); throw new Exception("Expected refusal " + expected); }
            catch (InvalidOperationException e) { Need(e.Message == expected, "Exact raw graph refusal"); }
            Need(Snapshot(cfgs) == before, "No CFG/context mutation before refusal");
        }
        static ControlFlowGraph[] Conditional(bool predicate)
        {
            var entry = new BasicBlock(0); var noWrite = new BasicBlock(1); var write = new BasicBlock(2);
            entry.Operations.AddLast(new Operation(Instruction.BranchIfTrue, OperandHelper.Label(), R(0, RegisterType.Predicate)));
            noWrite.Operations.AddLast(Ret()); write.Operations.AddLast(Copy(R(5), R(4))); write.Operations.AddLast(Ret());
            entry.Next = noWrite; entry.Branch = write;
            return new[] { Cfg(Copy(R(4), OperandHelper.Const(123)), Copy(R(5), OperandHelper.Const(456)), Copy(R(0, RegisterType.Predicate), OperandHelper.Const(predicate ? 1 : 0)), Call(1), Ret()),
                Cfg(Call(2), Ret()), new ControlFlowGraph(new[] { entry, noWrite, write }) };
        }
        public static string Run(string mode)
        {
            checks = 0;
            if (mode == "baseline")
            {
                var cfgs = Chain(2); var summaries = Legacy(cfgs);
                Need(Execute(0, cfgs, summaries, Array.Empty<uint>())[0] == 0, "Actual baseline stranded nested output");
                Need(summaries[1].OutArguments.Length == 0 && summaries[2].OutArguments.Any(r => r.Type == RegisterType.Gpr && r.Index == 5), "Actual missing transitive summary");
                return "BASELINE_NESTED_REGISTER_OUTPUT_LOST actual=00000000 checks=" + checks;
            }
            foreach (int depth in new[] { 1, 2, 3, 8 }) foreach (bool reverse in new[] { false, true })
                Need(Check(() => Chain(depth, reverse), "chain" + depth + reverse)[0] == 0x3f400000, "Transitive input/output exact");
            Need(Check(() => Conditional(false), "predicated no-write")[0] == 456, "Read-before-write input carried across multiple returns");
            Need(Check(() => Conditional(true), "predicated write")[0] == 123, "Predicated write carried across multiple returns");
            Check(() => new[] { Cfg(Copy(R(4), OperandHelper.Const(77)), Call(1), Call(2), Ret()), Cfg(Call(3), Ret()), Cfg(Call(3), Ret()), Cfg(Copy(R(5), R(4)), Copy(R(6), R(5)), Ret()) }, "Shared callee");
            var bank = Check(() => new[] { Cfg(Copy(R(0, RegisterType.Flag), OperandHelper.Const(1)), Copy(R(4), OperandHelper.Const(89)), Call(1), Ret()), Cfg(Call(2), Ret()), Cfg(Copy(R(1, RegisterType.Predicate), R(0, RegisterType.Flag)), Copy(R(1, RegisterType.Flag), R(4)), Ret()) }, "Flag/predicate banks");
            Need(bank[2] == 1 && bank[3] == 89, "Separate register banks retain values");
            foreach (int depth in new[] { 0, 1 })
            {
                Func<ControlFlowGraph[]> factory = depth == 0 ? () => new[] { Cfg(Copy(R(5), OperandHelper.Const(12)), Ret()), Cfg(Copy(R(6), R(4)), Ret()) } : () => Chain(1);
                var old = factory(); Legacy(old); var fresh = factory(); RawCallSummaries.Prepare(fresh);
                Need(Snapshot(old) == Snapshot(fresh), "No-call/simple-call exact IR unchanged");
            }
            Reject(() => new[] { Cfg(Call(0), Ret()) }, "RawCallGraphTarget");
            Reject(() => new[] { Cfg(Call(3), Ret()) }, "RawCallGraphTarget");
            Reject(() => new[] { Cfg(new Operation(Instruction.Call, null, R(4)), Ret()) }, "RawCallGraphNonRawCall");
            Reject(() => new[] { Cfg(new Operation(Instruction.Call, null, OperandHelper.Const(1), R(4)), Ret()), Cfg(Ret()) }, "RawCallGraphNonRawCall");
            Reject(() => new[] { Cfg(Call(1), Ret()), Cfg(Call(1), Ret()) }, "RawCallGraphCycle");
            Reject(() => new[] { Cfg(Call(1), Ret()), Cfg(Call(2), Ret()), Cfg(Call(1), Ret()) }, "RawCallGraphCycle");
            Reject(() => { var c = Chain(2); RawCallSummaries.Prepare(c); return c; }, "RawCallGraphNonRawCall");
            return "CANDIDATE_TRANSITIVE_REGISTER_SUMMARIES_PASS checks=" + checks;
        }
    }
}
