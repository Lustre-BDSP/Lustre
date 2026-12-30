using System;
using System.IO;
using System.Linq;
using PcPlatform;

namespace PcPlatform
{
    public static partial class PcMods
    {
        public static bool HasModFile(string path) => path == "NatDex/natdex.json";
        public static string Game => "fixture";
        public static bool IsPearl(string game) => false;
        public static string SaveDirOf(string game) => PcPaths.UserDir;
    }
    static class PcConfig { public const ulong UserId0 = 0, UserId1 = 1; }
    static class PcPaths { public static string UserDir; public static string Saves => UserDir; }
    static class PcFs { internal static void CloseUnder(string folder) { } }
    static class PcFirstRun { public static Func<string> OnlyBackup, KeepBackup, RestoreBackup; }
    // (what holds the end of the process back while something is written: counted, see the last check)
    static class PcClosing
    {
        public static int Held;
        public static void Hold() => System.Threading.Interlocked.Increment(ref Held);
        public static void Release() => System.Threading.Interlocked.Decrement(ref Held);
        public static IDisposable Writing() { Hold(); return new Once(); }
        sealed class Once : IDisposable { public void Dispose() => Release(); }
    }
    static class PcSaveVersions { public static bool OtherGames(string gameId, byte[] save) => false; public static bool NewerBeside(string save) => File.Exists(save + ".newer"); }
    static class PcExitGuard { public static int Attempts; internal static void Tried() => Attempts++; }
}

// Give the real form sidecar a mutable Personal table. Pairing and CRC are
// outside this test, which checks form ordinals across a layer replacement.
namespace Lumi
{
    static class LumiMode { public const bool On = true; }
    static class SaveDex
    {
        public static readonly System.Collections.Generic.HashSet<(uint, byte, bool)> Sexes = new();       // the save's own flags by species
        public static bool ZukanWork_IsGetSexFlags(uint species, bool shiny) => false;
        public static bool ZukanWork_IsGetSexFlag(uint species, byte sex, bool shiny) => Sexes.Contains((species, sex, shiny));
    }
}
namespace Mega { static class BondEncounter { public static int LastDay => 0; public static void Load(int day) {} } }
namespace NatDex
{
    static class Rifts
    {
        public static void Reset() {}
        public static bool HasData => false;
        public static void Write(System.Collections.Generic.List<byte> bytes) {}
        public static void Read(byte[] bytes, int start, int end) {}
    }
}
namespace Pml
{
    enum MonsNo { }
    namespace Personal
    {
        static class PersonalSystem
        {
            internal class Row { public int form_max; }
            public static int Forms;
            public static Row GetPersonalData(MonsNo species, int form) => new Row { form_max = Forms };
        }
    }
}
static class Gen9Evolve
{
    public static void Reset() {}
    public static bool HasData => false;
    public static void Write(System.Collections.Generic.List<byte> bytes) {}
    public static int Read(byte[] bytes, int start, int end) => start;
}
static class ZukanWorkEx
{
    public static byte[] SaveHashOf(byte[] save) => save;
    public static uint Crc32Of(byte[] bytes, int offset, int count) => 0;
}
static class PlayerWork
{
    public static bool PcReadSaveCard(byte[] bytes, out string name, out int badges, out int hours, out int minutes)
    { name = ""; badges = hours = minutes = 0; return false; }
}
class PcRandomizer
{
    public enum RMode { Off }
    public RMode Mode;
    public int Seed;
    public static PcRandomizer Read(string game) => new PcRandomizer();
    public static void Write(string game, PcRandomizer settings) { }
    public static int Remembered, WroteOwn;
    public static void Remember() => Remembered++;
    public static void WriteOwn() => WroteOwn++;
}

