// Test-only: AstOptimizer snapshot guard checked by interpreting small ASTs before and after optimization.
using System;
using System.Collections.Generic;
using System.Linq;
using Ryujinx.Graphics.Shader.IntermediateRepresentation;
using Ryujinx.Graphics.Shader.Translation;
using static Ryujinx.Graphics.Shader.StructuredIr.AstHelper;

namespace Ryujinx.Graphics.Shader.StructuredIr
{
    public static class AstSnapshotCpuTests
    {
        static int checks;
        static void Need(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        sealed class Fixture
        {
            internal readonly StructuredProgramContext Context;
            internal readonly AstBlock Block;
            internal Fixture()
            {
                // Real constructors; the AST pass needs no resource or host accessor.
                var definitions=new ShaderDefinitions(ShaderStage.Vertex,default(GpuGraphicsState),false,0,default(OutputTopology),0);
                Context=new StructuredProgramContext(null,definitions,null,false);
                Context.EnterFunction(3,"authored_snapshot",AggregateType.Void,new[]{AggregateType.U32},Array.Empty<AggregateType>());
                Block=Context.CurrentFunction.MainBlock;
            }
            internal AstOperand Temp(){var v=Local(AggregateType.U32);Context.CurrentFunction.Locals.Add(v);return v;}
            internal AstAssignment Assign(AstOperand dest,IAstNode source){var n=new AstAssignment(dest,source);Block.Add(n);return n;}
            internal void Optimize()=>AstOptimizer.Optimize(Context);
        }
        sealed class State
        {
            internal readonly uint[] Memory=new uint[16];
            internal readonly Dictionary<AstOperand,uint> Locals=new();
            internal readonly Dictionary<int,uint> Arguments=new();
            internal readonly Dictionary<int,uint> Output=new();
            internal int Loads,Calls,Atomics; internal uint LastCallInput;
            internal uint Fixed=0x3f123456;
            internal uint Eval(IAstNode node)
            {
                if(node is AstOperand v)return v.Type switch {
                    OperandType.Constant=>unchecked((uint)v.Value),
                    OperandType.LocalVariable=>Locals[v],
                    OperandType.Argument=>Arguments[v.Value],
                    _=>throw new Exception("unsupported authored operand "+v.Type)};
                var op=(AstOperation)node;uint E(int i)=>Eval(op.GetSource(i));
                switch(op.Inst&Instruction.Mask)
                {
                    case Instruction.Load:
                        if(op.StorageKind is StorageKind.Input or StorageKind.InputPerPatch or StorageKind.ConstantBuffer)return Fixed;
                        Need(op.StorageKind==StorageKind.LocalMemory,"authored interpreter local only");Loads++;return Memory[E(1)];
                    case Instruction.Add:return unchecked(E(0)+E(1));
                    case Instruction.Copy:return E(0);
                    case Instruction.BitfieldInsert:
                        uint old=E(0),value=E(1),offset=E(2),width=E(3);uint mask=width==32?0xffffffffu:(1u<<(int)width)-1;return (old&~(mask<<(int)offset))|((value&mask)<<(int)offset);
                    case Instruction.Store:
                        if(op.StorageKind==StorageKind.LocalMemory)Memory[E(1)]=E(2);else {Need(op.StorageKind==StorageKind.Output,"authored output store");Output[(int)E(0)]=E(1);}return 0;
                    case Instruction.Call:Calls++;Memory[0]=0x3f400000;if(op.SourcesCount>1){var pointer=op.GetSource(1) as AstOperand;if(pointer==null||pointer.Type!=OperandType.LocalVariable)throw new Exception("Call input is not addressable local");LastCallInput=Locals[pointer];Locals[pointer]=99;}return 7;
                    case Instruction.AtomicAdd:uint before=Memory[0];Memory[0]=unchecked(before+E(op.SourcesCount-1));Atomics++;return before;
                    default:throw new Exception("unsupported authored opcode "+op.Inst);
                }
            }
            internal void Execute(AstBlock block)
            {
                foreach(var node in block)
                {
                    if(node is AstAssignment assignment)
                    {
                        uint value=Eval(assignment.Source);var dest=(AstOperand)assignment.Destination;
                        if(dest.Type==OperandType.Argument)Arguments[dest.Value]=value;else Locals[dest]=value;
                    }
                    else if(node is AstBlock child){if(child.Type!=AstBlockType.If||Eval(child.Condition)!=0)Execute(child);}
                    else Eval(node);
                }
            }
        }
        static AstOperand C(uint value)=>Const(unchecked((int)value));
        static AstOperation LoadWord(int word=0,StorageKind storage=StorageKind.LocalMemory)=>new(Instruction.Load,storage,false,new IAstNode[]{C(0),C((uint)word)},2);
        static AstOperation StoreWord(int word,IAstNode value)=>new(Instruction.Store,StorageKind.LocalMemory,false,new IAstNode[]{C(0),C((uint)word),value},3);
        static AstOperation Output(int component,IAstNode value)=>new(Instruction.Store,StorageKind.Output,false,new IAstNode[]{C((uint)component),value},2);
        static State Execute(Fixture fixture){fixture.Optimize();var state=new State();state.Arguments[0]=11;state.Execute(fixture.Block);return state;}
        static State Narrow(bool candidate)
        {
            var f=new Fixture();f.Block.Add(StoreWord(0,C(0x3f112244)));
            f.Block.Add(StoreWord(0,new AstOperation(Instruction.BitfieldInsert,LoadWord(),C(0x99),C(8),C(8))));
            var first=f.Temp();f.Assign(first,LoadWord());
            f.Block.Add(StoreWord(0,new AstOperation(Instruction.BitfieldInsert,LoadWord(),C(0x5566),C(0),C(16))));
            var second=f.Temp();f.Assign(second,LoadWord());f.Block.Add(Output(0,first));f.Block.Add(Output(1,second));
            var state=Execute(f);
            Need(state.Output[0]==(candidate?0x3f119944u:0x3f115566u),candidate?"first load retains byte-neighbor snapshot":"unmodified pass reproduces late first load");
            Need(state.Output[1]==0x3f115566,"second load retains half-neighbor result");return state;
        }
        static void CallCopyIsolation(bool expectOmission)
        {
            var f=new Fixture();var caller=f.Temp();f.Assign(caller,C(10));var copy=f.Temp();var assignment=f.Assign(copy,caller);var call=new AstOperation(Instruction.Call,C(0),copy);f.Block.Add(call);f.Block.Add(Output(0,caller));var state=Execute(f);
            Need(state.Output[0]==(expectOmission?99u:10u),expectOmission?"Omitted owned Call guard aliases caller":"Owned Call guard protects caller storage");
            Need(expectOmission?!f.Block.Contains(assignment):f.Block.Contains(assignment),"Call-copy assignment storage");
            Need(ReferenceEquals(call.GetSource(1),expectOmission?caller:copy),"Actual call receives expected addressable local identity");
            if(expectOmission)return;
            f=new Fixture();caller=f.Temp();f.Assign(caller,C(10));copy=f.Temp();assignment=f.Assign(copy,new AstOperation(Instruction.Add,caller,C(1)));call=new AstOperation(Instruction.Call,C(0),copy);f.Block.Add(call);f.Block.Add(Output(0,caller));state=Execute(f);
            Need(f.Block.Contains(assignment)&&ReferenceEquals(call.GetSource(1),copy),"Pure arithmetic Call input retains addressable copy");
            Need(state.LastCallInput==11&&state.Output[0]==10,"Arithmetic input copied before callee write without caller alias");
        }
        public static string Run(string mode)
        {
            checks=0;
            if(mode=="oldcandidate"){CallCopyIsolation(true);return "OLD_CANDIDATE_OMITTED_CALL_GUARD_REPRODUCED";}
            bool baseline=mode=="baseline";CallCopyIsolation(false);var narrow=Narrow(!baseline);
            if(baseline)return "BASELINE_ACTUAL_AST_LATE_LOAD_REPRODUCED "+narrow.Output[0].ToString("x8");
            var f=new Fixture();f.Block.Add(StoreWord(0,C(1)));var v=f.Temp();f.Assign(v,new AstOperation(Instruction.Add,LoadWord(),C(5)));f.Block.Add(StoreWord(0,C(2)));f.Block.Add(Output(0,v));Need(Execute(f).Output[0]==6,"nested arithmetic(load) snapshot");
            f=new Fixture();f.Block.Add(StoreWord(0,C(1)));v=f.Temp();f.Assign(v,LoadWord());f.Block.Add(new AstOperation(Instruction.Call,C(0)));f.Block.Add(Output(0,v));Need(Execute(f).Output[0]==1,"snapshot before call writes same memory");
            f=new Fixture();f.Block.Add(StoreWord(0,C(1)));v=f.Temp();f.Assign(v,LoadWord());f.Block.Add(StoreWord(0,C(2)));var child=new AstBlock(AstBlockType.If,C(1));child.Add(Output(0,v));f.Block.Add(child);Need(Execute(f).Output[0]==1,"snapshot before store/control entry");
            f=new Fixture();f.Block.Add(StoreWord(0,C(3)));v=f.Temp();f.Assign(v,LoadWord());f.Block.Add(StoreWord(0,C(4)));f.Block.Add(Output(0,new AstOperation(Instruction.Add,v,v)));var state=Execute(f);Need(state.Output[0]==6&&state.Loads==1,"duplicate same-node operands retain one load and tracked use");
            f=new Fixture();f.Block.Add(StoreWord(0,C(3)));v=f.Temp();f.Assign(v,LoadWord());f.Block.Add(StoreWord(0,C(4)));f.Block.Add(Output(0,v));f.Block.Add(Output(1,v));state=Execute(f);Need(state.Output[0]==3&&state.Output[1]==3&&state.Loads==1,"repeated uses retain snapshot");
            f=new Fixture();var wide=new AstOperand[4];for(int i=0;i<4;i++){f.Block.Add(StoreWord(i,C((uint)(100+i))));wide[i]=f.Temp();f.Assign(wide[i],LoadWord(i));}for(int i=0;i<4;i++)f.Block.Add(StoreWord(i,C((uint)(200+i))));for(int i=0;i<4;i++)f.Block.Add(Output(i,wide[i]));state=Execute(f);Need(Enumerable.Range(0,4).All(i=>state.Output[i]==100+i),"wide snapshots across all word stores");
            f=new Fixture();var mutable=f.Temp();f.Assign(mutable,C(1));v=f.Temp();f.Assign(v,new AstOperation(Instruction.Add,mutable,C(1)));f.Assign(mutable,C(3));f.Block.Add(Output(0,v));Need(Execute(f).Output[0]==2,"multiple-definition/Phi-like local captured at assignment");
            f=new Fixture();var argument=new AstOperand(OperandType.Argument,0){VarType=AggregateType.U32};v=f.Temp();f.Assign(v,argument);f.Assign(argument,C(22));f.Block.Add(Output(0,v));Need(Execute(f).Output[0]==11,"pointer-backed argument read snapshot");
            foreach(var storage in new[]{StorageKind.Input,StorageKind.InputPerPatch,StorageKind.ConstantBuffer}){f=new Fixture();v=f.Temp();var asg=f.Assign(v,LoadWord(0,storage));f.Block.Add(Output(0,v));state=Execute(f);Need(state.Output[0]==state.Fixed&&!f.Block.Contains(asg),"immutable input/constant-buffer normal propagation preserved");}
            f=new Fixture();v=f.Temp();var dead=f.Assign(v,LoadWord());state=Execute(f);Need(!f.Block.Contains(dead)&&state.Loads==0,"unused pure snapshot may still delete");
            f=new Fixture();v=f.Temp();var call=f.Assign(v,new AstOperation(Instruction.Add,new AstOperation(Instruction.Call,C(0)),C(1)));state=Execute(f);Need(f.Block.Contains(call)&&state.Calls==1,"unused nested call retained exactly once");
            f=new Fixture();v=f.Temp();var atomic=f.Assign(v,new AstOperation(Instruction.AtomicAdd,StorageKind.LocalMemory,false,new IAstNode[]{C(0),C(0),C(1)},3));state=Execute(f);Need(f.Block.Contains(atomic)&&state.Atomics==1&&state.Memory[0]==1,"unused atomic retained once");
            f=new Fixture();v=f.Temp();var shared=new AstOperation(Instruction.Add,C(1),C(2));f.Assign(v,new AstOperation(Instruction.Add,shared,shared));f.Block.Add(Output(0,v));Need(Execute(f).Output[0]==6,"shared completed DAG is not a cycle");
            f=new Fixture();v=f.Temp();var cyclic=new AstOperation(Instruction.Add,C(1),C(2));cyclic.SetSource(0,cyclic);f.Assign(v,cyclic);f.Block.Add(Output(0,v));bool refused=false;try{f.Optimize();}catch(InvalidOperationException){refused=true;}Need(refused,"cyclic source refuses without recursion overflow");
            f=new Fixture();v=f.Temp();IAstNode deep=C(1);for(int i=0;i<4100;i++)deep=new AstOperation(Instruction.Add,deep,C(1));f.Assign(v,deep);f.Block.Add(Output(0,v));refused=false;try{f.Optimize();}catch(InvalidOperationException){refused=true;}Need(refused,"oversized source bounded");
            return "CANDIDATE_ACTUAL_AST_SNAPSHOT_PASS checks="+checks+" narrow="+narrow.Output[0].ToString("x8")+","+narrow.Output[1].ToString("x8");
        }
    }
}
