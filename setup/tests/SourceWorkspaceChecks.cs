// Authored export/edit-tracking checks against the actual tool source. No game inputs or Unity process.
using Lustre.DevTools;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

try {
string input=Path.GetFullPath(args[0]),output=Path.GetFullPath(args[1]),project=Path.GetFullPath(args[2]);
void Require(bool condition,string message){if(!condition)throw new Exception(message);}
var workspace=SourceWorkspace.Export(input,output,new[]{Path.GetDirectoryName(input)!});
Require(workspace.Files.Count==2&&workspace.MarkedMethods>10,"Authored type/method export incomplete");
Require(workspace.Files.Values.All(f=>f.SyntaxErrors==0),"Authored source did not parse");
void Clean(){var s=SourceWorkspace.Check(output);Require(s.ChangedMethods.Count==0&&s.Unsupported.Count==0,"Expected clean workspace");}
Clean();
string relative=workspace.Files.Keys.Single(f=>f.Contains("Sample_")),file=Path.Combine(output,relative),original=File.ReadAllText(file);
Require(original.Contains("+ 17;"),"Authored method body not exported");
File.WriteAllText(file,original.Replace("+ 17;","+ 31;"));
var status=SourceWorkspace.Check(output);
Require(status.ChangedMethods.Count==1&&status.Unsupported.Count==0,"One body edit was not isolated");
using(var stream=File.OpenRead(input))using(var pe=new PEReader(stream)) {
    var metadata=pe.GetMetadataReader();
    var method=metadata.MethodDefinitions.Single(h=>{var m=metadata.GetMethodDefinition(h);var sig=metadata.GetBlobBytes(m.Signature);return metadata.GetString(m.Name)=="Add"&&sig[^1]==0x08;});
    Require(status.ChangedMethods[0].Token==MetadataTokens.GetToken(method).ToString("x8"),"Overload mapped to the wrong original method");
}
string edited=File.ReadAllText(file);
try {SourceWorkspace.Export(input,output,Array.Empty<string>());throw new Exception("Existing workspace overwritten");}catch(IOException){}
Require(File.ReadAllText(file)==edited,"Export refusal damaged user edits");
File.WriteAllText(file,original.Replace("public int Field;","public long Field;"));
Require(SourceWorkspace.Check(output).Unsupported.Count>0,"Field edit accepted");
Require(original.Contains("Add(int value)"),"Authored signature not found");
File.WriteAllText(file,original.Replace("Add(int value)","Add(int renamed)"));
Require(SourceWorkspace.Check(output).Unsupported.Count>0,"Signature edit accepted");
File.WriteAllText(file,"// authored comment only\n"+original.Replace("\n","\r\n"));Clean();
File.WriteAllText(file,original.Replace("// lustre-method:","// removed-method:"));
Require(SourceWorkspace.Check(output).Unsupported.Count>0,"Lost method identity accepted");
File.WriteAllText(file,original);Clean();
string extra=Path.Combine(output,"extra.cs");File.WriteAllText(extra,"class AuthoredExtra {}");
Require(SourceWorkspace.Check(output).Unsupported.Count>0,"New declaration file accepted");File.Delete(extra);
File.Delete(file);Require(SourceWorkspace.Check(output).Unsupported.Count>0,"Missing source file accepted");File.WriteAllText(file,original);
byte[] assembly=File.ReadAllBytes(input);File.WriteAllBytes(input,assembly.Concat(new byte[]{0}).ToArray());
try {SourceWorkspace.Check(output);throw new Exception("Changed assembly accepted");}catch(InvalidDataException){}finally{File.WriteAllBytes(input,assembly);}
Clean();
string outside=Path.Combine(Path.GetDirectoryName(output)!,"outside-export");
int code=SourceWorkspace.Main(new[]{"--project",Path.Combine(project,"unrelated-project"),"--out",outside,"--source-dll",input});
Require(code==1&&!Directory.Exists(outside),"Export escaped the private SetupWork boundary");
Console.WriteLine("PASS actual source workspace: constructors/overloads/generics/properties/iterators/nesting/structs, exact body token, comment stability, structural/identity/input/overwrite refusals");
return 0;
} catch(Exception e) { Console.Error.WriteLine("FAIL source workspace checks: "+e);return 1; }
