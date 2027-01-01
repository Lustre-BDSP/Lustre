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

    // An import that can go on (ImportSteps): made in one go, stopped, ended in the middle of a step, and with a finished step's file damaged. stopAt: where it
    // ends ("" never; "b!" in the middle of step b, as when the system ends the app: the file is copied as it lies on the disk then).
    static List<string> made = new List<string>();
    static List<(string, string)> Whole(string file, string from, string stopAt, string left = null)
    {
        made.Clear();
        var told = new List<string>();
        var p = PackFile.Write(file);
        try
        {
            SourceFiles.Use();
            ImportSteps steps = new ImportSteps(p, from) { Again = told.Add };
            void Say(string line) { told.Add(line); steps.Told(line); }
            p.Put("table", Encoding.UTF8.GetBytes("first"));
            foreach (string name in new[] { "a", "b", "c" })
            {
                string state = steps.Do(name, () =>
                {
                    made.Add(name);
                    p.Put(name + "/1", Encoding.UTF8.GetBytes(name + " one"));
                    if (stopAt == name + "!") { File.Copy(file, left, true); throw new OperationCanceledException(); }
                    p.Put(name + "/2", Encoding.UTF8.GetBytes(name + " two"));
                    p.Put(name + "/draft", new byte[] { 1 });
                    p.Remove(name + "/draft");
                    if (name == "b") { p.Put("a/2", Encoding.UTF8.GetBytes("a changed by b")); SourceFiles.Skipped(Say, "b lacks a file"); }
                    Say("made " + name + "\nwith \\ two lines");
                    return "state of " + name;
                });
                Check(state == "state of " + name, "a step's state: " + state);
            }
            Check(string.Join("|", SourceFiles.Gone()) == "b lacks a file", "what was left out: " + string.Join("|", SourceFiles.Gone()));
            Check(told.Count == 4 && told[3] == "made c\nwith \\ two lines", "what the steps told: " + string.Join("|", told));
            p.Put("table", Encoding.UTF8.GetBytes("last"));
            steps.Finish();
            ImportSteps.Settle(p, "summary");
        }
        catch (OperationCanceledException) { }
        finally { p.Dispose(); SourceFiles.Use(); }
        return All(file);
    }
    static List<(string, string)> All(string file)
    {
        using var p = PackFile.Read(file);
        return p.Entries.OrderBy(e => e.Path, StringComparer.Ordinal).Select(e => (e.Path, Encoding.UTF8.GetString(p.Bytes(e)))).ToList();
    }
    static void Steps()
    {
        string at = DataPlaces.Work("steps") + "/", ended = at + "ended.lustre";
        var once = Whole(at + "once.lustre", "x", "");
        Check(string.Join("", made) == "abc" && string.Join("|", once.Select(e => e.Item1)) == "a/1|a/2|b/1|b/2|c/1|c/2|table", "in one go: " + string.Join("|", once.Select(e => e.Item1)));
        foreach (var (stop, again) in new[] { ("a!", "abc"), ("b!", "bc"), ("c!", "c") })
        {
            string file = at + "stop " + stop[0] + ".lustre";
            if (File.Exists(ended)) File.Delete(ended);
            Whole(file, "x", stop, ended);
            foreach (string f in new[] { file, ended })
            {
                Check(Whole(f, "x", "").SequenceEqual(once), "stopped at " + stop + ", gone on: the same file");
                Check(string.Join("", made) == again, "stopped at " + stop + ": made again " + string.Join("", made));
            }
        }
        // other games: everything is made; a finished step's file that is another one now: from that step on
        string other = at + "other.lustre";
        Whole(other, "x", "c!", ended);
        Check(Whole(other, "y", "").SequenceEqual(once) && string.Join("", made) == "abc", "other games begin anew: " + string.Join("", made));
        using (var p = PackFile.Write(ended)) { p.Put("b/2", new byte[] { 7 }); p.Commit(); }
        Check(Whole(ended, "x", "").SequenceEqual(once) && string.Join("", made).EndsWith("bc"), "a changed file is made again: " + string.Join("", made));
        // marks that cannot be read: their steps are made again, and so is what came after them (and a, whose file b had changed)
        foreach (var (step, text, again) in new[] { ("b", "w \n", "abc"), ("b", "end\n", "abc"), ("b", "n 2\nend\n", "abc"), ("a", "n 1\na a\ns \nw 00\nend\n", "abc"), ("a", "", "abc") })
        {
            Whole(ended, "x", ""); File.Delete(ended); Whole(at + "marks.lustre", "x", "c!", ended); File.Delete(at + "marks.lustre");
            using (var p = PackFile.Write(ended)) { p.Put(".steps/" + step, Encoding.UTF8.GetBytes(text)); p.Commit(); }
            Check(Whole(ended, "x", "").SequenceEqual(once) && string.Join("", made) == again, "the mark of " + step + " as \"" + text.Replace("\n", " ") + "\": made again " + string.Join("", made));
        }
        // a whole file whose installing was ended: what was put after Settle does not count
        string whole = at + "whole.lustre", half = at + "half.lustre";
        Whole(whole, "x", "");
        using (var p = PackFile.Write(whole)) { p.Put("Lustre/mod.json", new byte[] { 1 }); p.Remove("table"); File.Copy(whole, half, true); p.Commit(); }
        using (var p = PackFile.Write(half)) Check(p.Fact(ImportSteps.Whole) == "summary", "it is known as whole");
        Check(All(half).SequenceEqual(once), "an ended installing leaves the whole import");
    }

    // a .7z whose table of contents is packed (here: stored): stopped while that is unpacked to see how much room the mod needs
    static void Stopped(string root)
    {
        byte[] table = { 1, 0 }, packed = { 0x17, 6, 0, 1, 9, 2, 0, 7, 11, 1, 0, 1, 1, 0, 12, 2, 0, 0 };
        var f = new MemoryStream();
        f.Write(new byte[] { (byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C, 0, 4, 0, 0, 0, 0 });
        f.Write(BitConverter.GetBytes((long)table.Length)); f.Write(BitConverter.GetBytes((long)packed.Length)); f.Write(new byte[4]);
        f.Write(table); f.Write(packed);
        string at = root + "/stopped.7z";
        File.WriteAllBytes(at, f.ToArray());
        Check(SevenZip.Unpacked(at, null) == 0, "the archive can be read");
        bool asked = false;
        var none = ModSource.Open(at, out string problem, DataPlaces.Work("stopped"), null, () => true, _ => { asked = true; return null; });
        Check(none == null && problem == "Stopped." && !asked, "stopped at the table of contents: " + problem + (asked ? ", after the room was asked for" : ""));
    }

    // A serialized Image color binding with the last supported ease, loop and rotation values.
    static void Animation()
    {
        var target = new Dictionary<string, object> { ["m_PathID"] = 42L };
        var vector = new Dictionary<string, object> { ["x"] = 0f, ["y"] = 0f, ["z"] = 0f };
        var color = new Dictionary<string, object> { ["r"] = 1f, ["g"] = 0f, ["b"] = 0f, ["a"] = 1f };
        var completion = new Dictionary<string, object> { ["m_PersistentCalls"] = new List<object>() };
        var original = new Dictionary<string, object>
        {
            ["animationType"] = 6, ["targetType"] = 3, ["forcedTargetType"] = 0,
            ["isActive"] = 1, ["isValid"] = 1, ["tweenTargetIsTargetGO"] = 1, ["isSpeedBased"] = 0,
            ["useTargetAsV3"] = 0, ["updateType"] = 0, ["easeType"] = 37, ["loopType"] = 2,
            ["optionalRotationMode"] = 3, ["hasOnStart"] = 0, ["hasOnPlay"] = 0, ["hasOnUpdate"] = 0,
            ["hasOnStepComplete"] = 0, ["hasOnTweenCreated"] = 0, ["target"] = target, ["targetIsSelf"] = 1,
            ["m_GameObject"] = target, ["m_Enabled"] = 1, ["m_Script"] = target, ["m_Name"] = "",
            ["endValueV3"] = vector, ["endValueFloat"] = 0f, ["endValueColor"] = color, ["duration"] = .5f,
            ["delay"] = .25f, ["easeCurve"] = new Dictionary<string, object>(), ["autoPlay"] = 1,
            ["isRelative"] = 0, ["isFrom"] = 0, ["isIndependentUpdate"] = 0, ["autoKill"] = 1,
            ["id"] = "", ["loops"] = 2, ["hasOnComplete"] = 1, ["onComplete"] = completion, ["hasOnRewind"] = 0,
        };
        var migrated = ScriptPack.SceneAnimation(original, "CAB-animation", 1);
        Check((int)migrated["property"] == 3 && ReferenceEquals(migrated["subject"], target)
            && ReferenceEquals(migrated["colorDestination"], color), "migration keeps the Image color and subject");
        Check((bool)migrated["useEasingCurve"] && (int)migrated["easing"] == 37
            && (int)migrated["loopType"] == 2 && (int)migrated["rotationMode"] == 3
            && ReferenceEquals(migrated["completed"], completion), "migration keeps playback settings and callbacks");

        foreach (var (field, upper) in new[] { ("easeType", 38), ("loopType", 3), ("optionalRotationMode", 4) })
        {
            foreach (int value in new[] { -1, upper })
            {
                var invalid = new Dictionary<string, object>(original) { [field] = value };
                try
                {
                    ScriptPack.SceneAnimation(invalid, "CAB-animation", 1);
                    Check(false, $"migration accepted {field}={value}");
                }
                catch (ConvertException error)
                {
                    Check(error.Message.EndsWith("unknown standard DOTween enum value"), $"migration refused {field}={value} for the right reason");
                }
            }
        }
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
        Check(own.Now == ModImport.Phase.Failed && own.Errors.Count > 0 && own.Errors[0] != ModImport.NoDownload && File.Exists(made), "one made for the import stays for another try: " + string.Join(" | ", own.Errors));

        Steps();
        Stopped(root);
        Watch();
        Animation();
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
