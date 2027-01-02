#if !SWITCH
// PC platform layer: the start menu's window and what playing means. NOT shipped code.
//
// Shown by the Title scene before its opening (Title.Initialize), so each game's own opening and logos follow the choice. It borrows the game's backup-save window (Dpr.UI.BackUpReport, prefab
// BackUpStart): the window is created through UIManager as the title screen's backup command creates it, then filled by a page of our own (PcStartScreen; the Music menu, PcMusicScreen, in the game as
// well). The backup screen itself (B + X + Up on the title screen) is unchanged.
// Playing the game this run loaded (with the same mods) continues in place; any other choice starts the player again with --game <id> (PcProgram.Relaunch), because a game's files are layered at start
// (PcMods). The choice is remembered (settings.ini game=). Shown on every player unless --game (launchers, the menu's own restart) or start_menu=0 (scripted test runs). The menu's words are in the
// game's language (PcStartMenuWords).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Dpr.UI;
using SmartPoint.AssetAssistant;
using UnityEngine;
using UnityEngine.UI;
using static PcPlatform.PcStartMenuWords;

namespace PcPlatform
{
    public sealed partial class PcStartMenu
    {
        static bool shown;

        public static bool Wanted => !Application.isEditor && (ByChoice || PcFirstRun.StartMenuPage != PcNatDexSources.Action.Nothing);
        // the player's own choice: not with --game or --last-game, not with start_menu=0 (Options, or Start by itself)
        // (--start-menu: always, until it starts the player again for the game that was chosen)
        static bool ByChoice => PcArgs.Has("--start-menu") || !PcArgs.Has("--game") && !PcArgs.Has("--last-game") && PcSettingsIni.Get("start_menu") != "0";

        // The National Dex notice before the game (PcFirstRun) shows only on starts without the menu; its "Open the start menu"
        // shows it for that run (PcFirstRun.StartMenuPage, opening on the National Dex page or Luminescent's page).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookFirstRun() => PcFirstRun.StartMenuShows = () => !Application.isEditor && ByChoice;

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

        readonly BackUpReport w;
        readonly Action startLoaded;
        RectTransform window, card;                         // (the window's own save card: filled unseen, for what it says of the loaded save)
        GameObject textFrom;                                // a text of the card's, to make others from
        Animator animator;                                  // the window's: off while a page of ours is in it
        PcStartScreen screen;

        static T Find<T>(Transform root, string name) where T : Component
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t.GetComponent<T>();
            return null;
        }

        IEnumerator Run()
        {
            card = Find<RectTransform>(w.transform, "MainWindow");
            window = (RectTransform)card.parent;
            textFrom = UnityEngine.Object.Instantiate(Find<UIText>(card, "Text_Name_DYN").gameObject, window, false);
            textFrom.SetActive(false);
            foreach (var b in w.PcButtons) b.transform.parent.gameObject.SetActive(false);
            var group = card.GetComponent<CanvasGroup>() ?? card.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            if (Playing) { yield return RunInGame(); yield break; }
            UIManager.Instance.NowLoadingClose();                   // (the start-up's loading picture: the menu is what shows now)
            ReadLoaded();
            screen = new PcStartScreen(w, ScreenText, this);
            var asked = PcFirstRun.StartMenuPage;                   // (the notice before the game: "Open the start menu")
            var plan = PcNatDexJob.StartPlan;
            if (asked == PcNatDexSources.Action.Ask && plan != null) screen.ShowDex(plan.Paths);        // (its message was just read: straight to the dumps)
            else screen.UpdatesAtStart(asked == PcNatDexSources.Action.Notice);
            screen.Build(window);
            yield return w.PcOpOpenAsMenu((UIWindowID)(-2));
            animator = w.GetComponentInChildren<Animator>(true);    // (the open animation has played; it would hold the card at its pose)
            if (animator != null) animator.enabled = false;
            group.alpha = 0f;
            screen.Listen();
            UnityEngine.Debug.Log("[PcStartMenu] up: " + PcMods.Playable.Count + " game mods, " + PcMods.Installed.Count + " mods installed, loaded " + PcMods.Game);
        }

        // a text for a page of ours: the card's font
        UIText ScreenText(Transform parent)
        {
            var go = UnityEngine.Object.Instantiate(textFrom, parent, false);
            go.name = "Text";
            go.SetActive(true);
            var t = go.GetComponent<UIText>();
            t.useMessage = false;
            t.text = "";
            return t;
        }

