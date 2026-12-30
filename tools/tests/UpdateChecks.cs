// What a player keeps when Lustre is updated, or goes back a version (docs/UPDATES.md). Made-up files only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PcPlatform;
using Udpr.Multiplayer;

namespace UnityEngine
{
    enum RuntimePlatform { LinuxPlayer, WindowsPlayer, WindowsEditor }
    static class Application { public static RuntimePlatform platform => RuntimePlatform.LinuxPlayer; }
    static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } }
    enum RuntimeInitializeLoadType { BeforeSceneLoad }
    class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
}
namespace PcPlatform
{
    static class PcPaths { public static string Multiplayer; }
    static class PcStartMenuWords { public static string W(string english, params object[] args) => args.Length > 0 ? string.Format(english, args) : english; }
    static class PcFrameRate { public static string SettingsPath; }
    static class PcArgs { public static List<string> All(string flag) => new(); }
    static class PcFirstRun { public static Func<string> NewerSave, OtherGamesSave; }
    static class PcSaveFiles { public const string Main = "SaveData.bin", Backup = "Backup.bin"; public static string Folder(string id) => id; }
    static partial class PcMods { public const string Game = "vanilla", GameLabel = "Brilliant Diamond"; public static bool NationalDex = true; public static bool HasModFile(string file) => NationalDex; public static bool RunsCode(string id, string module) => id == "luminescent"; public static bool CodeOn(string module) => true; }
    static class PcClosing { sealed class None : IDisposable { public void Dispose() { } } public static IDisposable Writing() => new None(); }
}
namespace Udpr.Multiplayer
{
    public static class MpRules
    {
        public struct Policy { public bool Cheats, Boosts; public byte Flags => 0; public static Policy Of(byte flags) => default; }
        public class Value { }
        public static void Write(MpWriter w, bool cheats, List<Value> rules) { }
        public static bool Read(MpReader r, out bool cheats, out List<Value> rules) { cheats = false; rules = null; return true; }
        public static bool Read(MpReader r, out bool cheats, out List<Value> rules, out List<Value> signed) { signed = null; return Read(r, out cheats, out rules); }
    }
    public static class MpContent
    {
        public class Part { }
        public static void Write(MpWriter w, List<Part> parts) { }
        public static bool Read(MpReader r, out List<Part> parts, out bool cut) { parts = null; cut = false; return true; }
    }
    public class MpSession { public const int DefaultPort = 7777; public static MpSession Current => null; public void RevokeBlockedMember(string id) { } }
}

// The game behind the National Dex side file: a species has four forms.
namespace Lumi
{
    static class LumiMode { public const bool On = true; }
    static class SaveDex { public static bool ZukanWork_IsGetSexFlags(uint s, bool c) => false; public static bool ZukanWork_IsGetSexFlag(uint s, byte x, bool c) => false; }
}
namespace Mega { static class BondEncounter { public static int LastDay; public static void Load(int day) => LastDay = day; } }
namespace NatDex
{
    static class Rifts
    {
        public static PcPlatform.RiftSet Set = new();
        public static void Reset() => Set = new();
        public static bool HasData => !Set.Empty;
        public static void Write(System.Collections.Generic.List<byte> to) => Set.Write(to);
        public static void Read(byte[] file, int from, int end) => Set = PcPlatform.RiftSet.Read(file, from, end);
    }
}
namespace Pml { enum MonsNo { } }
namespace Pml.Personal { static class PersonalSystem { internal class Row { public int form_max = 4; } public static Row GetPersonalData(MonsNo species, int form) => new(); } }
static class Gen9Evolve          // (its section with no steps in it: a mark and a count)
{
    public static bool HasData => false;
    public static void Reset() { }
    public static void Write(List<byte> to) { to.AddRange(Encoding.ASCII.GetBytes("STEP")); to.AddRange(new byte[4]); }
    public static int Read(byte[] file, int from, int end) => from + 8 <= end && Encoding.ASCII.GetString(file, from, 4) == "STEP" ? from + 8 : from;
}
namespace Nuzlocke { static class NzRun { public const string FileSuffix = ".nuzlocke"; public static bool Newer(byte[] file) => file != null && Encoding.ASCII.GetString(file).StartsWith("NZLK\t2"); } }
static class ZukanWorkEx
{
    public const string FileSuffix = ".dexex";
    public static bool Newer(byte[] file) => ZukanFormEx.Newer(file);
    public static byte[] SaveHashOf(byte[] save) => save;
    public static uint Crc32Of(byte[] b, int from, int count) 
    {
        uint c = 0xffffffff;
        for (int i = from; i < from + count; i++) { c ^= b[i]; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xedb88320 : c >> 1; }
        return ~c;
    }
}

