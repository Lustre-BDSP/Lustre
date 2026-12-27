#if !SWITCH
// PC platform layer: the Music menu's Import tab. NOT shipped code.
//   left: My files, Choose a game copy, and every game Lustre can read music from, with how many songs of it are there.
//   right, by what is open on the left: the own files' folder; the folders of this computer, to a game copy; a game's songs kind by kind (Import again, Delete).
//   A game copy chosen: what it has, kind by kind, to be left out or taken; then the import's progress, and what came of it.
using System;
using System.Collections.Generic;
using System.IO;
using PcMusic;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcMusicScreen
    {
        const int RowOwn = 0, RowBrowse = 1, RowGames = 2;
        enum Doing { Row, Work, Pick, Note }

        int importRow = RowBrowse;
        Doing doing;
        string note;                                        // Note, and a line in the box while browsing
        readonly Folders files = new Folders { Accepts = p => Array.IndexOf(FilesShown, Path.GetExtension(p).ToLowerInvariant()) >= 0 };
        (IMusicSource source, string game) here;            // the game the shown folder is
        PcMusicImport import;
        (IMusicSource source, string game, string path) ask;        // the copy chosen, not yet imported
        List<(MusicTrack track, long bytes)> found;         // Pick: what it has
        readonly HashSet<int> off = new HashSet<int>();     // ... the kinds that stay out

        /// <summary>Where the search for a game copy begins (tests change it).</summary>
        public static string FirstFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static readonly string[] FilesShown = { ".nds", ".3ds", ".cci", ".cxi", ".app" };

        static (string id, string name)[] importGames;
        static (string id, string name)[] ImportGames
        {
            get
            {
                if (importGames != null) return importGames;
                var list = new List<(string, string)>();
                foreach (var s in MusicSources.All) list.AddRange(s.Games);
                return importGames = list.ToArray();
            }
        }

        bool Working => doing == Doing.Work;

        static MusicLibrary.Game Imported(string id) => Lib.Games.Find(g => g.Id == id);

        // imported by an older reader: it plays all the same
        internal static bool IsOld(MusicLibrary.Game g) => g != null && g.Reader < MusicSources.ReaderOf(g.Id);

        void OpenRow(int row)
        {
            Quiet();
            importRow = row;
            asked = null;
            if (doing != Doing.Work) { doing = Doing.Row; note = null; ask = default; }
            if (row == RowBrowse && !files.Read) Browse(FirstFolder);
        }

        // B within the tab; false: out of the menu
        bool ImportBack()
        {
            switch (doing)
            {
                case Doing.Work: import?.Cancel(); return true;
                case Doing.Pick: case Doing.Note: doing = Doing.Row; note = null; ask = default; Go(Left.Prefix + importRow); return true;
            }
            if (importRow == RowBrowse && Here?.Group == 1 && files.Dir != null) { Up(); return true; }
            return false;
        }

        void ImportPage()
        {
            ImportRows();
            d.Sheet(Window);
            if (doing == Doing.Work) WorkWindow();
            else if (doing == Doing.Pick) PickWindow();
            else if (doing == Doing.Note) NoteWindow();
            else if (importRow == RowOwn) OwnWindow();
            else if (importRow == RowBrowse) FilesWindow();
            else GameWindow();
        }

        void ImportRows()
        {
            Left.Count = RowGames + ImportGames.Length;
            foreach (int i in Left.Shown())
            {
                int k = i;
                bool open = i == importRow;
                LeftRow(i, open, out var r);
                string name;
                if (i < RowGames)
                {
                    d.Tile(i == RowOwn ? "note" : "down", r.x + 7f, r.y + 4f, 25f, Look.Tile);
                    name = W(i == RowOwn ? "My files" : "Choose a game copy");
                }
                else
                {
                    d.Cover(PcMenuCovers.Of(ImportGames[i - RowGames].id), r.x + 7f, r.y + 4f, 25f);
                    name = ImportGames[i - RowGames].name;
                }
                var has = Imported(i == RowOwn ? MusicLibrary.OwnId : i >= RowGames ? ImportGames[i - RowGames].id : "");
                LeftWords(r, name, open, has != null ? 74f : 10f);
                if (has != null) d.Pill(new Rect(r.xMax - 66f, r.y + 6f, 60f, 21f), IsOld(has) ? W("Again") : has.Tracks.Count.ToString(), IsOld(has) ? Hex(0xDC5348) : Look.Tile);
                if (!Working) Add(new Spot { Key = Left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => { if (importRow != k || doing != Doing.Row) OpenRow(k); } });
            }
            Listed(Left);
        }

        void Paragraph(string words) => d.Say(new Rect(Bar.x + 14f, 136f, Bar.width - 28f, 360f), words, 21f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);

        // ---- the own files

        void OwnWindow()
        {
            Heading("note", W("My files"), "", 0f);
            string text;
            try
            {
                string folder = PcMusicPlayer.MakeOwnFolder();
                text = W("Put your music files (.mp3, .ogg, .wav, .m4a) into this folder:\n{0}\n\nFiles in one of its folders, \"Wild battles\" for example, are also played there with Shuffle. Then press Read again.", PcStartMenu.ShortPath(folder)) +
                       "\n\n" + W("{0} songs", Imported(MusicLibrary.OwnId)?.Tracks.Count ?? 0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { text = e.Message; }
            Paragraph(text);
            Strip(W("My files"), 24f);
            BoxWords(W("New files are found when Lustre starts, or with Read again."));
            BoxButtons((W("Read again"), "again", MenuLayer.Tone.Blue, PcMusicPlayer.Reload));
        }

        // ---- a game that is there, or not yet

        void GameWindow()
        {
            var (id, name) = ImportGames[importRow - RowGames];
            var has = Imported(id);
            Heading("folder", name, has != null ? W("{0} songs", has.Tracks.Count) : "", 0f);
            if (has == null)
            {
                Paragraph(W("Not imported yet. Its music takes about {0} MB.", MusicSources.SizeOf(id)) + "\n\n" + W("Lustre reads it from your own copy of the game."));
                Strip(name, 24f);
                BoxButtons((W("Choose a game copy"), "browse", MenuLayer.Tone.Blue, () => { OpenRow(RowBrowse); Go("f 0"); }));
                return;
            }
            var many = new int[Kinds.Length];
            foreach (var e in Lib.All) if (e.Of == has) many[KindOf(e)]++;
            int at = 0;
            for (int i = 0; i < many.Length; i++)
                if (many[i] > 0 && at < 18)
                {
                    var r = FilePlace(at++);
                    d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                    d.Tile(KindGlyph(i), r.x + 8f, r.y + 6f, 26f, Look.Tile);
                    d.Say(new Rect(r.x + 44f, r.y, r.width - 110f, r.height), W(Kinds[i].label), 18.5f, Ink);
                    d.Say(new Rect(r.xMax - 66f, r.y, 56f, r.height), many[i].ToString(), 17f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                }
            Strip(name, 24f);
            string better = MusicSources.Better(id);
            BoxWords(IsOld(has) ? W("This version of Lustre reads this game better. Imported again, it improves; until then it plays as before.") + (better != null ? " " + W(better) : "")
                : W("Import again to choose other kinds of songs. Deleting takes its songs out of Lustre; your game copy stays as it is."));
            BoxButtons((W("Import again"), "browse", MenuLayer.Tone.Blue, () => { OpenRow(RowBrowse); Go("f 0"); }), (W(asked == "delete" ? "Sure?" : "Delete"), "delete", MenuLayer.Tone.Red, () =>
            {
                if (!Sure("delete")) return;
                PcMusicPlayer.Drop();
                string problem = PcMusicImport.Delete(id);
                PcMusicPlayer.Reload();
                if (problem != null) { doing = Doing.Note; note = problem; }
                Go(Left.Prefix + importRow);
            }));
        }

        // ---- the folders of this computer

        void Browse(string folder)
        {
            files.Open(folder);
            note = files.Problem;
            here = folder == null ? default : MusicSources.Recognise(folder);
        }

        void Up()
        {
            int at = files.Up();
            note = files.Problem;
            here = files.Dir == null ? default : MusicSources.Recognise(files.Dir);
            Go(files.Entries.Count == 0 ? Left.Prefix + importRow : "f " + at);
        }

        void FilesWindow()
        {
            Heading("folder", files.Name, "", 0f);
            if (files.Entries.Count == 0) Paragraph(note ?? (here.game == null ? W("No matching files or folders.") : ""));
            DrawFolders(files, Choose);
            Strip(here.game != null ? MusicSources.NameOf(here.game) : W("Choose a game copy"), 24f);
            BoxWords(files.Entries.Count > 0 && note != null ? note : here.game != null ? W("This folder is a copy of this game.")
                : W("Choose your own copy of a game: a .nds or .3ds file, or the folder of a Switch game's files."));
            var buttons = new List<(string, string, MenuLayer.Tone, Action)>();
            if (here.game != null) buttons.Add((W("Import"), "import", MenuLayer.Tone.Blue, () => Look_(here.source, here.game, files.Dir)));
            buttons.Add((W("Up one level"), "up", MenuLayer.Tone.Light, files.Dir == null ? null : Up));
            buttons.Add((W("Home folder"), "home", MenuLayer.Tone.Light, () => { Browse(Folders.Home); Go("f 0"); }));
            buttons.Add((W("Drives"), "drives", MenuLayer.Tone.Light, () => { Browse(null); Go("f 0"); }));
            BoxButtons(buttons.ToArray());
        }

        void Choose(string item)
        {
            if (Directory.Exists(item)) { Browse(item); Go(here.game != null ? "import" : files.Entries.Count > 0 ? "f 0" : "up"); return; }
            var (source, game) = MusicSources.Recognise(item);
            if (game != null) Look_(source, game, item);
            else note = W("This is not a game Lustre can read music from.");
        }

        // ---- what a copy has (seconds), before anything is written

        void Look_(IMusicSource source, string game, string path)
        {
            ask = (source, game, path);
            import = PcMusicImport.Look(source, game, path);
            doing = Doing.Work;
        }

        void Looked(List<(MusicTrack track, long bytes)> what)
        {
            found = what;
            off.Clear();
            doing = Doing.Pick;
            // imported before: the kinds chosen then
            var before = Imported(ask.game);
            if (before != null)
            {
                var kinds = FoundKinds();
                foreach (var (k, _) in kinds) off.Add(k);
                foreach (var e in Lib.All) if (e.Of == before) off.Remove(KindOf(e));
                if (kinds.TrueForAll(k => off.Contains(k.kind))) off.Clear();
            }
            Go("import");
        }

        static bool IsBattle(int k) => Kinds[k].moment == MusicMoment.Victory || Array.Exists(Kinds[k].kinds, x => x.ToString().StartsWith("Battle", StringComparison.Ordinal));

        List<(int kind, int songs)> FoundKinds()
        {
            var many = new int[Kinds.Length];
            foreach (var (t, _) in found) many[KindOf(t)]++;
            var list = new List<(int, int)>();
            for (int i = 0; i < many.Length; i++) if (many[i] > 0) list.Add((i, many[i]));
            return list;
        }

        // MB of what is chosen: by the songs' own sizes, or their share of the whole game's by how long they are
        int FoundSize()
        {
            double bytes = 0, all = 0, seconds = 0, allSeconds = 0;
            foreach (var (t, b) in found)
            {
                all += b; allSeconds += t.Seconds;
                if (!off.Contains(KindOf(t))) { bytes += b; seconds += t.Seconds; }
            }
            double mb = all > 0 ? bytes / 1e6 : allSeconds > 0 ? MusicSources.SizeOf(ask.game) * seconds / allSeconds : 0;
            return mb <= 0 ? 0 : Math.Max(1, (int)Math.Round(mb));
        }

        void PickWindow()
        {
            var kinds = FoundKinds();
            int many = 0;
            string name = MusicSources.NameOf(ask.game);
            Heading("folder", name, "", 0f);
            float high = kinds.Count > 18 ? 378f / ((kinds.Count + 1) / 2) : 42f;          // (at most 23 kinds)
            for (int i = 0; i < kinds.Count; i++)
            {
                var (k, songs) = kinds[i];
                bool on = !off.Contains(k);
                if (on) many += songs;
                var r = new Rect(Bar.x + i % 2 * 378f, 126f + i / 2 * high, 364f, high - 3f);
                float side = Mathf.Min(26f, high - 7f);
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                d.Tile(KindGlyph(k), r.x + 8f, r.center.y - side / 2f, side, on ? Look.Tile : Hex(0x9AA3AD));
                d.Say(new Rect(r.x + 44f, r.y, r.width - 140f, r.height), W(Kinds[k].label), 18.5f, on ? Ink : Soft);
                d.Say(new Rect(r.xMax - 94f, r.y, 50f, r.height), songs.ToString(), 16f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                d.Tick(r.xMax - 36f, r.center.y - side / 2f, side, on);
                Add(new Spot { Key = "k " + i, At = r, Group = 1, A = () => { if (!off.Remove(k)) off.Add(k); } });
            }
            Strip(W("What to import"), 24f);
            BoxWords(many == 0 ? W("{0} songs", 0) : W("{0} songs, about {1} MB", many, FoundSize()));
            void Only(Predicate<int> on) { off.Clear(); foreach (var (k, _) in kinds) if (!on(k)) off.Add(k); }
            BoxButtons((W("Import"), "import", MenuLayer.Tone.Blue, many == 0 ? null : (Action)Start), (W("All songs"), "all", MenuLayer.Tone.Light, () => Only(_ => true)),
                (W("Battles only"), "battles", MenuLayer.Tone.Light, kinds.Exists(k => IsBattle(k.kind)) ? () => Only(IsBattle) : (Action)null), (W("None"), "none", MenuLayer.Tone.Light, () => Only(_ => false)));
        }

        // ---- the import

        void Start()
        {
            var out_ = new HashSet<int>(off);
            import = new PcMusicImport(ask.source, ask.game, ask.path, out_.Count == 0 ? null : t => !out_.Contains(KindOf(t)));
            PcMusicPlayer.Replace(import);
            ask = default;
            doing = Doing.Work;
        }

        void WorkWindow()
        {
            float f = import?.Progress ?? 0f;
            bool looks = import?.Found != null;
            Heading("down", import?.Name ?? "", W(looks ? "Looking for songs" : "Importing"), 0f);
            var c = PcMenuCovers.Of(import?.Game);
            d.Cover(c, Window.center.x - 60f, 176f, 120f);
            d.Gauge(new Rect(Window.center.x - 240f, 336f, 480f, 20f), f, Look.Top, Look.Tile);
            d.Say(new Rect(Window.center.x - 240f, 362f, 480f, 34f), Mathf.RoundToInt(f * 100f) + " %", 22f, Ink, TMPro.TextAlignmentOptions.Center);
            Strip(W(looks ? "Looking for songs" : "Importing"), 24f);
            if (!looks) BoxWords(W("Please keep the original game files: a later version of Lustre can need them again to improve an import."));
            BoxButtons((W("Stop"), "stop", MenuLayer.Tone.Red, () => import?.Cancel()));
        }

        // every frame. True: nothing else happens in it
        bool ImportFrame()
        {
            if (!Working) return false;
            if (import != null && !import.Finished) { if ((shownFor += Time.unscaledDeltaTime) > 0.1f) Draw(); return false; }
            var done = import;
            import = null;
            doing = Doing.Row;
            if (done?.Found != null)
            {
                if (done.Stopped) ask = default;
                else if (done.Problem == null) Looked(done.Found);
                else { ask = default; doing = Doing.Note; note = done.Problem; }
            }
            else if (done != null && !done.Stopped)
            {
                PcMusicPlayer.Reload();
                doing = Doing.Note;
                note = done.Problem ?? W("{0}: {1} songs, {2} MB.", done.Name, done.Tracks, Mathf.RoundToInt(done.Bytes / 1e6f)) + "\n\n" +
                    W("Choose under When it plays: for every moment the original, songs you tick, or any that fit.") + "\n\n" +
                    W("Please keep the original game files: a later version of Lustre can need them again to improve an import.");
            }
            else PcMusicPlayer.Reload();
            Draw();
            return true;
        }

        void NoteWindow()
        {
            Heading("info", W("Import"), "", 0f);
            Paragraph(note ?? "");
            Strip(W("Import"), 24f);
            BoxButtons((W("When it plays"), "when", MenuLayer.Tone.Blue, () => { doing = Doing.Row; note = null; OpenTab(When); }), (W("OK"), "ok", MenuLayer.Tone.Light, () => { doing = Doing.Row; note = null; }));
        }
    }
}
#endif
