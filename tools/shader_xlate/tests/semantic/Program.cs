// Authored AST interpreter/regression: an in-argument's private cell must not alias the caller's original local.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
static class Program
{
    static Assembly assembly;
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static Type T(string name)=>assembly.GetType("Ryujinx.Graphics.Shader."+name,true);
    static object E(string name,string value)=>Enum.Parse(T(name),value);
    static object New(string name,params object[] args)=>Activator.CreateInstance(T(name),Flags,null,args,null);
    static object P(object node,string name)=>node.GetType().GetProperty(name,Flags).GetValue(node);
    static object Invoke(object node,string name,params object[] args)=>node.GetType().GetMethods(Flags).Single(m=>m.Name==name&&m.GetParameters().Length==args.Length).Invoke(node,args);
    static object Static(string type,string name,params object[] args)=>T(type).GetMethod(name,Flags).Invoke(null,args);
    static object Local()=>Static("StructuredIr.AstHelper","Local",E("Translation.AggregateType","S32"));
    static object Const(int value)=>Static("StructuredIr.AstHelper","Const",value);
    static object Argument(int value)=>New("StructuredIr.AstOperand",E("IntermediateRepresentation.OperandType","Argument"),value);
    static object Assignment(object destination,object source)=>New("StructuredIr.AstAssignment",destination,source);
    static object Call(object argument)
    {
        var sources=Array.CreateInstance(T("StructuredIr.IAstNode"),2);sources.SetValue(Const(1),0);sources.SetValue(argument,1);
        return New("StructuredIr.AstOperation",E("IntermediateRepresentation.Instruction","Call"),sources);
    }
    static (object Context,object Function,object Block) Fixture(bool constant,bool pure=false)
    {
        object block=New("StructuredIr.AstBlock",E("StructuredIr.AstBlockType","Main"),null);
        object empty=Array.CreateInstance(T("Translation.AggregateType"),0);
        object function=New("StructuredIr.StructuredFunction",block,"AuthoredMain",E("Translation.AggregateType","S32"),empty,empty);
        object locals=P(function,"Locals");
        object AddLocal(){object local=Local();Invoke(locals,"Add",local);return local;}
        void Add(object node)=>Invoke(block,"Add",node);
        if(pure)
        {
            object temporary=AddLocal();Add(Assignment(temporary,Const(23)));Add(Assignment(Argument(0),temporary));
        }
        else
        {
            object source=constant?null:AddLocal(),argument=AddLocal(),result=AddLocal();
            if(!constant)Add(Assignment(source,Const(7)));
            Add(Assignment(argument,constant?Const(7):source));Add(Assignment(result,Call(argument)));
            Add(Assignment(Argument(0),result));Add(Assignment(Argument(1),constant?Const(99):source));
        }
        object context=RuntimeHelpers.GetUninitializedObject(T("StructuredIr.StructuredProgramContext"));
        T("StructuredIr.StructuredProgramContext").GetField("<CurrentFunction>k__BackingField",Flags).SetValue(context,function);
        return(context,function,block);
    }
    static int[] Evaluate(object function,object block)
    {
        var cells=new Dictionary<object,int>();var outputs=new int[2];object declared=P(function,"Locals");
        int Read(object node)
        {
            switch(node.GetType().Name)
            {
                case "AstOperand":
                    return P(node,"Type").ToString() switch {"Constant"=>(int)P(node,"Value"),"LocalVariable"=>cells[node],"Argument"=>outputs[(int)P(node,"Value")],_=>throw new Exception("Unknown authored operand")};
                case "AstOperation":
                    if(P(node,"Inst").ToString()!="Call")throw new Exception("Unexpected authored operation");
                    object argument=Invoke(node,"GetSource",1);
                    if(argument.GetType().Name!="AstOperand"||P(argument,"Type").ToString()!="LocalVariable"||!(bool)Invoke(declared,"Contains",argument))throw new InvalidDataException("Call argument lost its addressable local");
                    // SPIR-V function parameters are pointers. This authored callee writes its input copy and returns it.
                    int changed=cells[argument]+1;cells[argument]=changed;return changed;
                default:throw new Exception("Unexpected authored expression");
            }
        }
        foreach(object node in (IEnumerable)block)
        {
            if(node.GetType().Name!="AstAssignment")throw new Exception("Unexpected authored statement");
            int value=Read(P(node,"Source"));object destination=P(node,"Destination");
            if(P(destination,"Type").ToString()=="Argument")outputs[(int)P(destination,"Value")]=value;else cells[destination]=value;
        }
        return outputs;
    }
    static int Main(string[] args)
    {
        try
        {
            assembly=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            if(args[1]=="resources")
            {
                var hashes=new Dictionary<string,string>();
                var reader=assembly.GetType("Ryujinx.Common.EmbeddedResources",true).GetMethod("ReadAllText",Flags);
                foreach(string name in new[]{"MultiplyHighS32.glsl","MultiplyHighU32.glsl","SwizzleAdd.glsl"})
                {
                    string text=(string)reader.Invoke(null,new object[]{"Ryujinx.Graphics.Shader/CodeGen/Glsl/HelperFunctions/"+name});
                    hashes.Add(name,Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant());
                }
                File.WriteAllText(args[2],JsonSerializer.Serialize(new{ResourceSha256=hashes},new JsonSerializerOptions{WriteIndented=true})+"\n");
                Console.WriteLine("GLSL_HELPER_RESOURCES_READ");return 0;
            }
            bool fixedExpected=args[1]=="fixed";var rows=new List<object>();
            foreach(bool constant in new[]{false,true})
            {
                var fixture=Fixture(constant);int[] before=Evaluate(fixture.Function,fixture.Block);if(before[0]!=8||before[1]!=(constant?99:7))throw new Exception("Bad independent semantic fixture");
                Static("StructuredIr.AstOptimizer","Optimize",fixture.Context);
                int[] after=null;string error=null;try{after=Evaluate(fixture.Function,fixture.Block);}catch(InvalidDataException e){error=e.Message;}
                bool correct=after!=null&&after.SequenceEqual(before);
                if(correct!=fixedExpected)throw new Exception("Unexpected regression verdict constant="+constant+" correct="+correct);
                if(!fixedExpected&&(!constant&&(after==null||after[1]!=8)||constant&&error==null))throw new Exception("Baseline did not exhibit expected alias/address bug");
                rows.Add(new{ConstantInput=constant,Before=before,After=after,Error=error,SemanticsPreserved=correct});
            }
            var pure=Fixture(false,true);Static("StructuredIr.AstOptimizer","Optimize",pure.Context);int[] value=Evaluate(pure.Function,pure.Block);int locals=(int)P(P(pure.Function,"Locals"),"Count");if(value[0]!=23||locals!=0)throw new Exception("Non-call propagation was disabled");
            File.WriteAllText(args[2],JsonSerializer.Serialize(new{ExpectedFixed=fixedExpected,Cases=rows,NonCallPropagationPreserved=true},new JsonSerializerOptions{WriteIndented=true})+"\n");Console.WriteLine("AUTHORED_CALL_ARGUMENT_SEMANTICS "+(fixedExpected?"FIXED":"BASELINE_BUG_REPRODUCED"));return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
