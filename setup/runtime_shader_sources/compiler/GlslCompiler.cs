// Owned portable CPU compiler adapter. Intended for Lustre.Player, never an interpreted game assembly.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Lustre.ShaderCompiler
{
 public enum GlslStage { Vertex=0, Fragment=1 }
 public sealed class GlslCompilationException : Exception
 {
  public int NativeStatus { get; }
  public ulong ErrorCount { get; }
  public ulong WarningCount { get; }
  public string Diagnostics { get; }
  internal GlslCompilationException(int status,ulong errors,ulong warnings,string diagnostics):base("GLSL compilation failed ("+status+"): "+diagnostics){NativeStatus=status;ErrorCount=errors;WarningCount=warnings;Diagnostics=diagnostics;}
 }
 public sealed class SpirvModule
 {
  readonly byte[] bytes;
  public string Diagnostics { get; }
  public ulong WarningCount { get; }
  internal SpirvModule(byte[] owned,string diagnostics,ulong warnings){bytes=owned;Diagnostics=diagnostics;WarningCount=warnings;}
  public byte[] CopyBytes(){return (byte[])bytes.Clone();}
 }
 public sealed unsafe class GlslCompiler : IDisposable
 {
  public const string Profile="GLSL_VULKAN11_SPIRV13_O0_MAIN_VS_FS_ABI1";
  public const int MaxSourceBytes=16*1024*1024;
  const int MaxModuleBytes=64*1024*1024,MaxDiagnosticBytes=1024*1024;
  static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true),Lenient=new UTF8Encoding(false,false);
  readonly object gate=new object();
  readonly Native.CompilerHandle compiler;
  bool disposed;
  public GlslCompiler(){if(Native.lc_abi_version()!=1)throw new InvalidOperationException("Unsupported native GLSL compiler ABI");compiler=new Native.CompilerHandle(Native.lc_create(1));}
  public SpirvModule Compile(string source,GlslStage stage,string diagnosticName="translated.glsl")
  {
   if(source==null)throw new ArgumentNullException(nameof(source));
   if(stage!=GlslStage.Vertex&&stage!=GlslStage.Fragment)throw new ArgumentOutOfRangeException(nameof(stage));
   if(source.Length==0||source.Length>MaxSourceBytes||source.IndexOf('\0')>=0||Utf8.GetByteCount(source)>MaxSourceBytes)throw new ArgumentException("Bounded nonempty UTF8 GLSL without NUL is required",nameof(source));
   diagnosticName=(diagnosticName??"translated.glsl").Replace('\0','_');if(diagnosticName.Length>100)diagnosticName=diagnosticName.Substring(0,100);   // (only a label in messages)
   byte[] input=Utf8.GetBytes(source),name=Lenient.GetBytes(diagnosticName+"\0");
   lock(gate)
   {
    if(disposed)throw new ObjectDisposedException(nameof(GlslCompiler));
    fixed(byte* s=input,n=name)
    using(var result=new Native.ResultHandle(Native.lc_compile(compiler,s,(UIntPtr)(uint)input.Length,(uint)stage,n)))
    {
     int status=Native.lc_result_status(result);ulong errors=Native.lc_result_errors(result).ToUInt64(),warnings=Native.lc_result_warnings(result).ToUInt64();
     byte[] message=Copy(Native.lc_result_diagnostic_bytes(result),Native.lc_result_diagnostic_length(result),MaxDiagnosticBytes,true);
     string diagnostic=Lenient.GetString(message);
     if(status!=0||errors!=0)throw new GlslCompilationException(status,errors,warnings,diagnostic);
     byte[] bytes=Copy(Native.lc_result_bytes(result),Native.lc_result_length(result),MaxModuleBytes);
     if(bytes.Length<20||(bytes.Length&3)!=0||Word(bytes,0)!=0x07230203u||Word(bytes,4)!=0x00010300u)throw new InvalidDataException("Native compiler returned an invalid SPIR-V1.3 envelope");
     return new SpirvModule(bytes,diagnostic,warnings);
    }
   }
  }
  static byte[] Copy(IntPtr pointer,UIntPtr size,int limit,bool clamp=false){ulong length=size.ToUInt64();if(length>(ulong)limit){if(!clamp)throw new InvalidDataException("Native compiler result exceeds copy budget");length=(ulong)limit;}if(length!=0&&pointer==IntPtr.Zero)throw new InvalidDataException("Native compiler result has no storage");var bytes=new byte[(int)length];if(length!=0)Marshal.Copy(pointer,bytes,0,bytes.Length);return bytes;}
  static uint Word(byte[] b,int i){return (uint)b[i]|((uint)b[i+1]<<8)|((uint)b[i+2]<<16)|((uint)b[i+3]<<24);}
  public void Dispose(){lock(gate){if(disposed)return;disposed=true;compiler.Dispose();}}
 }
 internal static unsafe class Native
 {
  const string Library="lustre_shader_compiler";
  internal sealed class CompilerHandle:SafeHandleZeroOrMinusOneIsInvalid
  {
   internal CompilerHandle(IntPtr p):base(true){SetHandle(p);if(IsInvalid)throw new InvalidOperationException("Native compiler initialization failed");}
   protected override bool ReleaseHandle(){lc_destroy(handle);return true;}
  }
  internal sealed class ResultHandle:SafeHandleZeroOrMinusOneIsInvalid
  {
   internal ResultHandle(IntPtr p):base(true){SetHandle(p);if(IsInvalid)throw new InvalidOperationException("Native compiler rejected arguments or could not allocate a result");}
   protected override bool ReleaseHandle(){lc_result_destroy(handle);return true;}
  }
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern uint lc_abi_version();
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern IntPtr lc_create(uint abi);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern void lc_destroy(IntPtr p);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern IntPtr lc_compile(CompilerHandle compiler,byte* source,UIntPtr bytes,uint stage,byte* name);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern void lc_result_destroy(IntPtr p);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern int lc_result_status(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern UIntPtr lc_result_length(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern IntPtr lc_result_bytes(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern UIntPtr lc_result_errors(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern UIntPtr lc_result_warnings(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern UIntPtr lc_result_diagnostic_length(ResultHandle result);
  [DllImport(Library,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]internal static extern IntPtr lc_result_diagnostic_bytes(ResultHandle result);
 }
}
