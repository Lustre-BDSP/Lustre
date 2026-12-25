// Wholly authored ASTs; invoke the actual pinned generator without test types in its assembly.
using System;using System.IO;using System.Linq;using System.Reflection;using System.Runtime.Loader;using System.Text.Json;using System.Collections.Generic;using System.Security.Cryptography;
static class Program
{
 static int Main(string[] args)
 {
  if(args.Length!=3)throw new ArgumentException("library, SHA256, new result path required");
  string path=Path.GetFullPath(args[0]);string digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
  if(digest!=args[1])throw new InvalidDataException("actual library hash");
  var alc=new AssemblyLoadContext("authored-glsl-grouping",true);var asm=alc.LoadFromAssemblyPath(path);
  if(asm.Location!=path)throw new InvalidDataException("loaded module path");
  Type T(string n)=>asm.GetType("Ryujinx.Graphics.Shader."+n,true);
  var operand=T("StructuredIr.AstOperand");var node=T("StructuredIr.IAstNode");var operation=T("StructuredIr.AstOperation");var instruction=T("IntermediateRepresentation.Instruction");var operandType=T("IntermediateRepresentation.OperandType");var aggregate=T("Translation.AggregateType");var context=T("CodeGen.Glsl.CodeGenContext");var parameters=T("CodeGen.CodeGenParameters");var generator=T("CodeGen.Glsl.Instructions.InstGen");
  var get=generator.GetMethods(BindingFlags.Public|BindingFlags.Static).Single(m=>m.Name=="GetExpression"&&m.GetParameters()[1].ParameterType==node);
  var rows=new List<object>();int failed=0;
  foreach(string type in new[]{"FP32","FP64","S32"})
  {
   var c=Activator.CreateInstance(context,new object[]{null,Activator.CreateInstance(parameters)});var manager=context.GetProperty("OperandManager").GetValue(c);
   object Local(){var o=Activator.CreateInstance(operand,new object[]{Enum.Parse(operandType,"LocalVariable"),0});operand.GetProperty("VarType").SetValue(o,Enum.Parse(aggregate,type));manager.GetType().GetMethod("DeclareLocal").Invoke(manager,new[]{o});return o;}
   var a=Local();var b=Local();
   object Op(string name,params object[]sources){int flags=type=="S32"?0:Convert.ToInt32(Enum.Parse(instruction,type));var op=Enum.ToObject(instruction,Convert.ToInt32(Enum.Parse(instruction,name))|flags);var typed=Array.CreateInstance(node,sources.Length);for(int i=0;i<sources.Length;i++)typed.SetValue(sources[i],i);return Activator.CreateInstance(operation,new object[]{op,typed});}
   string zero=type=="S32"?"0":"0.0";
   void Check(string name,object expression,string expected){string actual=(string)get.Invoke(null,new[]{c,expression});bool equal=actual==expected;if(!equal)failed++;rows.Add(new{Case=type+"."+name,Expected=expected,Actual=actual,Pass=equal});}
   Check("unary",Op("Negate",b),$"({zero} - (temp_1))");
   Check("multiply_rhs_negate",Op("Multiply",a,Op("Negate",b)),$"temp_0 * ({zero} - (temp_1))");
   Check("multiply_lhs_negate",Op("Multiply",Op("Negate",a),b),$"({zero} - (temp_0)) * temp_1");
   Check("negated_add",Op("Negate",Op("Add",a,b)),$"({zero} - (temp_0 + temp_1))");
   Check("nested_negate",Op("Negate",Op("Negate",b)),$"({zero} - (({zero} - (temp_1))))");
  }
  if(rows.Count!=15||Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant()!=digest)throw new InvalidDataException("exact case count/unchanged library");
  using(var output=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(output,new{Status=failed==0?"PASS":"FIXED_GROUPING_CONTRACT_FAILED",Library=path,Sha256=digest,Mvid=asm.ManifestModule.ModuleVersionId,Cases=rows,CaseCount=rows.Count,Failed=failed},new JsonSerializerOptions{WriteIndented=true});output.Flush(true);}
  alc.Unload();return failed==0?0:1;
 }
}
