// PC platform layer: copied per-call preparation data. NOT shipped code or publication/runtime authority.
using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Security.Cryptography;using System.Text;
namespace PcConvert {
 public interface IShaderBundlePreparedResultProvider {
  // Called only after successful Complete, before session disposal. Copy first, consume only this session's receipt.
  PreparedShaderArtifacts TakePreparedArtifacts();
 }
 public sealed class PreparedShaderArtifact {
  readonly byte[] bytes;public string Name{get;}public string Sha256{get;}public int ByteCount=>bytes.Length;
  public PreparedShaderArtifact(string name,byte[] value){
   if(name==null||name.Length==0||name.Length>128||name=="."||name==".."||name.Any(c=>!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='.'||c=='_'||c=='-')))throw new ArgumentException("A bounded flat artifact name is required",nameof(name));
   if(value==null)throw new ArgumentNullException(nameof(value));if(value.Length>PreparedShaderArtifacts.MaximumBytes)throw new ArgumentException("Artifact byte budget",nameof(value));Name=name;bytes=(byte[])value.Clone();Sha256=PreparedShaderArtifacts.Hash(bytes);
  }
  public byte[]CopyBytes()=>(byte[])bytes.Clone();
 }
 public sealed class PreparedShaderArtifacts {
  public const int MaximumCount=1024,MaximumBytes=64*1024*1024;
  public string OriginalArchiveSha256{get;}public string ConvertedArchiveSha256{get;}public string IdentitySha256{get;}public IReadOnlyList<PreparedShaderArtifact> Artifacts{get;}
  public bool FilesystemPublished=>false;public bool RuntimeAdmission=>false;public bool ShaderSemanticsVerified=>false;
  internal static string Hash(byte[]bytes){using var sha=SHA256.Create();return string.Concat(sha.ComputeHash(bytes).Select(x=>x.ToString("x2")));}
  static bool Digest(string s)=>s!=null&&s.Length==64&&s.All(c=>(c>='0'&&c<='9')||(c>='a'&&c<='f'));
  public PreparedShaderArtifacts(string originalArchiveSha256,string convertedArchiveSha256,IEnumerable<PreparedShaderArtifact> artifacts){
   if(!Digest(originalArchiveSha256)||!Digest(convertedArchiveSha256))throw new ArgumentException("Exact lowercase SHA256 archive identities required");if(artifacts==null)throw new ArgumentNullException(nameof(artifacts));
   var rows=new List<PreparedShaderArtifact>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
   foreach(var row in artifacts){if(row==null||rows.Count>=MaximumCount||!names.Add(row.Name))throw new ArgumentException("Null, duplicate or over-budget artifact roster",nameof(artifacts));total+=row.ByteCount;if(total>MaximumBytes)throw new ArgumentException("Total prepared artifact byte budget",nameof(artifacts));rows.Add(row);}   // (a sealed row owns its bytes and hands out only copies)
   if(rows.Count==0)throw new ArgumentException("A prepared result cannot silently omit all artifacts",nameof(artifacts));rows.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Name,b.Name));OriginalArchiveSha256=originalArchiveSha256;ConvertedArchiveSha256=convertedArchiveSha256;Artifacts=Array.AsReadOnly(rows.ToArray());
   using var m=new MemoryStream();using(var w=new BinaryWriter(m,Encoding.UTF8,true)){w.Write("Lustre.Neutral.PreparedShaderArtifacts.V1.NotPublication");w.Write(originalArchiveSha256);w.Write(convertedArchiveSha256);w.Write(rows.Count);foreach(var r in rows){w.Write(r.Name);w.Write(r.ByteCount);w.Write(r.Sha256);}}IdentitySha256=Hash(m.ToArray());
  }
  internal void RequireMatches(string original,string converted){if(OriginalArchiveSha256!=original||ConvertedArchiveSha256!=converted)throw new ConvertException("Prepared shader artifacts do not match this call's original and converted archive bytes");}
 }
 public sealed class PreparedBundleConversion {
  readonly byte[]converted;public PreparedShaderArtifacts Prepared{get;}
  // Only BundleConverter passes its unaliased private snapshot, allocated before the provider's consume operation.
  internal PreparedBundleConversion(byte[]ownedBytes,PreparedShaderArtifacts prepared){if(ownedBytes==null||prepared==null)throw new ArgumentNullException();converted=ownedBytes;prepared.RequireMatches(prepared.OriginalArchiveSha256,PreparedShaderArtifacts.Hash(converted));Prepared=prepared;}
  public byte[]CopyConvertedBundle()=>(byte[])converted.Clone();public bool FilesystemPublished=>false;public bool RuntimeAdmission=>false;
 }
 internal static class PreparedResultSlot {
  // Caller holds its registry lock; reference equality is mandatory, never select a shared registry's first/last row.
  internal static void Consume<T>(Dictionary<Guid,T>registry,Guid ticket,T expected)where T:class {
   if(expected==null||!registry.TryGetValue(ticket,out var actual)||!ReferenceEquals(actual,expected))throw new ConvertException("This completed receipt does not own the requested registry ticket");registry.Remove(ticket);
  }
 }
}
