// The files of a phone without Unity: how chosen ones are taken in (PcPhoneTaking, PcPreparedFile), the note about a damaged game (PcBrokenGame), and which system a
// run prepares for (PcTarget). Driven by test_phone_files.py; the data files are real ones with made-up contents.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PcConvert;
using PcPlatform;
using UnityEngine;

namespace UnityEngine
{
    public enum RuntimePlatform { LinuxPlayer, WindowsPlayer, OSXPlayer, OSXEditor, IPhonePlayer, Android }
    static class Application { public static RuntimePlatform platform = RuntimePlatform.Android; public static string identifier => "test"; }
    static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } public static void LogError(object o) { } }
    static class Time { public static float realtimeSinceStartup; }
}
namespace PcConvert
{
    static class ModImport { public const int Format = 1; public const string CharacterPacks = "-"; public static bool BuildOf(string title, out string a, out string b, out string needs) { a = b = needs = null; return false; } }
    static class NatDexImport { public const int OutputVersion = 1; public static int LayerVersion(string file) => 0; }
    static class LumiOriginals { public const string Id = "luminescent"; }
    static class ShaderRewriters { public static bool Current(string made) => true; }
}
namespace PcPlatform
{
    static class PcArgs { public static readonly Dictionary<string, string> Given = new Dictionary<string, string>(); public static bool Has(string n) => Given.ContainsKey(n); public static string Get(string n) => Given.TryGetValue(n, out var v) ? v : null; }
    static class PcEnvironment { public static string Get(string name) => null; }
    static class PcConfig { public static void Log(string s) { } }
    static class PcPaths { public static string UserDir; }
    static class PcFirstRun { public static void GameIsBroken(string rel) { } }
    static class PcMods { public const string Vanilla = "vanilla"; public static string Resolve(string path) => path; }
    static class PcGenerate { public static bool Fits(string dir) => true; }
    static class PcGameAssembly { public static string CodeDirOf(string root) => root + "/code"; }
    static class PcPrepare { public static void Target(out int platform, out bool astc, out string sound, out int workers, out bool bc) { platform = 13; astc = true; sound = ""; workers = 1; bc = false; } }
    static class PcSettingsIni { static readonly Dictionary<string, string> all = new Dictionary<string, string>(); public static string Get(string k) => all.TryGetValue(k, out var v) ? v : null; public static void Set(string note, string line) { int e = line.IndexOf('='); all[line.Substring(0, e)] = line.Substring(e + 1); } public static void Remove(string k) => all.Remove(k); }
    static class PcMusicFile { public const string Games = ""; public static string Problem(PackFile f) => null; public static string[] Installed(string g) => new string[0]; public static string Title(string id) => id; public static void Unpack(string f, string g, Action<float> p) { } }
    static class PcFits
    {
        public static Dictionary<string, object> Manifest(string f) { try { return PackFile.Is(f) ? new Dictionary<string, object> { ["id"] = DataPlaces.Fact(f, DataPlaces.ModId), ["title"] = DataPlaces.Fact(f, "title"), ["format"] = 1, ["base"] = "vanilla" } : null; } finally { PackFiles.Close(f); } }
        public static string Text(Dictionary<string, object> j, string k) => j != null && j.TryGetValue(k, out var v) ? v as string : null;
        public static string Why(Dictionary<string, object> j, bool strict, string name) => null;
    }
    static class PcData
    {
        public const string BrilliantDiamond = "Brilliant Diamond", ShiningPearl = "Shining Pearl"; public const int Format = 1;
        public static string Root => DataPlaces.DataFile(BrilliantDiamond);
        public static bool Ready => true; public static bool MadeByNewer(string f) => false; public static void Elsewhere() { }
        public static bool OurTweens(string f) => DataPlaces.Fact(f, "dotween") == null;
    }
    public static class PcFilePicker { public sealed class Request { public bool Done; public string Path, Problem; } public static Request Next; public static Request PickData(string title) => Next; }
}

