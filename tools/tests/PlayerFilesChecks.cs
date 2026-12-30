// The files a player brings - gifts, songs, a game's music - and two rules of texts and settings, without the game (test_player_files.py).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PcMusic;
using PcPlatform;

namespace UnityEngine { static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } } }
namespace DPData { static class MysteryGiftData { public const int DataSize = 732; } }
namespace PcConvert { static class PackFiles { public static string OnDisk(string path, string what) => path; public static bool Exists(string path) => File.Exists(path); public static string[] ReadAllLines(string path) => File.ReadAllLines(path); } }
namespace PcPlatform
{
    static class PcPaths { public static string UserDir, Gifts; }
    static class PcMusicPlayer { public static string GamesFolder; }
    static class PcPhoneWays { public static string Room; public static string NoRoom(string folder, long needs) => Room; }
    static class PcConfig { public static void Log(string s) { } }
    static class PcMods { public const string Game = "vanilla"; }
    static class PcSaveFiles { public static string Folder(string id) => id; }
    static class PcClosing { sealed class None : IDisposable { public void Dispose() { } } public static IDisposable Writing() => new None(); }
    static class PcStartMenuWords { public static string W(string english, params object[] args) => string.Format(english, args); }
    // (what the next start finds when the app is ended during the work last begun)
    static class PcStageLog
    {
        public sealed class Ended { public string What; }
        public static Ended Stopped;
        public static void Begin(string what, int workers) => Stopped = new Ended { What = what };
        public static void Next(string stage) { }
        public static void Failure(string what, string where) { }
        public static void End(string how) { }
    }
}
namespace PcMusic
{
    class NdsMusic { }
    static class MusicSources
    {
        public static string NameOf(string game) => game == "swsh" ? "Sword and Shield" : null;
        public static int SizeOf(string game) => 1;
        public static int ReaderOf(string game) => 1;
    }
    sealed class Source : IMusicSource
    {
        public IReadOnlyList<(string id, string name)> Games => null;
        public IReadOnlyList<string> Endings => null;
        public string Recognise(string path) => null;
        public ITrackReader Open(string file, string part) => null;
        public List<MusicTrack> Import(string path, string game, string folder, MusicWanted want, Action<string> say, Action<float> progress, CancellationToken stop)
        {
            var t = new MusicTrack { Id = "a", Title = "A", File = "a.x" };
            if (want != null && !want(t, 1)) return new List<MusicTrack>();
            File.WriteAllText(Path.Combine(folder, t.File), path);
            return new List<MusicTrack> { t };
        }
    }
}

// The game's side of the randomizer: nothing of it runs here.
namespace Dpr.Field { public class EncountResult { public enum BtlType { MovePoke } public BtlType Type; public Pml.MonsNo[] Enemy; public int[] Level; } }
namespace XLSXContent
{
    public class PersonalTable { public class Row { public bool valid_flag; public int monsno, basic_hp, basic_atk, basic_def, basic_agi, basic_spatk, basic_spdef; } public Row[] Personal; }
    public class EvolveTable { public class Row { public int[] ar; } public Row[] Evolve; }
    public class SheetDistributionTable { public int[] BeforeMorning, BeforeDaytime, BeforeNight, AfterMorning, AfterDaytime, AfterNight, Fishing, PokemonTraser, HoneyTree; }
}
namespace Pml { public enum MonsNo { } public static class MonsLimit { public const int End = 493, TamagoNo = 494, DameTamagoNo = 495; } }
namespace Pml.Personal { public static class PersonalSystem { public static XLSXContent.PersonalTable Pc_AllPersonal => null; public static XLSXContent.EvolveTable Pc_AllEvolve => null; } }
public static class PlayerWork { public static int zoneID => 0; }

// The game's message texts: every letter as wide as its number here.
namespace Dpr.Message
{
    public class StyleInfo { public int fontSize, maxWidth, colorIndex; }
    public class TagData { }
    public class WordData { public MessageEnumData.WordDataPatternID patternID; public MessageEnumData.MsgEventID eventID; public string str; public float strWidth; }
    public static class MessageEnumData { public enum WordDataPatternID { Str, Event } public enum MsgEventID { End, ScrollPage, NewLine } }
    public class LabelData { public int labelIndex, arrayIndex; public string labelName; public StyleInfo styleInfo; public int[] attributeValueArray; public TagData[] tagDataArray; public WordData[] wordDataArray; }
    public class MessageMsgFile { public int LanguageID => 0; public LabelData[] GetAllLabelDataArray() => null; }
    public class MessageTextParseDataModel { public void SetLabelData(LabelData l, int language) { } public void ApplyFormat() { } }
    public class MessageManager { public static MessageManager Instance => null; public int UserLanguageID => 0; public MessageMsgFile GetMsgFile(string name) => null; }
    public class FontAssetInfo { public class Asset { public (int pointSize, int) creationSettings = (1, 0); } public Asset fontAsset = new Asset(); }
    public class FontManager { public static readonly FontManager Instance = new FontManager(); public FontAssetInfo GetFontAssetInfo() => new FontAssetInfo(); }
    public static class MessageHelper { public static float CheckMessageWidth(FontAssetInfo f, string s, float scale) => s.Sum(c => c == 'i' || c == ' ' ? 1f : c == 'W' ? 3f : 2f); }
}
namespace Dpr.MsgWindow
{
    public class MsgWindow { public void CloseWindow() { } }
    public class MsgWindowParam { public Dpr.Message.MessageMsgFile useMsgFile; public Dpr.Message.MessageTextParseDataModel textDataModel; public bool inputEnabled, inputCloseEnabled; public Action onFinishedCloseWindow, onFinishedShowAllMessage; }
    public static class MsgWindowManager { public static MsgWindow OpenMsg(MsgWindowParam p) => null; public static void OpenYesNoMenu(Action<int> on) { } }
}

