#if !SWITCH
// PC platform layer: the start menu - which game to play and the mods.
//
// Shown by the Title scene before its opening (Title.Initialize), so each game's own opening and logos follow the choice. It
// REUSES the game's backup-save window (Dpr.UI.BackUpReport, prefab BackUpStart): the window is created through UIManager as the
// title screen's backup command creates it, then laid out and driven from here (BackUpReport.PcOpOpenAsMenu); the backup
// screen itself (B + X + Up on the title screen) is unchanged. Layout:
//   Main   - left: the highlighted game's save card, the window's own card (the game this run loaded shows its save as the
//            backup screen does - the save in use, never the backup); with Mods highlighted the mods window instead
//            (one card at a time, that of the button hovered or highlighted).
//            right: a button per game (Brilliant Diamond, each game mod that is on: Luminescent Platinum), then Mods ...
//   Game   - a game's page (A on its button): its card, and Start, Import save, Export save, Delete save, Back
//            (PcSaveFiles: nothing is destroyed - a save replaced or
//            deleted is kept in the game's "earlier saves").
//   Mods   - left: one window of the card's material over the whole left side listing the installed mods, each with an
//            "enabled" box and a Delete button (asks once more: "Sure?"). right: Add a mod, Back.
//            Add a mod opens the system's file picker (PcFilePicker) for the mod's archive (.zip, .7z, .rar, .tar.*: PcConvert.
//            ModSource); importing shows its progress bar in the window, and for a mod without code of its own (while a game mod
//            is installed) the right column asks which game it is for. No picker on the system: the newest archive put in the
//            mods folder beside the game is taken instead.
// Focus: Up / Down within a column, Left / Right between the columns (box, Delete, the buttons); the mouse points and clicks.
// Playing the game this run loaded (with the same mods) continues in place; any other choice starts the player again with
// --game <id> (PcProgram.Relaunch), because a game's files are layered at start (PcMods). The choice is remembered
// (settings.ini game=). Shown on every player unless --game (launchers, the menu's own restart) or start_menu=0
// (scripted test runs). The menu's words are in the game's language (PcStartMenuWords; the save card's row titles are the
// game's own). On the Mods page the list is in layer order (game mods, then each game's data mods, the one used first on
// top); with a data mod's row selected the right column also offers Move up / Move down and Use with <another game>.
// National Dex (Mods, National Dex): the source page starts with the remembered dump folders that still match, and its last row
// switches remembering them (a Lustre extension, PcNatDexJob); Forget saved folders removes them. When this start found the
// installed layer out of date (PcNatDexJob.StartPlan) and a remembered folder missing or changed, the menu opens on a page that
// says what is out of date and which dump to select again; with nothing remembered, Luminescent's page says it in one line.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Dpr.UI;
using SmartPoint.AssetAssistant;
using UnityEngine;
using UnityEngine.UI;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed class PcStartMenu
    {
        static bool shown;

        public static bool Wanted => !Application.isEditor && (ByChoice || PcFirstRun.StartMenuPage != PcNatDexSources.Action.Nothing);
        // the player's own choice: not with --game, not with start_menu=0 (Options, or the Game page's Start automatically)
        static bool ByChoice => !PcArgs.Has("--game") && PcSettingsIni.Get("start_menu") != "0";

        // The National Dex notice before the game (PcFirstRun) shows only on starts without the menu; its "Open the start menu"
        // shows it for that run (PcFirstRun.StartMenuPage, opening on the National Dex page or Luminescent's page).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookFirstRun() => PcFirstRun.StartMenuShows = () => !Application.isEditor && ByChoice;

        // mods are layered over converted game data only (a player's own bundles are built by our editor: other path IDs)
        static bool ModsPossible => PcData.Ready && !PcData.BuiltIn;

        /// <summary>Called by the Title scene before its opening: true when the menu is up; it calls `startLoaded` (the opening)
        /// when the game this run loaded is played, else the player starts again.</summary>
        public static bool Show(Action startLoaded)
        {
            if (shown || !Wanted)
                return false;
            shown = true;
            var w = UIManager.Instance.CreateUIWindow<BackUpReport>(UIWindowID.BACKUP_START);
            if (w == null)
            {
                UnityEngine.Debug.LogWarning("[PcStartMenu] the backup window could not be created: no start menu");
                return false;
            }
            Sequencer.Start(new PcStartMenu(w, startLoaded).Run());
            return true;
        }

        PcStartMenu(BackUpReport w, Action startLoaded)
        {
            this.w = w;
            this.startLoaded = startLoaded;
        }

        // ------------------------------------------------------------------ layout (the window is 1280 x 720)

        const float Margin = 24f, CardMaxScale = 0.62f, CardMinScale = 0.38f, CardGap = 12f, ButtonScale = 0.8f, ButtonStep = 74f, ButtonTop = 260f;
        const float ButtonX = 345f, LeftRight = 64f, RowH = 58f, RowTop = 112f;
        const int ButtonsVisible = 7;
        static readonly Vector2 CardSize = new Vector2(636f, 536f);
        // the game's UI colours (the context window, its rim, the selection bar; the key-guide grey)
        static readonly Color White = new Color32(0xFA, 0xFA, 0xFA, 0xFF), Rim = new Color32(0x46, 0x46, 0x46, 0xFF),
                              SelBlue = new Color32(0x95, 0xBB, 0xF7, 0xFF), Blue = new Color32(0x4A, 0x6F, 0xD0, 0xFF),
                              Grey = new Color32(0x70, 0x70, 0x70, 0xFF), Red = new Color32(0xD0, 0x4A, 0x4A, 0xFF);

        sealed class Card
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public UIText Place, Counter, NameT, NameV, BadgeT, BadgeV, DexT, DexV, TimeT, TimeV;
            public GameObject Dex, Icons, Slots;
            public bool Original;
        }

        sealed class Row
        {
            public RectTransform Root, Box, Action;
            public Image Bg, BoxFrame, Check, ActionBg;
            public UIText Name, Sub, ActionText;
        }

        // something the cursor can be on: a column (0 the box, 1 a row's button, 2 the right buttons) and a line in it
        sealed class Focus
        {
            public RectTransform Rt;
            public int X, Y;
            public Action Act;
        }

        sealed class Item
        {
            public string Id, Title, Path, Note;
            public PcMods.Mod Mod;
            public bool Mods;
        }

        enum Page { Main, Mods, Picking, Importing, Result, Characters, Options, Game, Randomizer, National, NationalFiles, NationalHelp, NationalStale }

        readonly BackUpReport w;
        readonly Action startLoaded;
        Page page;
        bool closing;
        PcConvert.ModImport import;
        PcFilePicker.Request picking;
        float pickingSince;
        bool askedBase;
        Thread importThread;
        string importName, importProblem, dexProblem;
        string[] titles;
        RectTransform window;
        Animator animator;                                  // the window's: off while the menu lays it out (it poses the card)
        // main page
        readonly List<Item> games = new List<Item>();
        readonly List<Card> cards = new List<Card>();
        readonly List<Card> pool = new List<Card>();
        Card original;
        GameObject cardTemplate;
        // the right column
        readonly List<BuckUpReportButton> buttons = new List<BuckUpReportButton>();
        GameObject buttonTemplate;
        int scroll;
        // the mods window
        RectTransform big;
        UIText bigTitle, bigCounter, bigNote;
        readonly List<Row> rows = new List<Row>();
        RectTransform bar, barFill;
        int rowScroll;
        int deleteAsk = -1;                                 // the row whose Delete asks "Sure?"
        int selRow = -1;                                    // the Mods page's selected row (its buttons in the right column)
        int charSlot = -1;                                  // the Characters page's outfit being given another character
        int charGroup = -1;                                 // ... and the group its character comes from: 0 the outfits, 1.. a pack
        int litRight = -1;                                  // the right column's line the cursor is on (Render)
        UnityEngine.UI.RawImage preview;                    // the Characters page's model of the lit character (PcCharacterPreview)

        // the lit character as a turning model in place of the slot list
        void Preview(string who)
        {
            if (who == null)
            {
                PcCharacterPreview.Hide();
                if (preview != null) preview.gameObject.SetActive(false);
                return;
            }
            PcCharacterPreview.Show(who);
            if (preview == null)
            {
                var go = new GameObject("PcCharacterPreview", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
                go.transform.SetParent(window, false);
                var r = (RectTransform)go.transform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(440f, 660f);
                r.anchoredPosition = new Vector2(-330f, -20f);
                preview = go.GetComponent<UnityEngine.UI.RawImage>();
                preview.raycastTarget = false;
            }
            big.gameObject.SetActive(false);
            preview.gameObject.SetActive(true);
            preview.texture = PcCharacterPreview.Texture;
            preview.enabled = preview.texture != null;
        }
        bool previewDrag, previewWasDown;                  // a drag on the preview (the mouse, the touch pointer, a script's mouse)
        float previewX;

        // the preview turned by hand: the right stick, or a drag on it with the mouse or a finger; true while a
        // drag holds the pointer (the rest of the page waits)
        bool TurnPreview()
        {
            bool down = PcMouseUi.Enabled && PcMouseUi.Left;
            Vector2 p = PcMouseUi.Position;
            bool pressed = down && !previewWasDown;
            previewWasDown = down;
            if (preview == null || !preview.gameObject.activeInHierarchy)
            {
                previewDrag = false;
                return false;
            }
            float stick = GameController.analogStickR.x;
            if (Mathf.Abs(stick) > 0.05f) PcCharacterPreview.Turn(-stick * 180f * Time.unscaledDeltaTime);
            if (!previewDrag)
            {
                if (!pressed || !PcMouseHover.OverPoint(preview, p)) return false;
                previewDrag = true;
                previewX = p.x;
                return true;
            }
            if (!down) { previewDrag = false; return false; }
            // (screen pixels -> degrees: the preview's width a half turn; the camera faces the model, so right on screen is its -x)
            float width = Mathf.Max(1f, ((RectTransform)preview.transform).rect.width * preview.canvas.scaleFactor);
            PcCharacterPreview.Turn(-(p.x - previewX) / width * 180f);
            previewX = p.x;
            return true;
        }

        bool PreviewShown => preview != null && preview.gameObject.activeInHierarchy;

        Dpr.UI.Keyguide keyguide;
        int keyguideShown = -1;

        // the page's button hints, the game's key guide: B Back on
        // every page but the first (Cancel while a mod imports), Y Auto turn while a character turns there. A click on one
        // presses its button (KeyguideItem.PcButton).
        void ShowKeyguide()
        {
            bool back = page != Page.Main, y = PreviewShown;
            int code = back ? (int)page * 4 + (y ? 2 : 0) + (y && PcCharacterPreview.AutoTurn ? 1 : 0) : 0;
            if (code == keyguideShown) return;
            keyguideShown = code;
            var param = new Dpr.UI.Keyguide.Param();
            if (y)
                param.itemParams.Add(new KeyguideItem.Param { pcButton = SharedSpriteID.KEY_Y, pcText = W("Auto turn") + ": " + W(PcCharacterPreview.AutoTurn ? "On" : "Off") });
            if (page == Page.Importing)
                param.itemParams.Add(new KeyguideItem.Param { pcButton = SharedSpriteID.KEY_B, pcText = W("Cancel") });
            else if (back)
                param.itemParams.Add(new KeyguideItem.Param { pcButton = SharedSpriteID.KEY_B, pcText = W("Back") });
            if (param.itemParams.Count == 0)
            {
                if (keyguide != null) keyguide.gameObject.SetActive(false);
                return;
            }
            if (keyguide == null)
            {
                keyguide = UIManager.Instance.GetKeyguide(w.transform, true);
                if (keyguide == null) return;
            }
            keyguide.gameObject.SetActive(true);
            keyguide.transform.SetAsLastSibling();
            keyguide.Setup(param);
        }

        void CloseKeyguide()
        {
            if (keyguide != null && keyguide.gameObject.activeSelf) keyguide.Close(null);
            keyguide = null;
        }

        // a game's page (PcSaveFiles)
        int gameAt = -1;                                    // its game (games)
        bool deleteSaveAsk;                                 // Delete save asks "Sure?"
        int gExportAt = GExport, gDeleteAt = GDelete;       // where Export / Delete are on the game page (backup buttons move them)
        bool olderShown;                                    // (the page shows Older backup: Export / Delete sit one lower)
        bool autoStart;                                     // Start automatically (start_menu=0 once started)
        bool startAsk;                                      // Start shows the auto start's note first ("OK, start")
        const int GStart = 0, GAuto = 1, GRandom = 2, GImport = 3, GExport = 4, GDelete = 5;   // the game page's buttons
        string gameNote;                                    // what the last import / export / delete did
        UIText gameNoteText;
        PcFilePicker.Request savePick;

        const float GameCardScale = 0.9f;

        // Restore backup (PcSaveBackups; only with Options > Game > Save backups on - PcQolOptions): the first press shows the
        // newest backup, "Older backup" steps back through them, a second Restore press makes the shown one the save
        int restoreAt = -1;
        string restoreFolder;                               // (the backup restoreAt showed)

        void ShowGame(int i)
        {
            page = Page.Game;
            gameAt = i;
            deleteSaveAsk = false;
            restoreAt = -1;
            startAsk = false;
            gameNote = null;
            // (the National Dex layer is out of date and cannot be updated by itself: one line under Luminescent's card)
            var plan = PcNatDexJob.StartPlan;
            if (plan != null && plan.What != PcNatDexSources.Action.Nothing && plan.What != PcNatDexSources.Action.Rebuild &&
                i >= 0 && i < games.Count && games[i].Id == "luminescent")
                gameNote = plan.Message;
            savePick = null;
            Render(2, GStart);
        }

        // Start automatically (later starts go straight into the game, without this menu): on, Start first shows where the menu comes back (the game's Options, Game page,
        // Start menu - PcExtrasOptions) as "OK, start"; the second press writes start_menu=0 and starts (the game is remembered)
        void ToggleAutoStart()
        {
            autoStart = !autoStart;
            startAsk = false;
            gameNote = autoStart ? W("From the next start on, the game you start here starts at once, without this menu. To get the menu back: in the game, Options, Game page, Start menu.") : null;
            Render(2, GAuto);
        }

        void StartGame(string id)
        {
            if (autoStart && !startAsk)
            {
                startAsk = true;
                gameNote = W("From now on {0} starts at once, without this menu. To get it back: in the game, Options, Game page, Start menu: Shown.", TitleOf(games[gameAt]));
                Se(AK.EVENTS.UI_COMMON_SELECT);
                Render(2, GStart);
                return;
            }
            if (autoStart)
            {
                PcSettingsIni.Set("# the start menu: 1 shown at every start, 0 skipped (the game played last starts at once; the game's Options, Game page, Start menu)",
                    "start_menu=0");
                UnityEngine.Debug.Log("[PcStartMenu] start automatically: " + id + " (start_menu=0)");
            }
            Play(id);
        }

        // the note under a game's card
        void GameNote(string text)
        {
            if (gameNoteText == null)
            {
                gameNoteText = Text("Text_Name_Title", window, "PcGameNote");
                var r = (RectTransform)gameNoteText.transform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.pivot = new Vector2(0f, 1f);
                r.sizeDelta = new Vector2(690f, 190f);                // (to the buttons: the longer notes in three lines)
                r.anchoredPosition = new Vector2(-640f + Margin, 360f - Margin - CardSize.y * GameCardScale - 14f);
#if UNITY_2023_2_OR_NEWER
                gameNoteText.textWrappingMode = TMPro.TextWrappingModes.Normal;
#else
                gameNoteText.enableWordWrapping = true;
#endif
                gameNoteText.alignment = TMPro.TextAlignmentOptions.TopLeft;
                gameNoteText.fontSize *= 0.68f;
                // (a longer note - the National Dex one names everything that is out of date - shrinks to fit the three lines
                // instead of ending in "...", which cut off what to do; shorter notes keep the size)
                gameNoteText.fontSizeMax = gameNoteText.fontSize;
                gameNoteText.fontSizeMin = gameNoteText.fontSize * 0.7f;
                gameNoteText.enableAutoSizing = true;
                gameNoteText.color = Rim;                        // (on the page's light background)
            }
            gameNoteText.gameObject.SetActive(!string.IsNullOrEmpty(text));
            Raw(gameNoteText, text);
        }

        // a folder under the home folder as ~/... (not on Windows, where ~ means nothing to a user)
        static string ShortPath(string path)
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer) return path;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return !string.IsNullOrEmpty(home) && path.StartsWith(home + "/", StringComparison.Ordinal) ? "~" + path.Substring(home.Length) : path;
        }

        void ImportSave()
        {
            restoreAt = -1;
            savePick = PcFilePicker.PickSave(W("Import save"));
            if (savePick.Done && savePick.Path == null && savePick.Problem != null) { gameNote = savePick.Problem; savePick = null; }
            else if (!savePick.Done) gameNote = W("Choose the save file (SaveData.bin) in the file picker.");
            Render(2, GImport);
        }

        void SavePicked(PcFilePicker.Request r)
        {
            if (gameAt < 0) return;
            var g = games[gameAt];
            if (r.Path == null) gameNote = r.Problem;               // (cancelled: nothing to say)
            else
            {
                string problem = PcSaveFiles.Import(g.Id, r.Path);
                Se(problem == null ? AK.EVENTS.UI_COMMON_DECIDE : AK.EVENTS.UI_COMMON_CANCEL);
                gameNote = problem ?? W("Save imported. The save it replaced is kept in the game's \"earlier saves\" folder.");
            }
            Render(2, GImport);
        }

        // the backup chooser ends (restoreAt -1): Older backup goes, Export and Delete move up one in the rebuilt list
        void EndChooser()
        {
            restoreAt = -1;
            if (olderShown && gExportAt >= 0) { gExportAt--; gDeleteAt--; }
            olderShown = false;
        }

        void ExportSave()
        {
            EndChooser();
            var g = games[gameAt];
            string to = PcSaveFiles.Export(g.Id, TitleOf(g), out string problem);
            gameNote = to != null ? W("Exported to {0}", ShortPath(to)) : problem;
            Render(2, gExportAt);
        }

        void DeleteSave()
        {
            EndChooser();
            if (!deleteSaveAsk)
            {
                deleteSaveAsk = true;
                gameNote = W("Press again to delete the save. It is kept in the game's \"earlier saves\" folder.");
                Render(2, gDeleteAt);
                return;
            }
            deleteSaveAsk = false;
            var g = games[gameAt];
            string kept = PcSaveFiles.Delete(g.Id, out string problem);
            gameNote = kept != null ? W("Save deleted. It is kept in {0}", ShortPath(kept)) : problem;
            Render(2, GStart);
        }

        void RestoreBackup(bool older)
        {
            var g = games[gameAt];
            var list = PcSaveBackups.List(g.Id);
            deleteSaveAsk = false;
            if (list.Count == 0) { restoreAt = -1; Render(2, GImport); return; }
            // (the backup shown is the one restored, by its folder: a backup made or pruned meanwhile must not shift the choice; the
            // one shown gone, the newest is shown again to be confirmed)
            int shown = restoreAt >= 0 && !older ? list.FindIndex(e => e.Folder == restoreFolder) : -1;
            if (shown >= 0)
            {
                string problem = PcSaveBackups.Restore(g.Id, list[shown]);
                Se(problem == null ? AK.EVENTS.UI_COMMON_DECIDE : AK.EVENTS.UI_COMMON_CANCEL);
                gameNote = problem ?? W("Backup restored. The save it replaced is kept in the game's \"earlier saves\" folder.");
                restoreAt = -1;
                Render(2, GImport + 1);
                return;
            }
            int current = restoreAt >= 0 ? list.FindIndex(e => e.Folder == restoreFolder) : -1;
            restoreAt = older ? ((current >= 0 ? current : restoreAt) + 1) % list.Count : 0;
            restoreFolder = list[restoreAt].Folder;
            gameNote = W("Backup {0} of {1}, saved {2}. Press Restore again to make it the save; the save now in use is kept in the game's \"earlier saves\" folder.",
                restoreAt + 1, list.Count, BackupTime(list[restoreAt]));
            Render(2, older ? GImport + 2 : GImport + 1);
        }

        static string BackupTime(PcSaveBackups.Entry e) => e.Time.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

        int optRow = -1;                                    // the Options page's option being given another value
        string optGame;                                     // the game the Options page shows (the one played, or the one chosen there)
        readonly List<int> cardGame = new List<int>();      // the main page's cards: each one's game (games without a save have none)
        // focus
        readonly List<Focus> focus = new List<Focus>();
        readonly List<RectTransform> focusRts = new List<RectTransform>();     // (their rects, for the pointer: made per page, not per frame)
        int cur;
        Sprite roundSprite;
        Sprite checkSprite;

        static T Find<T>(Transform root, string name) where T : Component
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t.GetComponent<T>();
            return null;
        }

        static Card MakeCard(RectTransform root, bool original)
        {
            var c = new Card
            {
                Root = root, Original = original,
                Place = Find<UIText>(root, "Text_Place_DYN"), Counter = Find<UIText>(root, "Text_CurrentTime_DYN"),
                NameT = Find<UIText>(root, "Text_Name_Title"), NameV = Find<UIText>(root, "Text_Name_DYN"),
                BadgeT = Find<UIText>(root, "Text_Badge_Title"), BadgeV = Find<UIText>(root, "Text_Badge_DYN"),
                DexT = Find<UIText>(root, "Text_Dex_Title"), DexV = Find<UIText>(root, "Text_Dex_DYN"),
                TimeT = Find<UIText>(root, "Text_PlayTime_Title"), TimeV = Find<UIText>(root, "Text_PlayTime_DYN"),
                Dex = Find<Transform>(root, "Dex")?.gameObject, Icons = Find<Transform>(root, "Pokemon_IMG")?.gameObject,
                Slots = Find<Transform>(root, "Pokemon_BG")?.gameObject,
            };
            c.Group = root.GetComponent<CanvasGroup>() ?? root.gameObject.AddComponent<CanvasGroup>();
            return c;
        }

        IEnumerator Run()
        {
            var main = Find<RectTransform>(w.transform, "MainWindow");
            window = (RectTransform)main.parent;
            // a pristine copy to clone cards (and the mods window's texts) from, before anything is filled in
            cardTemplate = UnityEngine.Object.Instantiate(main.gameObject, window, false);
            cardTemplate.name = "PcCardTemplate";
            cardTemplate.SetActive(false);
            original = MakeCard(main, true);
            buttons.AddRange(w.PcButtons);
            buttonTemplate = buttons.Count > 1 ? buttons[1].gameObject : buttons[0].gameObject;
            ((RectTransform)buttons[0].transform.parent).anchoredPosition = Vector2.zero;   // (buttons placed in window coordinates)
            roundSprite = RoundSprite();
            checkSprite = CheckSprite();

            UIManager.Instance.NowLoadingClose();                   // (the start-up's loading picture: the menu is what shows now)
            yield return w.PcOpOpenAsMenu((UIWindowID)(-2));
            yield return null;                                      // (the rows' titles are filled in by their Start)
            animator = w.GetComponentInChildren<Animator>(true);    // (the open animation has played; it would hold the card at its pose)
            if (animator != null) animator.enabled = false;
            titles = new[] { original.NameT.text, original.BadgeT.text, original.DexT.text, original.TimeT.text };
            BuildBig();
            ShowMain(PcMods.Game);
            var plan = PcNatDexJob.StartPlan;
            var asked = PcFirstRun.StartMenuPage;           // (the notice before the game: "Open the start menu")
            if (plan != null && HasLumi && ModsPossible && plan.What == PcNatDexSources.Action.Ask)
            {
                for (int i = 0; i < dexPaths.Length; i++) dexPaths[i] = plan.Paths[i];
                dexFilled = true;
                if (asked == PcNatDexSources.Action.Ask) DexHome();         // (its message was just read: straight to the dumps)
                else
                {
                    page = Page.NationalStale;
                    Render(2, 0);
                }
            }
            else if (asked == PcNatDexSources.Action.Notice)
            {
                int lumi = games.FindIndex(g => g.Id == "luminescent");
                if (lumi >= 0) ShowGame(lumi);
            }
            PcMouseHover.SetClickHandler(w, OnClick);
            Sequencer.update += Update;
            UnityEngine.Debug.Log("[PcStartMenu] up: " + games.Count + " games, " + PcMods.Installed.Count + " mods installed, loaded " + PcMods.Game);
        }

        // ------------------------------------------------------------------ the game's look, drawn

        // a rounded rectangle (white, 9-sliced): tinted for the box's frame, the rows' small buttons, the progress bar
        static Sprite RoundSprite()
        {
            const int n = 48, r = 12;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcRound" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(r - x - 0.5f, x + 0.5f - (n - r))), dy = Mathf.Max(0, Mathf.Max(r - y - 0.5f, y + 0.5f - (n - r)));
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
        }

        // a check mark (white, tinted)
        static Sprite CheckSprite()
        {
            const int n = 48;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PcCheck" };
            var px = new Color32[n * n];
            Vector2 a = new Vector2(11, 25), b = new Vector2(20, 14), c = new Vector2(37, 35);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(Seg(p, a, b), Seg(p, b, c));
                    float al = Mathf.Clamp01(3.5f - d + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(al * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static Image Img(RectTransform rt, Sprite s, Color c)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.sprite = s;
            i.type = s != null && s.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            i.color = c;
            return i;
        }

        // a text of the card (the game's font and size), placed in `parent`
        UIText Text(string from, Transform parent, string name)
        {
            var src = Find<UIText>(cardTemplate.transform, from);
            var go = UnityEngine.Object.Instantiate(src.gameObject, parent, false);
            go.name = name;
            go.SetActive(true);
            var t = go.GetComponent<UIText>();
            // (a long text shrinks a little, then ends in "...": never down to the tiny size the card's texts allow)
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = t.fontSize * 0.72f;
            t.enableAutoSizing = true;
            t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            Raw(t, "");
            return t;
        }

        // the mods window: the card's frame over the whole left side, its header, the rows, a note line, a progress bar
        void BuildBig()
        {
            var frameSrc = Find<Image>(Find<Transform>(cardTemplate.transform, "BG"), "Image_BG");
            big = Rect("PcModsWindow", window);
            big.anchorMin = big.anchorMax = new Vector2(0.5f, 0.5f);
            big.pivot = new Vector2(0f, 1f);
            big.anchoredPosition = new Vector2(-640f + Margin, 360f - Margin);
            big.sizeDelta = new Vector2(LeftRight - (-640f + Margin), 720f - 2 * Margin);
            var frame = big.gameObject.AddComponent<Image>();
            if (frameSrc != null)
            {
                frame.sprite = frameSrc.sprite;
                frame.type = frameSrc.type;
                frame.color = frameSrc.color;
                frame.pixelsPerUnitMultiplier = frameSrc.pixelsPerUnitMultiplier;
            }
            // the header, as the card's (place left, the count right)
            bigTitle = Text("Text_Place_DYN", big, "Title");
            bigCounter = Text("Text_CurrentTime_DYN", big, "Count");
            var tr = (RectTransform)bigTitle.transform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(0.62f, 1f); tr.pivot = new Vector2(0f, 0.5f);
            tr.sizeDelta = new Vector2(-40f, 50f); tr.anchoredPosition = new Vector2(40f, -40f);
            var cr = (RectTransform)bigCounter.transform;
            cr.anchorMin = new Vector2(0.62f, 1f); cr.anchorMax = new Vector2(1f, 1f); cr.pivot = new Vector2(1f, 0.5f);
            cr.sizeDelta = new Vector2(-40f, 50f); cr.anchoredPosition = new Vector2(-30f, -40f);
            bigCounter.alignment = TMPro.TextAlignmentOptions.MidlineRight;
            bigNote = Text("Text_Name_Title", big, "Note");
            var nr = (RectTransform)bigNote.transform;
            nr.anchorMin = new Vector2(0f, 1f); nr.anchorMax = new Vector2(1f, 1f); nr.pivot = new Vector2(0.5f, 1f);
            nr.sizeDelta = new Vector2(-80f, 160f);
#if UNITY_2023_2_OR_NEWER
            bigNote.textWrappingMode = TMPro.TextWrappingModes.Normal;
#else
            bigNote.enableWordWrapping = true;
#endif
            bigNote.alignment = TMPro.TextAlignmentOptions.TopLeft;
            // the progress bar (importing)
            bar = Rect("Progress", big);
            bar.anchorMin = new Vector2(0f, 1f); bar.anchorMax = new Vector2(1f, 1f); bar.pivot = new Vector2(0.5f, 1f);
            bar.sizeDelta = new Vector2(-80f, 36f); bar.anchoredPosition = new Vector2(0f, -RowTop - 3 * RowH);
            Img(bar, roundSprite, new Color(0.82f, 0.85f, 0.91f));
            barFill = Rect("Fill", bar);
            barFill.anchorMin = Vector2.zero; barFill.anchorMax = new Vector2(0f, 1f); barFill.pivot = new Vector2(0f, 0.5f);
            barFill.sizeDelta = Vector2.zero; barFill.anchoredPosition = Vector2.zero;
            Img(barFill, roundSprite, Blue);
            big.gameObject.SetActive(false);
        }

        int VisibleRows => Mathf.Max(1, Mathf.FloorToInt((big.sizeDelta.y - RowTop - 30f) / RowH));

        Row GetRow(int i)
        {
            while (rows.Count <= i)
            {
                var r = new Row();
                r.Root = Rect("Row_" + rows.Count, big);
                r.Root.anchorMin = new Vector2(0f, 1f); r.Root.anchorMax = new Vector2(1f, 1f); r.Root.pivot = new Vector2(0.5f, 1f);
                r.Root.sizeDelta = new Vector2(-48f, RowH - 6f);
                r.Bg = Img(r.Root, roundSprite, new Color(SelBlue.r, SelBlue.g, SelBlue.b, 0f));
                r.Name = Text("Text_Name_DYN", r.Root, "Name");
                var nt = (RectTransform)r.Name.transform;
                nt.anchorMin = new Vector2(0f, 0f); nt.anchorMax = new Vector2(1f, 1f); nt.pivot = new Vector2(0f, 0.5f);
                nt.offsetMin = new Vector2(16f, 0f); nt.offsetMax = new Vector2(-230f, 0f);
                r.Name.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
#if UNITY_2023_2_OR_NEWER
                r.Name.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
#else
                r.Name.enableWordWrapping = false;
#endif
                r.Name.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                // the enabled box
                r.Box = Rect("Enabled", r.Root);
                r.Box.anchorMin = r.Box.anchorMax = new Vector2(1f, 0.5f); r.Box.pivot = new Vector2(1f, 0.5f);
                r.Box.sizeDelta = new Vector2(48f, 48f); r.Box.anchoredPosition = new Vector2(-162f, 0f);
                var boxRim = Rect("Rim", r.Box);
                boxRim.anchorMin = boxRim.anchorMax = new Vector2(0.5f, 0.5f); boxRim.sizeDelta = new Vector2(36f, 36f);
                Img(boxRim, roundSprite, Rim);
                var boxIn = Rect("Inside", boxRim);
                boxIn.anchorMin = Vector2.zero; boxIn.anchorMax = Vector2.one; boxIn.offsetMin = new Vector2(3f, 3f); boxIn.offsetMax = new Vector2(-3f, -3f);
                r.BoxFrame = Img(boxIn, roundSprite, White);
                var chk = Rect("Check", boxRim);
                chk.anchorMin = chk.anchorMax = new Vector2(0.5f, 0.5f); chk.sizeDelta = new Vector2(34f, 34f);
                r.Check = Img(chk, checkSprite, Blue);
                // its button (Delete / Import)
                r.Action = Rect("Action", r.Root);
                r.Action.anchorMin = r.Action.anchorMax = new Vector2(1f, 0.5f); r.Action.pivot = new Vector2(1f, 0.5f);
                r.Action.sizeDelta = new Vector2(132f, 42f); r.Action.anchoredPosition = new Vector2(-12f, 0f);
                r.ActionBg = Img(r.Action, roundSprite, Blue);
                r.ActionText = Text("Text_Name_DYN", r.Action, "Label");
                var at = (RectTransform)r.ActionText.transform;
                at.anchorMin = Vector2.zero; at.anchorMax = Vector2.one; at.offsetMin = at.offsetMax = Vector2.zero;
                r.ActionText.alignment = TMPro.TextAlignmentOptions.Center;
                r.ActionText.color = White;
                rows.Add(r);
            }
            return rows[i];
        }

        BuckUpReportButton Button(int i)
        {
            while (buttons.Count <= i)
            {
                var go = UnityEngine.Object.Instantiate(buttonTemplate, buttonTemplate.transform.parent, false);
                go.name = "PcButton_" + buttons.Count;
                foreach (var c in go.GetComponentsInChildren<Dpr.UI.Cursor>(true))
                    UnityEngine.Object.DestroyImmediate(c.gameObject);       // (the selection frame, when it sat on the template)
                var label = Find<UIText>(go.transform, "Text_name");
                if (label != null)
                {
                    // (a long label - another language, a long mod name - shrinks a little, then ends in "...")
                    label.fontSizeMax = label.fontSize;
                    label.fontSizeMin = label.fontSize * 0.72f;
                    label.enableAutoSizing = true;
                    label.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                }
                buttons.Add(go.GetComponent<BuckUpReportButton>());
            }
            return buttons[i];
        }

        // ------------------------------------------------------------------ pages

        void ShowMain(string select)
        {
            // (back from a page: the cursor on that page's button - Mods, Characters, Options follow the games)
            bool chars = PcCharacters.Available && PcCharacters.Outfits().Count > 0;
            int from = page == Page.Characters ? 1 : page == Page.Options ? (chars ? 2 : 1) : 0;
            page = Page.Main;
            games.Clear();
            if (PcEdition.HasDiamond) games.Add(new Item { Id = PcMods.Vanilla, Title = W("Pokémon Brilliant Diamond") });
            if (PcEdition.HasPearl) games.Add(new Item { Id = PcMods.Pearl, Title = W("Pokémon Shining Pearl") });
            // one button per game mod, whichever editions' releases were imported (Lumi's BD and SP downloads hold the same data)
            foreach (var g in PcMods.Playable)
                games.Add(new Item { Id = g.Id, Title = g.Label, Mod = g });
            int at = select == null ? games.Count + from : Math.Max(0, games.FindIndex(i => i.Id == select));
            Render(2, at);
        }

        void ShowMods(int x = 2, int y = 0)
        {
            page = Page.Mods;
            deleteAsk = -1;
            rowScroll = 0;
            selRow = -1;
            if (ModsPossible && PcMods.Installed.Count > 0 && x == 2 && y == 0) x = 0;      // (straight into the list)
            Render(x, y);
        }

        static string DropFolder => PcData.ModsDir;

        // ---- the Characters page: who wears each of the protagonists' outfits (PcCharacters; Dechibified Platinum's Character
        // Replacement App, in the player). It takes effect when the game starts again: Play does that.
        void ShowCharacters()
        {
            page = Page.Characters;
            charSlot = -1;
            charGroup = -1;
            rowScroll = 0;
            Render(1, 0);
        }

        static string Called(PcCharacters.Outfit o) => PcCharacters.Called(o);

        // ---- the Options page: a game's options (PcGameOptions: Luminescent's extras for the unmodded game -
        // difficulty, Nuzlocke, quality of life, encounters and shinies). A game with Luminescent's code shows the Nuzlocke rules
        // only (its own options menu has the rest). They take effect as the game plays.
        void ShowOptions()
        {
            page = Page.Options;
            optRow = -1;
            optGame = games.Exists(g => g.Id == PcMods.Game) ? PcMods.Game : games.Count > 0 ? games[0].Id : PcMods.Game;
            rowScroll = 0;
            Render(1, 0);
        }

        void OptionsWindow(int litRow, List<(string, Action)> right)
        {
            string game = optGame ?? PcMods.Game;
            var defs = PcGameOptions.For(game);
            ShowBig(W("Options") + "  -  " + GameTitle(game), "", "", RowTop);
            var list = new List<(string, int, string, Color)>();
            string group = null;
            for (int i = 0; i < defs.Count; i++)
            {
                var d = defs[i];
                string name = d.Group != group ? (d.Label == d.Group ? W(d.Label) : W(d.Group) + ":  " + W(d.Label)) : "    " + W(d.Label);
                group = d.Group;
                list.Add((name, -1, W(d.Values[PcGameOptions.Index(game, d.Key)].label), i == optRow ? Blue : Grey));
            }
            FillRows(list, true, optRow >= 0 ? optRow : litRow, optRow);
            for (int i = 0; i < focus.Count; i++)
            {
                int k = focus[i].Y;
                focus[i].Act = () => { optRow = k; Render(2, PcGameOptions.Index(game, defs[k].Key)); };
            }
            if (optRow >= 0 && optRow < defs.Count)
            {
                var d = defs[optRow];
                for (int v = 0; v < d.Values.Length; v++)
                {
                    int value = v;
                    right.Add((W(d.Values[v].label), () =>
                    {
                        PcGameOptions.Set(game, d.Key, value);
                        int k = optRow; optRow = -1;
                        Render(1, Math.Min(k, PcGameOptions.For(game).Count - 1));     // (Nuzlocke on / off shows / hides its rules)
                    }));
                }
                right.Add((W("Back"), () => { int k = optRow; optRow = -1; Render(1, k); }));
            }
            else
            {
                // the games: which one's options the page shows
                foreach (var g in games)
                {
                    string id = g.Id;
                    right.Add(((id == game ? "▶ " : "") + TitleOf(g), () => { optGame = id; Render(1, 0); }));
                }
                right.Add((W("Back"), () => ShowMain(null)));
            }
        }

        // ---- the Randomizer page: the wild Pokemon randomizer of the game's save, or of its next new game (PcRandomizer; user
        // 2026-11-28 - Pokemon Infinite Fusion's, adapted). Written to the save's folder at once; "Reshuffle" draws a new seed.
        int rndRow = -1;                                    // the row being given another value
        string rndNote;                                     // a line under the list (after Reshuffle)

        void ShowRandomizer()
        {
            page = Page.Randomizer;
            rndRow = -1;
            rndNote = null;
            rowScroll = 0;
            Render(1, 0);
        }

        // the page's rows: (label, current value, help, the values offered - label and what choosing it does)
        List<(string label, string value, string help, List<(string, Action<global::PcRandomizer.Settings>)> values)> RandomizerRows(global::PcRandomizer.Settings s)
        {
            var rows = new List<(string, string, string, List<(string, Action<global::PcRandomizer.Settings>)>)>();
            rows.Add(("Wild Pokémon", s.Mode == global::PcRandomizer.RMode.Off ? "Off" : s.Mode == global::PcRandomizer.RMode.Global ? "Global" : "Per area",
                "Global: each species becomes one other species everywhere. Per area: every place's Pokémon are drawn on their own.",
                new List<(string, Action<global::PcRandomizer.Settings>)> {
                    ("Global", x => x.Mode = global::PcRandomizer.RMode.Global), ("Per area", x => x.Mode = global::PcRandomizer.RMode.Area),
                    ("Off", x => x.Mode = global::PcRandomizer.RMode.Off) }));
            if (s.Mode == global::PcRandomizer.RMode.Off) { LevelRows(s, rows); return rows; }
            string deg = s.Degree >= global::PcRandomizer.Anything ? "Anything" : null;
            foreach (var pr in global::PcRandomizer.Presets) if (pr.degree == s.Degree) deg = pr.label + (pr.degree < global::PcRandomizer.Anything ? " (±" + pr.degree + ")" : "");
            if (deg == null) deg = "Custom (±" + s.Degree + ")";
            var degVals = new List<(string, Action<global::PcRandomizer.Settings>)>();
            foreach (var pr in global::PcRandomizer.Presets)
            {
                int d = pr.degree;
                degVals.Add((pr.label + (d < global::PcRandomizer.Anything ? " (±" + d + ")" : ""), x => x.Degree = d));
            }
            foreach (int step in new[] { -25, -5, 5, 25 })
            {
                int st = step;
                degVals.Add(((st > 0 ? "+" : "−") + Math.Abs(st), x => x.Degree = Math.Max(global::PcRandomizer.CustomMin, Math.Min(global::PcRandomizer.CustomMax,
                    (x.Degree >= global::PcRandomizer.Anything ? global::PcRandomizer.CustomMax : x.Degree) + st))));
            }
            rows.Add(("Randomness", deg, "How far a replacement's base stat total may be from the original's (custom: 25 to 500).", degVals));
            rows.Add(("Keep evolution stage", s.KeepStage ? "On" : "Off", "A first stage becomes a first stage, a fully evolved Pokémon a fully evolved one.",
                new List<(string, Action<global::PcRandomizer.Settings>)> { ("On", x => x.KeepStage = true), ("Off", x => x.KeepStage = false) }));
            rows.Add(("Legendaries in the wild", s.Legendaries ? "On" : "Off", "On: ordinary Pokémon can become legendary ones. Legendaries always become legendaries.",
                new List<(string, Action<global::PcRandomizer.Settings>)> { ("Off", x => x.Legendaries = false), ("On", x => x.Legendaries = true) }));
            rows.Add(("Starters", s.Starters == global::PcRandomizer.RStarters.Off ? "Off" : s.Starters == global::PcRandomizer.RStarters.FirstStage ? "First stage" : "Any",
                "The Pokémon you get from the starter's bag.",
                new List<(string, Action<global::PcRandomizer.Settings>)> {
                    ("Off", x => x.Starters = global::PcRandomizer.RStarters.Off), ("First stage", x => x.Starters = global::PcRandomizer.RStarters.FirstStage),
                    ("Any", x => x.Starters = global::PcRandomizer.RStarters.Any) }));
            rows.Add(("Static encounters", s.Statics ? "On" : "Off", "Pokémon you meet in the overworld and legendary battles.",
                new List<(string, Action<global::PcRandomizer.Settings>)> { ("Off", x => x.Statics = false), ("On", x => x.Statics = true) }));
            rows.Add(("Gift Pokémon", s.Gifts ? "On" : "Off", "Pokémon and Eggs people give you (not revived fossils).",
                new List<(string, Action<global::PcRandomizer.Settings>)> { ("Off", x => x.Gifts = false), ("On", x => x.Gifts = true) }));
            LevelRows(s, rows);
            return rows;
        }

        // the level options - with the species randomized or not
        static void LevelRows(global::PcRandomizer.Settings s, List<(string, string, string, List<(string, Action<global::PcRandomizer.Settings>)>)> rows)
        {
            string Pct(int p) => p == 0 ? "As they are" : (p > 0 ? "+" : "−") + Math.Abs(p) + "%";
            List<(string, Action<global::PcRandomizer.Settings>)> PctValues(Action<global::PcRandomizer.Settings, int> set)
            {
                var l = new List<(string, Action<global::PcRandomizer.Settings>)>();
                foreach (int p in global::PcRandomizer.LevelPcts) { int v = p; l.Add((Pct(v), x => set(x, v))); }
                return l;
            }
            rows.Add(("Wild Pokémon levels", Pct(s.WildLevelPct), "Every wild Pokémon's level raised or lowered by this much.",
                PctValues((x, v) => x.WildLevelPct = v)));
            rows.Add(("Trainer Pokémon levels", Pct(s.TrainerLevelPct), "Every trainer's Pokémon's level raised or lowered by this much.",
                PctValues((x, v) => x.TrainerLevelPct = v)));
            var fe = new List<(string, Action<global::PcRandomizer.Settings>)>();
            foreach (int lv in global::PcRandomizer.FullyLevels) { int v = lv; fe.Add((v == 0 ? "Off" : "Level " + v, x => x.FullyEvolvedLevel = v)); }
            rows.Add(("Fully evolved from", s.FullyEvolvedLevel == 0 ? "Off" : "Level " + s.FullyEvolvedLevel,
                "Wild and trainer Pokémon at or above this level come fully evolved.", fe));
        }

        void RandomizerWindow(int litRow, List<(string, Action)> right)
        {
            string gid = games[gameAt].Id;
            var s = global::PcRandomizer.Read(gid);
            var rows = RandomizerRows(s);
            bool hasSave = SaveFile(gid) != null;
            string help = rndRow >= 0 && rndRow < rows.Count ? W(rows[rndRow].help)
                : rndNote ?? W(hasSave ? "For this save - changes and Reshuffle take effect when the game starts." : "For the next new game.");
            // (the note under the rows - at RowTop it lay over them)
            ShowBig(W("Randomizer") + "  -  " + TitleOf(games[gameAt]), "", help, RowTop + Math.Min(rows.Count, VisibleRows) * RowH + 6f);
            var list = new List<(string, int, string, Color)>();
            for (int i = 0; i < rows.Count; i++)
                list.Add((W(rows[i].label), -1, W(rows[i].value), i == rndRow ? Blue : Grey));
            FillRows(list, true, rndRow >= 0 ? rndRow : litRow, rndRow);
            for (int i = 0; i < focus.Count; i++)
            {
                int k = focus[i].Y;
                focus[i].Act = () => { rndRow = k; Render(2, 0); };
            }
            if (rndRow >= 0 && rndRow < rows.Count)
            {
                var vals = rows[rndRow].values;
                for (int vi = 0; vi < vals.Count; vi++)
                {
                    var v = vals[vi];
                    int at = vi;
                    var apply = v.Item2;
                    right.Add((W(v.Item1), () =>
                    {
                        var cur = global::PcRandomizer.Read(gid);
                        apply(cur);
                        global::PcRandomizer.Write(gid, cur);
                        int k = rndRow;
                        // (the degree's step buttons keep the row open; the other choices close it)
                        bool stepper = v.Item1.StartsWith("+") || v.Item1.StartsWith("−");
                        if (!stepper) rndRow = -1;
                        Render(stepper ? 2 : 1, stepper ? at : Math.Min(k, RandomizerRows(cur).Count - 1));   // (a step keeps the cursor on it)
                    }));
                }
                right.Add((W("Back"), () => { int k = rndRow; rndRow = -1; Render(1, k); }));
            }
            else
            {
                if (s.Mode != global::PcRandomizer.RMode.Off)
                    right.Add((W("Reshuffle"), () =>
                    {
                        global::PcRandomizer.Reshuffle(gid);
                        rndNote = W("Reshuffled: the wild Pokémon are drawn again when the game starts.");
                        Render(2, 0);
                    }));
                right.Add((W("Back"), () => { ShowGame(gameAt); Render(2, GRandom); }));
            }
        }

        void CharactersWindow(int litRow, List<(string, Action)> right)
        {
            var outfits = PcCharacters.Outfits();
            var byField = new Dictionary<string, PcCharacters.Outfit>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in outfits) byField[o.Field] = o;
            ShowBig(W("Characters") + "  -  " + GameTitle(PcMods.Game), W("{0} outfits", outfits.Count), "", RowTop);
            var list = new List<(string, int, string, Color)>();
            for (int i = 0; i < outfits.Count; i++)
            {
                var o = outfits[i];
                string inIt = PcCharacters.In(o.Field);
                string name = Called(o);
                if (!string.Equals(inIt, o.Field, StringComparison.OrdinalIgnoreCase))
                    name += "  ←  " + (byField.TryGetValue(inIt, out var w) ? Called(w) : PcCharacters.NameOf(inIt));
                list.Add((name, -1, W("Change"), i == charSlot ? Blue : Grey));
            }
            FillRows(list, true, charSlot >= 0 ? charSlot : litRow, charSlot);
            for (int i = 0; i < focus.Count; i++)
            {
                int k = focus[i].Y;
                focus[i].Act = () => { charSlot = k; Render(2, 0); };
            }
            if (charSlot >= 0 && charSlot < outfits.Count)
            {
                // a slot chosen: first which group (the outfits, each imported character pack), then who in it
                var slot = outfits[charSlot];
                var packs = PcCharacters.Packs();
                Action done = () => { int k = charSlot; charSlot = -1; charGroup = -1; Render(1, k); };
                if (charGroup < 0 && packs.Count > 0)
                {
                    Preview(null);
                    right.Add((W("Outfits"), () => { charGroup = 0; Render(2, 0); }));
                    for (int i = 0; i < packs.Count; i++)
                    {
                        int g = i + 1;
                        right.Add((packs[i].Name + "  (" + packs[i].Chars.Count + ")", () => { charGroup = g; Render(2, 0); }));
                    }
                    right.Add((W("Back"), done));
                }
                else if (charGroup <= 0)
                {
                    Preview(litRight >= 0 && litRight < outfits.Count ? outfits[litRight].Field : null);
                    foreach (var c in outfits)
                    {
                        var who = c;
                        right.Add((Called(who), () => { PcCharacters.Put(slot.Field, who.Field); done(); }));
                    }
                    right.Add((W("Back"), packs.Count > 0 ? (Action)(() => { charGroup = -1; Render(2, 0); }) : done));
                }
                else if (charGroup - 1 < packs.Count)
                {
                    var chars = packs[charGroup - 1].Chars;
                    Preview(litRight >= 0 && litRight < chars.Count ? chars[litRight].Id : null);
                    foreach (var c in chars)
                    {
                        var who = c;
                        right.Add((who.Name, () => { PcCharacters.Put(slot.Field, who.Id); done(); }));
                    }
                    int back = charGroup;
                    right.Add((W("Back"), () => { charGroup = -1; Render(2, back); }));
                }
            }
            else
            {
                Preview(null);
                if (PcCharacters.Any) right.Add((W("Reset all"), () => { PcCharacters.Reset(); Render(1, 0); }));   // (Any: a choice is saved)
                right.Add((W("Back"), () => ShowMain(null)));
            }
        }

        // the installed mods in layer order: the game mods, then each game's data mods (Brilliant Diamond's first), the one used
        // first on top (PcMods.Resolve asks them in this order)
        static List<PcMods.Mod> Shown()
        {
            var all = PcMods.Installed;
            var l = all.FindAll(m => m.Code != null);
            var bases = new List<string> { PcMods.Vanilla };
            foreach (var g in l) bases.Add(g.Id);
            foreach (var m in all) if (m.Code == null && !bases.Contains(m.Base)) bases.Add(m.Base);
            foreach (var b in bases) l.AddRange(PcMods.DataModsInOrder(b));
            if (!HasLumi) l.RemoveAll(m => m.Id == "lustre-national-dex");
            return l;
        }

        // the selected data mod's buttons in the right column: its place among its game's data mods, and its game
        void RowButtons(PcMods.Mod m, List<(string, Action)> right)
        {
            var same = PcMods.DataModsInOrder(m.Base);
            int at = same.FindIndex(x => x.Id == m.Id);
            if (at > 0) right.Add((W("Move up"), () => MoveRow(m, -1)));
            if (at >= 0 && at < same.Count - 1) right.Add((W("Move down"), () => MoveRow(m, 1)));
            // The generated tables are an overlay on Luminescent.
            if (m.Id == "lustre-national-dex") return;
            var others = new List<(string id, string title)> { (PcMods.Vanilla, W("Brilliant Diamond")) };
            foreach (var g in PcMods.Installed) if (g.Code != null) others.Add((g.Id, g.Label));
            foreach (var (id, title) in others)
                if (id != m.Base) right.Add((W("Use with {0}", title), () => Rebase(m, id)));
        }

        // after a move or a new game: the row follows the mod, the cursor stays on the button it was on (or the nearest)
        void MoveRow(PcMods.Mod m, int dir)
        {
            int y = focus[cur].Y;
            if (PcMods.Move(m, dir)) selRow = Shown().FindIndex(x => x.Id == m.Id);
            Render(2, y);
        }

        void Rebase(PcMods.Mod m, string id)
        {
            int y = focus[cur].Y;
            if (PcMods.SetBase(m, id)) selRow = Shown().FindIndex(x => x.Id == m.Id);
            Render(2, y);
        }

        // ------------------------------------------------------------------ drawing

        static void Raw(UIText t, string s)
        {
            if (t == null) return;
            t.useMessage = false;
            t.text = s ?? "";
        }

        static void Rows(Card c, string a, string av, string b, string bv, string d3, string d3v, string d, string dv)
        {
            Raw(c.NameT, a); Raw(c.NameV, av);
            Raw(c.BadgeT, b); Raw(c.BadgeV, bv);
            c.Dex?.SetActive(d3 != null);
            Raw(c.DexT, d3); Raw(c.DexV, d3v);
            Raw(c.TimeT, d); Raw(c.TimeV, dv);
            c.Icons?.SetActive(false);
            c.Slots?.SetActive(false);
        }

        // a game's title in the game's language (Brilliant Diamond's is the language's own; a game mod's is its name)
        static string TitleOf(Item it) => it.Id == PcMods.Vanilla ? W("Pokémon Brilliant Diamond") : it.Id == PcMods.Pearl ? W("Pokémon Shining Pearl") : it.Title;

        // a text of a card's header: at most `share` of the header's width (the save card's title leaves the place name the left
        // half), shrinking a little and then ending in "..." - the titles of other languages are wider than the English ones
        static readonly HashSet<UIText> fitted = new HashSet<UIText>();

        static void FitHeader(UIText t, float share)
        {
            if (t == null) return;
            if (fitted.Add(t))
            {
                t.fontSizeMax = t.fontSize;
                t.fontSizeMin = t.fontSize * 0.7f;
                t.enableAutoSizing = true;
#if UNITY_2023_2_OR_NEWER
                t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
#else
                t.enableWordWrapping = false;
#endif
                t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            }
            var rt = (RectTransform)t.transform;
            var header = rt.parent as RectTransform;
            float cut = header == null ? 0f : Mathf.Max(0f, rt.rect.width - header.rect.width * share);
            var m = t.margin;
            bool right = (t.alignment & (TMPro.TextAlignmentOptions)TMPro.HorizontalAlignmentOptions.Right) != 0;
            if (right) m.x = cut; else m.z = cut;
            t.margin = m;
        }

        static string GameTitle(string id)
        {
            if (id == PcMods.Vanilla) return W("Brilliant Diamond");
            if (id == PcMods.Pearl) return W("Shining Pearl");
            if (id == PcConvert.ModImport.CharacterPacks) return W("Character packs");
            var g = PcMods.Installed.Find(m => m.Id == PcMods.ModIdOf(id));
            return g != null ? g.Label + (PcMods.IsPearl(id) ? " (" + W("Shining Pearl") + ")" : "") : id;
        }

        /// <summary>"  (needs X)" / "  (X is used)" for a data mod that is on but left out (PcMods.NotUsedWhy: one build of a mod
        /// published per base at a time), else "".</summary>
        static string NotUsed(PcMods.Mod m)
        {
            if (!PcMods.IsOn(m)) return "";
            string why = PcMods.NotUsedWhy(m);
            if (why == null) return "";
            string id = why.Substring(why.IndexOf(' ') + 1).Trim(), title = GameTitle(id);
            if (id.StartsWith("coronet-platinum") && title == id) title = "Coronet Platinum";
            if (id.StartsWith("reformed-platinum") && title == id) title = "Reformed Platinum";
            return "  " + (why.StartsWith("needs") ? W("(needs {0})", title) : W("({0} is used)", title));
        }

        static string SaveFile(string gameId) => PcSaveFiles.Find(gameId);

        // (the loaded save is the one on disk while the menu has not imported or deleted another)
        // (and the save data in memory is a loaded save: a start that went on to a new game keeps the load result but resets the
        // data - zone UNKNOWN - and the card would show the window's placeholder texts; the file's own card shows it then)
        static bool LoadedSave(string gameId)
        {
            if (gameId != PcMods.Game || PcSaveFiles.Changed(gameId) || SaveFile(gameId) == null || PlayerWork.GetLoadResult() != PlayerWork.LoadResult.SUCCESS)
                return false;
            if (originalFailed) return false;
            if (PlayerWork.zoneID == ZoneID.UNKNOWN)
            {
                if (!notLoadedLogged)
                {
                    notLoadedLogged = true;
                    UnityEngine.Debug.Log("[PcStartMenu] " + gameId + ": the save data in memory is not a loaded save (zone UNKNOWN, load result SUCCESS, "
                        + Path.GetFileName(SaveFile(gameId)) + " on disk): the card reads the file");
                }
                return false;
            }
            return true;
        }
        static bool notLoadedLogged;

        /// <summary>The save card's place for a zone the loaded data's MapInfo has no row for (ReportWindowBase.Setup): "Unknown
        /// location", logged once a run.</summary>
        public static string UnknownZone(int zone, int rows)
        {
            if (!unknownZoneLogged)
            {
                unknownZoneLogged = true;
                UnityEngine.Debug.LogWarning("[PcStartMenu] the save's zone " + zone + " has no MapInfo row (rows: " + rows + "): the card shows an unknown location");
            }
            return W("Unknown location");
        }
        static bool unknownZoneLogged;
        // the loaded save's card (the game's own report window) threw once: the file's card from then on
        static bool originalFailed;

        // another game's save as its card shows it (PlayerWork.PcReadSaveCard), by file and its time; null: not readable here
        static readonly Dictionary<string, (DateTime when, (string name, int badges, int hours, int minutes)? info)> cardInfo =
            new Dictionary<string, (DateTime, (string, int, int, int)?)>();

        static (string name, int badges, int hours, int minutes)? CardInfo(string file)
        {
            try
            {
                var when = File.GetLastWriteTimeUtc(file);
                if (cardInfo.TryGetValue(file, out var c) && c.when == when) return c.info;
                (string, int, int, int)? info = null;
                if (PlayerWork.PcReadSaveCard(File.ReadAllBytes(file), out string name, out int badges, out int hours, out int minutes))
                    info = (name, badges, hours, minutes);
                cardInfo[file] = (when, info);
                return info;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[PcStartMenu] card of " + file + ": " + e.Message);
                return null;
            }
        }

        // the card of a game: the loaded game's save as the backup screen fills it (the original card), else what is known
        void GameCard(Card c, Item it)
        {
            if (c.Original)
            {
                Raw(c.NameT, titles[0]); Raw(c.BadgeT, titles[1]); Raw(c.DexT, titles[2]); Raw(c.TimeT, titles[3]);
                try
                {
                    w.PcShowReport();                               // (the save in use - the backup is only read by the backup command)
                }
                catch (Exception e)
                {
                    // (a save the card cannot show must not keep the start menu from opening: GameCards shows the file's card)
                    originalFailed = true;
                    UnityEngine.Debug.LogWarning("[PcStartMenu] the loaded save's card failed, showing the file's card: " + e.GetType().Name + ": " + e.Message);
                    return;
                }
                c.Icons?.SetActive(true);
                c.Slots?.SetActive(true);
                Raw(c.Counter, TitleOf(it));
                FitHeader(c.Counter, 0.5f);                         // (the place name keeps the left half)
                return;
            }
            string save = SaveFile(it.Id);
            Raw(c.Place, TitleOf(it));
            FitHeader(c.Place, 1f);
            Raw(c.Counter, "");
            // (a save of the game's own layout: what its card would show - the player, badges, play time - from the file)
            var info = save != null ? CardInfo(save) : null;
            if (info != null)
            {
                Rows(c, titles[0], info.Value.name, titles[1], info.Value.badges.ToString(),
                     titles[3], info.Value.hours + ":" + info.Value.minutes.ToString("D2"),
                     W("Saved on"), File.GetLastWriteTime(save).ToString("yyyy-MM-dd HH:mm"));
                return;
            }
            var mods = PcMods.DataModsOf(it.Id);
            Rows(c, W("Saved game"), save != null ? W("Yes") : W("None yet"),
                 W("Saved on"), save != null ? File.GetLastWriteTime(save).ToString("yyyy-MM-dd HH:mm") : "-",
                 W("Mods"), mods.Count == 0 ? W("None") : W("{0} on", mods.Count),
                 W("Version"), it.Mod != null ? (string.IsNullOrEmpty(it.Mod.Version) ? "-" : it.Mod.Version) : "1.3.0");
        }

        // the left side: the card of one game (lit: its index in games), big, from the top left; -1: none
        void GameCards(int lit)
        {
            HideCards();
            cards.Clear();
            cardGame.Clear();
            if (lit < 0 || lit >= games.Count) return;
            Card c;
            if (LoadedSave(games[lit].Id)) c = original;
            else
            {
                if (pool.Count == 0)
                {
                    var go = UnityEngine.Object.Instantiate(cardTemplate, window, false);
                    go.name = "PcCard_0";
                    pool.Add(MakeCard((RectTransform)go.transform, false));
                }
                c = pool[0];
            }
            cards.Add(c);
            cardGame.Add(lit);
            c.Root.gameObject.SetActive(true);
            c.Root.anchorMin = c.Root.anchorMax = new Vector2(0.5f, 0.5f);
            c.Root.pivot = new Vector2(0.5f, 0.5f);
            c.Root.localScale = new Vector3(GameCardScale, GameCardScale, 1f);
            c.Root.anchoredPosition = new Vector2(-640f + Margin + CardSize.x * GameCardScale / 2f, 360f - Margin - CardSize.y * GameCardScale / 2f);
            GameCard(c, games[lit]);
            if (c == original && originalFailed)
            {
                GameCards(lit);                                     // (once: LoadedSave is false from now on)
                return;
            }
            c.Group.alpha = 1f;
        }

        void HideCards()
        {
            original.Root.gameObject.SetActive(false);
            foreach (var c in pool) c.Root.gameObject.SetActive(false);
            if (gameNoteText != null) gameNoteText.gameObject.SetActive(false);
        }

        // the mods window's rows: (name, sub, box: -1 none / 0 off / 1 on, action label or null, action colour)
        int listRows;                                       // the rows the page's list last showed (Up / Down steps through them)

        void FillRows(List<(string name, int box, string action, Color actionColour)> list, bool interactive, int litRow, int selectedRow = -1)
        {
            listRows = interactive ? list.Count : 0;
            int vis = VisibleRows;
            rowScroll = Mathf.Clamp(rowScroll, Math.Max(0, litRow - vis + 1), Math.Max(0, litRow < 0 ? 0 : litRow));
            for (int i = 0; i < Math.Max(rows.Count, Math.Min(list.Count, vis)); i++)
            {
                int k = i + rowScroll;
                var r = GetRow(i);
                bool show = i < vis && k < list.Count;
                r.Root.gameObject.SetActive(show);
                if (!show) continue;
                r.Root.anchoredPosition = new Vector2(0f, -RowTop - i * RowH);
                var e = list[k];
                Raw(r.Name, e.name);
                r.Box.gameObject.SetActive(e.box >= 0);
                r.Check.enabled = e.box == 1;
                r.Action.gameObject.SetActive(e.action != null);
                if (e.action != null) { Raw(r.ActionText, e.action); r.ActionBg.color = e.actionColour; }
                var c = r.Bg.color; c.a = !interactive ? 0f : k == litRow ? 0.45f : k == selectedRow ? 0.22f : 0f; r.Bg.color = c;
                if (!interactive) continue;
                if (e.box >= 0) focus.Add(new Focus { Rt = r.Box, X = 0, Y = k, Act = null });
                if (e.action != null) focus.Add(new Focus { Rt = r.Action, X = 1, Y = k, Act = null });
            }
        }

        void ShowBig(string title, string counter, string note, float noteTop)
        {
            HideCards();
            big.gameObject.SetActive(true);
            Raw(bigTitle, title);
            Raw(bigCounter, counter);
            Raw(bigNote, note);
            var noteRect = (RectTransform)bigNote.transform;
            noteRect.anchoredPosition = new Vector2(0f, -noteTop);
            // Review needs room for all ten selections, not the short mod hint's four lines.
            bool expanded = page == Page.National || page == Page.NationalHelp || page == Page.NationalStale || importName == "National Dex" && page == Page.Result;
            noteRect.sizeDelta = new Vector2(-80f, expanded ? big.sizeDelta.y - noteTop - 24f : 160f);
            bar.gameObject.SetActive(false);
            foreach (var r in rows) r.Root.gameObject.SetActive(false);
        }

        // the mods window listing the installed mods (interactive on the Mods page, a preview on the main page)
        void ModsWindow(bool interactive, int litRow)
        {
            var mods = Shown();
            if (!ModsPossible)
            {
                ShowBig(W("Mods"), "", W("This player carries its own game files, so it cannot use mods. Mods work with a player that " +
                        "converted your own RomFS (start it without its game files, or give it --data <folder>)."), RowTop);
                return;
            }
            ShowBig(W("Mods"), W("{0} installed", mods.Count),
                    mods.Count == 0 ? W("No mods yet. Add a mod opens a file picker: choose a Switch mod's archive as you downloaded it " +
                                        "(.zip, .7z, .rar, ...).") : "", RowTop);
            var list = new List<(string, int, string, Color)>();
            for (int i = 0; i < mods.Count; i++)
            {
                var m = mods[i];
                string name = m.Label + (m.Code != null ? "" : "  " + W("(for {0})", GameTitle(m.Base))) + (m.CodeLeftOut ? "  " + W("(code left out)") : "") + NotUsed(m);
                list.Add((name, PcMods.IsOn(m) ? 1 : 0, deleteAsk == i ? W("Sure?") : W("Delete"), deleteAsk == i ? Red : Grey));
            }
            FillRows(list, interactive, litRow, interactive ? selRow : -1);
            if (interactive)
                for (int i = 0; i < focus.Count; i++)
                {
                    int k = focus[i].Y; var m = mods[k];
                    if (focus[i].X == 0) focus[i].Act = () => { PcMods.SetOn(m, !PcMods.IsOn(m)); deleteAsk = -1; Render(0, k); };
                    else focus[i].Act = () => AskDelete(k, m);
                }
        }

        static bool HasLumi => PcMods.Installed.Exists(m => m.Code != null && m.Id == "luminescent");
        readonly string[] dexPaths = new string[PcNatDexJob.Titles.Length];
        readonly List<string> dexEntries = new List<string>();
        PcNatDexJob dexJob;
        bool importedAfterLoad;
        bool dexFilled;
        int dexFirst;           // the first slot with a row: 1 when the import takes Luminescent from the installed mod, else 0
        string dexDir, dexNotice;
        int dexSlot;
        bool dexConfirm;
        bool dexKept;           // "Forget" could not change the settings file: the page says so

        void DexHome(int selected = 0)
        {
            if (!HasLumi) { ShowMods(); return; }
            if (!dexFilled)          // (the remembered folders that still match; once: "Clear source" is the player's word)
            {
                dexFilled = true;
                var saved = PcNatDexJob.SavedMatching();
                for (int i = 0; i < dexPaths.Length; i++) dexPaths[i] = saved[i];
            }
            string lumi = PcNatDexJob.Luminescent();
            if (lumi != null) dexPaths[0] = lumi;
            else if (dexFirst > 0) dexPaths[0] = null;      // (the installed mod changed meanwhile)
            dexFirst = lumi != null ? 1 : 0;
            page = Page.National;
            dexConfirm = dexKept = false;
            rowScroll = 0;
            Render(1, Math.Max(0, selected - dexFirst));
        }

        void DexBrowse(string folder)
        {
            dexEntries.Clear();
            dexNotice = null;
            dexDir = folder;
            try
            {
                if (folder == null) dexEntries.AddRange(Directory.GetLogicalDrives());
                else
                {
                    foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
                    {
                        if (Path.GetFileName(entry).StartsWith(".")) continue;
                        if (Directory.Exists(entry) || (PcNatDexJob.Image(dexSlot) && PcNatDexJob.Accepts(entry)))
                            dexEntries.Add(entry);
                    }
                }
                dexEntries.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e) { dexNotice = e.Message; }
            page = Page.NationalFiles;
            rowScroll = 0;
            Render(1, 0);
        }

        void DexChoose(string path)
        {
            dexPaths[dexSlot] = path;
            dexNotice = null;
            DexHome(dexSlot);
        }

        void DexFiles(int lit, List<(string, Action)> right)
        {
            var list = new List<(string, int, string, Color)>();
            string valid = dexDir == null ? null : PcNatDexJob.Folder(dexSlot, dexDir);
            string current = dexDir ?? "Drives";
            string title = PcNatDexJob.Titles[dexSlot];
            if (current.Length > 18) current = "…" + current.Substring(current.Length - 17);
            ShowBig(title + "  /  " + current, "", dexNotice ?? (dexEntries.Count == 0 ?
                (valid != null ? "Choose Use folder." : "No matching files or folders.") : ""), RowTop);
            if (dexNotice == null)
                foreach (var entry in dexEntries)
                {
                    var name = Path.GetFileName(entry);
                    bool file = !Directory.Exists(entry);
                    list.Add((string.IsNullOrEmpty(name) ? entry : name, -1, file ? "Select" : "Open", file ? Blue : Grey));
                }
            FillRows(list, true, lit);
            foreach (var f in focus)
            {
                string item = dexEntries[f.Y];
                f.Act = () => { if (Directory.Exists(item)) DexBrowse(item); else if (File.Exists(item)) DexChoose(item); };
            }
            if (valid != null) right.Add(("Use folder", () => DexChoose(valid)));
            if (dexDir != null) right.Add(("Up one level", () => DexBrowse(Path.GetDirectoryName(dexDir))));
            right.Add(("Home folder", () => DexBrowse(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
            right.Add(("Drives", () => DexBrowse(null)));
            if (dexPaths[dexSlot] != null) right.Add(("Clear source", () => DexChoose(null)));
            right.Add((W("Back"), () => DexHome(dexSlot)));
        }

        void DexWindow(int lit, List<(string, Action)> right)
        {
            if (!PcMods.Games.Exists(g => g.Id == "luminescent"))
            {
                ShowBig("National Dex", "", "Enable Luminescent Platinum in Mods first.", RowTop);
                right.Add((W("Back"), () => ShowMods()));
                return;
            }
            int selected = 0;
            for (int i = 1; i < dexPaths.Length; i++) if (dexPaths[i] != null) selected++;
            if (dexKept)
            {
                ShowBig("National Dex", "", "The saved dump folders could not be removed: Lustre cannot write its settings file " +
                        "(settings.ini). They are still saved on this computer.", RowTop);
                right.Add((W("Back"), () => DexHome()));
                return;
            }
            if (dexConfirm)
            {
                string summary = "This replaces the previous National Dex selection.";
                for (int i = dexFirst; i < dexPaths.Length; i++)
                    if (dexPaths[i] != null)
                    {
                        string name = Path.GetFileName(dexPaths[i]);
                        if (name.Length > 22) name = "…" + name.Substring(name.Length - 21);
                        summary += "\n" + PcNatDexJob.Titles[i] + "   " + name;
                    }
                ShowBig("Review National Dex", dexPaths[5] != null ? "With Mega" : "", summary, RowTop);
                right.Add(("Import", StartDex));
                right.Add((W("Back"), () => DexHome()));
                return;
            }
            var list = new List<(string, int, string, Color)>();
            for (int i = dexFirst; i < dexPaths.Length; i++)
                list.Add((PcNatDexJob.Titles[i] + (i == 0 ? "  (or import the mod once more)" : ""), -1,
                    dexPaths[i] == null ? "Browse" : "Selected", dexPaths[i] == null ? Grey : Blue));
            ShowBig("National Dex", selected + " / 9", "", RowTop);
            FillRows(list, true, lit);
            foreach (var f in focus)
            {
                int k = f.Y + dexFirst;
                f.Act = () =>
                {
                    dexSlot = k;
                    var path = dexPaths[k];
                    DexBrowse(path == null ? dexDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                        : File.Exists(path) ? Path.GetDirectoryName(path) : path);
                };
            }
            if (selected > 0 && dexPaths[0] != null)
                right.Add(("Review", () => { dexConfirm = true; Render(2, 1); }));
            if (PcNatDexJob.AnySaved())
                right.Add(("Forget saved folders", () => { dexKept = !PcNatDexJob.Forget(); Render(2, 0); }));
            // remembering the folders (a Lustre extension - PcNatDexJob.RememberOn): a right-column switch, in view without scrolling
            // the dump rows (Off also forgets: Forget's button goes, so the switch moves up one)
            int rememberAt = right.Count;
            right.Add(("Remember folders (Lustre): " + (PcNatDexJob.RememberOn ? "On" : "Off"), () =>
            {
                bool had = PcNatDexJob.AnySaved();
                bool on = !PcNatDexJob.RememberOn;
                dexKept = !PcNatDexJob.SetRemember(on) && !on && had;
                Render(2, dexKept ? 0 : rememberAt - (had && !PcNatDexJob.AnySaved() ? 1 : 0));
            }));
            right.Add(("Help", () => { page = Page.NationalHelp; Render(2, 0); }));
            right.Add((W("Back"), () => ShowMods()));
        }

        void StartDex()
        {
            importName = "National Dex";
            dexProblem = null;
            import = PcNatDexJob.NewImporter(out importProblem);
            if (import == null || !HasLumi)
            {
                import = null;
                importProblem = importProblem ?? "Install Luminescent Platinum first.";
                page = Page.Result;
            }
            else
            {
                dexJob = new PcNatDexJob(dexPaths, import);
                askedBase = false;
                importThread = new Thread(dexJob.Run) { IsBackground = true, Name = "National Dex import" };
                importThread.Start();
                page = Page.Importing;
            }
            Render(2, 0);
        }

        void StopImport()
        {
            if (dexJob != null) dexJob.Cancel();
            else import?.Cancel();
        }

        void ImportingWindow()
        {
            if (dexJob != null && !dexJob.Installing)
            {
                ShowBig("National Dex", "", dexJob.Progress, RowTop);
                return;
            }
            float f = import != null && import.Total > 0 ? (float)import.Done / import.Total : 0f;
            if (import != null && (import.Now == PcConvert.ModImport.Phase.Copying || import.Now == PcConvert.ModImport.Phase.Done)) f = 1f;
            string phase;
            switch (import?.Now)
            {
                case PcConvert.ModImport.Phase.Checking: phase = W("Reading the mod"); break;
                case PcConvert.ModImport.Phase.Indexing: phase = W("Reading the game data"); break;
                case PcConvert.ModImport.Phase.Converting: phase = W("Converting its files"); break;
                case PcConvert.ModImport.Phase.Copying: phase = W("Copying its sound and movies"); break;
                default: phase = ""; break;
            }
            if (import != null && import.WaitingForBase)
            {
                ShowBig(W("Add a mod"), "", (import.Title ?? importName) + "\n\n" + W("Which game is it for? (It changes textures, text or models, " +
                        "and has no code of its own.)") + (import.SuggestedBase != null ? "\n\n" + W("Its list of the game's files matches {0}.",
                        GameTitle(import.SuggestedBase)) : ""), RowTop);
                return;
            }
            if (import != null && import.Now == PcConvert.ModImport.Phase.Checking && import.Total > 0) phase = W("Unpacking the archive");
            ShowBig(W("Importing"), Mathf.RoundToInt(f * 100f) + " %",
                    (import?.Title ?? importName) + "\n" + phase + (import != null && import.Total > 0 ? "  -  " + W("{0} of {1}", import.Done, import.Total) : ""),
                    RowTop);
            bar.gameObject.SetActive(true);
            barFill.anchorMax = new Vector2(Mathf.Clamp01(f), 1f);
        }

        void ResultWindow()
        {
            bool ok = import != null && import.Now == PcConvert.ModImport.Phase.Done;
            string note = importProblem;
            if (import != null)
                lock (import.Errors)
                {
                    if (import.Errors.Count > 0) note = import.Errors[0];
                    else if (import.Warnings.Count > 0)
                    {
                        // (the importer's usual warnings in the game's language; anything else as it is)
                        var notes = new List<string>();
                        string shaderNote = import.ShaderFailures > 0
                            ? string.Format(PcConvert.ModImport.ShaderFailuresWarning, import.ShaderFailures) : null;
                        foreach (var x in import.Warnings)
                            notes.Add(x == PcConvert.ModImport.CodeWarning || x == PcConvert.ModImport.BaseWarning ? W(x)
                                      : x == shaderNote ? W(PcConvert.ModImport.ShaderFailuresWarning, import.ShaderFailures) : x);
                        note = string.Join("\n", notes);
                    }
                }
            if (dexProblem != null) note = dexProblem + (note != null ? "\n" + note : "");
            string what = !ok ? "" : import.Code != null ? W("A game: it is offered on the main page (its saves are kept apart).")
                                                         : import.Base == PcConvert.ModImport.CharacterPacks ? W("Its characters can now be chosen on the Characters page.")
                                                         : W("Used whenever you play {0}.", GameTitle(import.Base));
            ShowBig(ok ? W("Mod added") : W("Not added"), "", (import?.Title ?? importName) + "\n" + what + (note != null ? "\n" + note : ""), RowTop);
        }

        // the right column: labels and what they do
        int rightCount;                 // the right column's buttons, shown or not (RightButtons)

        void RightButtons(List<(string label, Action act)> list, int lit)
        {
            rightCount = list.Count;
            scroll = Mathf.Clamp(scroll, Math.Max(0, lit - ButtonsVisible + 1), Math.Max(0, lit));
            int total = Math.Max(list.Count, buttons.Count);
            for (int i = 0; i < total; i++)
            {
                var b = Button(i);
                bool show = i < list.Count && i >= scroll && i < scroll + ButtonsVisible;
                b.gameObject.SetActive(show);
                if (!show) continue;
                var rt = (RectTransform)b.transform;
                rt.localScale = new Vector3(ButtonScale, ButtonScale, 1f);
                rt.anchoredPosition = new Vector2(ButtonX, ButtonTop - (i - scroll) * ButtonStep);
                Raw(Find<UIText>(b.transform, "Text_name"), list[i].label);
                focus.Add(new Focus { Rt = rt, X = 2, Y = i, Act = list[i].act });
            }
        }

        // the whole page, with the cursor at column x, line y (the nearest there is)
        void Render(int x, int y)
        {
            // the delete question holds only while Delete has the focus (whatever moved it: keys, a list step, the pointer)
            if (deleteSaveAsk && !(page == Page.Game && x == 2 && y == gDeleteAt)) { deleteSaveAsk = false; gameNote = null; }
            focus.Clear();
            litRight = x == 2 ? y : -1;
            if (page != Page.Characters) Preview(null);
            var right = new List<(string, Action)>();
            switch (page)
            {
                case Page.Main:
                {
                    big.gameObject.SetActive(false);
                    for (int gi = 0; gi < games.Count; gi++) { int k = gi; right.Add((TitleOf(games[gi]), () => ShowGame(k))); }
                    right.Add((W("Mods"), () => ShowMods()));
                    if (PcCharacters.Available && PcCharacters.Outfits().Count > 0) right.Add((W("Characters"), () => ShowCharacters()));
                    right.Add((W("Options"), () => ShowOptions()));
                    // quitting from a controller too (uDPRE issue #10); not on iOS, where an app never quits itself
                    if (Application.platform != RuntimePlatform.IPhonePlayer)
                        right.Add((W("Quit"), () => Application.Quit()));
                    if (x == 2 && y == games.Count) ModsWindow(false, -1);
                    else { big.gameObject.SetActive(false); GameCards(x == 2 && y < games.Count ? y : -1); }
                    break;
                }
                case Page.Game:
                {
                    big.gameObject.SetActive(false);
                    var g = games[gameAt];
                    string gid = g.Id;
                    GameCards(gameAt);
                    GameNote(gameNote);
                    bool hasSave = SaveFile(gid) != null;
                    right.Add((startAsk ? W("OK, start") : W("Start"), () => StartGame(gid)));
                    right.Add((W("Start automatically") + ": " + W(autoStart ? "On" : "Off"), () => ToggleAutoStart()));
                    right.Add((W("Randomizer") + ": " + W(global::PcRandomizer.Read(gid).Describe()), () => ShowRandomizer()));
                    right.Add((W("Import save"), () => ImportSave()));
                    // (Save backups on, PcQolOptions: nothing shows here with the option at the original Off)
                    var backups = PcQolOptions.SaveBackups ? PcSaveBackups.List(gid) : null;
                    if (backups != null && backups.Count > 0)
                    {
                        // (named by its folder, as RestoreBackup restores it; gone meanwhile, the plain label - a press shows the
                        // newest to be confirmed)
                        int named = restoreAt >= 0 ? backups.FindIndex(e => e.Folder == restoreFolder) : -1;
                        right.Add((named < 0 ? W("Restore backup") : W("Restore {0}", BackupTime(backups[named])),
                            () => RestoreBackup(false)));
                        if (restoreAt >= 0 && backups.Count > 1)
                            right.Add((W("Older backup"), () => RestoreBackup(true)));
                    }
                    olderShown = restoreAt >= 0 && backups != null && backups.Count > 1;
                    gExportAt = gDeleteAt = -1;
                    if (hasSave)
                    {
                        gExportAt = right.Count;
                        right.Add((W("Export save"), () => ExportSave()));
                        gDeleteAt = right.Count;
                        right.Add((deleteSaveAsk ? W("Sure?") : W("Delete save"), () => DeleteSave()));
                    }
                    right.Add((W("Back"), () => Back()));
                    break;
                }
                case Page.Mods:
                {
                    var shown = Shown();
                    if (x < 2) selRow = y;
                    if (selRow >= shown.Count) selRow = shown.Count - 1;
                    ModsWindow(true, x < 2 ? y : -1);
                    if (ModsPossible) right.Add((W("Add a mod"), () => StartPick()));
                    if (ModsPossible && HasLumi) right.Add(("National Dex", () => DexHome()));
                    if (ModsPossible && selRow >= 0 && shown[selRow].Code == null) RowButtons(shown[selRow], right);
                    right.Add((W("Back"), () => ShowMain(null)));
                    break;
                }
                case Page.National: DexWindow(x < 2 ? y : -1, right); break;
                case Page.NationalFiles: DexFiles(x < 2 ? y : -1, right); break;
                case Page.NationalStale:
                    ShowBig("National Dex", "", (PcNatDexJob.StartPlan?.Message ?? "") + "\n\nSelect the dumps again on the National Dex " +
                            "page, then Review and Import. The folders that still match are already selected.", RowTop);
                    right.Add(("Select dumps", () => DexHome()));
                    right.Add((W("Back"), () => ShowMain(null)));
                    break;
                case Page.NationalHelp:
                    ShowBig("National Dex", "", (dexFirst > 0 ? "Select at least one source game. Luminescent comes from the installed mod." :
                            "Select the original Luminescent folder, then at least one source game. After importing Luminescent once more in Mods, its folder is no longer needed.") + " For Switch choose the folder containing romfs. For 3DS choose a decrypted image or RomFS folder.\n\nUse Review to check your choices before importing. Let's Go adds Mega rules. Choose Legends Z-A for additional forms and Ultra Sun for Primal effects. All selections install together.\n\nRemember folders (a Lustre extension, on by default) keeps the folders of a finished import in this computer's settings only, so that a newer Lustre can update the National Dex by itself at start. Forget saved folders removes them.", RowTop);
                    right.Add((W("Back"), () => DexHome()));
                    break;
                case Page.Picking:
                    ShowBig(W("Add a mod"), "", W("Choose the mod's archive in the file picker (.zip, .7z, .rar, .tar.gz, ...): a Switch mod " +
                            "for Brilliant Diamond v1.3.0, as you downloaded it."), RowTop);
                    right.Add((W("Back"), EndPick));
                    break;
                case Page.Importing:
                    ImportingWindow();
                    if (import != null && import.WaitingForBase)
                    {
                        right.Add((W("For {0}", W("Brilliant Diamond")), () => import.AnswerBase(PcMods.Vanilla)));
                        foreach (var g in PcMods.Games) { var id = g.Id; right.Add((W("For {0}", g.Label), () => import.AnswerBase(id))); }
                    }
                    right.Add((W("Stop"), StopImport));
                    break;
                case Page.Result:
                    ResultWindow();
                    right.Add((W("OK"), () => ShowMods(2, 0)));
                    break;
                case Page.Characters:
                    CharactersWindow(x < 2 ? y : -1, right);
                    break;
                case Page.Options:
                    OptionsWindow(x < 2 ? y : -1, right);
                    break;
                case Page.Randomizer:
                    RandomizerWindow(x < 2 ? y : -1, right);
                    break;
            }
            RightButtons(right, x == 2 ? y : -1);
            // the cursor: the asked place, else the nearest line in that column, else the right column's first
            int best = -1;
            for (int i = 0; i < focus.Count; i++)
                if (focus[i].X == x && (best < 0 || Math.Abs(focus[i].Y - y) < Math.Abs(focus[best].Y - y))) best = i;
            if (best < 0) best = focus.FindIndex(f => f.X == 2);
            focusRts.Clear();
            foreach (var f in focus) focusRts.Add(f.Rt);
            cur = Math.Max(0, best);
            if (focus.Count > 0)
            {
                w.PcCursor.transform.SetParent(focus[cur].Rt, false);
                if (page == Page.Main && focus[cur].X == 2 && focus[cur].Y < games.Count && !(x == 2 && y == focus[cur].Y)) Render(2, focus[cur].Y);
            }
        }

        // ------------------------------------------------------------------ input

        void Update(float dt)
        {
            if (closing) return;
            ShowKeyguide();
            // the selection cursor (the red frame) only when a pad, keyboard or mouse drives the menu - not on touch
            var cursorGo = w.PcCursor != null ? w.PcCursor.gameObject : null;
            bool cursorShown = !PcTouchControls.TouchDriven;
            if (cursorGo != null && cursorGo.activeSelf != cursorShown) cursorGo.SetActive(cursorShown);
            if (preview != null && preview.gameObject.activeSelf && preview.texture != PcCharacterPreview.Texture)
            {
                preview.texture = PcCharacterPreview.Texture;           // (the model loaded since the page was drawn)
                preview.enabled = preview.texture != null;
            }
            if (savePick != null && savePick.Done)
            {
                var r = savePick;
                savePick = null;
                if (page == Page.Game) SavePicked(r);
            }
            if (page == Page.Picking)
            {
                if (picking != null && picking.Done) PickDone();
                else if (w.PcPush(UIManager.ButtonB)) { EndPick(); return; }
                else if (w.PcPush(UIManager.ButtonA)) focus[cur].Act?.Invoke();
                return;
            }
            if (page == Page.Importing && import != null && import.WaitingForBase)
            {
                if (!askedBase)
                {
                    // the question shows: the cursor on the game its name suggests ("Lumi ..." -> Luminescent)
                    askedBase = true;
                    // (the game whose file list the mod's own matches - else its name: "Lumi ..." -> Luminescent)
                    string t = (import.Title ?? "").ToLowerInvariant();
                    var gs = PcMods.Games;
                    int guess = 0;
                    for (int i = 0; i < gs.Count; i++)
                        if (t.Contains(gs[i].Id.Substring(0, Math.Min(4, gs[i].Id.Length))) || t.Contains(gs[i].Title.ToLowerInvariant())) guess = i + 1;
                    if (import.SuggestedBase != null)
                        guess = import.SuggestedBase == PcMods.Vanilla ? 0 : Math.Max(0, gs.FindIndex(g => g.Id == import.SuggestedBase) + 1);
                    Render(2, guess);
                    return;
                }
                int h = PcMouseHover.Index(focusRts);
                if (h >= 0 && h != cur) MoveTo(h);
                if (w.PcPush(UIManager.ButtonA)) { Se(AK.EVENTS.UI_COMMON_DECIDE); focus[cur].Act?.Invoke(); }
                else if (w.PcPush(UIManager.ButtonB)) import.Cancel();
                else if (w.PcPush(UIManager.StickLUp) || w.PcRepeat(UIManager.StickLUp)) Step(0, -1);
                else if (w.PcPush(UIManager.StickLDown) || w.PcRepeat(UIManager.StickLDown)) Step(0, 1);
                return;
            }
            if (page == Page.Importing)
            {
                PcMainThread.Pump();                // (the import's clip upgrade loads bundles on the main thread)
                if (askedBase) { askedBase = false; Render(2, 0); }
                if (dexJob != null ? dexJob.Finished : import != null && import.Finished)
                {
                    importThread?.Join();
                    // The loaded file lists can change even if the replacement keeps its mod ID.
                    if (PcMods.Loaded != null && import?.Now == PcConvert.ModImport.Phase.Done) importedAfterLoad = true;
                    if (dexJob != null)
                    {
                        // (installed, and only its sources could not be noted down: added, and why the rest failed)
                        importProblem = dexJob.Installed ? dexJob.Summary : dexJob.Problem ?? dexJob.Summary;
                        dexProblem = dexJob.Installed ? dexJob.Problem : null;
                        if (dexJob.Problem != null && !dexJob.Installed) import = null;
                        if (dexJob.Installed) PcNatDexJob.StartPlan = null;     // (the layer is current now: no start notice)
                        dexJob = null;
                    }
                    PcMods.Rescan();
                    page = Page.Result;
                    Render(2, 0);
                    return;
                }
                if (w.PcPush(UIManager.ButtonB) || w.PcPush(UIManager.ButtonA)) StopImport();
                ImportingWindow();
                return;
            }
            if (TurnPreview()) return;
            if (PreviewShown && w.PcPush(UIManager.ButtonY))
            {
                Se(AK.EVENTS.UI_COMMON_SELECT);
                PcCharacterPreview.AutoTurn = !PcCharacterPreview.AutoTurn;
                return;
            }
            int hover = PcMouseHover.Index(focusRts);
            if (hover >= 0 && hover != cur) MoveTo(hover);
            if (w.PcPush(UIManager.ButtonA)) { Se(AK.EVENTS.UI_COMMON_DECIDE); focus[cur].Act?.Invoke(); }
            else if (w.PcPush(UIManager.ButtonB)) Back();
            else if (w.PcPush(UIManager.StickLUp) || w.PcRepeat(UIManager.StickLUp)) Step(0, -1);
            else if (w.PcPush(UIManager.StickLDown) || w.PcRepeat(UIManager.StickLDown)) Step(0, 1);
            else if (w.PcPush(UIManager.StickLLeft)) Step(-1, 0);
            else if (w.PcPush(UIManager.StickLRight)) Step(1, 0);
        }

        static void Se(uint ev) { if (Audio.AudioManager.Instance != null) Audio.AudioManager.Instance.PlaySe(ev, null); }

        void MoveTo(int i)
        {
            var f = focus[i];
            if (deleteAsk >= 0 && !(f.X == 1 && f.Y == deleteAsk)) deleteAsk = -1;
            if (startAsk && !(page == Page.Game && f.X == 2 && f.Y == GStart)) startAsk = false;     // (the note stays)
            Se(AK.EVENTS.UI_COMMON_SELECT);
            Render(f.X, f.Y);
        }

        // Up / Down: the next line in the column (wrapping); Left / Right: the nearest line in the next column that has one
        void Step(int dx, int dy)
        {
            if (focus.Count == 0) return;
            var f = focus[cur];
            if (dy != 0 && f.X < 2)
            {
                // a list: the next row that has this column (scrolling the list to it). (2026-11-28: every page's list - this
                // stepped only on the Mods page, so a controller / keyboard could not move down the Options, Characters and
                // Randomizer lists)
                int n = page == Page.Mods ? Shown().Count : listRows;
                if (n > 0)
                {
                    if (deleteAsk >= 0) deleteAsk = -1;
                    Se(AK.EVENTS.UI_COMMON_SELECT);
                    Render(f.X, ((f.Y + dy) % n + n) % n);
                }
                return;
            }
            if (dy != 0 && f.X == 2 && page == Page.Main && PcTouchControls.SwipeStepping)
            {
                // a swipe on the main page: through the entries with something on the left only - each game's save card, then Mods'
                // window - wrapping (it went on past Mods to Characters, Options, Quit and showed an empty left
                // side). Those buttons are tapped; a D-pad / keyboard still steps to them.
                int n = games.Count + 1;
                int to = f.Y < n ? ((f.Y + dy) % n + n) % n : dy > 0 ? 0 : n - 1;
                Se(AK.EVENTS.UI_COMMON_SELECT);
                Render(2, to);
                return;
            }
            if (dy != 0 && f.X == 2 && rightCount > ButtonsVisible)
            {
                // the right column is longer than it shows (six games and their buttons): step through all of it, scrolling, and
                // wrap at its real ends - the shown buttons alone wrapped back to the top before reaching Options and Quit
                Se(AK.EVENTS.UI_COMMON_SELECT);
                Render(2, ((f.Y + dy) % rightCount + rightCount) % rightCount);
                return;
            }
            if (dy != 0)
            {
                var col = focus.FindAll(o => o.X == f.X);
                col.Sort((a, b) => a.Y.CompareTo(b.Y));
                if (col.Count < 2)
                {
                    // (a column that shows only part of a longer list: scroll it)
                    return;
                }
                int i = col.IndexOf(f);
                MoveTo(focus.IndexOf(col[(i + dy + col.Count) % col.Count]));
                return;
            }
            int ty = f.X == 2 && dx < 0 && page == Page.Mods && selRow >= 0 ? selRow : f.Y;     // (back to the selected row)
            for (int x = f.X + dx; x >= 0 && x <= 2; x += dx)
            {
                int best = -1;
                for (int i = 0; i < focus.Count; i++)
                    if (focus[i].X == x && (best < 0 || Math.Abs(focus[i].Y - ty) < Math.Abs(focus[best].Y - ty))) best = i;
                if (best >= 0) { MoveTo(best); return; }
            }
        }

        // a click on a game's card (main page) highlights that game (everything else: hover + A)
        bool OnClick(Vector2 point)
        {
            if (closing) return false;
            // (a press on the character preview starts turning it: no A for the lit button - TurnPreview)
            if (preview != null && preview.gameObject.activeInHierarchy && PcMouseHover.OverPoint(preview, point)) return true;
            if (page != Page.Main) return false;
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].Root.gameObject.activeInHierarchy && PcMouseHover.Over(cards[i].Root))
                {
                    Se(AK.EVENTS.UI_COMMON_DECIDE);
                    ShowGame(i < cardGame.Count ? cardGame[i] : i);
                    return true;
                }
            return false;
        }

        void Back()
        {
            switch (page)
            {
                case Page.NationalFiles: DexHome(dexSlot); break;
                case Page.NationalHelp: DexHome(); break;
                case Page.NationalStale: ShowMain(null); break;
                case Page.National: if (dexConfirm || dexKept) DexHome(); else ShowMods(); break;
                case Page.Mods: Se(AK.EVENTS.UI_COMMON_CANCEL); ShowMain(null); break;
                case Page.Game: Se(AK.EVENTS.UI_COMMON_CANCEL); savePick = null; ShowMain(games[gameAt].Id); break;
                case Page.Result: Se(AK.EVENTS.UI_COMMON_CANCEL); ShowMods(2, 0); break;
                case Page.Characters:
                    Se(AK.EVENTS.UI_COMMON_CANCEL);
                    if (charSlot >= 0 && charGroup >= 0 && PcCharacters.Packs().Count > 0) { int g = charGroup; charGroup = -1; Render(2, g); }
                    else if (charSlot >= 0) { int k = charSlot; charSlot = -1; charGroup = -1; Render(1, k); }
                    else ShowMain(null);
                    break;
                case Page.Options:
                    Se(AK.EVENTS.UI_COMMON_CANCEL);
                    if (optRow >= 0) { int k = optRow; optRow = -1; Render(1, k); }
                    else ShowMain(null);
                    break;
                case Page.Randomizer:
                    Se(AK.EVENTS.UI_COMMON_CANCEL);
                    if (rndRow >= 0) { int k = rndRow; rndRow = -1; Render(1, k); }
                    else { ShowGame(gameAt); Render(2, GRandom); }
                    break;
            }
        }

        // Delete asks once ("Sure?"), the second A deletes the mod's folder (it can be imported again from its download)
        void AskDelete(int row, PcMods.Mod m)
        {
            if (deleteAsk != row)
            {
                deleteAsk = row;
                Render(1, row);
                return;
            }
            deleteAsk = -1;
            PcMods.Delete(m);
            ShowMods(PcMods.Installed.Count > 0 ? 1 : 2, Math.Min(row, Math.Max(0, PcMods.Installed.Count - 1)));
        }

        void StartPick()
        {
            picking = PcFilePicker.PickArchive(W("Add a mod"));
            pickingSince = Time.unscaledTime;
            page = Page.Picking;
            Render(2, 0);
        }

        // Back while the picker is open closes it. Back lies where Add a mod was: the second click of a double click, or of somebody who does
        // not see a slow picker coming, is not meant for it.
        void EndPick()
        {
            if (Time.unscaledTime - pickingSince < 1.5f) return;
            picking?.Cancel();
            picking = null;
            ShowMods(2, 0);
        }

        // the picker closed: import what was chosen; no picker on this system: the newest archive (or folder) in the mods folder
        void PickDone()
        {
            var req = picking;
            picking = null;
            string path = req.Path;
            if (path == null && req.Problem != null)
            {
                path = NewestInDropFolder();
                if (path == null)
                {
                    importName = W("No mod chosen");
                    importProblem = req.Problem + " " + W("Put the mod's archive in {0} and choose Add a mod again.", DropFolder);
                    import = null;
                    page = Page.Result;
                    Render(2, 0);
                    return;
                }
            }
            if (path == null) { ShowMods(2, 0); return; }                  // (cancelled)
            StartImport(path);
        }

        static string NewestInDropFolder()
        {
            try
            {
                Directory.CreateDirectory(DropFolder);
                string best = null;
                DateTime when = DateTime.MinValue;
                foreach (var e in Directory.GetFileSystemEntries(DropFolder))
                {
                    var t = File.GetLastWriteTimeUtc(e);
                    if (Path.GetFileName(e).StartsWith(".") || t <= when || PcConvert.DataPlaces.IsMod(e)) continue;
                    best = e; when = t;
                }
                return best;
            }
            catch (Exception) { return null; }
        }

        void StartImport(string path)
        {
            {
                // the name the download had (an archive's extensions and Nexus Mods' numbers off) until the import knows the mod
                string n = Path.GetFileName(path);
                for (int i = 0; i < 3 && Path.GetExtension(n).Length is int l && l > 1 && l <= 5; i++) n = Path.GetFileNameWithoutExtension(n);
                string t = PcConvert.ModImport.NexusName(n, out string v);
                importName = string.IsNullOrEmpty(v) ? t : t + " " + v;
            }
            importProblem = dexProblem = null;
            askedBase = false;
            import = PcPrepare.ModImporter(PcMods.Vanilla, out importProblem);
            if (import == null)
            {
                page = Page.Result;
                Render(2, 0);
                return;
            }
            import.AskBase = PcMods.Games.Count > 0;
            var imp = import;
            importThread = new Thread(() => imp.Run(path)) { IsBackground = true, Name = "Lustre mod import" };
            importThread.Start();
            UnityEngine.Debug.Log("[PcStartMenu] importing " + path + " for " + import.ForBase);
            page = Page.Importing;
            Render(2, 0);
        }

        // ------------------------------------------------------------------ playing

        void Play(string id)
        {
            closing = true;
            Sequencer.update -= Update;
            Preview(null);
            CloseKeyguide();
            PcMouseHover.SetClickHandler(null, null);
            string loaded = PcMods.Loaded ?? PcMods.LayerKey(PcMods.Game);
            string want = PcMods.LayerKey(id);
            PcMods.Remember(id);
            if (!importedAfterLoad && want == loaded && !PcCharacters.Changed && !PcSaveFiles.Changed(id))          // (another outfit choice: the models may be loaded already - start again)
            {
                UnityEngine.Debug.Log("[PcStartMenu] play " + id + " (loaded: " + loaded + ")");
                if (animator != null) animator.enabled = true;      // (its close animation)
                w.PcClose(_ => startLoaded?.Invoke());
                return;
            }
            UnityEngine.Debug.Log("[PcStartMenu] play " + id + ": " + want + " instead of " + loaded + " - starting again");
            Sequencer.Start(Restart(id));
        }

        IEnumerator Restart(string id)
        {
            SmartPoint.Components.Fader.fadeMode = SmartPoint.Components.Fader.FadeMode.Color;
            SmartPoint.Components.Fader.fillColor = Color.black;
            SmartPoint.Components.Fader.FadeOut(0.3f);
            yield return new WaitForSecondsRealtime(0.4f);
            PcProgram.Relaunch(PcProgram.ArgsFor(new[] { "--mods", "--relaunched", PcSoftReset.Flag }, new[] { "--game", "--mod", "--mod-for" },
                "--game", id, "--relaunched"));
            // (only reached when the relaunch failed: play the loaded game)
            SmartPoint.Components.Fader.FadeIn(0.3f);
            if (PcSaveFiles.Changed(PcMods.Game) || PcSaveFiles.Changed(id))
            {
                // the save on disk is not the one loaded: playing (and saving) the loaded copy would undo the import / delete - the
                // menu stays, to try again or quit
                closing = false;
                keyguideShown = -1;
                PcMouseHover.SetClickHandler(w, OnClick);
                Sequencer.update += Update;
                gameNote = W("The game could not be started again. Press Start again, or quit and start the game yourself.");
                Render(2, GStart);
                yield break;
            }
            if (animator != null) animator.enabled = true;
            w.PcClose(_ => startLoaded?.Invoke());
        }
    }
}
#endif
