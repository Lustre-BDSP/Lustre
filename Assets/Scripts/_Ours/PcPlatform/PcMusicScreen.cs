#if !SWITCH
// PC platform layer: the Music menu (music from other games and the player's own files, PcMusicPlayer), from the X menu's Music item and the start menu. NOT shipped code.
//   When it plays - left: every moment (wild battles, towns, ...) with what plays then; right: the songs that fit it, ticked for My songs; above them Original / My songs / Shuffle.
//   All songs     - left: the games; right: their songs, by kind. A listens, Y: for which moments to use one.
//   Import        - PcMusicScreenImport.cs.      Options - the song's name, one choice for every moment.
// Below, what is heard now.
using System;
using System.Collections.Generic;
using Dpr.UI;
using PcMusic;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcMusicScreen : PcMenuScreen
    {
        readonly bool playing;                              // over the running game (else: the start menu)
        readonly Action leave;

        public PcMusicScreen(BackUpReport w, Func<Transform, UIText> newText, bool playing, Action leave) : base(w, newText)
        {
            this.playing = playing;
            this.leave = leave;
            LoadSongs();
            if (PcTarget.Phone) PcPickedCopy.Tidy();
        }

        const int When = 0, Songs = 1, Import = 2, Settings = 3;
        static readonly (string, Theme)[] tabs = { ("note", Pink), ("folder", Cyan), ("down", Violet), ("gear", Yellow) };
        protected override (string glyph, Theme look)[] Tabs => tabs;
        protected override string Title => W("Music").ToUpperInvariant() + "   <size=80%>" + W(Tab == When ? "When it plays" : Tab == Songs ? "All songs" : Tab == Import ? "Import" : "Options") + "</size>";

        /// <summary>Opens at a tab (the start menu's Music tab: 0 When it plays, 1 All songs, 2 Import, 3 Options).</summary>
        public void OpenAt(int tab) => OpenTab(WasEnded ? Import : tab);

        /// <summary>Opens at a game's import (the Updates page).</summary>
        public void OpenImport(string game)
        {
            OpenTab(Import);
            int at = Array.FindIndex(ImportGames, g => g.id == game);
            importRow = at < 0 ? RowBrowse : RowGames + at;
            Go(Left.Prefix + importRow);
        }

        static MusicLibrary Lib => PcMusicPlayer.Library;

        internal static string GameName(MusicLibrary.Game g) => g == null ? W("All games") : g.Id == MusicLibrary.OwnId ? W("My files") : g.Name;

        // ------------------------------------------------------------------ what is shown

        readonly Lines Left = new Lines { Prefix = "l ", Rows = LeftRows, Area = LeftPanel, Bar = new Rect(LeftPanel.xMax - 13f, LeftPanel.y + 14f, 5f, LeftPanel.height - 28f) };
        readonly Lines songLines = new Lines { Prefix = "s ", Columns = 2, Rows = 6, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };
        readonly List<MusicLibrary.Entry> songs = new List<MusicLibrary.Entry>();   // the window's list
        int moment;                                         // When: which (MomentFolders)
        int gameAt;                                         // Songs: which game (Games; 0 all)
        string gameOf;                                      // ... its id (null all): the games can become others
        int kind = AllKinds;                                // ... and kind
        MusicLibrary.Entry using_;                          // ... the song a use is chosen for
        float shownFor;                                     // since the last drawing (the time that passes)
        int all;                                            // ... and how many songs there were when it was made
        UnityEngine.UI.Image record;                        // what turns
        float turned;

        static (MusicMoment moment, string folder)[] Moments => MusicLibrary.MomentFolders;
        static readonly string[] momentGlyphs = { "grass", "vs", "rival", "badge", "elite", "crown", "g", "boss", "leg", "cup", "town", "route", "cave", "build", "pc", "bike", "title" };

        MusicMoment Moment => Moments[moment].moment;

        static List<MusicLibrary.Game> Games()
        {
            var list = new List<MusicLibrary.Game> { null };
            list.AddRange(Lib.Games);
            return list;
        }

        // the window's songs anew: not at every tick, so that nothing jumps away under the cursor
        void LoadSongs()
        {
            songs.Clear();
            songLines.First = 0;
            all = Lib.All.Count;
            if (Tab == When)
            {
                var fit = Lib.For(Moment);
                foreach (string key in PcMusicPlayer.Choices.Of(Moment.ToString())) { var e = Lib.Find(key); if (e != null && !fit.Contains(e)) songs.Add(e); }
                songs.AddRange(fit);
            }
            else if (Tab == Songs)
            {
                var games = Games();
                int was = gameAt;
                gameAt = Mathf.Max(0, games.FindIndex(g => g?.Id == gameOf));
                gameOf = games[gameAt]?.Id;
                if (was != gameAt && On(Left.Prefix + was)) Go(Left.Prefix + gameAt);
                foreach (var e in Lib.All) if ((games[gameAt] == null || e.Of == games[gameAt]) && (kind == AllKinds || KindOf(e) == kind)) songs.Add(e);
            }
        }

        protected override void TabTurned()
        {
            Quiet();
            using_ = null;
            Left.First = 0;
            CloseTake();
            LoadSongs();
            if (Tab != Import) return;
            OpenRow(importRow);
            if (WasEnded) TellEnded();
        }

        static void Quiet() { if (PcMusicPlayer.Listening != null) PcMusicPlayer.Listen(null); }

        static void Listen(MusicLibrary.Entry e) => PcMusicPlayer.Listen(PcMusicPlayer.Listening == e.Key ? null : e);

        protected override void Back()
        {
            if (Tab == Songs && using_ != null) { string key = using_.Key; using_ = null; Go("s " + songs.FindIndex(e => e.Key == key)); return; }
            if (Tab == Import && (TakeBack() || ImportBack())) return;
            Quiet();
            leave();
        }

        protected override void X() { if (playing && PcMusicPlayer.CanNext && PcMusicPlayer.Listening == null) { PcMusicPlayer.Next(); } }

        protected override bool CanTurn => !Working && !TakeBusy && pick == null;

        protected override bool Frame(float dt)
        {
            if (Tab == Import && Taking) return TakeFrame();
            if (ImportFrame()) return true;
            if (PcMusicPlayer.Heard.entry != null)
            {
                turned -= Time.unscaledDeltaTime * 60f;
                if (record != null) record.transform.localRotation = Quaternion.Euler(0f, 0f, turned);
            }
            shownFor += Time.unscaledDeltaTime;
            if (all != Lib.All.Count && using_ == null)
            {
                // (the game's own songs came, before the others)
                LoadSongs();
                Draw();
            }
            if (shownFor > 0.5f) Draw();
            return false;
        }

        protected override void Page()
        {
            shownFor = 0f;
            record = null;
            switch (Tab)
            {
                case When: MomentRows(); SongWindow(); Heard(); break;
                case Songs: GameRows(); if (using_ != null) UseWindow(); else SongWindow(); Heard(); break;
                case Import: ImportPage(); break;
                default: SettingsPage(); Heard(); break;
            }
        }

        protected override void Keys(List<(SharedSpriteID key, string words)> keys)
        {
            keys.Add((SharedSpriteID.KEY_L, ""));
            keys.Add((SharedSpriteID.KEY_R, W("Page")));
            var on = Here;
            bool song = on != null && on.Key.StartsWith("s ", StringComparison.Ordinal);
            if (on?.A != null) keys.Add((SharedSpriteID.KEY_A, W(song && Tab == Songs && using_ == null ? "Listen" : Tab == When && on.Group == 0 ? "Change" : "Select")));
            if (on?.Y != null) keys.Add((SharedSpriteID.KEY_Y, W(Tab == Songs ? "Use for" : "Listen")));
            if (Tab != Import && playing && PcMusicPlayer.CanNext && PcMusicPlayer.Listening == null) keys.Add((SharedSpriteID.KEY_X, W("Next song")));
            keys.Add((SharedSpriteID.KEY_B, W("Back")));
        }

        // ------------------------------------------------------------------ the left list

        // (on a phone higher ones, for a finger)
        static readonly float RowHeight = PcTarget.Phone ? 46.5f : 33f;
        static readonly int LeftRows = PcTarget.Phone ? 12 : 17;

        // a row of the coloured panel; true: draw it (its place in r)
        void LeftRow(int i, bool open, out Rect r)
        {
            r = new Rect(LeftPanel.x + 13f, LeftPanel.y + 13f + (i - Left.First) * RowHeight, LeftPanel.width - 26f - (Left.Total > Left.Rows ? 6f : 0f), RowHeight);
            if (open) Chosen(r);
            else d.Pic(new Rect(r.x, r.yMax - 1f, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
        }

        void LeftWords(Rect r, string words, bool open, float free) => d.Say(new Rect(r.x + 42f, r.y, r.width - 42f - free, r.height), words, 19f, open ? Ink : Look.Ink);

        static string Mode(MusicMoment m) => PcGameOptions.Value(PcMods.Game, PcMusicPlayer.OptionPrefix + m);

        static void SetMode(MusicMoment m, string value)
        {
            var o = PcGameOptions.Find(PcMusicPlayer.OptionPrefix + m);
            PcGameOptions.Set(PcMods.Game, o.Key, Array.FindIndex(o.Values, v => v.value == value));
        }

        static string ModeName(string mode) => W(mode == "1" ? "My songs" : mode == "2" ? "Shuffle" : "Original");

        static Color ModeColour(string mode) => Hex(mode == "1" ? 0xE0528Au : mode == "2" ? 0x3F7BE0u : 0x8B939Du);

        // the next one there is: no Shuffle where nothing fits
        static void TurnMode(MusicMoment m, int by)
        {
            int now = int.TryParse(Mode(m), out int v) ? v : 0;
            do now = (now + by + 3) % 3; while (now != 0 && Lib.Empty || now == 2 && Lib.For(m).Count == 0);
            SetMode(m, now.ToString());
        }

        void MomentRows()
        {
            Left.Count = Moments.Length;
            foreach (int i in Left.Shown())
            {
                int k = i;
                bool open = i == moment;
                LeftRow(i, open, out var r);
                d.Tile(momentGlyphs[i], r.x + 7f, r.center.y - 12.5f, 25f, Look.Tile);
                LeftWords(r, PcGameOptions.MusicLabel(Moments[i].moment), open, 92f);
                string mode = Mode(Moments[i].moment);
                var pill = new Rect(r.xMax - 84f, r.center.y - 10.5f, 78f, 21f);
                d.Pill(pill, ModeName(mode), ModeColour(mode));
                Add(new Spot { Key = Left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => { if (moment != k) { moment = k; Quiet(); LoadSongs(); } }, A = () => TurnMode(Moments[k].moment, 1) });
                Add(new Spot { Key = "mode " + i, At = PcTarget.Phone ? new Rect(pill.x - 6f, r.y, pill.width + 12f, r.height) : pill, Group = 0, Pointer = true, A = () => { if (moment != k) { moment = k; LoadSongs(); } TurnMode(Moments[k].moment, 1); } });
            }
            Listed(Left);
        }

        void GameRows()
        {
            var games = Games();
            Left.Count = games.Count;
            foreach (int i in Left.Shown())
            {
                int k = i;
                bool open = i == gameAt;
                LeftRow(i, open, out var r);
                d.Cover(PcMenuCovers.Of(games[i]?.Id), r.x + 7f, r.center.y - 12.5f, 25f);
                LeftWords(r, GameName(games[i]), open, 64f);
                int many = 0;
                foreach (var e in Lib.All) if (games[i] == null || e.Of == games[i]) many++;
                d.Say(new Rect(r.xMax - 62f, r.y, 54f, r.height), many.ToString(), 16f, open ? Soft : Look.Ink, TMPro.TextAlignmentOptions.MidlineRight);
                Add(new Spot { Key = Left.Prefix + i, At = r, Group = 0, Home = open, Enter = () => { if (gameAt != k) { gameAt = k; gameOf = games[k]?.Id; kind = AllKinds; using_ = null; Quiet(); LoadSongs(); } } });
            }
            Listed(Left);
        }

        // ------------------------------------------------------------------ the songs

        static string Length(float seconds) => seconds <= 0f ? "" : (int)(seconds / 60f) + ":" + ((int)seconds % 60).ToString("00");

        void SongWindow()
        {
            d.Sheet(Window);
            var m = Moment;
            if (Tab == When)
            {
                var chosen = PcMusicPlayer.Choices.Of(m.ToString());
                int mine = 0;
                foreach (string k in chosen) if (Lib.Find(k) != null) mine++;
                Heading(momentGlyphs[moment], PcGameOptions.MusicLabel(m), Lib.Empty ? "" : W("{0} of {1} songs", mine, songs.Count), 236f);
                Selector(new Rect(Bar.xMax - 234f, Bar.y + 6f, 222f, 34f), ModeName(Mode(m)), "choice", by => TurnMode(m, by));
            }
            else
            {
                var games = Games();
                Heading("folder", GameName(games[gameAt]), W("{0} songs", songs.Count), 276f);
                if (!Lib.Empty) Selector(new Rect(Bar.xMax - 274f, Bar.y + 6f, 262f, 34f), kind == AllKinds ? W("All kinds") : W(Kinds[kind].label), "choice", TurnKind);
            }
            if (songs.Count == 0 && PcMusicPlayer.Listed is int listed)
            {
                d.Say(new Rect(Bar.x + 20f, 150f, Bar.width - 40f, 200f), W("The game's own songs are being listed: {0} %. This happens only once.", listed), 21f, Ink, TMPro.TextAlignmentOptions.TopLeft, true);
                return;
            }
            if (songs.Count == 0)
            {
                d.Say(new Rect(Bar.x + 20f, 150f, Bar.width - 40f, 200f), W(Lib.Empty ? "No music yet. Import a game takes the music out of your own copy of another Pokémon game; My files shows where to put files of your own."
                    : "None of your songs fits here yet. Under All songs, Use for takes any song for it."), 21f, Ink, TMPro.TextAlignmentOptions.TopLeft, true);
                Button(new Rect(Bar.x + 20f, 370f, 260f, 44f), W(Lib.Empty ? "Import a game" : "All songs"), "go", MenuLayer.Tone.Blue, () => { OpenTab(Lib.Empty ? Import : Songs); }, Lib.Empty ? "down" : "folder");
                return;
            }
            songLines.Count = songs.Count;
            songLines.Clamp();
            foreach (int i in songLines.Shown())
            {
                var e = songs[i];
                var r = SongPlace(i - songLines.First * 2);
                bool heard = PcMusicPlayer.Listening == e.Key;
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 2f), null, LineGrey);
                if (heard) { d.Pic(new Rect(r.x + 9f, r.y + 10f, 38f, 38f), Round, RedInk, 7f); d.Icon("pause", r.x + 18f, r.y + 19f, 20f, Color.white); }
                else d.Cover(PcMenuCovers.Of(e.Of.Id), r.x + 9f, r.y + 10f, 38f);
                bool ticks = Tab == When;
                float free = ticks ? 92f : 58f;
                d.Say(new Rect(r.x + 57f, r.y + 6f, r.width - 57f - free, 25f), e.Track.Title, 19.5f, Ink);
                d.Say(new Rect(r.x + 57f, r.y + 31f, r.width - 57f - free, 20f), GameName(e.Of), 14.5f, Soft);
                d.Say(new Rect(r.xMax - free + 2f, r.y, 46f, r.height), Length(e.Track.Seconds), 16f, heard ? RedInk : Soft, TMPro.TextAlignmentOptions.MidlineRight);
                if (ticks)
                {
                    d.Tick(r.xMax - 36f, r.y + 16f, 26f, PcMusicPlayer.Choices.Has(m.ToString(), e.Key));
                    Add(new Spot { Key = "s " + i, At = r, Group = 1, A = () => Use(m, e.Key), Y = () => Listen(e) });
                    Add(new Spot { Key = "hear " + i, At = new Rect(r.x + 4f, r.y + 5f, 48f, 48f), Group = 1, Pointer = true, A = () => Listen(e), Quiet = true });
                }
                else Add(new Spot { Key = "s " + i, At = r, Group = 1, A = () => Listen(e), Y = () => { using_ = e; Go("use 0"); }, Quiet = true });
            }
            Listed(songLines);
        }

        static Rect SongPlace(int i) => new Rect(Bar.x + i % 2 * 378f, 128f + i / 2 * 63f, 364f, 58f);

        void TurnKind(int by)
        {
            var there = new List<int> { AllKinds };
            var game = Games()[gameAt];
            var many = new bool[Kinds.Length];
            foreach (var e in Lib.All) if (game == null || e.Of == game) many[KindOf(e)] = true;
            for (int i = 0; i < many.Length; i++) if (many[i]) there.Add(i);
            kind = there[(there.IndexOf(kind) + by + there.Count) % there.Count];
            Quiet();
            LoadSongs();
        }

        // for which moments a song is used
        void UseWindow()
        {
            d.Sheet(Window);
            Heading("note", W("Use \"{0}\" for", using_.Track.Title), "", 0f);
            float high = Mathf.Min(WindowRow, 378f / ((Moments.Length + 1) / 2));
            for (int i = 0; i < Moments.Length; i++)
            {
                var m = Moments[i].moment;
                string key = using_.Key;
                var r = new Rect(Bar.x + i % 2 * 378f, 126f + i / 2 * high, 364f, high - 3f);
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                d.Tile(momentGlyphs[i], r.x + 8f, r.center.y - 13.5f, 27f, Pink.Tile);
                d.Say(new Rect(r.x + 46f, r.y, r.width - 92f, r.height), PcGameOptions.MusicLabel(m), 19f, Ink);
                d.Tick(r.xMax - 34f, r.center.y - 12.5f, 25f, PcMusicPlayer.Choices.Has(m.ToString(), key));
                Add(new Spot { Key = "use " + i, At = r, Group = 1, A = () => Use(m, key) });
            }
        }

        // in or out of a moment's songs; the first one switches the moment to My songs, the last one taken out back to the original
        static void Use(MusicMoment m, string key)
        {
            var choices = PcMusicPlayer.Choices;
            bool had = choices.Of(m.ToString()).Count > 0;
            choices.Toggle(m.ToString(), key);
            PcMusicPlayer.SaveChoices();
            PcMusicPlayer.Changed();
            bool has = choices.Of(m.ToString()).Count > 0;
            if (has && !had && Mode(m) == "0") SetMode(m, "1");
            else if (!has && Mode(m) == "1") SetMode(m, "0");
        }

        // ------------------------------------------------------------------ what is heard now

        void Heard()
        {
            Strip(W(PcMusicPlayer.Listening != null ? "Listening" : "Now playing"), 142f);
            var (e, seconds, preview) = PcMusicPlayer.Heard;
            var disc = new Rect(Box.x + 20f, Box.y + 14f, 112f, 112f);
            d.Pic(new Rect(disc.x - 5f, disc.y - 2f, 122f, 124f), Disc, new Color(0f, 0f, 0f, 0.28f));
            d.Pic(new Rect(disc.x - 3f, disc.y - 3f, 118f, 118f), Disc, Color.white);
            record = d.Turned(disc, Record, Color.white, turned);
            float x = Box.x + 148f, wide = Box.width - 148f - 222f;
            if (e != null)
            {
                d.Cover(PcMenuCovers.Of(e.Of.Id), disc.x + 33f, disc.y + 33f, 46f, true);
                d.Say(new Rect(x, Box.y + 42f, wide, 32f), e.Track.Title, 25f, Ink);
                d.Say(new Rect(x, Box.y + 73f, wide, 20f), GameName(e.Of), 16f, Soft);
                float all = e.Track.Seconds;
                if (all > 1f)
                {
                    float at = seconds % all;
                    d.Gauge(new Rect(x, Box.y + 98f, wide, 9f), at / all, Look.Top, Look.Tile);
                    d.Say(new Rect(x, Box.y + 109f, 80f, 18f), Length(Mathf.Max(at, 0.01f)), 13.5f, Soft);
                    d.Say(new Rect(x + wide - 80f, Box.y + 109f, 80f, 18f), Length(all), 13.5f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
                }
            }
            else
            {
                d.Pic(new Rect(disc.x + 33f, disc.y + 33f, 46f, 46f), Disc, Hex(0x8B939D));
                d.Icon("note", disc.x + 44f, disc.y + 44f, 24f, Color.white);
                d.Say(new Rect(x, Box.y + 42f, wide, 32f), W("The game's own music"), 25f, Ink);
                d.Say(new Rect(x, Box.y + 75f, wide, 40f), playing ? PcMusicPlayer.PlaceName : "", 16f, Soft, TMPro.TextAlignmentOptions.TopLeft, true);
            }
            var first = PcTarget.Phone ? new Rect(Box.xMax - 200f, Box.y + 40f, 178f, 43f) : new Rect(Box.xMax - 200f, Box.y + 45f, 178f, 36f);
            if (preview) Button(first, W("Stop"), "stop", MenuLayer.Tone.Red, Quiet, "pause");
            else if (playing) Button(first, W("Next song"), "next", MenuLayer.Tone.Blue, PcMusicPlayer.CanNext ? () => PcMusicPlayer.Next() : (Action)null, "next");
            bool on = NamesOn;
            Button(new Rect(first.x, Box.y + (PcTarget.Phone ? 90f : 91f), 178f, PcTarget.Phone ? 43f : 34f), W("Song names") + ": " + W(on ? "On" : "Off"), "names", MenuLayer.Tone.Light, () => SetNames(!on));
        }

        static bool NamesOn => PcGameOptions.Value(PcMods.Game, PcMusicPlayer.NamesOption) == "1";
        static void SetNames(bool on) => PcGameOptions.Set(PcMods.Game, PcMusicPlayer.NamesOption, on ? 1 : 0);

        // ------------------------------------------------------------------ the options

        void SettingsPage()
        {
            string all = Mode(Moments[0].moment);
            foreach (var (m, _) in Moments) if (Mode(m) != all) { all = null; break; }
            var rows = new (string glyph, string name, string value, Action<int> change)[]
            {
                ("tag", W("Song names"), W(NamesOn ? "On" : "Off"), _ => SetNames(!NamesOn)),
                ("note", W("Every moment"), all == null ? W("Mixed") : ModeName(all), by => { string to = all == "0" && !Lib.Empty ? "2" : "0"; foreach (var (m, _) in Moments) if (to == "0" || Lib.For(m).Count > 0) SetMode(m, to); }),
            };
            Left.Count = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                var (glyph, name, value, change) = rows[i];
                var r = new Rect(LeftPanel.x + 13f, LeftPanel.y + 13f + i * 54f, LeftPanel.width - 26f, 52f);
                d.Pic(new Rect(r.x, r.yMax, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
                d.Tile(glyph, r.x + 7f, r.y + 10f, 32f, Look.Tile);
                d.Say(new Rect(r.x + 50f, r.y, r.width - 200f, r.height), name, 20f, Look.Ink);
                d.Arrow(new Rect(r.xMax - 144f, r.y + 16f, 16f, 20f), false);
                d.Say(new Rect(r.xMax - 126f, r.y, 104f, r.height), value, 18f, Look.Ink, TMPro.TextAlignmentOptions.Center, false, 0.6f);
                d.Arrow(new Rect(r.xMax - 20f, r.y + 16f, 16f, 20f), true);
                Add(new Spot { Key = "o " + i, At = r, Group = 0, Change = change });
            }
            d.Sheet(Window);
            Heading("info", W("How it works"), "", 0f);
            d.Say(new Rect(Bar.x + 14f, 132f, Bar.width - 28f, 366f), string.Join("\n\n",
                W("Original: the game's own music.") + "\n" + W("My songs: the songs you ticked. With more than one, another one each time.") + "\n" + W("Shuffle: any of your songs that fit."),
                W("Song names: a song's title and game are shown for a moment when it starts."),
                W("Your own files: put them into the music folder (Import, My files). In one of its folders they also play there with Shuffle.")), 20f, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
        }

        // ------------------------------------------------------------------ kinds of songs

        const int AllKinds = -1;

        // in the order of the moments they are for, then what no moment asks for
        static readonly (string label, MusicMoment moment, MusicKind[] kinds)[] Kinds =
        {
            ("Wild battles", MusicMoment.Wild, new[] { MusicKind.BattleWild }), ("Trainer battles", MusicMoment.Trainer, new[] { MusicKind.BattleTrainer }),
            ("Rival battles", MusicMoment.Rival, new[] { MusicKind.BattleRival }), ("Gym Leader battles", MusicMoment.Gym, new[] { MusicKind.BattleGym }),
            ("Elite Four battles", MusicMoment.Elite, new[] { MusicKind.BattleElite }), ("Champion battle", MusicMoment.Champion, new[] { MusicKind.BattleChampion }),
            ("Team battles", MusicMoment.Team, new[] { MusicKind.BattleTeam }), ("Team boss battles", MusicMoment.TeamBoss, new[] { MusicKind.BattleTeamBoss }),
            ("Legendary battles", MusicMoment.Legend, new[] { MusicKind.BattleLegend }), ("Other battles", MusicMoment.None, new[] { MusicKind.BattleSpecial, MusicKind.BattleFacility }),
            ("Victory", MusicMoment.Victory, new MusicKind[0]), ("Towns", MusicMoment.Town, new[] { MusicKind.Town }), ("Routes", MusicMoment.Route, new[] { MusicKind.Route }),
            ("Caves", MusicMoment.Cave, new[] { MusicKind.Cave }), ("Buildings", MusicMoment.Building, new[] { MusicKind.Building }),
            ("Pokémon Center", MusicMoment.PokemonCenter, new[] { MusicKind.PokemonCenter }), ("Bicycle", MusicMoment.Bicycle, new[] { MusicKind.Bicycle }),
            ("Surfing", MusicMoment.None, new[] { MusicKind.Surf }), ("Title screen", MusicMoment.Title, new[] { MusicKind.Title }), ("Credits", MusicMoment.None, new[] { MusicKind.Credits }),
            ("Story scenes", MusicMoment.None, new[] { MusicKind.Scene, MusicKind.Encounter }), ("Jingles", MusicMoment.None, new[] { MusicKind.Jingle }),
            ("Other songs", MusicMoment.None, new[] { MusicKind.Other }),
        };

        // (an own file is of the moment whose folder it lies in)
        static int KindOf(MusicLibrary.Entry e) => e.Moment != MusicMoment.None ? Array.FindIndex(Kinds, k => k.moment == e.Moment) : KindOf(e.Track);

        static int KindOf(MusicTrack t)
        {
            if (MusicLibrary.IsVictory(t)) return Array.FindIndex(Kinds, k => k.moment == MusicMoment.Victory);
            int at = Array.FindIndex(Kinds, k => Array.IndexOf(k.kinds, t.Kind) >= 0);
            return at >= 0 ? at : Kinds.Length - 1;
        }

        static string KindGlyph(int k) => Kinds[k].moment == MusicMoment.None ? k == 9 ? "vs" : "note" : momentGlyphs[Array.FindIndex(Moments, m => m.moment == Kinds[k].moment)];
    }
}
#endif