static class SaveRecoveryChecks
{
    static void FormUpgrade()
    {
        var hash = new byte[16];
        ZukanFormEx.Reset();
        Pml.Personal.PersonalSystem.Forms = 4;
        ZukanFormEx.Flags(1017, false)[2] = true;
        ZukanFormEx.Flags(1017, true)[3] = true;
        ZukanFormEx.Overflow(493, false, 2)[3] = true;
        var old = ZukanFormEx.BuildSaveFile(hash);
        Pml.Personal.PersonalSystem.Forms = 0;
        if (!ZukanFormEx.ApplyLoaded(old, hash)) throw new Exception("form sidecar load failed");
        // The sexes a form was seen in: a record from before they were kept has the species' own, which stay when the other is seen.
        {
            bool Seen(byte sex, int form, bool color = false) => ZukanFormEx.SexSeen(1017, sex, form, color);
            void Expect(bool ok, string what) { if (!ok) throw new Exception("Pokedex sexes: " + what); }
            Expect(Seen(0, 2) && Seen(1, 2), "nothing is known of either");
            global::Lumi.SaveDex.Sexes.Add((1017, 0, false));
            Expect(Seen(0, 2) && !Seen(1, 2) && Seen(2, 2), "an older record of a male");
            ZukanFormEx.SeeSex(1017, 1, 2, false, true);
            Expect(Seen(0, 2) && Seen(1, 2), "a female seen after the older record's male");
            ZukanFormEx.SeeSex(1017, 1, 3, false, false);
            ZukanFormEx.Flags(1017, false)[3] = true;
            global::Lumi.SaveDex.Sexes.Add((1017, 1, false));
            Expect(!Seen(0, 3) && Seen(1, 3) && Seen(0, 3, true), "a form seen as a female only");
            Expect(ZukanFormEx.ApplyLoaded(ZukanFormEx.BuildSaveFile(hash), hash) && Seen(0, 2) && Seen(1, 2) && !Seen(0, 3) && Seen(1, 3) &&
                   ZukanFormEx.Flags(1017, false)[3] && !ZukanFormEx.Flags(1017, true)[2], "saved and read back");
            // Whatever the older save has seen stays, whichever sex is seen next, normal and shiny.
            foreach (bool color in new[] { false, true })
            foreach (var before in new byte[][] { new byte[] { 0, 1 }, new byte[] { 1 }, new byte[] { 0 } })
            foreach (byte next in new byte[] { 0, 1 })
            {
                if (!ZukanFormEx.ApplyLoaded(old, hash)) throw new Exception("form sidecar load failed");
                global::Lumi.SaveDex.Sexes.Clear();
                foreach (byte s in before) global::Lumi.SaveDex.Sexes.Add((1017, s, color));
                int form = color ? 3 : 2;
                ZukanFormEx.SeeSex(1017, next, form, color, true);
                for (byte s = 0; s < 2; s++)
                    Expect(Seen(s, form, color) == (s == next || Array.IndexOf(before, s) >= 0),
                        $"older save with {string.Join("+", before)}, then {next}{(color ? " shiny" : "")}: {s}");
            }
            global::Lumi.SaveDex.Sexes.Clear();
            if (!ZukanFormEx.ApplyLoaded(old, hash)) throw new Exception("form sidecar load failed");
        }
        Pml.Personal.PersonalSystem.Forms = 8;
        var normal = ZukanFormEx.Flags(1017, false);
        var shiny = ZukanFormEx.Flags(1017, true);
        var overflow = ZukanFormEx.Overflow(493, false, 2);
        if (normal.Length != 8 || shiny.Length != 8 || overflow.Length != 8 || !overflow[3] ||
            !normal[2] || normal[3] || !shiny[3] || shiny[2] || normal[4] || shiny[7])
            throw new Exception("missing, mixed or invented sightings after form expansion");
        normal[4] = shiny[7] = true;
        Pml.Personal.PersonalSystem.Forms = 4;
        if (!ZukanFormEx.Flags(1017, false)[4] || !ZukanFormEx.ApplyLoaded(ZukanFormEx.BuildSaveFile(hash), hash) ||
            !ZukanFormEx.Flags(1017, false)[4] || !ZukanFormEx.Flags(1017, true)[7])
            throw new Exception("a smaller form table erased newer sightings");
        ZukanFormEx.Reset();
    }

    // One write as the game does it: the old file deleted, the new one made, its side file after it.
    static bool Write(byte[] data, string side, Action<string> game = null)
    {
        string dir = PcSaveFiles.Folder(PcMods.Game), main = Path.Combine(dir, PcSaveFiles.Main);
        using var write = PcSaveWriter.Begin(data, System.Text.Encoding.UTF8.GetBytes(side), null, true, false);
        if (write == null) return false;
        try
        {
            File.Delete(main);
            if (game != null) game(main);
            else File.WriteAllBytes(main, data);
            File.WriteAllText(main + ".dexex", side);
            return write.End(true);
        }
        catch (IOException e) { return write.Failed(e); }
    }

    // (as in the game: the save's lock lies with the working files, not in the save folder)
    static void Places(string root) { PcPaths.UserDir = root; PcConvert.DataPlaces.Cache = root + "-cache"; }

    static void Expect(bool ok, string what) { if (!ok) throw new Exception("Save writer: " + what); }

