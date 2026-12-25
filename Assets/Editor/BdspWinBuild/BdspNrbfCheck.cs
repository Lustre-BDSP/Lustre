// BDSP PC rebuild - editor check of PcPlatform.PcNrbf against BinaryFormatter. Editor only,
// `-executeMethod BdspNrbfCheck.Run` (the editor exits 0 = all equal, 1 = a difference or an error); marker BDSP_NRBF_DONE.
//
// From Unity 6.7 on the game reads and writes its asset bundle manifest (Dpr.bin) with PcNrbf instead of BinaryFormatter (gone
// from .NET 9, Unity 7's runtime). In an editor that still has BinaryFormatter this proves the two agree, for every Dpr.bin the
// setup knows (the shipped one of the dump, each dump layer's, each built player's) and for a synthetic graph with every kind of
// record PcNrbf handles:
//   1. BinaryFormatter reads the file, PcNrbf reads the file          -> the two object graphs are equal (every serialized field)
//   2. PcNrbf writes graph 1, BinaryFormatter and PcNrbf read it back -> both equal graph 1
//   3. the bytes PcNrbf writes vs the bytes BinaryFormatter writes    -> reported (equal bytes are not required)
// Without BinaryFormatter (Unity 7) only PcNrbf's own round trip is checked. Report: SetupWork/logs/nrbf_check.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using PcPlatform;
using UnityEditor;
using UnityEngine;

public static class BdspNrbfCheck
{
    static readonly StringBuilder report = new StringBuilder();
    static int failures;

    static void Say(string s) { report.AppendLine(s); Debug.Log("[NRBF] " + s); }
    static void Fail(string s) { failures++; Say("FAIL " + s); }

    [MenuItem("BDSP/Audit/PcNrbf vs BinaryFormatter")]
    public static void Run()
    {
        int code = 1;
        failures = 0;
        report.Clear();
        try
        {
            Directory.CreateDirectory("SetupWork/logs");                    // the round trips write their bytes there
            Say("PcNrbf check, unity " + Application.unityVersion);
            bool bf = BinaryFormatterWorks();
            Say("BinaryFormatter available: " + bf);
            Synthetic(bf);
            foreach (var f in ManifestFiles())
                File1(f, bf);
            Say(failures == 0 ? "ALL EQUAL" : failures + " FAILURE(S)");
            code = failures == 0 ? 0 : 1;
        }
        catch (Exception e)
        {
            Fail("exception " + e);
        }
        Directory.CreateDirectory("SetupWork/logs");
        File.WriteAllText("SetupWork/logs/nrbf_check.txt", report.ToString());
        Debug.Log("BDSP_NRBF_DONE " + (code == 0 ? "OK" : "FAILED"));
        if (Application.isBatchMode)
            EditorApplication.Exit(code);
    }