static class PhoneFilesChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("phone files: " + what); }

    static string Mod(string path, string id, string content, string kind = DataPlaces.KindMod, Action<PackFile> more = null)
    {
        using var p = PackFile.Write(path);
        p.Put("Lustre/mod.json", Encoding.UTF8.GetBytes("{}"));
        p.Put("content", Encoding.UTF8.GetBytes(content));
        p.SetFact(DataPlaces.Kind, kind); p.SetFact(DataPlaces.ModId, id); p.SetFact("title", id); p.SetFact("format", "1");
        p.SetFact(PackUpdate.Made, "2026-01-01T00:00:00Z");
        more?.Invoke(p);
        p.SetFact(DataPlaces.Ready, "1");
        p.Commit();
        return path;
    }
    static string Content(string file) { using var p = PackFile.Read(file); return p.TryGet("content", out var e) ? Encoding.UTF8.GetString(p.Bytes(e)) : null; }
    static void Hurt(string file)
    {
        long at; using (var p = PackFile.Read(file)) { p.TryGet("content", out var e); at = e.Offset; }
        using var f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite); f.Position = at; int b = f.ReadByte(); f.Position = at; f.WriteByte((byte)(b ^ 1));
    }

    static List<string> Choose(PcPhoneTaking take, params string[] files)
    {
        PcFilePicker.Next = new PcFilePicker.Request();
        take.Pick();
        Expect(take.Busy, "busy while the chooser is open");
        take.Look();
        PcFilePicker.Next.Path = string.Join("\n", files); PcFilePicker.Next.Done = true;
        var done = new List<string>();
        for (int i = 0; i < 2000 && take.Busy; i++) { if (take.Look() is PcPreparedFile f && f.Problem == null) done.Add(f.Title); System.Threading.Thread.Sleep(2); }
        Expect(!take.Busy, "it comes to an end");
        return done;
    }

    static void Taking(string from)
    {
        var take = new PcPhoneTaking(true);
        string Small(string big, string at, string id)
        {
            using var b = PackFile.Read(big);
            return Mod(at, id, "new " + id, PackUpdate.Kind, u => { u.SetFact(PackUpdate.For, DataPlaces.KindMod); u.SetFact(PackUpdate.Base, PackUpdate.BaseOf(b, u)); u.SetFact(PackUpdate.Made, "2026-02-01T00:00:00Z"); });
        }
        // the small file is given first: the one it needs comes with it
        string big1 = Mod(from + "/one.lustre", "one", "one"), small1 = Small(big1, from + "/one update.lustre", "one");
        var done = Choose(take, small1, big1);
        Expect(take.Problem == null && done.SequenceEqual(new[] { "one", "one" }) && File.Exists(PackUpdate.Place(DataPlaces.DataFile("one"))), "a small file before its big one: " + string.Join(",", done) + " " + take.Problem);
        // and alone it is told, once
        string big2 = Mod(from + "/two.lustre", "two", "two"), small2 = Small(big2, from + "/two update.lustre", "two"), big3 = Mod(from + "/three.lustre", "three", "three");
        done = Choose(take, small2, big3);
        Expect(done.SequenceEqual(new[] { "three" }) && take.Problem != null && take.Problem.Split('\n').Length == 1 && take.Problem.Contains("two"), "a small file without its big one: " + take.Problem);
        // more than one waits for its turn
        PcFilePicker.Next = new PcFilePicker.Request { Done = true, Path = big2 };
        take.Pick(); take.Look();
        Expect(take.Picking == null && take.Moving == null && take.Busy && !take.Idle, "a chosen file that waits");
        for (int i = 0; i < 2000 && take.Busy; i++) { take.Look(); System.Threading.Thread.Sleep(2); }
        Expect(take.Problem == null && Content(DataPlaces.DataFile("two")) == "two", "then it is taken");
    }

    static string Game(string path, string content) => Mod(path, null, content, DataPlaces.KindGame, p => { p.SetFact("title", PcData.BrilliantDiamond); });
    static PcPreparedFile Bring(string file) { var j = PcPreparedFile.Move(file); while (!j.Done) System.Threading.Thread.Sleep(2); return j; }

    static void Games(string from)
    {
        string own = DataPlaces.DataFile(PcData.BrilliantDiamond), note = own.Replace(".lustre", ".repair");
        // the first one is not read through (it would be noticed later); one that takes the place of a whole one is
        string first = Game(from + "/first.lustre", "first");
        Expect(Bring(first).Problem == null && Content(own) == "first", "the first game");
        string bad = Game(from + "/bad.lustre", "worse"); Hurt(bad);
        var j = Bring(bad);
        Expect(j.Problem != null && j.Problem.Contains("damaged") && Content(own) == "first" && File.Exists(bad), "a damaged one leaves the whole one: " + j.Problem);
        Expect(Bring(Game(from + "/better.lustre", "better")).Problem == null && Content(own) == "better", "a whole one takes its place");

        // the note about a damaged game: for that file only, until the mending has begun; then until it is through
        Expect(PcBrokenGame.ToRepair(own) == null, "no note");
        PcBrokenGame.Write();
        Expect(PcBrokenGame.ToRepair(own) != null, "a note");
        PcBrokenGame.Begin(own, new List<string> { "a", "b" });
        File.SetLastWriteTimeUtc(own, DateTime.UtcNow.AddHours(1));
        Expect(PcBrokenGame.ToRepair(own)?.SequenceEqual(new[] { "a", "b" }) == true, "begun, and the file is another one now: the names stay");
        Expect(Bring(Game(from + "/again.lustre", "again")).Problem == null && !File.Exists(note) && PcBrokenGame.ToRepair(own) == null, "a new file: the note goes");
        PcBrokenGame.Write();
        File.SetLastWriteTimeUtc(own, DateTime.UtcNow.AddHours(2));
        Expect(PcBrokenGame.ToRepair(own) == null, "a note about another file");
        PcBrokenGame.Repaired(own);
    }

    // a game made by a player with the other DOTween: no small file can make it this one's
    static void Tweens(string from)
    {
        string Made(string name, string with) => Mod(from + "/" + name + ".lustre", null, name, DataPlaces.KindGame, p =>
            { p.SetFact("title", PcData.BrilliantDiamond); p.SetFact("source", DataSource.Of(PcData.Format, 13, true, false)); p.SetFact("dotween", with); });
        string ours = Made("ours", null), other = Made("other", "free");
        foreach (bool brought in new[] { false, true })
        {
            PcPreparedFile.Brought = brought;
            string fine = PcPreparedFile.Check(ours, out _), problem = PcPreparedFile.Check(other, out _);
            Expect(fine == null && problem != null && problem.Contains("another version"), "the other DOTween: " + fine + " / " + problem);
        }
        PcPreparedFile.Brought = false;
    }

    static void Targets()
    {
        string Is() => (PcTarget.Mac ? "mac " : "") + (PcTarget.Ios ? "ios " : "") + (PcTarget.Android ? "android " : "") + (PcTarget.Metal ? "metal " : "") + PcTarget.Platform + (PcTarget.Other ? " other" : "");
        void For(RuntimePlatform here, string to, string what)
        {
            Application.platform = here;
            PcArgs.Given.Clear();
            if (to != null) { PcArgs.Given["--prepare"] = ""; PcArgs.Given["--for"] = to; }
            Expect(Is() == what, "on " + here + " for " + to + ": " + Is());
        }
        For(RuntimePlatform.LinuxPlayer, null, "LinuxPlayer");
        For(RuntimePlatform.OSXPlayer, null, "mac metal OSXPlayer");
        For(RuntimePlatform.OSXPlayer, "mac", "mac metal OSXPlayer");
        For(RuntimePlatform.OSXPlayer, "android", "android Android other");
        For(RuntimePlatform.OSXPlayer, "ios", "ios metal IPhonePlayer other");
        For(RuntimePlatform.WindowsPlayer, "mac", "mac metal OSXPlayer other");
        For(RuntimePlatform.IPhonePlayer, null, "ios metal IPhonePlayer");
        For(RuntimePlatform.LinuxPlayer, "android", "android Android other");
        foreach (string data in new[] { null, "", " " })
        {
            if (data != null) PcArgs.Given["--data"] = data;
            Expect(PcTarget.Problem()?.Contains("--data") == true, "without a folder of its own: \"" + data + "\"");
        }
        PcArgs.Given["--data"] = "x";
        Expect(PcTarget.Problem() == null, "with one");
    }

    static int Main(string[] a)
    {
        string root = a[0], from = root + "/from";
        DataPlaces.Data = root + "/data"; DataPlaces.Mods = root + "/mods"; DataPlaces.Cache = root + "/cache"; PcPaths.UserDir = root + "/app";
        foreach (string d in new[] { DataPlaces.Data, DataPlaces.Mods, DataPlaces.Cache, PcPaths.UserDir, from }) Directory.CreateDirectory(d);
        Taking(from);
        Games(from);
        Tweens(from);
        Targets();
        Console.Write("ok");
        return 0;
    }
}