    // What a write that fails, is refused or never ends leaves behind, and that the save thread's loop ends only with the save or the player's word.
    static void Writer(string root)
    {
        Places(root);
        string dir = PcSaveFiles.Folder(PcMods.Game), main = Path.Combine(dir, PcSaveFiles.Main), aside = Path.Combine(root, PcSaveWriter.PreviousFolder);
        Directory.CreateDirectory(dir);
        byte[] Save(byte mark) { var b = new byte[600 * 1024]; b[0] = 1; b[5000] = mark; return b; }
        bool Has(byte mark, string side) => File.ReadAllBytes(main)[5000] == mark && File.ReadAllText(main + ".dexex") == side && !Directory.Exists(aside);
        Expect(Write(Save(1), "one") && Has(1, "one"), "the first save");
        Expect(Write(Save(2), "two") && Has(2, "two"), "a save over another");
        Expect(!Write(Save(3), "three", at => { File.WriteAllBytes(at, new byte[10]); throw new IOException("disk full"); }) && Has(2, "two"),
               "a write that throws puts the old save back");
        Expect(!Write(Save(3), "three", at => File.WriteAllBytes(at, new byte[600 * 1024])) && Has(2, "two"), "an empty file is no save");

        // a virus scanner has the old save open for a moment (Windows: it cannot be moved): the write waits for it and keeps the old save aside
        {
            var rename = PcMove.Rename;
            int tries = 0;
            PcMove.Rename = (from, to) => { if (tries++ < 3) throw new UnauthorizedAccessException("held"); rename(from, to); };
            Expect(!Write(Save(9), "nine", at =>
            {
                Expect(File.ReadAllBytes(Path.Combine(aside, PcSaveFiles.Main))[5000] == 2, "the old save is aside when the new one is written");
                throw new IOException("disk full");
            }) && tries > 3 && Has(2, "two"), "a save held for a moment has its net, and comes back");
            PcMove.Rename = rename;
        }

        // another window has the folder for a while: refused, nothing touched, then written
        using (var taken = new System.Threading.ManualResetEventSlim())
        {
            var other = System.Threading.Tasks.Task.Run(() =>
            {
                using var held = PcConvert.SaveLock.TryTake(root, out _);
                taken.Set();
                System.Threading.Thread.Sleep(400);
            });
            taken.Wait();
            Expect(!Write(Save(3), "three") && File.ReadAllBytes(main)[5000] == 2, "a held folder is left alone");
            Expect(PcSaveWriter.AgainSoon(0) && !PcSaveWriter.AgainSoon(8), "the main thread tries for a moment only");
            int tries = 0;
            bool saved;
            do { saved = Write(Save(3), "three"); tries++; } while (!saved && PcSaveWriter.Again());
            other.Wait();
            Expect(saved && tries > 1 && Has(3, "three") && PcSaveWriter.Stuck == null && !PcSaveWriter.Lost, "written once the folder is free");
        }

        // the lock file cannot be opened: saved all the same
        string locked = Path.Combine(root, PcConvert.SaveLock.FileName);
        File.Delete(locked);
        Directory.CreateDirectory(locked);
        Expect(Write(Save(4), "four") && Has(4, "four"), "an unusable lock file stops no save");
        Directory.Delete(locked);

        // a write that keeps failing: the player reads why, and only their word ends it
        var thread = System.Threading.Tasks.Task.Run(() =>
        {
            bool saved;
            do saved = Write(Save(5), "five", at => throw new IOException("disk full")); while (!saved && PcSaveWriter.Again());
            return saved;
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (PcSaveWriter.Stuck == null && clock.ElapsedMilliseconds < 20000) System.Threading.Thread.Sleep(20);
        Expect(PcSaveWriter.Stuck == "disk full" && !thread.IsCompleted && !PcSaveWriter.Lost, "a stuck save says why");
        PcSaveWriter.GiveUp();
        Expect(!thread.Result && PcSaveWriter.Lost && PcSaveWriter.Stuck == null && Has(4, "four"), "given up: the save from before is there");
        Expect(Write(Save(6), "six") && !PcSaveWriter.Lost, "the next save counts again");

        thread = System.Threading.Tasks.Task.Run(() =>
        {
            while (!Write(Save(7), "seven", at => throw new IOException("ENOSPC", Path.DirectorySeparatorChar == '\\' ? unchecked((int)0x80070070) : 28)) && PcSaveWriter.Again()) { }
            return false;
        });
        clock.Restart();
        while (PcSaveWriter.Stuck == null && clock.ElapsedMilliseconds < 20000) System.Threading.Thread.Sleep(20);
        Expect(PcSaveWriter.Stuck == PcSaveWriter.Full, "a full disk is named");
        PcSaveWriter.GiveUp();
        thread.Wait();
        Expect(Write(Save(6), "six") && Has(6, "six"), "and forgotten");

        CutOff(root, dir, main, aside, Save);
        Windows(root, dir, main, Save);
        Expect(PcClosing.Held == 0 && PcExitGuard.Attempts > 0, "no write, written or failed, holds the end of the process back for ever");
    }

    static string Text(string file) => File.Exists(file) ? File.ReadAllText(file) : null;
    static string[] Kept(string root, string why) => Directory.Exists(Path.Combine(root, "earlier saves")) ? Directory.GetDirectories(Path.Combine(root, "earlier saves"), "*_" + why + "*") : new string[0];

    // A crash or a power cut at every point of a write: what is there at the next start.
    static void CutOff(string root, string dir, string main, string aside, Func<byte, byte[]> Save)
    {
        byte[] Whole(byte mark) { var b = Save(mark); for (int i = 30000; i < b.Length; i++) b[i] = mark; return b; }
        string side = main + ".dexex", history = Path.Combine(root, "earlier saves");
        // the state a stopped write leaves: `left` in the save's place, `sideLeft` in the side file's (null: not there)
        void Stop(byte[] left, string sideLeft)
        {
            if (Directory.Exists(history)) Directory.Delete(history, true);
            PcSaveWriter.Notice = null;
            Expect(Write(Whole(10), "ten"), "the save before");
            var write = PcSaveWriter.Begin(Whole(11), System.Text.Encoding.UTF8.GetBytes("eleven"), null, true, false);
            Expect(write != null && !File.Exists(main) && !File.Exists(side), "the old files are set aside");
            string copy = root + "-stopped";
            Directory.CreateDirectory(copy);
            foreach (string f in Directory.GetFiles(aside)) File.Copy(f, Path.Combine(copy, Path.GetFileName(f)), true);
            write.Dispose();                                            // (this process goes on, so its lock has to go; the stop is made up again)
            Expect(File.Exists(main) && Text(side) == "ten" && !Directory.Exists(aside), "a write that is given up puts everything back");
            File.Delete(main); File.Delete(side);
            Directory.Move(copy, aside);
            if (left != null) File.WriteAllBytes(main, left);
            if (sideLeft != null) File.WriteAllText(side, sideLeft);
        }
        void Start() => Expect(PcSaveFiles.OnlyBackup(PcMods.Game) == null, "a save is there");
        void Is(byte mark, string text, string what)
        {
            Start();
            var b = File.ReadAllBytes(main);
            Expect(b[5000] == mark && b[b.Length - 1] == mark && Text(side) == text && !Directory.Exists(aside), what);
        }
        foreach (int cut in new[] { 0, 1, 4096, 22072, 30001, 300 * 1024, 600 * 1024 - 1 })
        {
            var left = Whole(11);
            Array.Clear(left, cut, left.Length - cut);                  // (the file has its size from the start: PcFs.CreateFile)
            Stop(left, null);
            if (cut >= 30000) Expect(PcSaveFiles.HoldsGame(main, out _), "it passes for a save by size, version and zone");
            Is(10, "ten", "cut off after " + cut + " bytes: the save from before is back");
            var kept = Kept(root, "cut_off");
            Expect(kept.Length == 1 && File.ReadAllBytes(Path.Combine(kept[0], PcSaveFiles.Main)).AsSpan().SequenceEqual(left), "what was written is kept");
            Expect(PcSaveWriter.Notice == PcSaveWriter.CutOff, "and the player is told");
        }
        Stop(Whole(11), "eleven");
        Is(11, "eleven", "all new files whole: they stay");
        Expect(Kept(root, "cut_off").Length == 0 && PcSaveWriter.Notice == null, "nothing to tell then");
        Stop(Whole(11), "ele");
        Is(10, "ten", "a side file cut off: the save from before with its own side file");
        Stop(Whole(11), null);
        Is(10, "ten", "a side file missing");
        Stop(null, null);
        Is(10, "ten", "nothing written yet");
        Expect(Kept(root, "cut_off").Length == 0 && PcSaveWriter.Notice == null, "nothing was lost, nothing to tell");
        Stop(null, null);
        File.Move(Path.Combine(aside, PcSaveFiles.Main), main);
        Is(10, "ten", "stopped while the old files were set aside");
        Stop(Whole(11), "eleven");
        File.WriteAllText(Path.Combine(aside, "files.txt"), "old 00");
        Is(10, "ten", "no whole list: the old files count");
        Expect(Kept(root, "cut_off").Length == 1, "and the new ones are kept");
        // an import while such files wait: they must not come back over it
        Stop(new byte[600 * 1024], null);
        string from = root + "-other";
        Directory.CreateDirectory(from);
        File.WriteAllBytes(Path.Combine(from, PcSaveFiles.Main), Whole(12));
        string refused = PcSaveFiles.Import(PcMods.Game, Path.Combine(from, PcSaveFiles.Main));
        Expect(refused == null, "imported: " + refused);
        Start();
        Expect(File.ReadAllBytes(main)[5000] == 12 && Kept(root, "replaced").Any(d => File.ReadAllBytes(Path.Combine(d, PcSaveFiles.Main))[5000] == 10), "the imported save stays, the one before is kept");

        // an exported save as one .zip (from a phone's Downloads) comes back the same way; a .zip without a save changes nothing
        File.Delete(Path.Combine(from, PcSaveFiles.Main));
        string packed = Path.Combine(root + "-packed", "save 1");
        Directory.CreateDirectory(packed);
        File.WriteAllBytes(Path.Combine(packed, PcSaveFiles.Main), Whole(15));
        File.WriteAllText(Path.Combine(packed, "notes.txt"), "not the save's");
        string zip = PcShare.Pack(packed);
        refused = PcSaveFiles.Import(PcMods.Game, zip);
        Expect(refused == null && File.ReadAllBytes(main)[5000] == 15 && !File.Exists(Path.Combine(dir, "notes.txt")), "imported from a .zip: " + refused);
        Expect(!Directory.GetDirectories(PcPaths.Saves, "unpacked*").Any(), "nothing unpacked is left");
        File.Delete(zip);
        File.Delete(Path.Combine(packed, PcSaveFiles.Main));
        zip = PcShare.Pack(packed);
        Expect(PcSaveFiles.Import(PcMods.Game, zip) != null && File.ReadAllBytes(main)[5000] == 15, "a .zip without a save is refused");
        Directory.Delete(root + "-packed", true);
        // the replacing of its side files was cut off: what is left of them comes along, from the folder and from a .zip, under their own names
        foreach (bool zipped in new[] { false, true })
            foreach (bool own in new[] { false, true })             // (a backup that is another save has its own)
            {
                Directory.CreateDirectory(packed);
                string save = Path.Combine(packed, PcSaveFiles.Main), other = Path.Combine(packed, PcSaveFiles.Backup);
                File.WriteAllBytes(save, Whole(16));
                File.WriteAllText(save + ".dexex.old", "sixteen");
                File.WriteAllText(save + ".nuzlocke", "run");
                File.WriteAllText(save + ".nuzlocke.old", "run before");
                if (own) { File.WriteAllBytes(other, Whole(17)); File.WriteAllText(other + ".dexex.old", "seventeen"); }
                refused = PcSaveFiles.Import(PcMods.Game, zipped ? PcShare.Pack(packed) : save);
                string at = Path.Combine(dir, PcSaveFiles.Backup), what = (zipped ? "a .zip" : "a folder") + (own ? " with a backup" : "");
                Expect(refused == null && File.ReadAllBytes(main)[5000] == 16 && Text(side) == "sixteen" && Text(main + ".nuzlocke") == "run", "a side file left as .old, " + what + ": " + refused);
                Expect(File.ReadAllBytes(at)[5000] == (own ? 17 : 16) && Text(at + ".dexex") == (own ? "seventeen" : "sixteen"), "the backup's side file left as .old, " + what);
                Expect(!Directory.GetFiles(dir, "*.old").Any(), "it has its own name again, " + what);
                Directory.Delete(root + "-packed", true);
                // the backup as the only save: kept, and restored, with it
                File.Delete(main);
                File.Move(at + ".dexex", at + ".dexex.old");
                Expect(Text(Path.Combine(PcSaveFiles.KeepBackup(PcMods.Game), PcSaveFiles.Backup + ".dexex")) == (own ? "seventeen" : "sixteen"), "a kept backup, " + what);
                Expect(PcSaveFiles.RestoreBackup(PcMods.Game) == null && Text(side) == (own ? "seventeen" : "sixteen"), "a restored backup, " + what);
            }
        foreach (string f in Directory.GetFiles(dir, PcSaveFiles.Backup + "*").Append(main + ".nuzlocke")) File.Delete(f);
        PcSaveWriter.Know();

        // a side file that was not written is a save that was not written
        Expect(Write(Whole(13), "thirteen"), "a save with its side file");
        using (var write = PcSaveWriter.Begin(Whole(14), new byte[] { 1, 2 }, null, true, false))
        {
            File.WriteAllBytes(main, Whole(14));
            Expect(!write.End(true), "no side file: not saved");
        }
        Expect(File.ReadAllBytes(main)[5000] == 13 && Text(side) == "thirteen", "the save and side file from before are there");

        // the old save cannot come back after a failed write (a program holds it): the next attempt must not lose it
        var rename = PcMove.Rename;
        try
        {
            PcMove.Rename = (a, b) => { if (a.StartsWith(aside, StringComparison.Ordinal)) throw new IOException("in use"); rename(a, b); };
            Expect(!Write(Whole(15), "fifteen", at => { File.WriteAllBytes(at, new byte[600 * 1024]); throw new IOException("disk full"); }), "the write fails");
            Expect(!Write(Whole(16), "sixteen") && File.ReadAllBytes(Path.Combine(aside, PcSaveFiles.Main))[5000] == 13, "no attempt while the good save waits");
            PcMove.Rename = rename;
            Expect(!Write(Whole(16), "sixteen", at => throw new IOException("disk full")) && File.ReadAllBytes(main)[5000] == 13 && Text(side) == "thirteen", "back once it can move");
            Expect(Write(Whole(16), "sixteen") && File.ReadAllBytes(main)[5000] == 16, "then the save is written");
            // it cannot be moved at all, but read: a copy is its net
            PcMove.Rename = (a, b) => { if (b.StartsWith(aside, StringComparison.Ordinal)) throw new IOException("in use"); rename(a, b); };
            Expect(!Write(Whole(17), "seventeen", at => throw new IOException("disk full")) && File.ReadAllBytes(main)[5000] == 16 && Text(side) == "sixteen", "copied aside");
        }
        finally { PcMove.Rename = rename; }

        // what is left of an old save after a good write never comes back: a program holds one of the old files, or the game ends there
        var delete = PcSaveWriter.Delete;
        foreach (string left in new[] { PcSaveFiles.Main, PcSaveFiles.Main + ".dexex" })
            foreach (bool byHand in new[] { false, true })
            {
                if (Directory.Exists(history)) Directory.Delete(history, true);
                PcSaveWriter.Notice = null;
                PcSaveWriter.Know();
                Expect(Write(Whole(30), "thirty"), "a save");
                PcSaveWriter.Delete = f => { if (f == Path.Combine(aside, left)) throw new IOException("in use"); delete(f); };
                Expect(Write(Whole(31), "thirty-one") && File.Exists(Path.Combine(aside, left)), "the next one is written, " + left + " of the old one stays");
                Start();
                Expect(File.ReadAllBytes(main)[5000] == 31 && Text(side) == "thirty-one", "a start while " + left + " is held");
                Expect(!Write(Whole(33), "thirty-three") && File.ReadAllBytes(main)[5000] == 31 && Text(side) == "thirty-one", "no write into a place that is not empty");
                PcSaveWriter.Delete = delete;
                if (byHand) File.WriteAllBytes(main, Whole(32));
                Is((byte)(byHand ? 32 : 31), "thirty-one", "the new save stays" + (byHand ? ", also one the player put there" : ""));
                Expect(Kept(root, "cut_off").Length == 0 && PcSaveWriter.Notice == null, "nothing to tell");
            }
        // the game ends when the list is written and nothing has moved yet, and the player puts another save there before the next start
        PcSaveWriter.Know();
        Expect(Write(Whole(40), "forty"), "a save");
        string list;
        using (PcSaveWriter.Begin(Whole(41), System.Text.Encoding.UTF8.GetBytes("forty-one"), null, true, false)) list = File.ReadAllText(Path.Combine(aside, "files.txt"));
        Directory.CreateDirectory(aside);
        File.WriteAllText(Path.Combine(aside, "files.txt"), list);
        File.WriteAllBytes(main, Whole(32));
        Is(32, "forty", "the save the player put there stays");
        Expect(Kept(root, "cut_off").Length == 0 && PcSaveWriter.Notice == null, "nothing was moved, nothing to tell");
        // a side file made by a write that failed cannot be deleted: it does not stay beside the old save
        File.Delete(side);
        PcSaveWriter.Know();
        PcSaveWriter.Delete = f => { if (f == side) throw new IOException("in use"); delete(f); };
        using (var write = PcSaveWriter.Begin(Whole(33), new byte[] { 1, 2 }, null, true, false))
        {
            File.WriteAllBytes(side, new byte[] { 1 });
            write.Failed(new IOException("disk full"));
        }
        PcSaveWriter.Delete = delete;
        Is(32, null, "the old save, without the failed one's side file");
        // the old file is not what it was (a copy a power cut has emptied): it does not become the save, and nothing is lost
        Stop(new byte[600 * 1024], null);
        File.WriteAllBytes(Path.Combine(aside, PcSaveFiles.Main), new byte[600 * 1024]);
        File.WriteAllBytes(Path.Combine(dir, PcSaveFiles.Backup), Whole(9));
        Expect(PcSaveFiles.OnlyBackup(PcMods.Game) != null && !File.Exists(main) && Directory.GetFiles(Kept(root, "cut_off")[0]).Length == 2, "the backup is offered, both files are kept");
        // the backup is offered because the good save could not be moved at the start: by the time of the answer it can
        Stop(null, null);
        try
        {
            PcMove.Rename = (a, b) => throw new IOException("in use");
            Expect(PcSaveFiles.OnlyBackup(PcMods.Game) != null, "the backup is offered");
            PcMove.Rename = rename;
            Expect(PcSaveFiles.RestoreBackup(PcMods.Game) == "A save appeared. Restart Lustre to load it." && File.ReadAllBytes(main)[5000] == 10, "the save from before comes first");
        }
        finally { PcMove.Rename = rename; }
        File.Delete(Path.Combine(dir, PcSaveFiles.Backup));
        PcSaveWriter.Know();
        Expect(Write(Whole(16), "sixteen"), "a save");

        // the old save cannot be set aside in any way: it is not replaced
        File.WriteAllText(aside, "no folder");
        Expect(!Write(Whole(18), "eighteen") && File.ReadAllBytes(main)[5000] == 16 && Text(side) == "sixteen", "no net, no write");
        File.Delete(aside);
        Expect(Write(Whole(18), "eighteen") && File.ReadAllBytes(main)[5000] == 18, "written once there is one");
    }

    // Another Lustre window (a process of its own) puts another save there while this one plays on.
    static void Windows(string root, string dir, string main, Func<byte, byte[]> Save)
    {
        string from = root + "-other", file = Path.Combine(from, PcSaveFiles.Main);
        System.Diagnostics.Process Other(byte mark, int wait)
        {
            File.WriteAllBytes(file, Save(mark));
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, RedirectStandardOutput = true };
            foreach (string a in new[] { Environment.GetCommandLineArgs()[0], "save_import", root, file, wait.ToString() }) start.ArgumentList.Add(a);
            var p = System.Diagnostics.Process.Start(start);
            p.StandardOutput.ReadLine();                                // (it has the folder's lock)
            return p;
        }
        bool KeptMark(byte mark) => Kept(root, "from_another_window").Any(d => File.ReadAllBytes(Path.Combine(d, PcSaveFiles.Main))[5000] == mark);
        byte Now() => File.ReadAllBytes(main)[5000];
        Directory.CreateDirectory(from);
        int own = PcRandomizer.WroteOwn;
        Expect(Write(Save(20), "a") && Write(Save(21), "b") && Kept(root, "from_another_window").Length == 0, "one window alone keeps nothing");
        PcSaveWriter.Notice = null;
        // a save that waits for the import and is written after it
        using (var p = Other(77, 600))
        {
            bool saved; int tries = 0;
            do { saved = Write(Save(22), "c"); tries++; } while (!saved && PcSaveWriter.Again());
            p.WaitForExit();
            Expect(saved && tries > 1 && Now() == 22 && KeptMark(77), "the imported save is kept when a waiting one replaces it");
            Expect(PcSaveWriter.Notice == PcSaveWriter.OtherWindow && PcRandomizer.WroteOwn == own + 1, "the player is told, the randomizer's settings are this save's");
        }
        // any later save
        using (var p = Other(78, 0)) p.WaitForExit();
        Expect(Now() == 78 && Write(Save(23), "d") && Now() == 23 && KeptMark(78), "the same for a later save");
        Expect(Write(Save(24), "e") && Kept(root, "from_another_window").Length == 2, "kept once");
        // it cannot be kept: nothing is written over it
        using (var p = Other(79, 0)) p.WaitForExit();
        string history = Path.Combine(root, "earlier saves"), away = history + ".away";
        Directory.Move(history, away);
        File.WriteAllText(history, "no folder");
        Expect(!Write(Save(25), "f") && Now() == 79, "no copy, no write");
        File.Delete(history);
        Directory.Move(away, history);
        Expect(Write(Save(25), "f") && Now() == 25 && KeptMark(79), "kept as soon as that works");
        // loaded: the save this window goes on from
        using (var p = Other(80, 0)) p.WaitForExit();
        var loaded = File.ReadAllBytes(main);
        PcSaveWriter.Loaded("SaveData:/SaveData.bin", loaded, loaded.Length);
        Expect(Write(Save(26), "g") && !KeptMark(80) && PcRandomizer.Remembered > 0, "a loaded save is this window's own");
        // replaced between the game's read and here
        using (var p = Other(81, 0)) p.WaitForExit();
        PcSaveWriter.Loaded("SaveData:/SaveData.bin", loaded, loaded.Length);
        Expect(Write(Save(27), "h") && KeptMark(81), "a save that came while the game was loading");
    }

    /// <summary>A second window that imports a save: prints when it has the folder, and keeps it that long first.</summary>
    public static void OtherWindow(string root, string file, int wait)
    {
        Places(root);
        using (PcConvert.SaveLock.TryTake(root, out _))
        {
            Console.WriteLine("held"); Console.Out.Flush();
            System.Threading.Thread.Sleep(wait);
            string problem = PcSaveFiles.Import(PcMods.Game, file);
            if (problem != null) Console.WriteLine(problem);
        }
    }

    /// <summary>A game that saves without end, as the game writes it; every save it was told is written is printed. For a kill at any moment.</summary>
    public static void Endless(string root, int from)
    {
        Places(root);
        Directory.CreateDirectory(root);
        PcSaveFiles.OnlyBackup(PcMods.Game);
        for (int n = from; ; n++)
        {
            var (data, side) = Numbered(n);
            using (var write = PcSaveWriter.Begin(data, side, null, true, true))
            {
                if (write == null) { Console.WriteLine("refused"); return; }
                foreach (string name in new[] { PcSaveFiles.Main, PcSaveFiles.Backup })
                    foreach (var (at, b) in new[] { (Path.Combine(root, name), data), (Path.Combine(root, name + ".dexex"), side) })
                    {
                        File.Delete(at);
                        using var f = new FileStream(at, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
                        f.SetLength(b.Length);
                        for (int i = 0; i < b.Length; i += 65536) { f.Write(b, i, Math.Min(65536, b.Length - i)); f.Flush(); }
                    }
                if (!write.End(true)) { Console.WriteLine("failed"); return; }
            }
            Console.WriteLine("saved " + n); Console.Out.Flush();
        }
    }
    static (byte[] data, byte[] side) Numbered(int n)
    {
        var b = new byte[600 * 1024]; b[0] = 1;
        for (int i = 30000; i + 4 <= b.Length; i += 4) BitConverter.TryWriteBytes(b.AsSpan(i), n);
        return (b, System.Text.Encoding.UTF8.GetBytes(new string('s', 5000) + n));
    }

    /// <summary>The start after a kill: prints the save's number; its files are whole and belong together.</summary>
    public static void AfterKill(string root, int told)
    {
        Places(root);
        PcSaveFiles.OnlyBackup(PcMods.Game);
        int found = -1;
        foreach (string name in new[] { PcSaveFiles.Main, PcSaveFiles.Backup })
        {
            var b = File.ReadAllBytes(Path.Combine(root, name));
            int n = BitConverter.ToInt32(b, 30000);
            var (data, side) = Numbered(n);
            Expect(b.AsSpan().SequenceEqual(data) && File.ReadAllBytes(Path.Combine(root, name + ".dexex")).AsSpan().SequenceEqual(side), name + " " + n + " and its side file are whole");
            Expect(n >= told, name + " is " + n + ", the player was told " + told);
            found = Math.Max(found, n);
        }
        Expect(!Directory.Exists(Path.Combine(root, PcSaveWriter.PreviousFolder)), "nothing is left open");
        Console.Write(found);
    }

    public static void Run(string root)
    {
        FormUpgrade();
        Writer(root + "-writer");
        Places(root);
        string game = PcMods.Game, dir = PcSaveFiles.Folder(game);
        Directory.CreateDirectory(dir);
        string backup = Path.Combine(dir, PcSaveFiles.Backup), main = Path.Combine(dir, PcSaveFiles.Main);
        var bytes = new byte[512 * 1024];
        bytes[0] = 1;
        File.WriteAllBytes(backup, bytes);
        File.WriteAllText(backup + ".dexex", "side");
        File.WriteAllText(Path.Combine(dir, "randomizer.txt"), "settings");
        using (var writer = PcSaveFiles.BeginWrite(out _))
        {
            if (writer == null) throw new Exception("Save lock unavailable");
            using (var nested = PcConvert.SaveLock.TryTake(root, out _))
                if (nested == null) throw new Exception("Rolling snapshot cannot nest");
            bool refused = System.Threading.Tasks.Task.Run(() =>
            {
                using var other = PcSaveFiles.BeginWrite(out string busy);
                if (other != null || busy == null || PcSaveFiles.RestoreBackup(game) == null) return false;
                try { PcSaveFiles.KeepBackup(game); return false; }
                catch (IOException) { return !File.Exists(main); }
            }).GetAwaiter().GetResult();
            if (!refused) throw new Exception("Concurrent writer or recovery bypassed save lock");
        }
        string history = Path.Combine(root, "earlier saves");
        File.WriteAllText(history, "blocked");
        try { PcSaveFiles.KeepBackup(game); Console.Write("unsafe copy failure"); return; }
        catch (IOException) { }
        File.Delete(history);
        string kept = PcSaveFiles.KeepBackup(game);
        if (File.ReadAllBytes(Path.Combine(kept, PcSaveFiles.Backup))[0] != 1 ||
            File.ReadAllText(Path.Combine(kept, "Backup.bin.dexex")) != "side" ||
            File.ReadAllText(Path.Combine(kept, "randomizer.txt")) != "settings") return;
        File.WriteAllText(main, "old");
        Directory.CreateDirectory(main + ".dexex");
        if (PcSaveFiles.RestoreBackup(game) == null || File.ReadAllText(main) != "old") return;
        Directory.Delete(main + ".dexex");
        if (PcSaveFiles.RestoreBackup(game) != null || File.ReadAllText(main + ".dexex") != "side") return;
        bytes[0] = 2;
        File.WriteAllBytes(main, bytes);
        if (PcSaveFiles.RestoreBackup(game) == null || File.ReadAllBytes(main)[0] != 2) return;
        // a save of a newer Lustre is not imported, and the one there stays
        string other = Path.Combine(Directory.CreateDirectory(root + "-other").FullName, "SaveData.bin");
        File.WriteAllBytes(other, bytes);
        File.WriteAllText(other + ".newer", "");
        if (PcSaveFiles.Import(game, other)?.Contains("newer") != true || File.ReadAllBytes(main)[0] != 2) return;
        File.Delete(other + ".newer");
        if (PcSaveFiles.Import(game, other) != null) return;
        Console.Write("ok");
    }
}
