// Authored CPU-only interop checks; host-only resolver/test JSON are outside the portable adapter.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Lustre.ShaderCompiler;
static class Program
{
 const string Vs="#version 460\nvoid main(){gl_Position=vec4(0,0,0,1);}\n";
 const string Fs="#version 460\nlayout(location=0)out vec4 color;void main(){color=vec4(.25,.5,.75,1);}\n";
 const string Nan="#version 460\nlayout(location=0)in vec4 x;layout(location=0)out vec4 color;void main(){color=vec4(min(x.x,x.y),max(x.x,x.y),clamp(x.z,0.0,1.0),1.0);}\n";
 // (numbers of the GLSL.std.450 functions a module calls)
 static HashSet<uint> Functions(byte[] m){var found=new HashSet<uint>();for(int i=20;i<m.Length;){uint w=BitConverter.ToUInt32(m,i);if((w&0xffff)==12)found.Add(BitConverter.ToUInt32(m,i+16));i+=(int)(w>>16)*4;}return found;}
 static readonly List<string> checks=new List<string>();
 static void Check(bool value,string name){if(!value)throw new Exception(name);checks.Add(name);}
 static void Throws<T>(Action action,string name)where T:Exception{try{action();}catch(T){checks.Add(name);return;}throw new Exception("No expected refusal: "+name);}
 static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
 public static int Main(string[] args)
 {
  string native=Path.GetFullPath(args[0]),output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);
  NativeLibrary.SetDllImportResolver(typeof(GlslCompiler).Assembly,(name,assembly,path)=>name=="lustre_shader_compiler"?NativeLibrary.Load(native):IntPtr.Zero);
  byte[] vertex,fragment;
  using(var c=new GlslCompiler())
  {
   var v=c.Compile(Vs,GlslStage.Vertex);vertex=v.CopyBytes();var f=c.Compile(Fs,GlslStage.Fragment);fragment=f.CopyBytes();
   Check(vertex.Length>=20&&BitConverter.ToUInt32(vertex)==0x07230203,"vertex actual SPIRV envelope");
   Check(fragment.Length>=20&&BitConverter.ToUInt32(fragment,4)==0x00010300,"fragment fixedSPIRV1.3");
   Check(v.Diagnostics==""&&f.Diagnostics==""&&v.WarningCount==0&&f.WarningCount==0,"clean authored diagnostics");
   Check(c.Compile(Vs,GlslStage.Vertex).CopyBytes().SequenceEqual(vertex),"deterministic reused compiler");
   Check(Functions(c.Compile(Nan,GlslStage.Fragment).CopyBytes()).SetEquals(new uint[]{79,80,81}),"min max clamp are NMin NMax NClamp");
   byte[] copy=v.CopyBytes();copy[0]^=255;Check(v.CopyBytes().SequenceEqual(vertex),"module copy immutable");
   var concurrent=Enumerable.Range(0,16).Select(i=>Task.Run(()=>c.Compile(i%2==0?Vs:Fs,i%2==0?GlslStage.Vertex:GlslStage.Fragment).CopyBytes().SequenceEqual(i%2==0?vertex:fragment))).ToArray();Task.WaitAll(concurrent);Check(concurrent.All(t=>t.Result),"same compiler serialized concurrent calls");
   Throws<ArgumentNullException>(()=>c.Compile(null,GlslStage.Vertex),"null source refuses");
   Throws<ArgumentException>(()=>c.Compile("",GlslStage.Vertex),"empty source refuses");
   Throws<ArgumentException>(()=>c.Compile(Vs+"\0ignored",GlslStage.Vertex),"NUL source refuses");
   Throws<EncoderFallbackException>(()=>c.Compile(Vs+"\ud800",GlslStage.Vertex),"unpaired surrogate refuses");
   Throws<ArgumentOutOfRangeException>(()=>c.Compile(Vs,(GlslStage)(-1)),"negative stage refuses");
   Throws<ArgumentOutOfRangeException>(()=>c.Compile(Vs,(GlslStage)2),"compute is explicitly unimplemented");
   // (the name is only a label in messages: made to fit, never a reason to refuse)
   Check(c.Compile(Vs,GlslStage.Vertex,"bad\0name").CopyBytes().SequenceEqual(vertex),"NUL name made to fit");
   Check(c.Compile(Vs,GlslStage.Vertex,new string('a',513)).CopyBytes().SequenceEqual(vertex),"oversize name made to fit");
   Throws<ArgumentException>(()=>c.Compile(new string(' ',GlslCompiler.MaxSourceBytes+1),GlslStage.Vertex),"source byte budget precheck");
   Throws<ArgumentException>(()=>c.Compile(new string('\u03c0',GlslCompiler.MaxSourceBytes/2+1),GlslStage.Vertex),"UTF8 byte budget differs charcount");
   try{c.Compile("#version 460\ninvalid;",GlslStage.Fragment,"invalid-\u03c0.frag");throw new Exception("invalid GLSL accepted");}
   catch(GlslCompilationException e){Check(e.NativeStatus!=0&&e.ErrorCount>0&&e.Diagnostics.Contains("invalid-\u03c0.frag"),"native UTF8 compile diagnostics status");}
   File.WriteAllText(Path.Combine(output,"include.glsl"),"vec4 included(){return vec4(1);}");
   string include="#version 460\n#extension GL_GOOGLE_include_directive : require\n#include \""+Path.Combine(output,"include.glsl")+"\"\nvoid main(){gl_Position=included();}\n";
   Throws<GlslCompilationException>(()=>c.Compile(include,GlslStage.Vertex),"no include callback/filesystem fallback");
   Check(c.Compile(Fs,GlslStage.Fragment).CopyBytes().SequenceEqual(fragment),"compiler usable after refused compile");
   c.Dispose();c.Dispose();Throws<ObjectDisposedException>(()=>c.Compile(Vs,GlslStage.Vertex),"disposed compiler refuses");
   Check(v.CopyBytes().SequenceEqual(vertex),"module independent of compiler disposal");
  }
  var separate=Enumerable.Range(0,4).Select(_=>Task.Run(()=>{using(var c=new GlslCompiler())return c.Compile(Fs,GlslStage.Fragment).CopyBytes().SequenceEqual(fragment);})).ToArray();Task.WaitAll(separate);Check(separate.All(t=>t.Result),"independent compilers concurrent");
  for(int i=0;i<16;i++)using(var c=new GlslCompiler()){Check(c.Compile(Vs,GlslStage.Vertex).CopyBytes().SequenceEqual(vertex),"repeated owned lifetime "+i);}
  GC.Collect();GC.WaitForPendingFinalizers();
  File.WriteAllBytes(Path.Combine(output,"vertex.spv"),vertex);File.WriteAllBytes(Path.Combine(output,"fragment.spv"),fragment);
  File.WriteAllText(Path.Combine(output,"vertex.glsl"),Vs);File.WriteAllText(Path.Combine(output,"fragment.glsl"),Fs);
  Console.WriteLine(JsonSerializer.Serialize(new{Status="AUTHORED_GLSL_COMPILER_ADAPTER_CPU39_PASS_NOT_PLAYER",Profile=GlslCompiler.Profile,Checks=checks,Adapter=typeof(GlslCompiler).Assembly.FullName,AdapterMvid=typeof(GlslCompiler).Assembly.ManifestModule.ModuleVersionId,TargetFramework=typeof(GlslCompiler).Assembly.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()?.FrameworkName,VertexSha256=Hash(vertex),FragmentSha256=Hash(fragment),AuthoredFixtureOnly=true}));return 0;
 }
}
