// The mod importer (Player/Converter/ModImport.cs) on real files outside Unity, driven by tools/tests/test_mod_import.py: what it does to files
// that are not its own when an import does not finish.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using PcConvert;
static class ImportChecks
{
    static int failed;
    static void Check(bool ok, string what) { if (!ok) { failed++; Console.WriteLine("FAILED " + what); } }

    static string DataFile(string path)
    {
        using var p = PackFile.Write(path);
        p.Put("AssetAssistant/no bundle", Encoding.UTF8.GetBytes("this is no bundle"));
        p.Put("Lustre/mod.json", Encoding.UTF8.GetBytes("{\n  \"id\": \"mine\",\n  \"title\": \"Mine\"\n}\n"));
        p.SetFact(DataPlaces.Kind, DataPlaces.KindMod); p.SetFact(DataPlaces.Ready, "1"); p.Commit();
        return path;
    }
    static ModImport Import(string source, bool ours)
    {
        var i = new ModImport { DataRoot = DataPlaces.DataFile("Brilliant Diamond"), ForBase = "vanilla", Workers = 1, Log = _ => { } };
        i.Run(source, ours);
        return i;
    }

    // A bundle with one made-up mesh of `triangles` triangles, each of three different corners.
    static byte[] MeshBundle(string name, int triangles)
    {
        int level = 0;
        TypeNode Node(string type, string field, params TypeNode[] children) { var n = new TypeNode { Type = type, Name = field, ByteSize = -1, Version = 1 }; n.Children.AddRange(children); return n; }
        TypeNode Array(string type, string field, string of) => Node(type, field, Node("Array", "Array", Node("int", "size"), Node(of, "data")));
        void Levels(TypeNode n) { n.Level = level++; foreach (var c in n.Children) Levels(c); level--; }
        var tree = Node("Mesh", "Base", Array("string", "m_Name", "char"), Node("int", "m_IndexFormat"), Array("vector", "m_IndexBuffer", "UInt8"), Node("VertexData", "m_VertexData", Node("unsigned int", "m_VertexCount")));
        Levels(tree);
        var indices = new byte[triangles * 6];
        for (int i = 0; i < triangles * 3; i++) BitConverter.GetBytes((ushort)(i + 1)).CopyTo(indices, i * 2);
        var f = new SerializedFile { Name = "CAB-test", Version = 21, UnityVersion = "2019.4.29f1", HasTypeTree = true };
        f.Types.Add(new SerializedType { ClassId = 43, OldTypeHash = new byte[16], Tree = tree });
        f.Add(new SerializedObject { PathId = 7, Data = TypeValue.WriteObject(new Dictionary<string, object> { ["m_Name"] = name, ["m_IndexFormat"] = 0, ["m_IndexBuffer"] = indices,
            ["m_VertexData"] = new Dictionary<string, object> { ["m_VertexCount"] = (uint)(triangles * 3 + 1) } }, tree, false) });
        var u = new UnityFs { Version = 7, EngineVersion = "2019.4.29f1" };
        u.Entries.Add(new ArchiveEntry { Name = "CAB-test", Flags = 4, Data = f.Write() });
        return u.Write();
    }
    static byte[] File0(byte[] bundle) => UnityFs.Read(bundle).Entries[0].Data;
    static byte[] Indices(byte[] bundle) => (byte[])TypeValue.ReadObject(SerializedFile.Read(File0(bundle), "CAB-test").TableOrder[0])["m_IndexBuffer"];

    // Barry's watch (BarryWatch): two runs of triangles of one known mesh become empty, and nothing else changes.
    static void Watch()
    {
        byte[] bundle = MeshBundle("body", 10), indices = Indices(bundle);
        string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(indices)).ToLowerInvariant();
        BarryWatch.Part Part(string name, int vertices, string sum) => new BarryWatch.Part { Name = name, Vertices = vertices, Indices = 30, Sha256 = sum, Hidden = new[] { (3, 6), (24, 3) } };
        var part = Part("body", 31, sha); var log = new List<string>();
        byte[] done = BarryWatch.Hide((byte[])bundle.Clone(), part, log.Add), now = Indices(done);
        bool right = true;
        for (int i = 0; i < 30; i++)
        {
            bool hidden = i is >= 3 and < 9 or >= 24 and < 27;
            right &= BitConverter.ToUInt16(now, i * 2) == (hidden ? i / 3 * 3 : i) + 1;
        }
        Check(right, "the watch's triangles are empty and the others stay");
        byte[] a = File0(bundle), b = File0(done);
        Check(a.Length == b.Length && a.Zip(b).Count(p => p.First != p.Second) == 6, "nothing else of the file changes");
        Check(ReferenceEquals(BarryWatch.Hide(done, part, log.Add), done), "a second time changes nothing");
        foreach (var other in new[] { Part("head", 31, sha), Part("body", 30, sha), Part("body", 31, new string('0', 64)) })
            Check(ReferenceEquals(BarryWatch.Hide(bundle, other, log.Add), bundle), "another mesh stays as it is");
        Check(log.Count == 5 && log.Skip(1).All(l => l.EndsWith("left as it is")), "each is told: " + string.Join(" | ", log));
        log.Clear();
        Check(ReferenceEquals(BarryWatch.Hide("Characters/persons/battle/tr0001_00", bundle, log.Add), bundle) && log.Count == 0, "other bundles are not looked at");
    }

    static int Main(string[] a)
    {
        string root = a[0]; DataPlaces.Data = root + "/data"; DataPlaces.Mods = root + "/mods"; DataPlaces.Cache = root + "/cache";
        foreach (var d in new[] { DataPlaces.Data, DataPlaces.Mods, DataPlaces.Cache, root + "/elsewhere" }) Directory.CreateDirectory(d);
        string installed = DataFile(DataPlaces.DataFile("Mine")), copy = DataFile(root + "/elsewhere/Mine.lustre"), made = DataFile(DataPlaces.Work("made") + "/Mine.lustre");
        foreach (var f in new[] { installed, copy })
        {
            byte[] before = File.ReadAllBytes(f);
            var i = Import(f, false);
            Check(i.Now == ModImport.Phase.Failed && i.Errors.SequenceEqual(new[] { ModImport.NoDownload }), "a data file is no mod's download: " + string.Join(" | ", i.Errors));
            Check(File.Exists(f) && File.ReadAllBytes(f).SequenceEqual(before) && DataPlaces.Files().Count == 1, "and stays as it is");
        }
        var own = Import(made, true);
        Check(own.Now == ModImport.Phase.Failed && own.Errors.Count > 0 && own.Errors[0] != ModImport.NoDownload && !File.Exists(made), "one made for the import is used up: " + string.Join(" | ", own.Errors));

        Watch();
        Console.WriteLine(failed == 0 ? "OK" : failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
namespace PcConvert
{
    // (the one part that needs a library: it reads the generated code's types, for the game's Resources only)
    public sealed class ScriptTreeException : ConvertException { public ScriptTreeException(string message) : base(message) { } }
    public sealed class ScriptTrees { public TypeNode For(string assembly, string space, string name) => null; }
}
namespace PcPlatform { static class PcMods { public const string HomeColorsDir = "home colors"; } static class PcEnvironment { public static string Get(string name) => null; } }
