#if !SWITCH
// PC platform layer: the start menu - tabs for the games, mods, characters, options, music and updates (a page of PcMenuScreen in the window PcStartMenu borrows). NOT shipped code.
//   Games       - left: the games; right: the chosen one's save (place, badges, party); below: Start and what can be done with the save; also the randomizer and the save's backups.
//   Mods        - PcStartScreenMods.cs (adding one), PcStartScreenDex.cs (the National Dex).
//   Characters  - PcStartScreenCharacters.cs: only with a mod that has replaceable characters.
//   Options     - PcStartScreenOptions.cs, by group, for each game; below them PcStartScreenPhone.cs, the files for a phone.
//   Music       - the way into PcMusicScreen.
//   Updates     - what this version could improve with the original files (PcStartScreenUpdates.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dpr.UI;
using UnityEngine;
using static PcPlatform.PcMenuKit;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartScreen : PcMenuScreen
    {
        enum Part { Games, Mods, Characters, Options, Music, Updates }

        readonly PcStartMenu menu;
        readonly List<Part> parts = new List<Part>();
        (string, Theme)[] tabs;

        static (string, Theme) Of(Part p) => p switch
        {
            Part.Games => ("game", Blue), Part.Mods => ("puzzle", Green), Part.Characters => ("person", Orange),
            Part.Options => ("gear", Yellow), Part.Music => ("note", Pink), _ => ("up", Violet),
        };

        public PcStartScreen(BackUpReport w, Func<Transform, UIText> newText, PcStartMenu menu) : base(w, newText)
        {
            this.menu = menu;
            ReadGames();
            ReadParts();
            gameAt = Math.Max(0, games.FindIndex(g => g.Id == PcMods.Game));
            optGame = PcMods.Game;
        }

        // the tabs there are now (a mod switched on or off can bring or take the characters)
        void ReadParts()
        {
            var open = tabs == null ? Part.Games : Here_;
            parts.Clear();
            foreach (Part p in Enum.GetValues(typeof(Part))) if (p != Part.Characters || PcCharacters.Available && PcCharacters.Outfits().Count > 0) parts.Add(p);
            tabs = parts.ConvertAll(Of).ToArray();
            KeepTab(Math.Max(0, parts.IndexOf(open)));
        }

        Part Here_ => parts[Tab];
        void Open(Part p) => OpenTab(Math.Max(0, parts.IndexOf(p)));

        protected override (string glyph, Theme look)[] Tabs => tabs;
        protected override string Title => "LUSTRE   <size=80%>" + W(Here_.ToString()) + "</size>";
        protected override bool Marked(int tab) => parts[tab] == Part.Updates && menuOld.Count > 0;

        readonly Lines left = new Lines { Prefix = "l ", Area = LeftPanel, Bar = new Rect(LeftPanel.xMax - 13f, LeftPanel.y + 14f, 5f, LeftPanel.height - 28f) };
        string note;                                        // what the last thing done came to
        bool showOpen = true;                               // a tab was just opened: its open row is scrolled into sight

        void LeftList(int count, int rows)
        {
            left.Count = count;
            left.Rows = rows;
            if (showOpen) left.First = Mathf.Clamp(left.First, LeftAt - rows + 1, LeftAt);
            showOpen = false;
            left.Clamp();
        }

        protected override void TabTurned()
        {
            note = null;
            left.First = 0;
            showOpen = true;
            view = View.Save;
            asked = null;
            HideModel();
            CloseTake();
            if (Here_ == Part.Mods) OpenMods();
            if (Here_ == Part.Options) OpenPhone();
            if (Here_ == Part.Updates) ReadUpdates();
        }

        protected override void Page()
        {
            // (a question - "Sure?" - holds while the cursor stays on its button)
            if (asked != null && !On(asked)) asked = null;
            switch (Here_)
            {
                case Part.Games: GamesPage(); break;
                case Part.Mods: ModsPage(); break;
                case Part.Characters: CharactersPage(); break;
                case Part.Options: OptionsPage(); break;
                case Part.Music: MusicPage(); break;
                default: UpdatesPage(); break;
            }
        }

        protected override bool CanTurn => !Busy;

        // What is pressed for a file picker is not for the page: the key or the click that closes it can arrive here too, where Cancel or Stop is under the cursor by then.
        float pickerClosed = -1f;
        protected override bool Held => (picking != null || savePick != null || phonePick != null) && !Application.isFocused || Time.unscaledTime - pickerClosed < 0.6f;
        protected override void WhileHeld() { if (!Picked()) SavePicked(); }

        protected override bool Frame(float dt) => Picked() || SavePicked() || Here_ switch
        {
            Part.Games => GamesFrame(), Part.Mods => ModsFrame(), Part.Characters => CharactersFrame(), Part.Music => MusicFrame(), Part.Options => PhoneFrame(), _ => false,
        };

        protected override void Keys(List<(SharedSpriteID key, string words)> keys)
        {
            if (!Busy)
            {
                keys.Add((SharedSpriteID.KEY_L, ""));
                keys.Add((SharedSpriteID.KEY_R, W("Page")));
            }
            var on = Here;
            if (on?.A != null) keys.Add((SharedSpriteID.KEY_A, W(on.Says ?? "Select")));
            else if (on?.Change != null) keys.Add((SharedSpriteID.KEY_A, W("Change")));
            switch (Here_)
            {
                case Part.Options:
                    if (on?.X != null) keys.Add((SharedSpriteID.KEY_X, W(OnPhone ? "Choose its file" : "Original value")));
                    if (games.Count > 1 && !OnPhone) keys.Add((SharedSpriteID.KEY_Y, W("Next game")));
                    break;
                case Part.Characters: keys.Add((SharedSpriteID.KEY_Y, W("Auto turn") + ": " + W(PcCharacterPreview.AutoTurn ? "On" : "Off"))); break;
            }
            if (CanGoBack) keys.Add((SharedSpriteID.KEY_B, W("Back")));
            else if (CanQuit) keys.Add((SharedSpriteID.KEY_PLUS, W("Quit")));
        }

        // (not on iOS, where an app never quits itself)
        static bool CanQuit => Application.platform != RuntimePlatform.IPhonePlayer;

        bool CanGoBack => Here_ != Part.Games || view != View.Save || Here?.Group > 0;

        protected override void Plus() { if (CanQuit && !Busy) Application.Quit(); }

        protected override void Back()
        {
            asked = null;
            switch (Here_)
            {
                case Part.Games when view != View.Save: { string to = view == View.Random ? "random" : "backup"; view = View.Save; note = null; Go(to); return; }
                case Part.Mods when ModsBack(): return;
                case Part.Options when OnPhone && PhoneBack(): return;
            }
            if (Here?.Group > 0) { Go(left.Prefix + LeftAt); return; }
            if (Here_ != Part.Games && !Busy) Open(Part.Games);
        }

        // the open entry of the left list
        int LeftAt => Here_ switch { Part.Games => gameAt, Part.Mods => modRow, Part.Characters => outfit, Part.Options => groupAt, Part.Updates => updateAt, _ => 0 };

        // ------------------------------------------------------------------ pieces

        // a row of the coloured panel
        Rect LeftRow(int i, bool open, float height, float from = 13f)
        {
            var r = new Rect(LeftPanel.x + 13f, LeftPanel.y + from + (i - left.First) * height, LeftPanel.width - 26f - (left.Total > left.Rows ? 6f : 0f), height);
            if (open) Chosen(r);
            else d.Pic(new Rect(r.x, r.yMax - 1f, r.width, 1f), null, new Color(1f, 1f, 1f, 0.35f));
            return r;
        }

        // a setting: its name, its value between arrows
        void Setting(Rect r, string name, string value, bool changed, string key, Action<int> change, Action original, int depth = 0)
        {
            d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
            d.Say(SettingName(r, depth), name, 19f, Ink);
            d.Arrow(new Rect(r.xMax - 188f, r.center.y - 8f, 15f, 16f), false);
            d.Arrow(new Rect(r.xMax - 24f, r.center.y - 8f, 15f, 16f), true);
            d.Say(new Rect(r.xMax - 170f, r.y, 142f, r.height), value, 18f, changed ? RedInk : Hex(0x3A4350), TMPro.TextAlignmentOptions.Center, false, 0.55f);
            Add(new Spot { Key = key, At = r, Group = 1, Change = change, X = original, A = () => change(1), Sided = true, Says = "Change" });
        }

        // the place of its name; one that belongs to the option above it is set in, behind a thin corner
        Rect SettingName(Rect r, int depth)
        {
            float x = r.x + 12f + NameStep * depth;
            if (depth > 0)
            {
                d.Pic(new Rect(x - 17f, r.y + 6f, 1.5f, r.height * .5f - 5f), null, Soft);
                d.Pic(new Rect(x - 17f, r.center.y, 11f, 1.5f), null, Soft);
            }
            return new Rect(x, r.y, NameRoom(depth), r.height);
        }
        const float NameStep = 22f;
        internal static float NameRoom(int depth) => Bar.width - 230f - NameStep * depth;

        // one that cannot be changed now: grey, without arrows; the cursor still goes there, the box says why
        void LockedSetting(Rect r, string name, string value, string key, int depth = 0)
        {
            d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
            d.Say(SettingName(r, depth), name, 19f, Soft);
            d.Say(new Rect(r.xMax - 170f, r.y, 142f, r.height), value, 18f, Soft, TMPro.TextAlignmentOptions.Center, false, 0.55f);
            Add(new Spot { Key = key, At = r, Group = 1 });
        }

        // ------------------------------------------------------------------ the games

        internal sealed class Item { public string Id, Title; public PcMods.Mod Mod; }

        readonly List<Item> games = new List<Item>();
        int gameAt;
        enum View { Save, Random, Backups, Files }
        View view;
        Item Game => games[gameAt];

        // a game's title in the game's language (Brilliant Diamond's is the language's own; a game mod's is its name)
        static string TitleOf(Item it) => it.Id == PcMods.Vanilla ? W("Pokémon Brilliant Diamond") : it.Id == PcMods.Pearl ? W("Pokémon Shining Pearl") : it.Title;

        void ReadGames()
        {
            string at = gameAt < games.Count ? Game.Id : null;
            games.Clear();
            if (PcEdition.HasDiamond) games.Add(new Item { Id = PcMods.Vanilla, Title = "Pokémon Brilliant Diamond" });
            if (PcEdition.HasPearl) games.Add(new Item { Id = PcMods.Pearl, Title = "Pokémon Shining Pearl" });
            // one per game mod, whichever editions' releases were imported (Lumi's BD and SP downloads hold the same data)
            foreach (var g in PcMods.Playable) games.Add(new Item { Id = g.Id, Title = g.Title, Mod = g });
            gameAt = Math.Max(0, games.FindIndex(g => g.Id == at));
        }

        static readonly PcMenuCovers.Cover Diamond = new PcMenuCovers.Cover(0x56AEE8, 0xC9D8E6, "BD"), Pearl_ = new PcMenuCovers.Cover(0xEB9BC4, 0xF3E1EC, "SP"),
            Lumi_ = new PcMenuCovers.Cover(0x7387D6, 0xC4CCE0, "LP");

        static PcMenuCovers.Cover CoverOf(Item it)
        {
            if (it.Id == PcMods.Vanilla) return Diamond;
            if (it.Id == PcMods.Pearl) return Pearl_;
            if (it.Id.StartsWith("luminescent", StringComparison.Ordinal)) return Lumi_;
            string letters = string.Concat(it.Title.Split(' ').Where(x => x.Length > 0 && char.IsLetterOrDigit(x[0])).Take(2).Select(x => char.ToUpperInvariant(x[0])));
            return new PcMenuCovers.Cover(0x4CAF6D, 0xC7DDCB, letters);
        }

        // what a game's save says of itself
        struct Card { public bool Saved; public string Place, Name, Time, Dex, When; public int Badges; }

        Card CardOf(Item it)
        {
            string file = PcSaveFiles.Find(it.Id);
            var c = new Card { Badges = -1 };
            if (file == null) return c;
            c.Saved = true;
            c.When = File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm");
            var info = PcStartMenu.CardInfo(file);
            if (info != null) { c.Name = info.Value.name; c.Badges = info.Value.badges; c.Time = info.Value.hours + ":" + info.Value.minutes.ToString("D2"); }
            var loaded = menu.LoadedCard(it.Id);
            if (loaded != null) { c.Place = loaded.Value.place; c.Dex = loaded.Value.dex; c.Name ??= loaded.Value.name; c.Time ??= loaded.Value.time; }
            return c;
        }

        void GamesPage()
        {
            const float High = 74f;
            LeftList(games.Count, 7);
            foreach (int i in left.Shown())
            {
                int k = i;
                var r = LeftRow(i, i == gameAt, High);
                var ink = i == gameAt ? Ink : Look.Ink;
                d.Cover(CoverOf(games[i]), r.x + 8f, r.y + 11f, 52f);
                d.Say(new Rect(r.x + 72f, r.y + 10f, r.width - 82f, 30f), TitleOf(games[i]), 20.5f, ink);
                var c = CardOf(games[i]);
                string says = !c.Saved ? W("No save yet") : c.Name == null ? W("Saved on") + " " + c.When : c.Name + ", " + c.Time + (c.Badges >= 0 ? ", " + W("{0} badges", c.Badges) : "");
                d.Say(new Rect(r.x + 72f, r.y + 39f, r.width - 82f, 22f), says, 15f, i == gameAt ? Soft : Look.Ink);
                Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Home = i == gameAt, Says = "Start", Enter = () => { if (gameAt != k) { gameAt = k; view = View.Save; note = PlanNote(); startAsk = false; } }, A = StartGame });
            }
            Listed(left);
            d.Sheet(Window);
            if (view == View.Random) RandomPage();
            else if (view == View.Backups) BackupsPage();
            else if (view == View.Files) FilesPage();
            else SavePage();
        }

        static readonly uint[] badgeColours = { 0x8D99A8, 0x43AE68, 0xCB8A49, 0x5A8FDB, 0x8E5CC2, 0x7D8C99, 0x6CC4E0, 0xE8BB37 };

        void SavePage()
        {
            var it = Game;
            var c = CardOf(it);
            string version = it.Mod != null ? it.Mod.Version : "1.3.0";
            Heading("game", TitleOf(it), version, 200f);
            if (c.Saved) d.Say(new Rect(Bar.xMax - 260f, Bar.y, 248f, Bar.height), W("Saved on") + " " + c.When, 17f, Hex(0x6D5400), TMPro.TextAlignmentOptions.MidlineRight);
            float x = Bar.x + 4f;
            if (!c.Saved) d.Say(new Rect(x + 8f, 130f, Bar.width - 24f, 34f), W("No save yet"), 24f, Ink);
            else if (c.Name == null) d.Say(new Rect(x + 8f, 130f, Bar.width - 24f, 34f), W("Saved game"), 24f, Ink);
            else
            {
                Fact(new Rect(x, 126f, 228f, 62f), W("Place"), c.Place ?? "-");
                Fact(new Rect(x + 253f, 126f, 228f, 62f), W("Player"), c.Name);
                Fact(new Rect(x + 507f, 126f, 228f, 62f), W("Play time"), c.Time);
                Fact(new Rect(x, 200f, 477f, 70f), W("Badges"), null);
                for (int i = 0; i < 8; i++)
                {
                    bool on = i < c.Badges;
                    var at = new Rect(x + i * 45f, 230f, 34f, 34f);
                    if (on) d.Pic(new Rect(at.x - 1f, at.y + 1f, 36f, 36f), Disc, new Color(0f, 0f, 0f, 0.2f));
                    d.Pic(at, Disc, on ? Hex(badgeColours[i]) : Hex(0xE1E6EC));
                    d.Icon("badge", at.x + 8f, at.y + 8f, 18f, on ? Color.white : Hex(0xC2CAD3));
                }
                Fact(new Rect(x + 503f, 200f, 232f, 70f), W("Pokédex"), c.Dex ?? "-");
                var party = menu.LoadedParty(it.Id);
                if (party.Count > 0)
                {
                    d.Say(new Rect(x + 2f, 286f, 200f, 24f), W("Party"), 15.5f, Soft);
                    for (int i = 0; i < 6; i++)
                    {
                        var at = new Rect(Bar.x + i * 125.6f, 312f, 114f, 84f);
                        d.Pic(at, Round, Hex(0xC4D2E8), 9f);
                        d.Pic(new Rect(at.x + 1.5f, at.y + 1.5f, at.width - 3f, at.height - 3f), Round, Hex(0xE7EDF7), 8f);
                        if (i < party.Count && party[i] != null) d.Pic(new Rect(at.center.x - 37f, at.y + 5f, 74f, 74f), party[i], Color.white);
                    }
                }
            }
            var mods = PcMods.DataModsOf(it.Id);
            string line = W("Mods") + ": <b>" + (mods.Count == 0 ? W("None") : string.Join(", ", mods.Select(m => m.Title))) + "</b>     " + W("Randomizer") + ": <b>" + global::PcRandomizer.Read(it.Id).InWords() + "</b>";
            d.Say(new Rect(x + 2f, 408f, Bar.width - 8f, 26f), line, 17f, Hex(0x3A4350));
            string says = asked == "delete" ? W("Press again to delete the save. It is kept in the game's \"earlier saves\" folder.") : note;
            if (!string.IsNullOrEmpty(says)) d.Say(new Rect(x + 2f, 438f, Bar.width - 8f, 72f), says, 17.5f, RedInk, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);
            SaveButtons(it, c.Saved);
        }

        // ---- starting

        bool startAsk;

        void StartGame()
        {
            if (AutoStart && !StartsItself && !startAsk && !PcPaths.FromLauncher)
            {
                startAsk = true;
                note = W("From now on {0} starts at once, without this menu. To get it back: in the game, Options, Game page, Start menu: Shown.", TitleOf(Game));
                Go("start");
                return;
            }
            if (AutoStart && !StartsItself)
            {
                StartsItself = true;
                UnityEngine.Debug.Log("[PcStartMenu] start automatically: " + Game.Id + " (start_menu=0)");
            }
            HideModel();
            menu.Play(Game.Id, importedAfterLoad);
        }

        bool AutoStart = StartsItself;                       // (as last saved; a new On is saved with Start, Off at once)

        static bool StartsItself
        {
            get => PcSettingsIni.Get("start_menu") == "0";
            set => PcSettingsIni.Set("# the start menu: 1 shown at every start, 0 skipped (the game played last starts at once; the game's Options, Game page, Start menu)",
                "start_menu=" + (value ? "0" : "1"));
        }

        /// <summary>An iPhone: no app starts itself again, and this choice needs that.</summary>
        internal void OpenAgain() => note = W("Close Lustre and open it again, then press Start: that takes another game or new mods in.");

        /// <summary>The player could not be started again: the save on disk is not the loaded one, the menu stays.</summary>
        internal void CouldNotStart() => note = W("The game could not be started again. Press Start again, or quit and start the game yourself.");

        // the National Dex is out of date and cannot be updated by itself: said with Luminescent's save
        string PlanNote()
        {
            var plan = PcNatDexJob.StartPlan;
            return plan != null && plan.What != PcNatDexSources.Action.Nothing && plan.What != PcNatDexSources.Action.Rebuild && games.Count > 0 && Game.Id == "luminescent" ? plan.Message : null;
        }

        void SaveButtons(Item it, bool saved)
        {
            Strip(null, 0f);
            if (startAsk && !On("start")) startAsk = false;
            var big = PcTarget.Phone ? new Rect(Box.x + 18f, Box.y + 14f, 190f, 112f) : new Rect(Box.x + 24f, Box.y + 26f, 196f, 88f);
            d.Button(big, startAsk ? W("OK, start") : W("Start"), MenuLayer.Tone.Blue, "play", 27f);
            Add(new Spot { Key = "start", At = big, Group = 2, Home = true, Says = "Start", A = StartGame });
            var backups = PcQolOptions.SaveBackups ? PcSaveBackups.List(it.Id) : null;
            void Small(int i, string words, string key, Action act, MenuLayer.Tone tone = MenuLayer.Tone.Light) =>
                Button(PcTarget.Phone ? new Rect(Box.x + 220f + i % 4 * 144f, Box.y + 14f + i / 4 * 60f, 136f, 52f) : new Rect(Box.x + 238f + i % 3 * 185f, Box.y + 26f + i / 3 * 50f, 171f, 38f),
                    words, key, tone, act, null, 17.5f);
            Small(0, W("Randomizer"), "random", () => { view = View.Random; note = null; Go("r 0"); });
            Small(1, W("Start by itself") + ": " + W(AutoStart ? "On" : "Off"), "auto", () =>
            {
                AutoStart = !AutoStart;
                if (!AutoStart && StartsItself) StartsItself = false;
                note = !AutoStart ? null : PcPaths.FromLauncher ? W("RecompLauncher decides what Play opens. Choose \"The last game\" there under \"Play opens\".") : W("From the next start on, the game you start here starts at once, without this menu. To get the menu back: in the game, Options, Game page, Start menu.");
            });
            Small(2, W("Restore backup"), "backup", backups != null && backups.Count > 0 ? () => { view = View.Backups; note = null; Go("b 0"); } : (Action)null);
            Small(3, W("Import save"), "import", ImportSave);
            Small(4, W("Export save"), "export", saved ? ExportSave : (Action)null);
            Small(5, asked == "delete" ? W("Sure?") : W("Delete save"), "delete", saved ? DeleteSave : (Action)null, asked == "delete" ? MenuLayer.Tone.Red : MenuLayer.Tone.Light);
            if (PcTarget.Phone) Small(6, W("Mystery Gift"), "card", AddCard);
        }

        // ---- the save's files (PcSaveFiles: nothing is destroyed - a save replaced or deleted is kept in the game's "earlier saves")

        PcFilePicker.Request savePick;
        string savePickFor;
        float iconsSince = -1f;
        int iconsSeen;

        void ImportSave()
        {
            if (NoPicker) { ReadFiles(); view = View.Files; note = null; Go("w 0"); return; }
            savePick = PcFilePicker.PickSave(W("Import save"));
            savePickFor = Game.Id;
            if (savePick.Done && savePick.Path == null && savePick.Problem != null) { note = savePick.Problem; savePick = null; }
            else if (!savePick.Done) note = W("Choose the save file (SaveData.bin) in the file picker.");
        }

        bool SavePicked()
        {
            if (savePick == null || !savePick.Done) return false;
            var r = savePick;
            savePick = null;
            pickerClosed = Time.unscaledTime;
            if (cardPick) { cardPick = false; CardPicked(r); return true; }
            if (Here_ != Part.Games && r.Path != null && !Busy) Open(Part.Games);
            // (for the game it was asked for, also when another one was opened meanwhile)
            int asker = games.FindIndex(g => g.Id == savePickFor);
            if (asker >= 0)
            {
                if (r.Path != null && gameAt != asker)
                {
                    gameAt = asker;
                    view = View.Save;
                    startAsk = false;
                    showOpen = true;
                    Go(left.Prefix + asker);
                }
                if (r.Path == null) note = r.Problem;               // (cancelled: nothing to say)
                else
                {
                    string problem = PcSaveFiles.Import(Game.Id, r.Path);
                    Se(problem == null ? AK.EVENTS.UI_COMMON_DECIDE : AK.EVENTS.UI_COMMON_CANCEL);
                    note = problem ?? W("Save imported. The save it replaced is kept in the game's \"earlier saves\" folder.");
                    Used(r.Path);
                }
                Draw();
            }
            return true;
        }

        bool GamesFrame()
        {
            // (the party's pictures load after the card asked for them)
            if (iconsSince < 0f) iconsSince = Time.unscaledTime;
            if (view == View.Save && Time.unscaledTime - iconsSince < 20f)
            {
                int there = menu.LoadedParty(Game.Id).Count(s => s != null);
                if (there != iconsSeen) { iconsSeen = there; Draw(); }
            }
            return false;
        }

        void ExportSave()
        {
            string to = PcSaveFiles.Export(Game.Id, TitleOf(Game), out string problem);
            note = to == null ? problem : PcShare.Offered ? SendSave(to) : W("Exported to {0}", PcStartMenu.ShortPath(to));
        }

        void DeleteSave()
        {
            if (!Sure("delete")) { note = null; return; }
            string kept = PcSaveFiles.Delete(Game.Id, out string problem);
            note = kept != null ? W("Save deleted. It is kept in {0}", PcStartMenu.ShortPath(kept)) : problem;
            Go("start");
        }

        // ---- its backups (Options, Game page, Save backups)

        readonly Lines backupLines = new Lines { Prefix = "b ", Columns = 2, Rows = WindowRows, Area = Window, Bar = new Rect(1234f, 128f, 7f, 376f) };

        string askedBackup;                                 // the one "Sure?" stands for

        static Rect Half(int i) => new Rect(Bar.x + i % 2 * 378f, 126f + i / 2 * WindowRow, 364f, WindowRow - 3f);

        void BackupsPage()
        {
            var list = PcSaveBackups.List(Game.Id);
            Heading("disk", W("Restore backup"), TitleOf(Game), 0f);
            if (list.Count == 0) { view = View.Save; SavePage(); return; }
            backupLines.Count = list.Count;
            backupLines.Clamp();
            foreach (int i in backupLines.Shown())
            {
                var e = list[i];
                var r = Half(i - backupLines.First * 2);
                string key = "b " + i;
                if (asked == key && askedBackup != e.Folder) asked = null;             // (a newer one came into this row)
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                d.Tile("disk", r.x + 8f, r.center.y - 13f, 26f, asked == key ? RedInk : Look.Tile);
                d.Say(new Rect(r.x + 46f, r.y, r.width - 50f, r.height), asked == key ? W("Sure?") : e.Time.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), 18.5f, asked == key ? RedInk : Ink);
                Add(new Spot
                {
                    Key = key, At = r, Group = 1, A = () =>
                    {
                        askedBackup = e.Folder;
                        if (!Sure(key)) return;
                        string problem = PcSaveBackups.Restore(Game.Id, e);
                        note = problem ?? W("Backup restored. The save it replaced is kept in the game's \"earlier saves\" folder.");
                        view = View.Save;
                        Go("backup");
                    }
                });
            }
            Listed(backupLines);
            Strip(W("Restore backup"), 24f);
            BoxWords(W("Choose a backup to make it the save. The save now in use is kept in the game's \"earlier saves\" folder."), true);
        }

        // ------------------------------------------------------------------ music

        (int?, int) musicSeen;                              // of the list being made: how far it was, and the songs there were

        bool MusicFrame()
        {
            if (musicSeen != (PcMusicPlayer.Listed, PcMusicPlayer.Library.All.Count)) Draw();
            return false;
        }

        void MusicPage()
        {
            var rows = new[] { ("note", "When it plays"), ("folder", "All songs"), ("down", "Import"), ("gear", "Options") };
            LeftList(rows.Length, rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                int k = i;
                var r = LeftRow(i, On(left.Prefix + i), 54f);
                d.Tile(rows[i].Item1, r.x + 8f, r.y + 11f, 32f, Look.Tile);
                d.Say(new Rect(r.x + 52f, r.y, r.width - 60f, r.height), W(rows[i].Item2), 21f, On(left.Prefix + i) ? Ink : Look.Ink);
                Add(new Spot { Key = left.Prefix + i, At = r, Group = 0, Enter = () => { }, A = () => menu.ShowMusic(k), Home = On(left.Prefix + i), Opens = true });
            }
            Listed(left);
            d.Sheet(Window);
            var lib = PcMusicPlayer.Library;
            Heading("note", W("Music"), W("{0} songs", lib.All.Count), 0f);
            musicSeen = (PcMusicPlayer.Listed, lib.All.Count);
            if (lib.Empty && PcMusicPlayer.Listed == null) Paragraph(W("No music yet. Import a game takes the music out of your own copy of another Pokémon game; My files shows where to put files of your own."));
            for (int i = 0; i < lib.Games.Count && i < WindowRows * 2; i++)
            {
                var g = lib.Games[i];
                var r = Half(i);
                d.Pic(new Rect(r.x, r.yMax + 1f, r.width, 1.5f), null, LineGrey);
                d.Cover(PcMenuCovers.Of(g.Id), r.x + 8f, r.center.y - 15.5f, 31f);
                d.Say(new Rect(r.x + 50f, r.y, r.width - 120f, r.height), PcMusicScreen.GameName(g), 18.5f, Ink);
                d.Say(new Rect(r.xMax - 66f, r.y, 56f, r.height), g.Tracks.Count.ToString(), 17f, Soft, TMPro.TextAlignmentOptions.MidlineRight);
            }
            if (PcMusicPlayer.Listed is int listed) d.Say(new Rect(Bar.x + 14f, Window.yMax - 40f, Bar.width - 28f, 28f), W("The game's own songs are being listed: {0} %. This happens only once.", listed), 17f, RedInk, TMPro.TextAlignmentOptions.MidlineLeft, false, 0.6f);
            Strip(W("Music"), 24f);
            BoxWords(W("Music from other Pokémon games and your own files, in battles, towns, on routes and more. The game's own music stays wherever you change nothing."), true);
        }
    }
}
#endif