static class PlayerFilesChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception(what); }

    static int Main(string[] args)
    {
        string root = args[0];
        Gifts(Path.Combine(root, "gifts"));
        Songs(Path.Combine(root, "songs"));
        GameMusic(Path.Combine(root, "games"));
        EndedLook(Path.Combine(root, "user"));
        Lines();
        Randomizers();
        Console.Write("ok");
        return 0;
    }

    // What is said to be there is also read; one more than fit is refused.
    static void Gifts(string folder)
    {
        PcPaths.Gifts = folder;
        string from = folder + "-from";
        Directory.CreateDirectory(from);
        string Card(string name, int records) { string f = Path.Combine(from, name); File.WriteAllBytes(f, new byte[records * 732]); return f; }
        int Read() => (PcGiftFiles.Read(out _)?.Length ?? 0) / 732;
        Expect(PcGiftFiles.Add(Card("a.wb8", 2047)) == null && PcGiftFiles.Add(Card("y.wb8", 1)) == null && Read() == 2048, "gifts: as many as fit");
        string why = PcGiftFiles.Add(Card("z.wb8", 1));
        Expect(why != null && why.Contains("too many") && !File.Exists(Path.Combine(folder, "z.wb8")) && Read() == 2048, "gifts: one more is refused: " + why);
        Expect(PcGiftFiles.Add(Card("a.wb8", 2000)) == null && Read() == 2001, "gifts: a file of the same name is replaced, not counted twice");
        File.WriteAllBytes(Path.Combine(folder, "other.bin"), new byte[3000 * 732]);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "no gift");
        Expect(PcGiftFiles.Add(Card("z.wb8", 1)) == null && Read() == 2002, "gifts: files that are never read take no place");
        Expect(PcGiftFiles.Add(Path.Combine(folder, "notes.txt")).Contains("not a gift"), "gifts: another file");
    }

    static void Songs(string folder)
    {
        string a = Path.Combine(folder + "-a", "song.mp3"), b = Path.Combine(folder + "-b", "song.mp3");
        foreach (string f in new[] { a, b }) Directory.CreateDirectory(Path.GetDirectoryName(f));
        Directory.CreateDirectory(folder);
        byte[] Song(byte mark) { var s = new byte[200000]; s[^1] = mark; return s; }
        File.WriteAllBytes(a, Song(1));
        File.WriteAllBytes(b, Song(2));
        string There() => string.Join(",", Directory.GetFiles(folder).Select(f => Path.GetFileName(f) + "=" + File.ReadAllBytes(f)[^1]).OrderBy(x => x, StringComparer.Ordinal));
        Expect(PcMusicImport.TakeSongs(new[] { a }, folder) == null && There() == "song.mp3=1", "songs: taken: " + There());
        Expect(PcMusicImport.TakeSongs(new[] { b, a, b }, folder) == null && There() == "2 song.mp3=2,song.mp3=1", "songs: another one of that name does not replace it, the same one is there already: " + There());
        Expect(PcMusicImport.TakeSongs(new[] { Path.Combine(folder, "song.mp3") }, folder) == null && There() == "2 song.mp3=2,song.mp3=1", "songs: one from the folder itself");
        // the copy fails: what was there stays, and no half song
        Expect(PcMusicImport.TakeSongs(new[] { Path.Combine(folder + "-a", "gone.mp3") }, folder) != null && There() == "2 song.mp3=2,song.mp3=1", "songs: one that cannot be read");
        PcPhoneWays.Room = "full";
        File.WriteAllBytes(b, Song(3));
        Expect(PcMusicImport.TakeSongs(new[] { b }, folder) == "full" && There() == "2 song.mp3=2,song.mp3=1", "songs: no room");
        PcPhoneWays.Room = null;
    }

    static PcMusicImport Done(PcMusicImport import)
    {
        import.Start();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!import.Finished) { Expect(clock.ElapsedMilliseconds < 20000, "an import that does not end"); Thread.Sleep(5); }
        Expect(import.Problem == null, "an import: " + import.Problem);
        return import;
    }

    // An earlier import beside the one that replaced it (it could not be deleted then) never comes back.
    static void GameMusic(string folder)
    {
        PcMusicPlayer.GamesFolder = folder;
        string place = Path.Combine(folder, "swsh"), old = Path.Combine(folder, ".old-swsh");
        void Left() { Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(old, MusicTable.FileName), "old"); }
        Done(new PcMusicImport(new Source(), "swsh", "first"));
        Left();
        Expect(PcMusicImport.Delete("swsh") == null, "music: deleted");
        PcMusicImport.PutBack();
        Expect(!Directory.Exists(place) && !Directory.Exists(old), "music: and it stays deleted");
        Done(new PcMusicImport(new Source(), "swsh", "second"));
        Left();
        PcMusicImport.PutBack();
        Expect(!Directory.Exists(old) && File.ReadAllText(Path.Combine(place, "a.x")) == "second", "music: what was replaced goes at the next start");
        Directory.Move(place, old);
        PcMusicImport.PutBack();
        Expect(!Directory.Exists(old) && File.ReadAllText(Path.Combine(place, "a.x")) == "second", "music: a replacing that was cut off is put back");
    }

    // The app ended while it looked what a game copy has: the copy is still there to begin again.
    static void EndedLook(string user)
    {
        PcPaths.UserDir = user;
        Directory.CreateDirectory(PcPickedCopy.Folder);
        string copy = Path.Combine(PcPickedCopy.Folder, "game.3ds");
        File.WriteAllText(copy, "a game");
        var look = PcMusicImport.Look(new Source(), "swsh", copy);
        while (!look.Finished) Thread.Sleep(5);
        Expect(look.Found.Count == 1 && PcStageLog.Stopped.What.StartsWith("music"), "music: a look");
        PcPickedCopy.Tidy();
        Expect(PcPickedCopy.Here() == copy, "music: the copy of an ended look stays for the next try");
    }

    static void Lines()
    {
        var m = new Nuzlocke.NzText.Measure(null) { Limit = 10f };
        void Is(string text, params string[] lines)
        {
            var got = Nuzlocke.NzText.Wrap(text, m);
            Expect(got.SequenceEqual(lines), "lines: \"" + text + "\": " + string.Join(" | ", got));
            foreach (string l in got) Expect(m.Width(l) <= m.Limit, "lines: \"" + l + "\" is too wide");
        }
        Is("iW ii W", "iW ii", "W");
        Is("aaaaaaa", "aaaaa", "aa");
        Is("aaaaa,a", "aaaa", "a,a");           // (no line begins with a comma)
        Is("iW!!!!", "iW!!!", "!");             // (what would come along has no room there)
    }

    static void Randomizers()
    {
        PcRandomizer.Settings S(Action<PcRandomizer.Settings> with = null)
        {
            var s = new PcRandomizer.Settings { Mode = PcRandomizer.RMode.Global, Seed = 7 };
            with?.Invoke(s);
            return s;
        }
        PcRandomizer.Settings Off(Action<PcRandomizer.Settings> with = null) => S(s => { s.Mode = PcRandomizer.RMode.Off; with?.Invoke(s); });
        void Same(bool same, PcRandomizer.Settings a, PcRandomizer.Settings b, string what) => Expect(a.PlaysAs(b) == same && b.PlaysAs(a) == same, "randomizer: " + what);
        Same(true, S(), S(), "the same");
        foreach (var (name, with) in new (string, Action<PcRandomizer.Settings>)[]
        {
            ("the seed", s => s.Seed = 8), ("the stage", s => s.KeepStage = false), ("legendaries", s => s.Legendaries = true), ("starters", s => s.Starters = PcRandomizer.RStarters.Any),
            ("statics", s => s.Statics = true), ("gifts", s => s.Gifts = true), ("the degree", s => s.Degree = 100), ("the mode", s => s.Mode = PcRandomizer.RMode.Area),
            ("wild levels", s => s.WildLevelPct = 10), ("trainer levels", s => s.TrainerLevelPct = 10), ("fully evolved", s => s.FullyEvolvedLevel = 30),
        }) Same(false, S(), S(with), name);
        Same(true, Off(), Off(s => { s.Seed = 0; s.Gifts = true; s.Degree = 100; }), "off is off, whatever else is set");
        Same(false, Off(s => s.FullyEvolvedLevel = 30), Off(s => { s.FullyEvolvedLevel = 30; s.Seed = 8; }), "off, but the seed picks what a Pokemon evolves into");
        Same(false, Off(), Off(s => s.WildLevelPct = 10), "off, but other levels");
        Expect(PcRandomizer.Unpack(PcRandomizer.Pack(S(s => s.Gifts = true))).PlaysAs(S(s => s.Gifts = true)), "randomizer: as the host sends it");
    }
}
