// Lustre's data files (Player/Converter/PackFile.cs, PackFiles.cs), driven from outside Unity by tools/tests/test_data_files.py.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using System.Threading.Tasks; using PcConvert;
static class PackChecks
{
    static int failed;
    static void Check(bool ok, string what) { if (!ok) { failed++; Console.WriteLine("FAILED " + what); } }
    static byte[] Data(int seed, int n) { var b = new byte[n]; new Random(seed).NextBytes(b); return b; }
    static byte[] Bundle(int seed, int n) { var b = Data(seed, n); Encoding.ASCII.GetBytes("UnityFS\0").CopyTo(b, 0); return b; }

    static int Main(string[] a)
    {
        if (a[0] == "dump") { using var p = PackFile.Read(a[1]); foreach (var e in p.Entries.OrderBy(x => x.Path, StringComparer.Ordinal)) Console.WriteLine(e.Path + " " + e.Length + " " + e.Offset % (e.Path.EndsWith("bundle") ? 4096 : 16)); foreach (var f in p.Facts) Console.WriteLine(f.Key + "=" + f.Value); return p.Verify().Count; }
        if (a[0] == "add") { using var p = PackFile.Write(a[1]); p.Put(a[2], Encoding.UTF8.GetBytes(a[3])); p.SetFact("by", "C#"); p.Commit(); return 0; }
        if (a[0] == "disk") { Console.WriteLine(DataDisk.Problem(a[1], long.Parse(a[2])) ?? "fits"); return 0; }
        if (a[0] == "writer") { if (a.Length > 3) EndsItself(int.Parse(a[3])); return Writer(a[1], int.Parse(a[2])); }
        if (a[0] == "laid") return Laid(a[1]);
        if (a[0] == "match") { Console.WriteLine(PackUpdate.Matches(a[1], a[2])); return 0; }
        if (a[0] == "remember") { PackUpdate.Remember(a[1], a[2]); return 0; }
        if (a[0] == "make") { Console.WriteLine(PackUpdate.Make(a[1], a[2]) ? "small" : "both"); return 0; }
        if (a[0] == "lister") return Lister(a[1]);
        if (a[0] == "listed") return Listed(a[1]);
        if (a[0] == "pairs") return Pairs(a[1], int.Parse(a[2]));
        if (a[0] == "paired") return Paired(a[1]);
        if (a[0] == "tear") return Tear(a[1], int.Parse(a[2]));
        if (a[0] == "after") return After(a[1], a[2]);
        if (a[0] == "window") return Window(a[1]);
        if (a[0] == "windows") return Windows(a[1]);
        string dir = a[1];
        Basics(Path.Combine(dir, "a.lustre")); Together(Path.Combine(dir, "b.lustre")); Again(Path.Combine(dir, "c.lustre")); Stopped(Path.Combine(dir, "d.lustre")); TwoRuns(Path.Combine(dir, "t.lustre")); Damage(Path.Combine(dir, "e.lustre")); OneWriter(Path.Combine(dir, "w.lustre")); LateSounds(Path.Combine(dir, "l.lustre")); Paths(dir); Sounds(Path.Combine(dir, "s.lustre")); Missing(Path.Combine(dir, "m.lustre")); Held(Path.Combine(dir, "held")); EveryStop(Path.Combine(dir, "stops")); Locks(Path.Combine(dir, "locks")); Disk(dir);
        Mend(Path.Combine(dir, "mend"));
        Waiting(Path.Combine(dir, "waiting"));
        Console.WriteLine(failed == 0 ? "OK" : failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    // ---- "Make it again": what is damaged in a prepared game and the small file beside it, and what is left for the preparation to make
    // converted bundles that wait for their clips: the next run takes the whole ones of its own making, and no other
    static void Waiting(string dir)
    {
        DataPlaces.Cache = dir;
        byte[] Data(byte n) { var d = new byte[5000]; Array.Fill(d, n); return d; }
        KeptBundles Run(string identity = "a") => new KeptBundles(identity);
        string Left(KeptBundles k) => string.Join(" ", k.Left().Keys.OrderBy(x => x, StringComparer.Ordinal));
        string folder = Path.Combine(dir, KeptBundles.Folder);

        var first = Run();
        string one = first.Put("maps/one", 11, 3, true, Data(1)), two = first.Put("maps/two", 22, 1, false, Data(2)), three = first.Put("three", 33, 1, false, Data(3));
        File.WriteAllBytes(one + ".here", Data(9));                                       // (the copy for this system)
        KeptBundles.Remove(three);
        var next = Run();
        var left = next.Left();
        Check(Left(next) == "maps/one maps/two" && left["maps/one"].Clips == 3 && left["maps/one"].Shaders && !left["maps/two"].Shaders, "what waits: " + Left(next));
        Check(Directory.GetFiles(folder).Length == 4, "nothing else stays in the folder");
        Check(next.Take(left["maps/one"], 11, out var data) && data.SequenceEqual(Data(1)) && File.Exists(one), "a whole one is taken and stays");

        Check(!next.Take(left["maps/two"], 23, out _) && !File.Exists(two), "of another file of the game: deleted");
        Check(!Run("b").Take(left["maps/one"], 11, out _) && !File.Exists(one) && Left(next) == "", "of another build: deleted");

        one = next.Put("maps/one", 11, 3, false, Data(1));
        using (var f = File.OpenWrite(one)) f.SetLength(4000);
        Check(!next.Take(next.Left()["maps/one"], 11, out _), "one cut off is not taken");
        one = next.Put("maps/one", 11, 3, false, Data(1));
        File.WriteAllBytes(one, Data(4));                                                 // (stopped before its note was written again)
        Check(!next.Take(next.Left()["maps/one"], 11, out _), "one under the note of an earlier one is not taken");
        one = next.Put("maps/one", 11, 3, false, Data(1));
        File.WriteAllText(one + ".note", "x");
        Check(Left(next) == "" && !File.Exists(one), "one with a broken note is deleted");

        one = Run(null).Put("maps/one", 11, 3, false, Data(1));
        Check(File.Exists(one) && Left(Run(null)) == "" && !File.Exists(one), "without a build nothing is taken over");
    }

    static void Mend(string dir)
    {
        Directory.CreateDirectory(dir);
        string game = Path.Combine(dir, "Brilliant Diamond.lustre");
        const int Large = 5_000_000;
        const string Sound = "Audio/GeneratedSoundBanks/Windows/7.wem";
        byte[] Original(string path) => path == Sound ? Data(7, 5_000) : null;
        using (var p = PackFile.Write(game))
        {
            p.Put(Sound, Data(7, 5_000));
            for (int i = 0; i < 20; i++) p.Put("AssetAssistant/b" + i, Bundle(i, 40_000));
            p.Put("AssetAssistant/large", Bundle(99, Large));
            p.Put("AssetAssistant/old", Bundle(98, 40_000));
            p.Put("empty", new byte[0]);
            foreach (string n in new[] { "Assembly-CSharp.dll", "DebugLog.dll", "graft.txt" }) p.Put("code/" + n, Data(n.Length, 3_000));
            p.SetFact(DataPlaces.Kind, DataPlaces.KindGame); p.SetFact(DataPlaces.Ready, "1"); p.SetFact(PackUpdate.Made, "2026-01-01T00:00:00Z"); p.SetFact("shaders", "one");
            p.Commit();
        }
        void Hurt(string file, string path, long at)
        {
            long place;
            using (var p = PackFile.Read(file)) { p.TryGet(path, out var e); place = e.Offset + at; }
            using var f = File.OpenHandle(file, FileMode.Open, FileAccess.ReadWrite);
            var b = new byte[1]; RandomAccess.Read(f, b, place); b[0] ^= 1; RandomAccess.Write(f, b, place);
        }
        PackMend Look(double[] share = null) => PackMend.Look(game, Original, s => { if (share != null) { Check(s >= share[0] && s <= 1, "the check only goes forward"); share[0] = s; } }, () => false);
        string Is(PackMend m) => string.Join(" ", m.Damaged.OrderBy(x => x, StringComparer.Ordinal));
        byte[] was = File.ReadAllBytes(game);
        var shown = new double[1];
        var whole = Look(shown);
        Check(whole.Damaged.Count == 0 && !whole.TooMuch && whole.Count == 27 && shown[0] == 1 && whole.Has("assetassistant/B3") && !whole.Has("AssetAssistant/b20"), "a whole game");
        Check(was.AsSpan().SequenceEqual(File.ReadAllBytes(game)) && Directory.GetFiles(dir).Length == 1, "looking changes nothing");
        int asked = 0;
        Check(PackMend.Look(game, Original, null, () => ++asked > 12) == null, "stopped in between");

        Hurt(game, "AssetAssistant/large", Large - 1); Hurt(game, "AssetAssistant/b7", 20_000); Hurt(game, "code/DebugLog.dll", 5);
        var m = Look();
        Check(Is(m) == "AssetAssistant/b7 AssetAssistant/large code/DebugLog.dll" && m.DamagedBytes == Large + 43_000 && m.TooMuch, "one byte in three entries: " + Is(m));
        using (var p = PackFile.Write(game)) { p.Put("AssetAssistant/large", Bundle(99, Large)); p.Commit(); }
        m = Look();
        Check(Is(m) == "AssetAssistant/b7 code/DebugLog.dll" && !m.TooMuch, "two");
        // (a small file beside it, one of its entries damaged)
        string small = PackUpdate.Place(game);
        using (var big = PackFile.Read(game)) using (var u = PackFile.Write(small))
        {
            u.Put("AssetAssistant/b1", Bundle(101, 41_000)); u.Put("AssetAssistant/b2", Bundle(102, 41_000)); u.Put("AssetAssistant/new", Bundle(103, 41_000)); u.Put("AssetAssistant/b7", Bundle(107, 41_000)); u.Put("AssetAssistant/b5", Bundle(5, 40_000));
            u.SetFact(DataPlaces.Kind, PackUpdate.Kind); u.SetFact(DataPlaces.Ready, "1"); u.SetFact(PackUpdate.Made, "2026-02-01T00:00:00Z"); u.SetFact("shaders", "two"); u.SetFact(PackUpdate.Without, "AssetAssistant/old");
            u.SetFact(PackUpdate.Base, PackUpdate.BaseOf(big, u));
            u.Commit();
        }
        Hurt(small, "AssetAssistant/b2", 40_000);
        Hurt(game, Sound, 4_999);
        Hurt(game, "AssetAssistant/b5", 30_000);                             // (the small file has the same one: the big file's is not looked at)
        Check(PackMend.Look(game, x => x == Sound ? Data(8, 5_000) : null, null, () => false).SoundLost == Sound && PackMend.Look(game, x => null, null, () => false).SoundLost == Sound, "a sound the copy has not, or another one");
        m = Look();
        Check(m.SoundLost == null, "a sound the copy has");
        long soundAt; using (var p = PackFile.Read(game)) { p.TryGet(Sound, out var e); soundAt = e.Offset; }
        Check(Is(m) == "AssetAssistant/b2 " + Sound + " code/DebugLog.dll" && m.Has("AssetAssistant/new") && !m.Has("AssetAssistant/old"), "with the small file: " + Is(m));
        using (var p = PackFile.Write(game)) { m.Prepare(p, new[] { "AssetAssistant/b9" }, Original); p.Commit(); }
        using (var p = PackFile.Read(game))
        {
            bool Same(string path, byte[] data) => p.TryGet(path, out var e) && p.Bytes(e).AsSpan().SequenceEqual(data);
            Check(p.Verify().Count == 0 && Same("AssetAssistant/b1", Bundle(101, 41_000)) && Same("AssetAssistant/b7", Bundle(107, 41_000)) && Same("AssetAssistant/new", Bundle(103, 41_000)) && Same("AssetAssistant/b3", Bundle(3, 40_000)) && Same("AssetAssistant/b5", Bundle(5, 40_000)), "what is whole stays, and what the small file brought is in the game");
            Check(Same(Sound, Data(7, 5_000)) && p.TryGet(Sound, out var s) && s.Offset == soundAt, "the sound is whole again, in its old place");
            Check(new[] { "AssetAssistant/b2", "AssetAssistant/b9", "AssetAssistant/old", "code/Assembly-CSharp.dll", "code/DebugLog.dll", "code/graft.txt" }.All(x => !p.TryGet(x, out _)), "what is to be made again is out, the code all of it");
            Check(p.Fact("shaders") == "two" && p.Fact(DataPlaces.Kind) == DataPlaces.KindGame && p.Fact(PackUpdate.Made) == "2026-01-01T00:00:00Z" && p.Fact(PackUpdate.Base) == null && p.Fact(PackUpdate.Without) == null, "the small file's facts, but not those about itself");
        }
    }

    // ---- a game file with the small one beside it, as the game sees it
    static int Laid(string game)
    {
        DataPlaces.Problem = (f, why) => Console.WriteLine("! " + why);
        foreach (var f in PackFolders.GetFiles(game, "*", SearchOption.AllDirectories))
        {
            using var r = PackFiles.OpenText(f);
            string text = PackFiles.ReadAllText(f);
            Check(r.ReadToEnd() == text && PackFiles.Length(f) == PackFiles.ReadAllBytes(f).Length && PackFiles.Exists(f.ToUpperInvariant().Replace(game.ToUpperInvariant(), game)), "the ways to read " + f);
            Check(PackFiles.Locate(f, out var file, out long at, out long n) && Encoding.UTF8.GetString(File.ReadAllBytes(file), (int)at, (int)n) == text, "the place of " + f);
            Console.WriteLine(f.Substring(game.Length + 1) + "=" + text + (file == game ? "" : " (small)"));
        }
        Console.WriteLine("shaders " + DataPlaces.Fact(game, "shaders") + ", kind " + DataPlaces.Fact(game, "kind"));
        Console.WriteLine("folders " + string.Join(" ", PackFolders.GetDirectories(game).Select(Path.GetFileName)) + "; sounds " + Path.GetFileName(SoundPackage.For(game)));
        return failed;
    }

    // ---- imports that take their place, with Windows' rule on (HeldFiles.Strict): what Unity or Wwise has open is not touched
    static string Kind(string place) => PackFiles.Exists(place + "/what") ? PackFiles.ReadAllText(place + "/what") : "?";
    static string[] Here() => DataPlaces.Files(DataPlaces.KindMod).Concat(DataPlaces.ModFolders()).Select(f => Kind(f)).ToArray();
    static string Finished(string what, bool folder)
    {
        string work = Path.Combine(DataPlaces.Work("importing"), what + (folder ? "" : PackFile.Extension));
        if (folder) { Directory.CreateDirectory(work); File.WriteAllText(work + "/what", what); File.WriteAllText(work + "/more", what); }
        else { using var p = PackFile.Write(work); p.Put("what", Encoding.UTF8.GetBytes(what)); p.SetFact(DataPlaces.Kind, DataPlaces.KindMod); p.SetFact(DataPlaces.Ready, "1"); p.Commit(); }
        return work;
    }
    static void Places(string dir) { DataPlaces.Data = dir + "/data"; DataPlaces.Mods = dir + "/mods"; DataPlaces.Cache = dir + "/cache"; foreach (var d in new[] { DataPlaces.Data, DataPlaces.Mods }) Directory.CreateDirectory(d); }
    static void Start() { DataUse.End(); HeldFiles.Forget(); foreach (var f in Directory.GetFiles(DataPlaces.Data)) PackFiles.Close(f); DataUse.Begin(DataPlaces.Data, DataPlaces.Data, DataPlaces.Mods); }
    static int Lying(string place) => Directory.GetFileSystemEntries(Path.GetDirectoryName(place)).Count(f => Path.GetFileName(f) != ".locks");
    static void Open(string place) => HeldFiles.Opened(File.Exists(place) ? place : place + "/what", "Unity");

    // no title takes the place of another one: "X.next" is a newer "X" that waits (InPlace)
    static void Titles()
    {
        foreach (var (title, name) in new[] { ("Brilliant Diamond.next", "Brilliant Diamond-next"), ("shining pearl.NEXT2", "shining pearl-NEXT2"), ("National Dex update.next", "National Dex update-next"), ("A.next.next", "A.next-next"),
                                               ("Maps.next.lustre", "Maps-next.lustre"), ("What.next1", "What.next1"), ("Next", "Next"), ("v1.2", "v1.2"), ("Maps.nextgen", "Maps.nextgen") })
        {
            Check(DataPlaces.PlaceName(title) == name && DataPlaces.PlaceName(name) == name, title + " is " + DataPlaces.PlaceName(title));
            foreach (string place in new[] { DataPlaces.ModFile("x", title), DataPlaces.DataFile(title), Path.Combine(DataPlaces.Mods, DataPlaces.PlaceName(title)) })
                Check(InPlace.Place(place, out int n) == Path.GetFullPath(place) && n == 0, place + " is a place of its own");
        }
        Check(DataPlaces.ModFile("x", "Brilliant Diamond") == DataPlaces.DataFile("Brilliant Diamond (mod)") && DataPlaces.FileName("A.next") == "A.next", "Lustre's own names, and those of save folders");
    }

    static void Held(string root)
    {
        HeldFiles.Strict = true;
        foreach (bool folder in new[] { false, true })
        {
            string dir = root + (folder ? "/folders" : "/files"), n = folder ? " (a folder)" : ""; Places(dir); Start(); Titles();
            string place = folder ? DataPlaces.Mods + "/A mod" : DataPlaces.DataFile("A mod");
            Check(InPlace.Put(Finished("one", folder), place) && Here().SequenceEqual(new[] { "one" }) && Lying(place) == 1, "the first import is in place at once" + n);
            Check(InPlace.Put(Finished("two", folder), place) && Here().SequenceEqual(new[] { "two" }) && Lying(place) == 1, "a second one too when nobody has the first open" + n);
            Open(place); bool refused = false; try { if (folder) PackFolders.Move(place, place + "x"); else PackFiles.Delete(place); } catch (IOException) { refused = true; }
            Check(refused || folder, "Windows' rule holds in the test"); if (folder && Directory.Exists(place + "x")) Directory.Move(place + "x", place);
            Check(!InPlace.Put(Finished("three", folder), place) && Here().SequenceEqual(new[] { "three" }) && Kind(place) == "two", "over an open one: installed, and the open one untouched" + n);
            Check(!InPlace.Put(Finished("four", folder), place) && Here().SequenceEqual(new[] { "four" }) && Kind(place) == "two", "and once more" + n);
            Start(); Check(Here().SequenceEqual(new[] { "four" }) && Kind(place) == "four" && Lying(place) == 1, "in place at the next start, the others gone" + n);
            Open(place); Check(!InPlace.Delete(DataPlaces.ModRoots().FirstOrDefault() ?? place) && Here().Length == 0 && Kind(place) == "four", "an open one deleted: off the list" + n);
            Check(!InPlace.Put(Finished("five", folder), place) && Here().SequenceEqual(new[] { "five" }), "and put back in the meantime" + n);
            Start(); Check(Here().SequenceEqual(new[] { "five" }) && Kind(place) == "five" && Lying(place) == 1, "is there at the next start" + n);
            Open(place); InPlace.Put(Finished("six", folder), place); InPlace.Delete(folder ? DataPlaces.ModFolders()[0] : DataPlaces.Files()[0]); Check(Here().Length == 0, "one that waits deleted" + n);
            Start(); Check(Here().Length == 0 && Lying(place) == 0, "nothing is left of it" + n);
            Check(InPlace.Put(Finished("seven", folder), place) && InPlace.Delete(place) && Here().Length == 0 && Lying(place) == 0, "deleted at once when nobody has it open" + n);
        }
        Places(root + "/twice"); Start(); DataUse.Begin(DataPlaces.Data, DataPlaces.Data, DataPlaces.Mods); Check(DataUse.Alone(() => { }), "a window that asks twice is one window");
        Places(root + "/coming"); Start(); string at = DataPlaces.DataFile("A mod");
        File.Move(Finished("whole", false), at + ".coming"); Start(); Check(Here().SequenceEqual(new[] { "whole" }) && Lying(at) == 1, "a whole file that was coming is taken over");
        string half = Finished("half", false); using (var f = new FileStream(half, FileMode.Open)) f.SetLength(f.Length - 20); File.Move(half, at + ".coming"); Start();
        Check(Here().SequenceEqual(new[] { "whole" }) && Lying(at) == 1, "half a one goes, and what was there stays");
        // a folder from another disk: no rename does that (Linux: a real one; elsewhere the rename is made to fail). Copied, and half a one goes
        string folderAt = DataPlaces.Mods + "/Far", far = Finished("far", true), shm = "/dev/shm/lustre test " + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(far + "/deep/er"); File.WriteAllText(far + "/deep/er/file", "x");
        if (Directory.Exists("/dev/shm")) { foreach (var d in Directory.GetDirectories(far, "*", SearchOption.AllDirectories).Prepend(far)) Directory.CreateDirectory(shm + d.Substring(far.Length)); foreach (var f in Directory.GetFiles(far, "*", SearchOption.AllDirectories)) File.Copy(f, shm + f.Substring(far.Length)); Directory.Delete(far, true); far = shm; }
        else InPlace.FolderRename = (from, to) => { if (Path.GetDirectoryName(from) != Path.GetDirectoryName(to)) throw new IOException("not on one disk"); Directory.Move(from, to); };
        try { Check(InPlace.Put(far, folderAt) && Here().Contains("far") && File.ReadAllText(folderAt + "/deep/er/file") == "x" && !Directory.Exists(far), "a mod folder from another disk is copied"); }
        catch (IOException x) { Check(false, "a mod folder from another disk is copied: " + x.Message); if (Directory.Exists(shm)) Directory.Delete(shm, true); }
        InPlace.FolderRename = Directory.Move;
        Directory.CreateDirectory(folderAt + ".coming/deep"); Start(); Check(!Directory.Exists(folderAt + ".coming") && DataPlaces.ModFolders().Count == 1, "half a copied folder goes");
        foreach (var f in DataPlaces.ModFolders()) Directory.Delete(f, true);
        foreach (var (title, name) in new[] { ("CON", "CON-"), ("nul", "nul-"), ("Com1.x", "Com1-.x"), ("LPT²", "LPT²-"), ("Console", "Console"), ("COM10", "COM10"), ("A: b?", "A- b-") }) Check(DataPlaces.FileName(title) == name, title + " is " + DataPlaces.FileName(title));
        // the last commit of a run fails (here: the file is gone under it): the data file is closed all the same
        string failing = root + "/failing.lustre"; var open = PackFiles.MountForWriting(failing); open.Put("x", Data(1, 10)); open.Dispose(); bool thrown = false;
        using (var l = SetupLock.TryTake(root + "/a run", out _)) try { PackFiles.Finish(l, failing); } catch (Exception) { thrown = true; }
        Check(thrown && PackFiles.Mount(failing) != open, "a data file is closed when its last commit fails, and the failure is told"); PackFiles.Close(failing);
        // an empty file behind what was given back to the disk: the file still opens
        string shrunk = root + "/shrunk.lustre";
        using (var p = PackFile.Write(shrunk)) { p.Put("large", new byte[50000]); p.Put("empty", new byte[0]); p.Commit(); p.Remove("large"); p.Commit(); p.SetFact("x", "y"); p.Commit(); }
        try { using var p = PackFile.Read(shrunk); Check(p.TryGet("empty", out var e) && p.Bytes(e).Length == 0 && p.Verify().Count == 0, "the empty file is still in it"); }
        catch (InvalidDataException x) { Check(false, "a file with an empty entry opens again: " + x.Message); }
        // sounds of a mod folder: another package for other sounds, and never over one that is open
        string mod = DataPlaces.Mods + "/Songs", bank = mod + "/Audio/GeneratedSoundBanks/Windows/1.wem"; Directory.CreateDirectory(Path.GetDirectoryName(bank)); File.WriteAllBytes(bank, Data(1, 500)); string first = SoundPackage.For(mod);
        File.WriteAllBytes(bank, Data(2, 700)); string second = SoundPackage.For(mod); Check(first != second && File.Exists(first) && File.Exists(second), "Wwise keeps the package it has");
        HeldFiles.Forget(); Check(SoundPackage.For(mod) == second, "made once"); File.WriteAllBytes(bank, Data(3, 900)); HeldFiles.Forget(); SoundPackage.For(mod); Check(Directory.GetFiles(DataPlaces.Work("sounds")).Length == 1, "old packages go");
        // imported again: other sounds of the same length and time
        var time = File.GetLastWriteTimeUtc(bank); File.WriteAllBytes(bank, Data(4, 900)); File.SetLastWriteTimeUtc(bank, time); Directory.CreateDirectory(mod + "/Lustre"); File.WriteAllText(mod + "/Lustre/mod.json", "{ \"order\": 2 }"); HeldFiles.Forget();
        using (var p = PackFile.Read(SoundPackage.For(mod))) Check(p.Entries.Any(e => p.Bytes(e).SequenceEqual(Data(4, 900))), "a mod imported again has its new sounds");
        // two windows that make the same package at once
        Directory.Delete(DataPlaces.Work("sounds"), true); HeldFiles.Forget(); var both = new string[8]; var wrong = new List<string>(); using (var go = new System.Threading.Barrier(8))
        { var ts = Enumerable.Range(0, 8).Select(i => new System.Threading.Thread(() => { go.SignalAndWait(); try { both[i] = SoundPackage.For(mod); } catch (Exception x) { lock (wrong) wrong.Add(x.GetType().Name + " " + x.Message); } })).ToList(); ts.ForEach(t => t.Start()); ts.ForEach(t => t.Join()); }
        Check(wrong.Count == 0 && both.Distinct().Count() == 1 && Directory.GetFiles(DataPlaces.Work("sounds")).Length == 1, "all get the package: " + string.Join(" | ", wrong));
        HeldFiles.Strict = false; HeldFiles.Forget(); DataUse.End(); DataPlaces.Data = DataPlaces.Mods = DataPlaces.Cache = null;
    }

    sealed class Killed : Exception { }
    // stopped before every single change on the disk: what is installed is the old import or the new one, and the next start tidies up
    static void EveryStop(string root)
    {
        int cases = 0;
        foreach (bool folder in new[] { false, true })
            foreach (var what in new[] { "first", "again", "again, open", "deleted", "deleted, open", "deleted, open, put back", "start", "start after deleting", "start after putting back" })
                for (int stop = 0; ; stop++)
                {
                    Places(root + "/" + cases++); Start(); string place = folder ? DataPlaces.Mods + "/A mod" : DataPlaces.DataFile("A mod");
                    if (what != "first") InPlace.Put(Finished("old", folder), place);
                    if (what.Contains("open") || what.StartsWith("start")) Open(place);
                    if (what == "deleted, open, put back" || what.StartsWith("start after")) InPlace.Delete(place);
                    string work = what.StartsWith("start") || what.StartsWith("deleted") && !what.Contains("back") ? null : Finished("new", folder);
                    if (what == "start" || what == "start after putting back") InPlace.Put(Finished("new", folder), place);
                    var before = Here(); int left = stop; bool killed = false; InPlace.Step = () => { if (left-- == 0) throw new Killed(); };
                    try { if (what.StartsWith("start")) Start(); else if (work == null) InPlace.Delete(place); else InPlace.Put(work, place); }
                    catch (Killed) { killed = true; }
                    InPlace.Step = null; string n = " (" + what + ", step " + stop + (folder ? ", folder)" : ")");
                    var after = what.StartsWith("start") ? before : work == null ? new string[0] : new[] { "new" }; var now = Here();
                    Check(now.SequenceEqual(after) || killed && now.SequenceEqual(before), "old or new, not " + string.Join("+", now) + n);
                    Start(); var then = Here(); Check(then.SequenceEqual(now) || then.SequenceEqual(after), "the same after the next start, not " + string.Join("+", then) + n);
                    Check(Lying(place) == then.Length && (then.Length == 0 || Kind(place) == then[0]), "tidy" + n);
                    if (!killed) break;
                }
        Check(cases > 60, "stops tried: " + cases); DataUse.End(); DataPlaces.Data = DataPlaces.Mods = DataPlaces.Cache = null;
    }

    // one lock for one data folder, whoever asks and however it is written
    static void Locks(string root)
    {
        bool Free(string what) { bool got = false; var t = new System.Threading.Thread(() => { using var l = SetupLock.TryTake(what, out _); got = l != null; }); t.Start(); t.Join(); return got; }
        Places(root + "/one"); string data = DataPlaces.Data, game = DataPlaces.DataFile("A game");
        using (var held = SetupLock.TryTake(data, out _))
        {
            Check(held != null && !Free(data) && !Free(game), "a preparation (the folder) keeps an import (the game's file in it) out");
            DataPlaces.Cache = root + "/two/cache"; Check(!Free(data) && !Free(game), "also one of another copy of Lustre that uses this folder");
            Check(Free(root + "/two/player"), "another folder has a lock of its own");
        }
        using (SetupLock.TryTake(game, out _)) Check(!Free(data), "and the other way round");
        Check(Free(data), "free again");
        string Lock(string folder) => SetupLock.LockFolder(folder, out string mark) + "/" + mark; bool was = SetupLock.CaseMatters;
        SetupLock.CaseMatters = false; Check(Lock(root + "/Saves") == Lock(root + "/saves") && Lock(root + "/one/DATA") == Lock(data), "upper and lower case are one folder on Windows");
        SetupLock.CaseMatters = true; Check(Lock(root + "/Saves") != Lock(root + "/saves"), "and two on Linux"); SetupLock.CaseMatters = was;
        // another window changes the data for longer than a start waits: this one is told, and not let in uncounted
        Start(); DataUse.End(); DataUse.Patience = 200;
        using (File.Open(data + "/.locks/changing.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(!DataUse.Begin(data, data), "a start that is not counted says so");
        DataUse.Patience = 30000; Check(DataUse.Begin(data, data) && DataUse.Alone(() => { }), "and the next one is let in");
        DataUse.End(); DataPlaces.Data = DataPlaces.Mods = DataPlaces.Cache = null;
    }

    // two windows on one folder: "window" is the other one; it plays until its input ends
    static int Window(string dir) { Places(dir); Start(); Console.WriteLine("open " + string.Join("+", Here())); Console.Out.Flush(); Console.In.ReadLine(); Console.WriteLine("still " + string.Join("+", DataPlaces.Files().Select(Kind))); return 0; }
    static int Windows(string dir)
    {
        Places(dir); Start(); string place = DataPlaces.DataFile("A mod"); bool alone = DataUse.Alone(() => { });
        Console.WriteLine((alone ? "alone " : "beside ") + (InPlace.Put(Finished("new", false), place) ? "in place " : "waits ") + string.Join("+", Here()) + " " + Kind(place)); return failed;
    }

    static void Disk(string dir)
    {
        string linux = DataSource.Of(9, 24, false, true), withAstc = DataSource.Of(9, 24, true, true), phone = DataSource.Of(9, 13, true, false);
        Check(linux == "format 9, platform 24, rgba" && phone == "format 9, platform 13, astc, etc2", "the source as it stands in finished files");
        Check(DataSource.OtherSystem(linux, 24) == null && DataSource.OtherSystem(linux, 19) == "Linux" && DataSource.OtherSystem(DataSource.Of(9, 2, false, true), 24) == "a Mac", "a file of another system");
        Check(!DataSource.ForAnotherCard(linux, false, true) && !DataSource.ForAnotherCard(linux, true, true) && !DataSource.ForAnotherCard(withAstc, true, true), "textures this card shows");
        string iphone = DataSource.Of(1, 9, true, false);
        Check(!DataSource.ForAnotherCard(iphone, true, true, true) && !DataSource.ForAnotherCard(iphone, true, false, true) && DataSource.ForAnotherCard(iphone, true, true), "a phone's file on a phone whose card also has BC");
        Check(DataSource.ForAnotherCard(withAstc, false, true) && DataSource.ForAnotherCard(DataSource.Of(9, 24, false, false), false, true) && DataSource.ForAnotherCard(linux, false, false), "and those it does not");
        foreach (var name in new[] { "FAT32", "fat", "msdos", "vfat" }) Check(DataDisk.Small(name), name + " holds no file over 4 GB");
        foreach (var name in new[] { "exFAT", "exfat", "NTFS", "ntfs3", "ext4", "btrfs", "apfs", "fuseblk", null }) Check(!DataDisk.Small(name), name + " does");
        Check(DataDisk.Problem(Path.Combine(dir, "not", "there", "yet"), 1) == null, "a folder that is made later");
        // (measured imports of all Pokémon: the games by slot, and the finished file in GB)
        foreach (var (slots, gb) in new[] { ("1", 8.77), ("2", 6.68), ("3", 0.72), ("4", 2.78), ("5", 0.24), ("6", 1.32), ("7", 0.97), ("8", 0.66), ("9", 0.66), ("123456", 14.01), ("123456789", 13.89) })
        {
            var games = new string[10];
            foreach (char slot in slots) games[slot - '0'] = "a game";
            double asked = DataDisk.NationalDex(games) / 1e9;
            Check(asked >= gb && asked <= gb * 1.12, "the room asked for a National Dex from the games " + slots + ": " + asked + " GB, it needs " + gb);
        }
        string full = DataDisk.Problem(dir, long.MaxValue); Check(full != null && full.Contains("GB are free"), "too little room is said");
    }

    static void Basics(string f)
    {
        using (var p = PackFile.Write(f))
        {
            p.Put("AssetAssistant/Dpr/shaders", Bundle(1, 10000)); p.Put("empty", new byte[0]); p.Put("Lustre\\data.json", Encoding.UTF8.GetBytes("{}")); p.SetFact("game", "Pokemon Brilliant Diamond"); p.Commit();
            Check(p.TryGet("assetassistant/DPR/Shaders", out var e) && e.Offset % 4096 == 0 && e.Path == "AssetAssistant/Dpr/shaders", "any case, bundle on 4 KB");
        }
        using var r = PackFile.Read(f);
        Check(r.Count == 3 && r.Fact("game") == "Pokemon Brilliant Diamond", "contents after reopening");
        r.TryGet("AssetAssistant/Dpr/shaders", out var x); Check(r.Bytes(x).SequenceEqual(Bundle(1, 10000)), "the same bytes");
        r.TryGet("empty", out x); Check(r.Bytes(x).Length == 0, "an empty entry");
        r.TryGet("AssetAssistant/Dpr/shaders", out x); using var s = r.Open(x); s.Position = 9000; var tail = new byte[5000]; int n = 0, m; while ((m = s.Read(tail, n, tail.Length - n)) > 0) n += m; Check(n == 1000 && tail.Take(1000).SequenceEqual(Bundle(1, 10000).Skip(9000)), "a stream ends with its entry");
        Check(r.Verify().Count == 0, "verify");
        bool refused = false; try { r.Put("x", new byte[1]); } catch (InvalidOperationException) { refused = true; } Check(refused, "no writing into a file opened for reading");
        foreach (var bad in new[] { "../x", "a/../b", "", "." }) { bool no = false; try { PackFile.Clean(bad); } catch (ArgumentException) { no = true; } Check(no, "refuses the path '" + bad + "'"); }
        Check(PackFile.Is(f) && !PackFile.Is(typeof(PackChecks).Assembly.Location), "knows its own files");
    }

    // sounds that come after everything else, or become sounds by a new path
    static void LateSounds(string f)
    {
        const string Sound = "Audio/GeneratedSoundBanks/Windows/";
        using (var p = PackFile.Write(f))
        {
            p.KeepRoomForSounds(300000);
            p.Put("models", Data(1, 500000)); p.Put("odd", Data(2, 33)); p.Put("x/late.bnk", Data(3, 1001)); p.Commit();
            p.Put("small", Data(4, 100)); p.Put(Sound + "first.bnk", Data(5, 70001)); p.Rename("x/late.bnk", Sound + "late.bnk"); p.Rename("odd", "even"); p.Commit();
        }
        using var r = PackFile.Read(f); PackEntry At(string n) { r.TryGet(n, out var e); return e; }
        Check(r.Count == 5 && r.Verify().Count == 0 && !r.TryGet("x/late.bnk", out _) && !r.TryGet("odd", out _), "late sounds: contents");
        Check(new[] { "first.bnk", "late.bnk" }.All(n => At(Sound + n).Offset % 64 == 0 && At(Sound + n).Offset < 600000) && r.Bytes(At(Sound + "late.bnk")).SequenceEqual(Data(3, 1001)), "late sounds lie in their room, on 64 bytes");
        Check(new[] { "models", "small", "even" }.All(n => At(n).Offset >= 264 * 1024 + 300000), "other data stays out of it");
    }

    // many threads put while another commits all the time
    static void Together(string f)
    {
        using (var p = PackFile.Write(f))
        {
            bool done = false; var commits = Task.Run(() => { while (!done) p.Commit(); });
            Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => p.Put("d" + i % 50 + "/" + i, Data(i, 100 + i * 7 % 30000)));
            Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => { if (i % 3 == 0) p.Put("d" + i % 50 + "/" + i, Data(-i - 1, 50 + i * 13 % 40000)); });
            done = true; commits.Wait(); p.Commit();
        }
        using var r = PackFile.Read(f); Check(r.Count == 2000 && r.Verify().Count == 0, "2,000 entries by 8 threads, commits in between");
        bool same = true; for (int i = 0; i < 2000; i++) { r.TryGet("d" + i % 50 + "/" + i, out var e); same &= r.Bytes(e).SequenceEqual(i % 3 == 0 ? Data(-i - 1, 50 + i * 13 % 40000) : Data(i, 100 + i * 7 % 30000)); } Check(same, "every entry its last data");
        var at = r.Entries.OrderBy(e => e.Offset).ToList(); Check(at.Zip(at.Skip(1), (x, y) => x.Offset + x.Length <= y.Offset).All(o => o), "no two entries overlap");
    }

    // an update needs no more room than it brings, and replacing the same again and again does not grow the file
    static void Again(string f)
    {
        long first;
        using (var p = PackFile.Write(f)) { for (int i = 0; i < 100; i++) p.Put("e" + i, Data(i, 200000)); p.Commit(); }
        first = new FileInfo(f).Length;
        for (int round = 0; round < 12; round++) using (var p = PackFile.Write(f)) { for (int i = 0; i < 10; i++) p.Put("e" + i, Data(1000 + round * 10 + i, 200000)); p.Commit(); }
        Check(new FileInfo(f).Length < first + 3 * 10 * 210000, "twelve updates of a tenth reuse their room (" + first + " -> " + new FileInfo(f).Length + ")");
        using (var p = PackFile.Write(f)) { for (int i = 10; i < 100; i++) p.Remove("e" + i); p.Commit(); }
        using (var p = PackFile.Write(f)) { p.SetFact("a", "b"); p.Commit(); Check(p.Count == 10 && p.Verify().Count == 0, "removed entries are gone, the rest is whole"); }
    }

    // two preparations of one folder in one game: the second is refused, and its end leaves the first one's file open and writable
    static void TwoRuns(string f)
    {
        string folder = Path.GetDirectoryName(f);
        using var held = SetupLock.TryTake(folder, out _);
        PackFiles.MountForWriting(f).Put("a", Data(1, 5000));
        IDisposable second = held; string busy = null;
        var other = new System.Threading.Thread(() => { second = SetupLock.TryTake(folder, out busy); PackFiles.Finish(second, f); }); other.Start(); other.Join();
        Check(held != null && second == null && busy != null, "the second run is refused");
        Check(PackFiles.Mount(f).Writable, "the first run's file is still open for writing");
        if (PackFiles.Mount(f).Writable) PackFiles.Mount(f).Put("b", Data(2, 5000));
        PackFiles.Finish(held, f);
        var p = PackFiles.Mount(f); Check(!p.Writable && p.Count == 2 && p.Verify().Count == 0, "both files are there after the first run's end"); PackFiles.Close(f);
    }

    // stopped before the Commit: what was finished is there again, a torn last entry is not
    static void Stopped(string f)
    {
        var p = PackFile.Write(f); p.Put("kept", Data(1, 5000)); p.Commit(); for (int i = 0; i < 20; i++) p.Put("late" + i, Data(i, 9000)); p.Dispose();
        using (var r = PackFile.Read(f)) Check(r.Count == 1, "readers see only what was committed");
        using (var s = new FileStream(f, FileMode.Open)) s.SetLength(s.Length - 100);
        using (var w = PackFile.Write(f)) { Check(w.Recovered == 19 && w.Count == 20 && !w.TryGet("late19", out _), "19 of 20 taken over, the torn one not (" + w.Recovered + ")"); w.Put("late19", Data(19, 9000)); w.Commit(); Check(w.Verify().Count == 0, "whole after going on"); }
    }

    // two Lustre windows: one may write, the others only read
    static void OneWriter(string f)
    {
        using (var p = PackFile.Write(f)) { p.Put("a", Data(1, 100)); p.Commit();
            using (var r = PackFile.Read(f)) Check(r.Count == 1, "reading while another writes");
            string said = null; try { using var q = PackFile.Write(f); } catch (IOException e) { said = e.Message; } Check(said != null, "a second writer is refused"); }
        using (var r = PackFile.Read(f)) using (var p = PackFile.Write(f)) Check(p.Count == 1, "writing while another reads");
    }

    static void Damage(string f)
    {
        using (var p = PackFile.Write(f)) { p.Put("a", Data(1, 50000)); p.Put("b", Data(2, 50000)); p.Commit(); }
        long at; using (var r = PackFile.Read(f)) { r.TryGet("b", out var e); at = e.Offset; }
        using (var s = new FileStream(f, FileMode.Open)) { s.Position = at + 10; s.WriteByte(1); s.WriteByte(2); s.WriteByte(3); }
        using (var r = PackFile.Read(f)) Check(r.Verify().SequenceEqual(new[] { "b" }), "a damaged entry is named");
        using (var s = new FileStream(f, FileMode.Open)) s.SetLength(at + 20);
        string said = null; try { using var r = PackFile.Read(f); } catch (InvalidDataException e) { said = e.Message; } Check(said != null && said.Contains("Copy"), "a file cut off by a copy says so: " + said);

        // damaged in itself (made again), or not: whole, unfinished, nothing yet, a newer Lustre's, not to be opened now
        const int slot = 4096; const long room = 256 * 1024;
        Check(PackFile.Damage(f) == said, "cut off: damaged");
        using (var s = new FileStream(f, FileMode.Create)) s.SetLength(0);
        Check(PackFile.Damage(f) == null && PackFile.Damage(f + ".none") == null, "an empty file, or none: nothing yet");
        using (var p = PackFile.Write(f)) { p.Put("a", Data(1, 50000)); p.Commit(); Check(PackFile.Damage(f) == null, "one that is being written, or was not finished"); p.Put("b", Data(2, 50000)); }
        Check(PackFile.Damage(f) == null, "whole");
        var good = File.ReadAllBytes(f);
        long list = Math.Max(BitConverter.ToInt64(good, (int)room + 24), BitConverter.ToInt64(good, (int)room + slot + 24));
        void Changed(string what, bool damaged, Action<byte[]> change) { var b = (byte[])good.Clone(); change(b); File.WriteAllBytes(f, b); Check(PackFile.Damage(f) != null == damaged, what); Check(File.ReadAllBytes(f).SequenceEqual(b), what + ": nothing changed"); }
        void Newer(byte[] b) { for (int i = 0; i < 2; i++) if (b[room + i * slot] != 0) b[room + i * slot + 8]++; }
        Changed("the list of contents", true, b => b[list + 20] ^= 255);
        Changed("no start of a list", true, b => Array.Clear(b, (int)room, 2 * slot));
        Changed("a newer Lustre's", false, Newer);
        Changed("a newer Lustre's with a list it cannot read", false, b => { Newer(b); b[list + 20] ^= 255; });
        File.WriteAllBytes(f, good.AsSpan(0, (int)list + 20).ToArray());
        using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bool busy = false; try { PackFile.Damage(f); } catch (IOException) { busy = true; }
            Check(busy, "damaged or not, somebody has it open: that is told, not damage");
        }
        Check(PackFile.Damage(f) != null && DataPlaces.Aside(Path.Combine("data", "Brilliant Diamond.lustre")) == Path.Combine("data", "Brilliant Diamond.damaged"), "its name while it is made again");
    }

    static void Paths(string dir)
    {
        string f = Path.Combine(dir, "Brilliant Diamond.lustre"), root = f;
        PackFiles.MountForWriting(f);
        PackFiles.WriteAllBytes(root + "/AssetAssistant/Pokemon Database/pm0001", Data(1, 300)); PackFiles.WriteAllText(Path.Combine(root, "Lustre", "mod.json"), "{ \"a\": 1 }"); PackFiles.WriteAllText(root + "/AssetAssistant/Dpr.bin", "x");
        using (var w = new StreamWriter(PackFiles.Create(root + "/Lustre/list.txt"))) { w.WriteLine("one"); w.WriteLine("two"); }
        PackFiles.Mount(f).Commit(); PackFiles.Close(f);
        Check(PackFiles.Exists(root + "//AssetAssistant/pokemon database/PM0001") && !PackFiles.Exists(root + "/AssetAssistant") && !PackFiles.Exists(root + "/nothing"), "Exists");
        Check(PackFiles.ReadAllText(root + "/Lustre/mod.json") == "{ \"a\": 1 }" && PackFiles.ReadAllLines(root + "/Lustre/list.txt").SequenceEqual(new[] { "one", "two" }), "text");
        Check(PackFolders.Exists(root) && PackFolders.Exists(root + "/AssetAssistant") && !PackFolders.Exists(root + "/AssetAssistant/Dpr.bin"), "folders");
        Check(PackFolders.GetDirectories(root + "/AssetAssistant").SequenceEqual(new[] { root + "/AssetAssistant/Pokemon Database" }) && PackFolders.GetDirectories(root).Length == 2, "the folders in a folder");
        Check(PackFolders.GetFiles(root + "/AssetAssistant").SequenceEqual(new[] { root + "/AssetAssistant/Dpr.bin" }) && PackFolders.GetFiles(root, "*", SearchOption.AllDirectories).Length == 4, "the files in a folder");
        Check(PackFiles.Locate(root + "/AssetAssistant/Pokemon Database/pm0001", out var real, out long at, out long n) && real == Path.GetFullPath(f) && at > 0 && n == 300 && File.ReadAllBytes(real).Skip((int)at).Take(300).SequenceEqual(Data(1, 300)), "the place on disk");
        string loose = Path.Combine(dir, "loose"); Directory.CreateDirectory(loose + "/Brilliant Diamond.lustre/Lustre"); File.WriteAllText(loose + "/Brilliant Diamond.lustre/Lustre/mod.json", "loose"); File.WriteAllText(loose + "/Brilliant Diamond.lustre/Lustre/new.txt", "new");
        PackFiles.Loose = loose; Check(PackFiles.ReadAllText(root + "/Lustre/mod.json") == "loose" && PackFolders.GetFiles(root + "/Lustre").Length == 3, "loose files go over the data file"); PackFiles.Loose = null; Check(PackFiles.ReadAllText(root + "/Lustre/mod.json").StartsWith("{"), "and only then");
        File.WriteAllText(dir + "/plain.txt", "p"); Check(PackFiles.ReadAllText(dir + "/plain.txt") == "p" && PackFiles.Length(dir + "/plain.txt") == 1, "ordinary files");
        Directory.CreateDirectory(dir + "/Unpacked.lustre/x"); File.WriteAllText(dir + "/Unpacked.lustre/x/y", "z"); Check(PackFiles.ReadAllText(dir + "/Unpacked.lustre/x/y") == "z" && PackFolders.GetFiles(dir + "/Unpacked.lustre", "*", SearchOption.AllDirectories).Length == 1, "a folder with a data file's name");
        PackFiles.MountForWriting(f); PackFiles.Copy(root + "/Lustre/mod.json", root + "/x/a.json"); PackFiles.Move(root + "/x/a.json", root + "/x/b.json"); PackFiles.AppendAllText(root + "/x/b.json", "!"); Check(PackFiles.ReadAllText(root + "/x/b.json").EndsWith("!") && !PackFiles.Exists(root + "/x/a.json") && PackFolders.GetFiles(root, "*.json", SearchOption.AllDirectories).Length == 2, "copy, move, append, by ending"); PackFolders.Delete(root + "/x", true); Check(!PackFolders.Exists(root + "/x"), "a folder deleted"); PackFiles.Close(f);
        bool missing = false; try { PackFiles.ReadAllBytes(root + "/nothing"); } catch (FileNotFoundException) { missing = true; } Check(missing, "a missing entry is a missing file");
        PackFiles.Close(f);
    }

    // a part that fails twice is left out, and no order of failures goes on for ever
    static void Missing(string f)
    {
        bool Try(params string[] parts) { using var p = PackFile.Write(f); return MissingParts.GoOn(p, parts); }
        Check(!Try("a", "b"), "the first time: once more"); Check(Try("b"), "the second time: without it"); Check(!Try("b", "c"), "another one: once more"); Check(Try("a", "c"), "known ones in turn: without them");
        using (var p = PackFile.Read(f)) Check(MissingParts.WasMissing(p, "a") && !MissingParts.WasMissing(p, "a/b"), "by their whole names");
        Check(MissingParts.Text(new List<string> { "x" }).Contains("without it") && MissingParts.Text(Enumerable.Range(0, 9).Select(i => "x" + i).ToList()).Contains("and 3 more"), "the text");
    }

    static void Sounds(string f)
    {
        using (var p = PackFile.Write(f)) { p.Put("Audio/GeneratedSoundBanks/Mac/Init.bnk", Data(1, 1000)); p.Put("Audio/GeneratedSoundBanks/Mac/77.wem", Data(2, 3000)); p.Put("Audio/GeneratedSoundBanks/Mac/5.wem", Data(3, 100)); p.Commit(); }
        var b = File.ReadAllBytes(f); int U(int at) => BitConverter.ToInt32(b, at);
        Check(Encoding.ASCII.GetString(b, 0, 4) == "AKPK" && U(8) == 1 && U(12) == 4 && U(16) == 24 && U(20) == 44, "Wwise's table: its sizes");
        Check((uint)U(36) == 1355168291u && U(40) == 64 && U(44) == 1000 && b.Skip(U(48) * 64).Take(1000).SequenceEqual(Data(1, 1000)), "the bank by the hash of its name");
        Check(U(56) == 2 && U(60) == 5 && U(80) == 77 && b.Skip(U(92) * 64).Take(3000).SequenceEqual(Data(2, 3000)), "the streams by number, in order");
        b[60] ^= 1; File.WriteAllBytes(f, b); using (var p = PackFile.Write(f)) p.Commit(); Check(BitConverter.ToInt32(File.ReadAllBytes(f), 60) == 5, "a table that does not fit is written again");
    }

    // a game that is being closed (PcPlatform.PcClosing): it ends its own process between two commits, whatever other threads put
    static void EndsItself(int after)
    {
        int committing = 0;
        PackFile.CommitBegins = () => System.Threading.Interlocked.Increment(ref committing);
        PackFile.CommitEnds = () => System.Threading.Interlocked.Decrement(ref committing);
        new System.Threading.Thread(() =>
        {
            System.Threading.Thread.Sleep(after);
            while (System.Threading.Volatile.Read(ref committing) != 0) System.Threading.Thread.Yield();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
    }

    // a writer that is killed from outside: entry "k/<n>" holds data made from its round, printed after the Commit
    static int Writer(string f, int seed)
    {
        var r = new Random(seed); using var p = PackFile.Write(f); int round = int.Parse(p.Fact("round") ?? "0");
        while (true)
        {
            round++; int now = round;
            Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { int k = (now * 7 + i) % 60; p.Put("k/" + k, Made(now, k)); });
            if (r.Next(3) == 0) p.Remove("k/" + r.Next(60));
            p.SetFact("round", round.ToString()); p.Commit(); Console.WriteLine("round " + round); Console.Out.Flush();
        }
    }
    // entries that a list names, as the preparation keeps the bundles with shaders: killed anywhere, no finished one may be missing from it
    static int Lister(string f)
    {
        using var p = PackFile.Write(f);
        while (p.Count < 40)
            Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                string name = "s/" + i;
                if (p.TryGet(name, out _)) return;
                if (i % 5 == 0) p.Note("list", name);
                p.Put(name, Made(1, i));
                Console.WriteLine("put " + i); Console.Out.Flush();
            });
        p.Commit();
        return 0;
    }
    static int Listed(string f)
    {
        using var p = PackFile.Write(f);
        var list = (p.Fact("list") ?? "").Split('\n');
        foreach (var e in p.Entries) if (int.Parse(e.Path.Substring(2)) % 5 == 0) Check(list.Contains(e.Path), e.Path + " is in the list");
        p.Commit(); Console.WriteLine("entries " + p.Count + " listed " + list.Count(x => x.Length > 0));
        return failed;
    }
    // what was put first is there when what came after it is: a small entry, then the large one it belongs to (a model's HOME copy and the
    // model), with commits, replaced entries and other threads' half-written ones in between
    static int Pairs(string f, int seed)
    {
        using var p = PackFile.Write(f);
        int from = p.Entries.Count == 0 ? 0 : p.Entries.Max(e => int.Parse(e.Path.Substring(2))) + 1;
        Parallel.For(from, from + 100000, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            var r = new Random(seed * 1000 + i);
            p.Put("a/" + i, Data(i, 300 + r.Next(900))); p.Put("b/" + i, Data(i, 200000 + r.Next(3000000)));
            p.Put("x/" + i % 7, Data(i, 700));                               // (replaced again and again: the newest one counts)
            if (r.Next(9) == 0) p.Remove("b/" + r.Next(i + 1));              // (room is given up)
            if (r.Next(12) == 0) p.Note("list", "n" + i);
            if (i % 8 == 0) { Console.WriteLine("put " + i); Console.Out.Flush(); }
        });
        return 0;
    }
    // a power cut: of what was written after the last commit the disk has some blocks and not others
    static int Tear(string f, int seed)
    {
        var used = new List<(long, long)>(); long index, length;
        using (var p = PackFile.Read(f)) used.AddRange(p.Entries.Select(e => (e.Offset, e.Offset + e.Length)));
        using var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite);
        var b = new byte[8192]; s.Position = 256 * 1024; s.ReadExactly(b);
        int slot = BitConverter.ToInt64(b, 16) > BitConverter.ToInt64(b, 4096 + 16) ? 0 : 4096;
        index = BitConverter.ToInt64(b, slot + 24); length = BitConverter.ToInt64(b, slot + 32); used.Add((index, index + length)); used.Sort();
        var r = new Random(seed); int torn = 0, at = 0; var none = new byte[4096];
        for (long block = 256 * 1024 + 8192; block + 4096 <= s.Length; block += 4096)
        {
            while (at < used.Count && used[at].Item2 <= block) at++;
            if (at < used.Count && used[at].Item1 < block + 4096 || r.Next(400) != 0) continue;
            s.Position = block; s.Write(none); torn++;
        }
        Console.WriteLine("torn " + torn); return 0;
    }
    static int Paired(string f)
    {
        using var p = PackFile.Write(f);
        Check(p.Verify().Count == 0, "all whole");
        foreach (var e in p.Entries) if (e.Path[0] == 'b') Check(p.TryGet("a" + e.Path.Substring(1), out _), "a" + e.Path.Substring(1) + " was put before " + e.Path + " and is missing");
        Console.WriteLine("entries " + p.Count + ", taken over " + p.Recovered);
        return failed;
    }
    static byte[] Made(int round, int k) { var b = Data(round * 100 + k, 200 + (round * 7919 + k * 104729) % 300000); BitConverter.GetBytes(round).CopyTo(b, 0); return b; }
    static int After(string f, string last)
    {
        using (var p = PackFile.Read(f)) { int got = int.Parse(p.Fact("round") ?? "0"); Check(got >= int.Parse(last), "round " + got + " is there, " + last + " was announced"); Check(p.Verify().Count == 0, "all whole after the kill"); foreach (var e in p.Entries) { var b = p.Bytes(e); int k = int.Parse(e.Path.Substring(2)); Check(b.SequenceEqual(Made(BitConverter.ToInt32(b, 0), k)), e.Path + " holds its own data"); } }
        using (var p = PackFile.Write(f)) { Check(p.Verify().Count == 0, "whole after taking over " + p.Recovered); p.Commit(); }
        return failed == 0 ? 0 : 1;
    }
}