        // a folder as the player finds it: on a phone as its Files app names it (never ~/...: the game's font draws ~ as a dash)
        internal static string ShortPath(string path)
        {
            if (PcTarget.Phone && path.StartsWith(PcPaths.UserDir, StringComparison.Ordinal))
                return (Application.platform == RuntimePlatform.Android ? "Android/data/" + Application.identifier + "/files" : "Lustre") + path.Substring(PcPaths.UserDir.Length);
            return path;
        }

        // ------------------------------------------------------------------ the saves

        // the loaded game's save as the backup screen shows it: where it is, the Pokedex, the party's pictures
        (string place, string name, string dex, string time)? report;
        readonly List<Sprite> party = new List<Sprite>();

        void ReadLoaded()
        {
            if (!LoadedSave(PcMods.Game)) return;
            try
            {
                w.PcShowReport();                                   // (the save in use - the backup is only read by the backup command)
                string Says(string name) { var t = Find<UIText>(card, name); return t == null || !t.gameObject.activeInHierarchy ? null : t.text; }
                report = (Says("Text_Place_DYN"), Says("Text_Name_DYN"), Says("Text_Dex_DYN"), Says("Text_PlayTime_DYN"));
            }
            catch (Exception e)
            {
                // (a save the card cannot show must not keep the start menu from opening: what the file says is shown)
                originalFailed = true;
                UnityEngine.Debug.LogWarning("[PcStartMenu] the loaded save's card failed, showing what the file says: " + e.GetType().Name + ": " + e.Message);
            }
        }

        internal (string place, string name, string dex, string time)? LoadedCard(string gameId) => report != null && LoadedSave(gameId) ? report : null;

        /// <summary>The loaded save's party, its pictures (null: not loaded yet); another game's: none.</summary>
        internal List<Sprite> LoadedParty(string gameId)
        {
            party.Clear();
            if (report == null || !LoadedSave(gameId)) return party;
            var icons = Find<Transform>(card, "Pokemon_IMG");
            if (icons == null) return party;
            foreach (var icon in icons.GetComponentsInChildren<PokemonIcon>(true))
            {
                if (!icon.gameObject.activeSelf) continue;
                Sprite s = null;
                foreach (var i in icon.GetComponentsInChildren<Image>()) if (i.enabled && i.sprite != null && (s == null || i.sprite.rect.width > s.rect.width)) s = i.sprite;
                party.Add(s);
            }
            return party;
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

        internal static (string name, int badges, int hours, int minutes)? CardInfo(string file)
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

        // ------------------------------------------------------------------ playing

        internal void Play(string id, bool importedAfterLoad)
        {
            string loaded = PcMods.Loaded ?? PcMods.LayerKey(PcMods.Game);
            string want = PcMods.LayerKey(id);
            PcMods.Remember(id);
            if (Application.platform == RuntimePlatform.IPhonePlayer && (importedAfterLoad || want != loaded || PcCharacters.Changed || PcSaveFiles.Changed(id))) { screen.OpenAgain(); return; }
            screen.Close();
            if (!importedAfterLoad && want == loaded && !PcCharacters.Changed && !PcSaveFiles.Changed(id))          // (another outfit choice: the models may be loaded already - start again)
            {
                UnityEngine.Debug.Log("[PcStartMenu] play " + id + " (loaded: " + loaded + ")");
                Leave();
                return;
            }
            UnityEngine.Debug.Log("[PcStartMenu] play " + id + ": " + want + " instead of " + loaded + " - starting again");
            Sequencer.Start(Restart(id));
        }

        void Leave()
        {
            if (animator != null) animator.enabled = true;          // (its close animation)
            w.PcClose(_ => startLoaded?.Invoke());
        }

        IEnumerator Restart(string id)
        {
            SmartPoint.Components.Fader.fadeMode = SmartPoint.Components.Fader.FadeMode.Color;
            SmartPoint.Components.Fader.fillColor = Color.black;
            SmartPoint.Components.Fader.FadeOut(0.3f);
            yield return new WaitForSecondsRealtime(0.4f);
            PcProgram.Relaunch(PcProgram.ArgsFor(new[] { "--mods", "--start-menu", "--last-game", "--relaunched", PcSoftReset.Flag }, new[] { "--game", "--mod", "--mod-for" },
                "--game", id, "--relaunched"));
            // (only reached when the relaunch failed: play the loaded game)
            SmartPoint.Components.Fader.FadeIn(0.3f);
            if (PcSaveFiles.Changed(PcMods.Game) || PcSaveFiles.Changed(id))
            {
                // the save on disk is not the one loaded: playing (and saving) the loaded copy would undo the import / delete - the
                // menu stays, to try again or quit
                screen.CouldNotStart();
                screen.Listen();
                yield break;
            }
            Leave();
        }
    }
}
#endif