static class UpdateChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception(what); }

    static int Main(string[] args)
    {
        string root = args[0];
        if (args.Length > 2 && args[2] == "make") { MakeFirstRelease(args[1]); Console.Write("ok"); return 0; }
        FirstRelease(args[1]);
        Directory.CreateDirectory(root);
        Journal(Path.Combine(root, "journal", "trade.journal"));
        Players(Path.Combine(root, "known.txt"));
        Profiles(Path.Combine(root, "profiles.txt"));
        Identity(Path.Combine(root, "identity.key"));
        Sessions(Path.Combine(root, "sessions.txt"));
        OtherVersions();
        DataFiles(Path.Combine(root, "newer.lustre"));
        DexRecord();
        BesideTheSave(Path.Combine(root, "SaveData.bin"));
        Folder(Path.Combine(root, "folder"));
        SaveFolders(Path.Combine(root, "savefolders"));
        Console.Write("ok");
        return 0;
    }

    // ------------------------------------------------------------------ multiplayer

    static void Journal(string path)
    {
        const int Core = 328;
        MpTradeJournal Trade(uint deal, uint trainer = 1, byte state = 1) => new()
        {
            State = state, Deal = deal, Trainer = trainer, Name = "Luna", Other = "Lucas", Session = Enumerable.Repeat((byte)deal, 32).ToArray(),
            Tray = -1, Pos = 2, MyHash = new byte[32], TheirCore = new byte[Core],
        };
        uint[] Deals() => MpTradeJournal.Read(path, Core, out _).Select(j => j.Deal).ToArray();
        Expect(Deals().Length == 0, "journal: none yet");
        Trade(1).Write(path);
        Trade(1, state: 2).Write(path);
        var read = MpTradeJournal.Read(path, Core, out var unused);
        Expect(read.Count == 1 && read[0].State == 2 && read[0].Tray == -1 && read[0].Pos == 2 && read[0].Other == "Lucas" && !unused.Newer && unused.Damaged == null,
               "journal: confirmed, then committed, is one record");
        Trade(2, trainer: 9).Write(path);
        Expect(Deals().OrderBy(d => d).SequenceEqual(new uint[] { 1, 2 }), "journal: a new trade keeps another save's record");
        Trade(2, trainer: 9).Delete(path);
        Expect(Deals().SequenceEqual(new uint[] { 1 }), "journal: only the finished trade's record goes");
        Trade(1).Delete(path);
        Expect(Directory.GetFiles(Path.GetDirectoryName(path)).Length == 0, "journal: nothing stays");

        // a newer Lustre's record, whatever it looks like after its version
        byte[] newer = Encoding.ASCII.GetBytes("UDTJ").Append((byte)2).Concat(new byte[3000]).ToArray();
        File.WriteAllBytes(path, newer);
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 0 && unused.Newer && unused.Damaged == null && File.ReadAllBytes(path).SequenceEqual(newer),
               "journal: a newer record is left where it is");
        // (however long it is)
        byte[] longer = newer.Concat(new byte[100 * 1024]).ToArray();
        File.WriteAllBytes(path, longer);
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 0 && unused.Newer && unused.Damaged == null && File.ReadAllBytes(path).SequenceEqual(longer),
               "journal: a long newer record too");
        File.WriteAllBytes(path, newer);
        Trade(3).Write(path);
        Expect(Deals().SequenceEqual(new uint[] { 3 }), "journal: a trade beside a newer record");
        Trade(3).Delete(path);
        Expect(Directory.GetFiles(Path.GetDirectoryName(path)).Select(File.ReadAllBytes).Single().SequenceEqual(newer), "journal: the newer record is still there");
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(path))) File.Delete(f);

        // damaged: kept under a name that says so, and told once
        File.WriteAllText(path, "UDTJ\u0001 cut off");
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 0 && !unused.Newer && File.ReadAllText(unused.Damaged) == "UDTJ\u0001 cut off", "journal: a damaged record is kept");
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 0 && unused.Damaged == null, "journal: told once");
        File.WriteAllBytes(path, longer.Select((b, i) => i == 4 ? (byte)1 : b).ToArray());
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 0 && !unused.Newer && new FileInfo(unused.Damaged).Length == longer.Length, "journal: far too long for this version is damaged");

        // a trade that is done comes before one that may not be; one that cannot be opened now hides no other
        Trade(4, state: 2).Write(path);
        Trade(5).Write(path);
        Expect(Deals().SequenceEqual(new uint[] { 4, 5 }), "journal: the trade that is done first");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Expect(MpTradeJournal.Read(path, Core, out unused).Single().Deal == 4 && unused.Closed, "journal: a record that cannot be opened now");
        Expect(MpTradeJournal.Read(path, Core, out unused).Count == 2 && !unused.Closed, "journal: and it is there later");
    }

    static void Players(string path)
    {
        string a = new('a', 64), b = new('b', 64), c = new('c', 64);
        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("Lucas"));
        File.WriteAllText(path, $"block {a} 2027-01-01 {name} until=2028\nmute {b} 2027-01-01 {name}\n");
        MpKnownPlayers.UseFile(path);
        Expect(MpKnownPlayers.IsBlocked(a) && MpKnownPlayers.All.Count == 1, "players: a newer entry counts with what is known of it");
        Expect(MpKnownPlayers.Allow(c, "Dawn") == MpKnownPlayers.Outcome.Saved, "players: saved");
        string text = File.ReadAllText(path);
        Expect(text.Contains($"block {a} 2027-01-01 {name} until=2028\n") && text.Contains($"mute {b} 2027-01-01 {name}\n") && text.Contains("allow " + c), "players: a newer Lustre's lines stay");
        string big = new string('#', 300 * 1024);
        File.WriteAllText(path, big);
        MpKnownPlayers.UseFile(path);
        Expect(MpKnownPlayers.Block(a, "Lucas") == MpKnownPlayers.Outcome.NotSaved && MpKnownPlayers.IsBlocked(a) && File.ReadAllText(path) == big,
               "players: a list that could not be read is not written over");
    }

    static void Profiles(string path)
    {
        const string Settings = "name= port=7777 lan=1 cheats=0 boosts=1 players=8 pw=-";
        File.WriteAllText(path, $"current {Settings} voice=1\nprofile UDE= {Settings} voice=0\nteam AAAA\n");
        MpProfiles.UseFile(path);
        Expect(MpProfiles.All.Count == 1 && MpProfiles.All[0].Name == "P1" && MpProfiles.Current.MaxPlayers == 8, "profiles: read with a setting that is not known");
        var changed = MpProfiles.Current;
        changed.MaxPlayers = 4;
        MpProfiles.SaveCurrent(changed);
        string text = File.ReadAllText(path);
        Expect(text.Contains("players=4 pw=- voice=1\n") && text.Contains("pw=- voice=0\n") && text.Contains("team AAAA\n"), "profiles: what is not known stays");
        File.WriteAllText(path, new string('#', 100 * 1024));
        MpProfiles.UseFile(path);
        Expect(!MpProfiles.Add("P2", changed) && MpProfiles.SaveFailed && new FileInfo(path).Length == 100 * 1024, "profiles: a file that could not be read is not written over");
    }

    static void Identity(string path)
    {
        MpIdentity.UseFile(path);
        string id = MpIdentity.Mine.Id;
        Expect(MpIdentity.EnsureSaved(out var why) && why == null, "identity: made and saved");
        MpIdentity.UseFile(path);
        Expect(MpIdentity.Mine.Id == id, "identity: the same at the next start");
        string mine = File.ReadAllText(path);

        const string Newer = "udpr-identity-v2 ed25519 AAAA\n";
        File.WriteAllText(path, Newer);
        MpIdentity.UseFile(path);
        Expect(!MpIdentity.EnsureSaved(out why) && why.Contains("newer") && !MpIdentity.EnsureSaved(out _) && !MpIdentity.Persisted && File.ReadAllText(path) == Newer &&
               Directory.GetFiles(Path.GetDirectoryName(path), "identity.key*").Length == 1, "identity: a newer one is left alone, and nobody plays as somebody new");

        File.WriteAllText(path, "udpr-identity-v1 p256 AAAA BBBB CCCC\n");
        MpIdentity.UseFile(path);
        Expect(MpIdentity.Mine.Id != id && !MpIdentity.EnsureSaved(out why) && why.Contains("damaged") && Directory.GetFiles(Path.GetDirectoryName(path), "identity.key.bad-*").Length == 1 && MpIdentity.EnsureSaved(out _),
               "identity: a damaged one is put aside, and the player is told once");

        File.WriteAllText(path, mine);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            MpIdentity.UseFile(path);
            Expect(!MpIdentity.EnsureSaved(out why) && why.Contains("cannot be read"), "identity: one that cannot be opened now");
        }
        MpIdentity.UseFile(path);
        Expect(MpIdentity.Mine.Id == id && File.ReadAllText(path) == mine, "identity: is still there");
    }

    static void Sessions(string path)
    {
        foreach (int length in new[] { 10, 300 * 1024 })
        {
            string text = "# a newer Lustre's list\nversion 2\n" + new string('x', length) + "\n";
            File.WriteAllText(path, text);
            MpSavedSessions.UseFile(path);
            Expect(MpSavedSessions.All.Count == 0 && MpSavedSessions.Problem?.Contains("newer") == true, "sessions: a newer list is known, " + length);
            MpSavedSessions.Joined(MpIdentity.P256, MpIdentity.Mine.PublicKey, "host.example", 7777, "Luna's", new byte[16], new byte[32], true);
            Expect(File.ReadAllText(path) == text && Directory.GetFiles(Path.GetDirectoryName(path), "sessions.txt*").Length == 1, "sessions: and left alone, " + length);
        }
        File.WriteAllText(path, "version 1\n" + new string('x', 300 * 1024));
        MpSavedSessions.UseFile(path);
        Expect(MpSavedSessions.All.Count == 0 && MpSavedSessions.Problem == null && !File.Exists(path) && Directory.GetFiles(Path.GetDirectoryName(path), "sessions.txt.unread-*").Length == 1,
               "sessions: far too long for this version is damaged, and kept");
    }

    static void DataFiles(string path)
    {
        using (var file = PcConvert.PackFile.Write(path)) { file.Put("a", new byte[] { 1 }); file.SetFact("ready", "1"); }
        Expect(!PcConvert.PackFile.Newer(path) && PcConvert.PackFile.Is(path), "data file: this version's");
        byte[] bytes = File.ReadAllBytes(path);
        foreach (int slot in new[] { 256 * 1024, 256 * 1024 + 4096 })
            if (bytes[slot] != 0) { bytes[slot + 8]++; for (int i = slot + 12; i < slot + 4096; i++) bytes[i] = 0xEE; }      // (nothing after the version need be as it is now)
        File.WriteAllBytes(path, bytes);
        foreach (Action open in new Action[] { () => PcConvert.PackFile.Read(path).Dispose(), () => PcConvert.PackFile.Write(path).Dispose() })
        {
            string said = null;
            try { open(); } catch (InvalidDataException e) { said = e.Message; }
            Expect(said == "newer.lustre: it was made by a newer version of Lustre. Please update Lustre." && File.ReadAllBytes(path).SequenceEqual(bytes), "data file: a newer one is left alone (" + said + ")");
        }
        Expect(PcConvert.PackFile.Newer(path) && !PcConvert.PackFile.Newer(path + ".none"), "data file: known as a newer one");
    }

    static void OtherVersions()
    {
        byte[] Of(byte[] message, int version) { var m = (byte[])message.Clone(); m[4] = (byte)version; m[5] = (byte)(version >> 8); return m; }
        byte[] ask = MpProtocol.CertRequest(), answer = MpProtocol.VersionReply();
        foreach (int version in new[] { 1, MpProtocol.Version + 1, 40000 })
        {
            Expect(MpProtocol.IsOtherCertRequest(Of(ask, version), ask.Length) && !MpProtocol.IsCertRequest(Of(ask, version), ask.Length), "versions: a question from " + version);
            Expect(MpProtocol.IsOtherCertReply(Of(answer, version), answer.Length) && MpProtocol.ParseCertReply(Of(answer, version), answer.Length) == null, "versions: an answer from " + version);
        }
        Expect(MpProtocol.IsCertRequest(ask, ask.Length) && !MpProtocol.IsOtherCertRequest(ask, ask.Length) && !MpProtocol.IsOtherCertReply(answer, answer.Length), "versions: the same one");
        Expect(answer.Length < 64 && !MpProtocol.IsOtherCertRequest(Of(answer, 9), answer.Length) && !MpProtocol.IsOtherCertRequest(Of(ask, 9), 63), "versions: no answer longer than its question");
        var beacon = MpProtocol.Write(new MpProtocol.Beacon { GameId = "vanilla", SessionName = "Luna", Players = 1, Max = 2, Port = 7777, CertSha256 = new byte[MpProtocol.HashSize] });
        Expect(MpProtocol.ParseBeacon(beacon, beacon.Length) != null && !MpProtocol.IsOtherBeacon(beacon, beacon.Length), "versions: a session of this one");
        Expect(MpProtocol.ParseBeacon(Of(beacon, 99), beacon.Length) == null && MpProtocol.IsOtherBeacon(Of(beacon, 99), beacon.Length), "versions: a session of another one");
        for (int n = 0; n < 6; n++) Expect(!MpProtocol.IsOtherBeacon(Of(beacon, 99), n) && !MpProtocol.IsOtherCertReply(Of(answer, 9), n), "versions: cut off");
    }

    // ------------------------------------------------------------------ the save's side files

    static void DexRecord()
    {
        var hash = new byte[16];
        ZukanFormEx.Reset();
        ZukanFormEx.Flags(1017, false)[2] = true;
        NatDex.Rifts.Set.Day = 12;
        Mega.BondEncounter.LastDay = 7;
        byte[] mine = ZukanFormEx.BuildSaveFile(hash);
        byte[] Sealed(byte[] file) { BitConverter.TryWriteBytes(file.AsSpan(file.Length - 4), ZukanWorkEx.Crc32Of(file, 0, file.Length - 4)); return file; }
        bool Whole() => ZukanFormEx.Flags(1017, false)[2] && NatDex.Rifts.Set.Day == 12 && Mega.BondEncounter.LastDay == 7;
        Expect(ZukanFormEx.ApplyLoaded(mine, hash) && Whole(), "dex: saved and read back");

        // saved while the National Dex is off
        PcPlatform.PcMods.NationalDex = false;
        Expect(ZukanFormEx.ApplyLoaded(mine, hash) && ZukanFormEx.Flags(1017, false) == null, "dex: off");
        var meanwhile = ZukanFormEx.BuildSaveFile(hash);
        PcPlatform.PcMods.NationalDex = true;
        Expect(ZukanFormEx.ApplyLoaded(meanwhile, hash) && Whole(), "dex: a save with the National Dex off keeps the record");

        // a part added by a newer Lustre: written back as it was, before and after a change
        byte[] part = { (byte)'N', (byte)'E', (byte)'W', (byte)'!', 9, 0, 3, 0, 1, 2, 3 };
        byte[] more = Sealed(mine.Take(mine.Length - 4).Concat(part).Concat(part).Concat(new byte[4]).ToArray());
        Expect(ZukanFormEx.ApplyLoaded(more, hash) && Whole() && ZukanFormEx.BuildSaveFile(hash).SequenceEqual(more), "dex: parts that are not known stay");
        // a newer version of the rifts' part: no second one beside it
        byte[] rifts = (byte[])mine.Clone();
        int at = Enumerable.Range(32, rifts.Length).First(i => BitConverter.ToInt32(rifts, i) == PcPlatform.RiftSet.Mark);
        rifts[at + 4]++;
        Expect(ZukanFormEx.ApplyLoaded(Sealed(rifts), hash) && NatDex.Rifts.Set.Empty && ZukanFormEx.BuildSaveFile(hash).SequenceEqual(rifts), "dex: newer rifts stay as they are");

        byte[] newer = (byte[])mine.Clone();
        newer[4]++;
        Expect(ZukanFormEx.Newer(newer) && !ZukanFormEx.Newer(mine) && !ZukanFormEx.ApplyLoaded(newer, hash), "dex: a newer file is not read");
        ZukanFormEx.Flags(1017, false)[1] = true;
        Expect(ZukanFormEx.BuildSaveFile(hash) == null, "dex: and not written over");
        ZukanFormEx.Reset();
        for (int n = 0; n < more.Length; n++) ZukanFormEx.ApplyLoaded(more.Take(n).ToArray(), hash);        // (cut off anywhere: no exception)
    }

    // The game reads "<file>.old" when the file itself is not there (SaveSystem.ReadSideFile): a newer one there counts as well.
    static void BesideTheSave(string save)
    {
        byte[] newer = { (byte)'D', (byte)'X', (byte)'F', (byte)'M', 99, 0, 0, 0 }, mine = { (byte)'D', (byte)'X', (byte)'F', (byte)'M', 2, 0, 0, 0 };
        Expect(!PcSaveVersions.NewerBeside(save), "beside the save: nothing");
        File.WriteAllBytes(save + ".dexex.old", newer);
        Expect(PcSaveVersions.NewerBeside(save), "beside the save: a newer file whose replacing was cut off");
        File.WriteAllBytes(save + ".dexex", mine);
        Expect(!PcSaveVersions.NewerBeside(save), "beside the save: the file itself counts first");
        File.WriteAllText(save + ".nuzlocke.old", "NZLK\t2");
        Expect(PcSaveVersions.NewerBeside(save), "beside the save: the run too");
        byte[] luminescent = { 0x34, 1, 0xFF, 0xFF, 7 }, plain = { 0x34, 0, 0, 0, 7 };
        Expect(PcSaveVersions.OtherGames("vanilla", luminescent) && PcSaveVersions.OtherGames("pearl", luminescent), "a Luminescent save: not for the game itself");
        Expect(!PcSaveVersions.OtherGames("luminescent", luminescent) && !PcSaveVersions.OtherGames("luminescent", plain) && !PcSaveVersions.OtherGames("vanilla", plain), "every other save: as before");
        Expect(!PcSaveVersions.OtherGames("vanilla", null) && !PcSaveVersions.OtherGames("vanilla", new byte[2]), "no save: nothing to refuse");
    }

    // ------------------------------------------------------------------ the folder's form

    static string Ini(string root) => Path.Combine(root, "saves", "Lustre.ini");
    // every file below the folder and what is in it
    static string All(string root) => string.Join("\n", Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.Contains("/cache/")).OrderBy(f => f, StringComparer.Ordinal).Select(f => Path.GetRelativePath(root, f) + ": " + File.ReadAllText(f)));

    static void Folder(string root)
    {
        void Put(string rel, string text) { string at = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(at)); File.WriteAllText(at, text); }
        Directory.CreateDirectory(root);
        Expect(PcFolder.Open(root) == null && File.ReadAllText(Ini(root)).EndsWith("\nlayout=" + PcFolder.Layout + "\nrelease=" + PcFolder.Release + "\n"), "folder: a new one gets its numbers");
        string first = File.ReadAllText(Ini(root));
        Expect(PcFolder.Open(root) == null && File.ReadAllText(Ini(root)) == first, "folder: and keeps them");
        if (PcFolder.Layout == 1) Expect(first.Contains("layout=1\n"), "folder: the first release");

        // what Lustre 1 had among the program's files goes, and nothing else (a new version is copied over the old one on Windows)
        string program = Path.Combine(root, "a program"), was = Path.Combine(program, "Resources", "ooz");
        void Old(params string[] names) { foreach (string n in names) Put(Path.GetRelativePath(root, Path.Combine(was, n)), "old"); }
        PcFolder.DropOldParts(program);
        Old("ooz.exe", "build.py", "GPL-3.0.txt", "TOOLCHAIN-windows.txt", "llvm-mingw-notices/LICENSE.llvm.txt");
        PcFolder.DropOldParts(program);
        Expect(File.Exists(Path.Combine(was, "ooz.exe")), "folder: files that are not known as Lustre's stay");
        Old("lustre_ooz.cpp", "mine.txt");
        PcFolder.DropOldParts(program);
        Expect(All(program) == "Resources/ooz/mine.txt: old", "folder: the player's own file stays (" + All(program) + ")");
        File.Delete(Path.Combine(was, "mine.txt"));
        Old("lustre_ooz.cpp", "ooz.exe");
        Put("a program/Lustre_Data/x", "new");
        PcFolder.DropOldParts(program);
        Expect(All(program) == "Lustre_Data/x: new" && !Directory.Exists(Path.Combine(program, "Resources")), "folder: the old parts are gone (" + All(program) + ")");
        Directory.Delete(program, true);

        // one invented step after another
        Put("settings.ini", "fps=30\nnew_key=1\n");
        Put("gifts/a.wb8", "gift");
        Put("saves/Brilliant Diamond/SaveData.bin", "save");
        File.AppendAllText(Ini(root), "of_later=1\n");
        string before = All(root);
        int ran = 0;
        PcFolder.Step Sorted(Action<string> also = null) => new()
        {
            From = 1, What = "sort the gifts", Changes = new[] { "gifts", "gifts sorted", "settings.ini" },
            Run = r =>
            {
                ran++;
                Directory.Move(Path.Combine(r, "gifts"), Path.Combine(r, "gifts sorted"));
                File.WriteAllText(Path.Combine(r, "settings.ini"), "changed");
                also?.Invoke(r);
            }
        };
        var second = new PcFolder.Step { From = 2, What = "a second one", Changes = new[] { "gifts sorted" }, Run = r => File.WriteAllText(Path.Combine(r, "gifts sorted", "b"), "2") };

        string problem = PcFolder.Open(root, new[] { Sorted(r => throw new IOException("the disk is full.")) }, 2);
        Expect(problem.Contains("sort the gifts") && problem.Contains("the disk is full.") && ran == 1 && All(root) == before, "folder: a step that fails leaves everything as it was");
        // cut off in the middle: the next start undoes it and does it again, an older Lustre just undoes it
        void CutOff()
        {
            string copy = Path.Combine(root, "saves", ".step-2");
            CopyAll(Path.Combine(root, "gifts"), Path.Combine(copy, "files", "gifts"));
            CopyAll(Path.Combine(root, "settings.ini"), Path.Combine(copy, "files", "settings.ini"));
            File.WriteAllLines(Path.Combine(copy, "changes.txt"), new[] { "+gifts", "-gifts sorted", "+settings.ini" });
            Directory.Move(Path.Combine(root, "gifts"), Path.Combine(root, "gifts sorted"));
            File.WriteAllText(Path.Combine(root, "settings.ini"), "half");
        }
        CutOff();
        Expect(PcFolder.Open(root) == null && All(root) == before, "folder: a step cut off is undone, whichever version starts next");
        CutOff();
        Expect(PcFolder.Open(root, new[] { Sorted(), second }, 3) == null, "folder: two steps");
        Expect(File.ReadAllText(Path.Combine(root, "gifts sorted", "a.wb8")) == "gift" && File.ReadAllText(Path.Combine(root, "gifts sorted", "b")) == "2" && !Directory.Exists(Path.Combine(root, "gifts")) &&
               File.ReadAllText(Path.Combine(root, "saves", "before layout 2", "files", "settings.ini")) == "fps=30\nnew_key=1\n" && Directory.Exists(Path.Combine(root, "saves", "before layout 3")) &&
               File.ReadAllText(Path.Combine(root, "saves", "Brilliant Diamond", "SaveData.bin")) == "save", "folder: both done, with a copy of what they changed");
        Expect(File.ReadAllText(Ini(root)).Contains("layout=3\n") && File.ReadAllText(Ini(root)).Contains("of_later=1\n"), "folder: its number, and the lines it does not know");
        string after = All(root);
        Expect(PcFolder.Open(root, new[] { Sorted(), second }, 3) == null && All(root) == after, "folder: nothing to do at the next start");

        // an older Lustre
        Expect(PcFolder.Open(root) is string newer && newer.Contains("newer version of Lustre") && All(root) == after, "folder: a newer one is left untouched");
        // the number lost, or never there
        foreach (string text in new[] { null, "", "\u0000\u0001 not ours", "layout=x\nfolder.a=b\n" })
        {
            if (text == null) File.Delete(Ini(root)); else File.WriteAllText(Ini(root), text);
            Expect(PcFolder.Open(root) == null && File.ReadAllText(Ini(root)).Contains("layout=1\n"), "folder: without its number it is the first form (" + text + ")");
        }
        Expect(File.ReadAllText(Ini(root)).Contains("folder.a=b\n") && File.ReadAllText(Ini(root) + ".unread").StartsWith("layout=x"), "folder: what can still be read stays, and the file as it was");
        File.WriteAllText(Ini(root), "layout=\nrelease=99\n");
        Expect(PcFolder.Open(root) != null, "folder: a newer release without a layout number");
    }

    static void CopyAll(string from, string to)
    {
        if (File.Exists(from)) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(from, to); return; }
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
    }

    static void SaveFolders(string saves)
    {
        string Ask(string id, string title) { PcFolder.Forget(); return PcFolder.SaveFolder(saves, id, title); }
        void Save(string folder) { Directory.CreateDirectory(Path.Combine(saves, folder)); File.WriteAllText(Path.Combine(saves, folder, "SaveData.bin"), folder); }
        PcFolder.Titles = () => new[] { "Brilliant Diamond", "Shining Pearl", "Luminescent Platinum" };
        Expect(Ask("luminescent", "Luminescent Platinum") == "Luminescent Platinum" && PcFolder.Unclear("luminescent") == null, "save folder: the title");
        Save("Luminescent Platinum");
        Expect(Ask("luminescent", "Luminescent Platinum: Next/3") == "Luminescent Platinum" && PcFolder.Unclear("luminescent") == null, "save folder: a new title finds the old folder");
        Expect(PcFolder.SaveFolder(saves, "luminescent", "Something else") == "Luminescent Platinum", "save folder: the same for the whole run");
        Expect(Ask("luminescent", null) == "Luminescent Platinum" && Ask("other", null) == "other" && !File.ReadAllText(Path.Combine(saves, "Lustre.ini")).Contains("other"),
               "save folder: also when the mod cannot be read");
        PcFolder.SaveFolder(saves, "other", null);
        Expect(PcFolder.SaveFolder(saves, "other", "Other Mod") == "Other Mod", "save folder: its title once it is known");
        Expect(Ask("luminescent@pearl", "Luminescent Platinum (Shining Pearl)") == "Luminescent Platinum (Shining Pearl)", "save folder: the other edition's own");
        Expect(Ask("copy", "Luminescent Platinum") == "Luminescent Platinum (copy)", "save folder: never one that another game has");

        // two folders for one game: asked, whatever the answer nothing moves, and asked once only
        Save("Luminescent Platinum 3");
        Expect(Ask("luminescent", "Luminescent Platinum 3") == "Luminescent Platinum" && PcFolder.Unclear("luminescent").SequenceEqual(new[] { "Luminescent Platinum", "Luminescent Platinum 3" }), "save folder: two are asked about");
        PcFolder.Belongs(saves, "luminescent", "Luminescent Platinum 3", "Luminescent Platinum");
        Expect(Ask("luminescent", "Luminescent Platinum 3") == "Luminescent Platinum" && PcFolder.Unclear("luminescent") == null, "save folder: the old one was chosen");
        PcFolder.Belongs(saves, "luminescent", "Luminescent Platinum 3", "Luminescent Platinum 3");
        Expect(Ask("luminescent", "Luminescent Platinum 3") == "Luminescent Platinum 3" && PcFolder.Unclear("luminescent") == null, "save folder: the new one was chosen");
        Expect(File.ReadAllText(Path.Combine(saves, "Luminescent Platinum", "SaveData.bin")) == "Luminescent Platinum", "save folder: the other one is still there");

        // the list is lost, and the title is another one
        foreach (string lost in new[] { null, "\u0000garbage" })
        {
            if (lost == null) File.Delete(Path.Combine(saves, "Lustre.ini")); else File.WriteAllText(Path.Combine(saves, "Lustre.ini"), lost);
            Save("Coronet Platinum");
            Expect(Ask("luminescent", "Luminescent Platinum 3") == "Luminescent Platinum 3" && PcFolder.Unclear("luminescent") == null, "save folder: by its title without the list");
            Expect(Ask("coronet-platinum", "Coronet Platinum II") == "Coronet Platinum II" && PcFolder.Unclear("coronet-platinum").SequenceEqual(new[] { "Coronet Platinum" }),
                   "save folder: a save that no game is known for is asked about");
        }
        Expect(!Directory.Exists(Path.Combine(saves, "Coronet Platinum II")), "save folder: nothing is made before the answer");
        PcFolder.Belongs(saves, "coronet-platinum", "Coronet Platinum II", null);
        Expect(Ask("coronet-platinum", "Coronet Platinum II") == "Coronet Platinum II" && PcFolder.Unclear("coronet-platinum") == null, "save folder: none of them, asked once");
        // a game whose title's folder belongs to another game, and a save that no game is known for: with "none of them" too it gets one of its own
        File.AppendAllText(Path.Combine(saves, "Lustre.ini"), "folder.first=Shared\nfolder.third=Shared (second)\n");
        Save("Shared");
        Save("Old copy");
        Expect(Ask("second", "Shared") == "Shared (second 2)" && PcFolder.Unclear("second").Contains("Old copy"), "save folder: asked, with a name no other game has");
        PcFolder.Belongs(saves, "second", "Shared", null);
        Expect(Ask("second", "Shared") == "Shared (second 2)" && PcFolder.Unclear("second") == null && Ask("first", "Shared") == "Shared", "save folder: none of them, and still not another game's");
        Directory.CreateDirectory(Path.Combine(saves, "Reformed", "being written"));
        File.WriteAllText(Path.Combine(saves, "Reformed", "being written", "SaveData.bin"), "cut off");
        Expect(Ask("reformed-platinum", "Reformed Platinum") == "Reformed Platinum" && PcFolder.Unclear("reformed-platinum").Contains("Reformed"), "save folder: a save that was being written counts");
        File.AppendAllText(Path.Combine(saves, "Lustre.ini"), "folder.bad=../outside\nfolder.worse=/etc\n");
        Expect(Ask("bad", "Bad") == "Bad" && Ask("worse", "Worse") == "Worse", "save folder: never a path");
    }

    // ------------------------------------------------------------------ the first release

    const string Me = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Friend = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    static byte[] Hash => new byte[16];

    // A folder as Lustre leaves it, with made-up content: written by the real code where that runs without the game. (Only for a release that is not
    // out yet: test_updates.py.)
    static void MakeFirstRelease(string root)
    {
        void Put(string rel, byte[] bytes) { string at = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(at)); File.WriteAllBytes(at, bytes); }
        PcFrameRate.SettingsPath = Path.Combine(root, "settings.ini");
        void Text(string rel, string text) => Put(rel, Encoding.UTF8.GetBytes(text));
        PcFolder.Forget();
        PcFolder.Titles = () => new[] { "Brilliant Diamond", "Luminescent Platinum" };
        Directory.CreateDirectory(root);
        Expect(PcFolder.Open(root) == null, "make: folder");
        string saves = Path.Combine(root, "saves");
        foreach (var (id, title) in new[] { ("vanilla", "Brilliant Diamond"), ("luminescent", "Luminescent Platinum") }) PcFolder.SaveFolder(saves, id, title);
        foreach (string game in new[] { "Brilliant Diamond", "Luminescent Platinum" })
            foreach (string save in new[] { "SaveData.bin", "Backup.bin" }) Text("saves/" + game + "/" + save, "made-up " + save + " of " + game + "\n");
        ZukanFormEx.Reset();
        ZukanFormEx.Flags(1017, false)[2] = true;
        ZukanFormEx.SeeSex(1017, 1, 2, false, false);
        NatDex.Rifts.Set.Day = 20811;
        NatDex.Rifts.Set.Given.Add(25);
        Mega.BondEncounter.LastDay = 20810;
        Put("saves/Luminescent Platinum/SaveData.bin.dexex", ZukanFormEx.BuildSaveFile(Hash));
        Text("saves/Brilliant Diamond/SaveData.bin.nuzlocke", "NZLK\t1\nstate\tactive\nend\t00000000\n");
        Text("saves/Brilliant Diamond/randomizer.txt", "mode=1\ndegree=50\nseed=00000000DEADBEEF\n");
        Text("saves/Brilliant Diamond/backups/2026-12-25 10.00.00/SaveData.bin", "a backup\n");
        Text("saves/Luminescent Platinum/earlier saves/2026-12-25 11.00.00_replaced/SaveData.bin", "an earlier one\n");
        PcSettingsIni.Set("# frames per second", "fps=60");
        PcSettingsIni.Set(null, "game=luminescent", "key_a=Space", "outfits_luminescent=fc0001_00:playable-characters-g01/fc0100", "natdex_dump_violet=tid:0100000000000000|/games/violet");
        MpKnownPlayers.UseFile(Path.Combine(saves, "Multiplayer", "known_players.txt"));
        MpKnownPlayers.Allow(Me, "Luna");
        MpKnownPlayers.Block(Friend, "Lucas");
        MpProfiles.UseFile(Path.Combine(saves, "Multiplayer", "profiles.txt"));
        MpProfiles.Add("Evening", new MpHostSettings { Name = "Luna's", MaxPlayers = 4 });
        MpIdentity.UseFile(Path.Combine(saves, "Multiplayer", "identity.key"));
        Expect(MpIdentity.EnsureSaved(out _), "make: identity");
        MpSavedSessions.UseFile(Path.Combine(saves, "Multiplayer", "sessions.txt"));
        MpSavedSessions.Joined(MpIdentity.P256, MpIdentity.Mine.PublicKey, "host.example", 7777, "Luna's", new byte[16], new byte[32], true);
        MpSavedSessions.SetFavourite(MpIdentity.Mine.Id, true);
        new MpTradeJournal { State = 2, Deal = 77, Trainer = 12345, Name = "Luna", Other = "Lucas", Session = new byte[32], Tray = 3, Pos = 4, MyHash = new byte[32], TheirCore = new byte[328] }
            .Write(Path.Combine(saves, "Multiplayer", "trade.journal"));
        using (var file = PcConvert.PackFile.Write(Path.Combine(root, "data", "Luminescent Platinum.lustre")))
        {
            file.Put("Lustre/mod.json", Encoding.UTF8.GetBytes("{ \"format\": 1, \"id\": \"luminescent\", \"title\": \"Luminescent Platinum\" }"));
            foreach (var (fact, value) in new[] { ("kind", "mod"), ("title", "Luminescent Platinum"), ("ready", "1") }) file.SetFact(fact, value);
            file.Commit();
        }
        Text("mods/Playable Characters G01/Lustre/mod.json", "{ \"format\": 1, \"id\": \"playable-characters-g01\", \"title\": \"Playable Characters G01\" }");
        Text("gifts/card.wb8", "a card\n");
        Text("screenshots/2026-12-25.png", "a picture\n");
        if (Directory.Exists(Path.Combine(root, "cache"))) Directory.Delete(Path.Combine(root, "cache"), true);
    }

    // The same folder opened by the version that is here: everything is there, and what need not change has not changed.
    static void FirstRelease(string root)
    {
        string saves = Path.Combine(root, "saves"), multiplayer = Path.Combine(saves, "Multiplayer");
        var before = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        Expect(File.ReadAllText(Ini(root)).Contains("layout=1\n") && before.Count > 15, "first release: the folder");
        PcFrameRate.SettingsPath = Path.Combine(root, "settings.ini");
        PcFolder.Forget();
        PcFolder.Titles = () => new[] { "Brilliant Diamond", "Luminescent Platinum: Another Title" };
        Expect(PcFolder.Open(root) == null, "first release: opens");
        string Save(string id, string title) => Path.Combine(saves, PcFolder.SaveFolder(saves, id, title));
        string diamond = Save("vanilla", "Brilliant Diamond"), luminescent = Save("luminescent", "Luminescent Platinum: Another Title");
        Expect(PcFolder.Unclear("vanilla") == null && PcFolder.Unclear("luminescent") == null, "first release: nothing to ask");
        Expect(File.ReadAllText(Path.Combine(diamond, "SaveData.bin")).Contains("of Brilliant Diamond") && File.ReadAllText(Path.Combine(luminescent, "Backup.bin")).Contains("of Luminescent"), "first release: the saves");
        Expect(File.Exists(Path.Combine(diamond, "SaveData.bin.nuzlocke")) && File.Exists(Path.Combine(diamond, "randomizer.txt")) && Directory.GetDirectories(Path.Combine(diamond, "backups")).Length == 1 &&
               Directory.GetDirectories(Path.Combine(luminescent, "earlier saves")).Length == 1, "first release: what lies with them");
        Expect(ZukanFormEx.ApplyLoaded(File.ReadAllBytes(Path.Combine(luminescent, "SaveData.bin.dexex")), Hash) && ZukanFormEx.Flags(1017, false)[2] && ZukanFormEx.SexSeen(1017, 1, 2, false) &&
               !ZukanFormEx.SexSeen(1017, 0, 2, false) && NatDex.Rifts.Set.Day == 20811 && NatDex.Rifts.Set.Given.Contains(25) && Mega.BondEncounter.LastDay == 20810, "first release: the Pokedex record");
        Expect(PcSettingsIni.Get("fps") == "60" && PcSettingsIni.Get("game") == "luminescent" && PcSettingsIni.Get("key_a") == "Space" && PcSettingsIni.Get("outfits_luminescent") == "fc0001_00:playable-characters-g01/fc0100" &&
               PcSettingsIni.Get("natdex_dump_violet") == "tid:0100000000000000|/games/violet", "first release: the settings");
        MpKnownPlayers.UseFile(Path.Combine(multiplayer, "known_players.txt"));
        Expect(MpKnownPlayers.IsAllowed(Me) && MpKnownPlayers.IsBlocked(Friend), "first release: friends and blocked players");
        MpProfiles.UseFile(Path.Combine(multiplayer, "profiles.txt"));
        Expect(MpProfiles.All.Single().Name == "Evening" && MpProfiles.All[0].Settings.MaxPlayers == 4, "first release: the host's profiles");
        MpIdentity.UseFile(Path.Combine(multiplayer, "identity.key"));
        Expect(MpIdentity.EnsureSaved(out var why) && why == null, "first release: the identity");
        MpSavedSessions.UseFile(Path.Combine(multiplayer, "sessions.txt"));
        var session = MpSavedSessions.All.Single();
        Expect(session.Id == MpIdentity.Mine.Id && session.Address == "host.example" && session.Port == 7777 && session.Name == "Luna's" && session.Favourite && session.PasswordKey.Length == 32 && session.PasswordSalt.Length == 16,
               "first release: the saved sessions");
        var trade = MpTradeJournal.Read(Path.Combine(multiplayer, "trade.journal"), 328, out _).Single();
        Expect(trade.State == 2 && trade.Deal == 77 && trade.Trainer == 12345 && trade.Name == "Luna" && trade.Other == "Lucas" && trade.Tray == 3 && trade.Pos == 4, "first release: the unfinished trade");
        using (var file = PcConvert.PackFile.Read(Path.Combine(root, "data", "Luminescent Platinum.lustre")))
            Expect(file.Fact("kind") == "mod" && file.Fact("ready") == "1" && file.TryGet("Lustre/mod.json", out var entry) && Encoding.UTF8.GetString(file.Bytes(entry)).Contains("luminescent"), "first release: a data file");
        foreach (var (file, bytes) in before)
            if (file != Ini(root)) Expect(File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(bytes), "first release: untouched, " + Path.GetRelativePath(root, file));
    }
}
