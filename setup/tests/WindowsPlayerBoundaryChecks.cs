// Authored SDK-only checks against the actual Windows-define player DLL. No Unity process or Windows API calls.
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;

string player=Path.GetFullPath(args[0]),dependencies=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving+=(context,name)=>{
    string path=Path.Combine(dependencies,name.Name+".dll");return File.Exists(path)?context.LoadFromAssemblyPath(path):null;
};
var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(player);
void Require(bool value,string reason){if(!value)throw new Exception(reason);}
Require(!assembly.GetReferencedAssemblies().Any(a=>new[]{"Assembly-CSharp","nn","AssetAssistant","DebugLog"}.Contains(a.Name)),"Player depends on a game assembly");
const BindingFlags hidden=BindingFlags.Static|BindingFlags.NonPublic;
var pad=assembly.GetType("PcPlatform.PcXInput",true)!;
Require(pad.GetMethod("Read")!.GetParameters()[0].ParameterType==typeof(long).MakeByRefType(),"Controller mask ABI is game-dependent or changed size");
var gamepad=pad.GetNestedType("Gamepad",BindingFlags.NonPublic)!;
var state=pad.GetNestedType("State",BindingFlags.NonPublic)!;
Require(Marshal.SizeOf(gamepad)==12&&Marshal.SizeOf(state)==16,"XInput native structure size changed");
Require(Marshal.OffsetOf(state,"pad").ToInt32()==4&&Marshal.OffsetOf(gamepad,"thumbLX").ToInt32()==4,"XInput native field offsets changed");
string[] flags={"A","B","X","Y","StickL","StickR","L","R","ZL","ZR","Plus","Minus","Left","Up","Right","Down"};
for(int bit=0;bit<flags.Length;bit++)Require((long)pad.GetField(flags[bit],hidden)!.GetRawConstantValue()! == (1L<<bit),"Controller protocol mask changed: "+flags[bit]);

var keyboard=assembly.GetType("PcPlatform.PcSwkbdNative",true)!;
var parameters=keyboard.GetMethod("Ask")!.GetParameters().Select(p=>p.ParameterType).ToArray();
Require(parameters.SequenceEqual(new[]{typeof(string),typeof(string),typeof(string),typeof(string),typeof(int),typeof(string).MakeByRefType(),typeof(string)}),"Keyboard ABI must contain only independent text/value types");
foreach(bool edit in new[]{false,true}) {
    const string title="Authored \u65e5\u672c\u8a9e \ud83d\ude00",ok="Accept",cancel="Back";
    byte[] template=(byte[])keyboard.GetMethod("Template",hidden)!.Invoke(null,new object[]{title,2,edit,ok,cancel})!;
    using var stream=new MemoryStream(template);using var reader=new BinaryReader(stream,Encoding.Unicode);
    string Wide(){var text=new StringBuilder();ushort c;while((c=reader.ReadUInt16())!=0)text.Append((char)c);return text.ToString();}
    uint style=reader.ReadUInt32();reader.ReadUInt32();int count=reader.ReadUInt16();
    Require((style&0x40)!=0&&count==(edit?4:3),"Dialog font flag/control count changed");
    reader.ReadInt16();reader.ReadInt16();Require(reader.ReadInt16()==300&&reader.ReadInt16()==(edit?70:50),"Dialog bounds changed");
    Require(reader.ReadUInt16()==0&&reader.ReadUInt16()==0&&Wide()==title,"UTF-16 dialog header changed");
    Require(reader.ReadUInt16()==9&&Wide()=="Segoe UI","Dialog font changed");
    var controls=new List<(int Id,int Class,string Text)>();
    for(int i=0;i<count;i++) {
        while(stream.Position%4!=0)reader.ReadByte();
        reader.ReadUInt32();reader.ReadUInt32();for(int n=0;n<4;n++)reader.ReadInt16();int id=reader.ReadUInt16();
        Require(reader.ReadUInt16()==0xffff,"Control class is no longer a native atom");int cls=reader.ReadUInt16();string text=Wide();
        Require(reader.ReadUInt16()==0,"Unexpected control creation payload");controls.Add((id,cls,text));
    }
    Require(controls.Any(c=>c==(100,0x82,""))&&controls.Any(c=>c==(1,0x80,ok))&&controls.Any(c=>c==(2,0x80,cancel)),"Dialog text/IDs changed");
    Require(controls.Any(c=>c.Id==101&&c.Class==0x81)==edit&&stream.Position==stream.Length,"Dialog edit control or alignment changed");
}
Console.WriteLine("PASS actual Windows-define DLL: no game dependencies, controller ABI/masks/layouts, keyboard primitive ABI and Unicode native dialog templates");