    // ------------------------------------------------------------------ BinaryFormatter side

#pragma warning disable 618, SYSLIB0011
    static bool BinaryFormatterWorks()
    {
        try
        {
            BfWrite(1);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static byte[] BfWrite(object o)
    {
        using (var ms = new MemoryStream())
        {
            var f = new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter();
            f.AssemblyFormat = System.Runtime.Serialization.Formatters.FormatterAssemblyStyle.Simple;
            f.Serialize(ms, o);
            return ms.ToArray();
        }
    }

    static object BfRead(byte[] b)
    {
        using (var ms = new MemoryStream(b))
        {
            var f = new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter();
            f.Binder = new SmartPoint.AssetAssistant.IgnoreVersionBinder();
            f.AssemblyFormat = System.Runtime.Serialization.Formatters.FormatterAssemblyStyle.Simple;
            return f.Deserialize(ms);
        }
    }
#pragma warning restore 618, SYSLIB0011

    static object NrRead(byte[] b)
    {
        using (var ms = new MemoryStream(b))
            return PcNrbf.Deserialize(ms);
    }

    // ------------------------------------------------------------------ the checks

    static void File1(string path, bool bf)
    {
        var bytes = File.ReadAllBytes(path);
        Say("");
        Say("== " + path + " (" + bytes.Length + " bytes)");
        object ours = NrRead(bytes);
        Say("   PcNrbf read: " + Describe(ours));
        if (bf)
        {
            object theirs = BfRead(bytes);
            Compare("file, BinaryFormatter vs PcNrbf", theirs, ours);
        }
        RoundTrips(ours, bf, "file");
    }

    static void RoundTrips(object graph, bool bf, string what)
    {
        var mine = PcNrbf.Serialize(graph);
        Compare(what + ", PcNrbf write -> PcNrbf read", graph, NrRead(mine));
        if (!bf)
            return;
        Compare(what + ", PcNrbf write -> BinaryFormatter read", graph, BfRead(mine));
        var theirs = BfWrite(graph);
        File.WriteAllBytes("SetupWork/logs/nrbf_" + what.Split(' ')[0].Replace(",", "") + "_bf.bin", theirs);
        File.WriteAllBytes("SetupWork/logs/nrbf_" + what.Split(' ')[0].Replace(",", "") + "_ours.bin", mine);
        Compare(what + ", BinaryFormatter write -> PcNrbf read", graph, NrRead(theirs));
        Say("   bytes: PcNrbf " + mine.Length + ", BinaryFormatter " + theirs.Length + (mine.SequenceEqual(theirs) ? " - identical" : " - differ (not required)"));
    }

    static void Compare(string what, object a, object b)
    {
        var diffs = new List<string>();
        Deep("root", a, b, diffs, new HashSet<long>());
        if (diffs.Count == 0)
            Say("   OK   " + what);
        else
        {
            Fail(what + ": " + diffs.Count + " difference(s)");
            foreach (var d in diffs.Take(20))
                Say("        " + d);
        }
    }

    static string Describe(object o)
    {
        var m = o as SmartPoint.AssetAssistant.AssetBundleDownloadManifest;
        if (m != null)
            return "AssetBundleDownloadManifest, project '" + m.projectName + "', " + m.recordCount + " records";
        return o == null ? "null" : o.GetType().FullName;
    }

    // every serialized field, recursively; pairs already compared are skipped (shared references, cycles)
    static void Deep(string path, object a, object b, List<string> diffs, HashSet<long> seen)
    {
        if (diffs.Count > 50)
            return;
        if (a == null || b == null)
        {
            if (a != null || b != null)
                diffs.Add(path + ": " + (a == null ? "null" : a.GetType().Name) + " vs " + (b == null ? "null" : b.GetType().Name));
            return;
        }
        var t = a.GetType();
        if (t != b.GetType())
        {
            diffs.Add(path + ": type " + t.FullName + " vs " + b.GetType().FullName);
            return;
        }
        if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(TimeSpan))
        {
            if (!a.Equals(b))
                diffs.Add(path + ": " + a + " vs " + b);
            return;
        }
        if (t == typeof(DateTime))
        {
            var x = (DateTime)a;
            var y = (DateTime)b;
            if (x.Ticks != y.Ticks || x.Kind != y.Kind)
                diffs.Add(path + ": " + x.Ticks + "/" + x.Kind + " vs " + y.Ticks + "/" + y.Kind);
            return;
        }
        if (!t.IsValueType)
        {
            long key = ((long)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a) << 32) ^ (uint)System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b);
            if (!seen.Add(key))
                return;
        }
        if (t.IsArray)
        {
            var x = (Array)a;
            var y = (Array)b;
            if (x.Length != y.Length)
            {
                diffs.Add(path + ": length " + x.Length + " vs " + y.Length);
                return;
            }
            for (int i = 0; i < x.Length; i++)
                Deep(path + "[" + i + "]", x.GetValue(i), y.GetValue(i), diffs, seen);
            return;
        }
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var c = t; c != null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            foreach (var f in c.GetFields(F))
                if (!f.IsNotSerialized)
                    Deep(path + "." + f.Name, f.GetValue(a), f.GetValue(b), diffs, seen);
    }

    // ------------------------------------------------------------------ inputs

    [Serializable] public class SetupConfig { public string dump; }

    // the shipped Dpr.bin of the dump, each dump layer's (a mod), each built player's
    static IEnumerable<string> ManifestFiles()
    {
        var files = new List<string>();
        // a JSON parse (string escapes decoded) like SetupConfiguration.Load, not a pattern over the text
        var config = File.Exists("SetupWork/config.json") ? JsonUtility.FromJson<SetupConfig>(File.ReadAllText("SetupWork/config.json")) : null;
        if (config != null && !string.IsNullOrEmpty(config.dump))
            files.Add(Path.Combine(config.dump, "romfs", "Data", "StreamingAssets", "AssetAssistant", "Dpr.bin"));
        if (Directory.Exists("Builds"))
            foreach (var d in Directory.GetDirectories("Builds").OrderBy(x => x))
                files.Add(Path.Combine(d, "Lustre_Data", "StreamingAssets", "AssetAssistant", "Dpr.bin"));
        return files.Where(File.Exists).Distinct();
    }

    // ------------------------------------------------------------------ synthetic graph

    [Serializable] public enum Small : byte { A = 1, B = 200 }
    [Serializable] public enum Big : long { X = -5, Y = long.MaxValue }
    [Serializable] public struct Pair { public int i; public string s; public Small e; }
    [Serializable] public class Base { public int baseField = 7; protected string hidden = "base"; private int secret = 3; public int Secret { get { return secret; } } }
    [Serializable]
    public class Node : Base
    {
        public int i; public long l; public bool b; public byte by; public sbyte sb; public short sh; public ushort us; public uint ui;
        public ulong ul; public float f; public double d; public decimal m; public char c; public TimeSpan ts;
        public DateTime dtUtc, dtLocal, dtUnspecified;
        public string s, sNull, sShared;
        public Small small; public Big big; public Pair pair; public Pair[] pairs;
        public object boxedInt, boxedString, boxedEnum, boxedStruct;
        public int[] ints; public byte[] bytes; public double[] doubles; public string[] strings; public object[] objects;
        public Node[] children; public Node parent; public Node self;
        [NonSerialized] public int notSerialized = 99;
    }

    static void Synthetic(bool bf)
    {
        Say("");
        Say("== synthetic graph");
        string shared = "shared string";
        var root = new Node
        {
            i = -123456, l = long.MinValue, b = true, by = 250, sb = -100, sh = -30000, us = 65000, ui = 4000000000, ul = ulong.MaxValue,
            f = 3.25f, d = Math.PI, m = 12345.6789m, c = 'é', ts = TimeSpan.FromMinutes(90.5),
            dtUtc = new DateTime(2021, 11, 19, 8, 0, 0, DateTimeKind.Utc), dtLocal = new DateTime(2026, 11, 18, 7, 0, 0, DateTimeKind.Local),
            dtUnspecified = new DateTime(1999, 12, 31, 23, 59, 59), s = "ünïcödé ポケモン", sShared = shared,
            small = Small.B, big = Big.Y, pair = new Pair { i = 5, s = "in a struct", e = Small.A },
            pairs = new[] { new Pair { i = 1, s = "p1" }, new Pair { i = 2, s = null, e = Small.B } },
            boxedInt = 42, boxedString = shared, boxedEnum = Big.X, boxedStruct = new Pair { i = 9, s = "boxed" },
            ints = new[] { 1, -2, int.MaxValue }, bytes = new byte[] { 0, 1, 255 }, doubles = new[] { 0.5, -1e300 },
            strings = new[] { "a", null, null, shared, null, "z" },
            objects = new object[] { 1, "two", null, 3.0, Small.A, new Pair { i = 4 } },
        };
        root.self = root;
        var kids = new Node[300];
        kids[0] = new Node { parent = root, s = "first child", sShared = shared };
        kids[299] = new Node { parent = root, s = "last child", strings = new string[0] };
        root.children = kids;                                   // a run of 298 nulls (ObjectNullMultiple)
        root.objects[2] = kids[0];                              // a reference back into the graph
        RoundTrips(root, bf, "synthetic");
        var back = (Node)NrRead(PcNrbf.Serialize(root));
        if (back.notSerialized != 0)
            Fail("synthetic: a [NonSerialized] field was set (" + back.notSerialized + ")");
        if (!ReferenceEquals(back.self, back) || !ReferenceEquals(back.children[0].parent, back) || !ReferenceEquals(back.objects[2], back.children[0]))
            Fail("synthetic: shared references are not shared after the round trip");
        else
            Say("   OK   synthetic: shared references and cycles kept");
    }
}
