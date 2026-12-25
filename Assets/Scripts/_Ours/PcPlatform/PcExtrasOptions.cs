#if !SWITCH
// PC platform layer: the game's options (PcGameOptions - Luminescent's extras for the unmodded game, the Nuzlocke rules) as rows
// of the game's own Options window, on their own page (PcOptionsPages: Extras).
//
// The switches are in the start menu's Options page AND in the game's settings. The rows are the options of
// the game being played (a game with Luminescent's code: the Nuzlocke rules only); they apply with the window's "save these
// settings?" yes, like the shipped rows, and take effect as the game goes on. A Nuzlocke rule is greyed out while Nuzlocke is off.
// Also the Game page's Start menu row (the start menu's "Start automatically" is turned off here): Shown / Skipped = settings.ini start_menu=1 / 0 (skipped: the game played last starts at once).
using System.Collections.Generic;
using System.Linq;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcExtrasOptions
    {
        // ConfigID FirstRow + the option's index in PcGameOptions.Defs: the last range, with room to grow. (It was 120: with more than 40
        // options the rows had the quality of life rows' numbers, 160 on, and the image effects', 170 on - a switch changed another
        // option than its own, and stood on another page.)
        public const int FirstRow = 500;
        public const ConfigID StartMenuRow = (ConfigID)115;                 // the Game page's Start menu row (PcOptionsPages)
        const string StartRowName = "PcStartMenuRow";
        static SettingMenuItem startItem;
        static int startChosen;

        // 0 Shown, 1 Skipped
        static int StartIndex => PcSettingsIni.Get("start_menu") == "0" ? 1 : 0;

        static readonly List<(PcGameOptions.Def def, SettingMenuItem item)> rows = new List<(PcGameOptions.Def, SettingMenuItem)>();
        static readonly Dictionary<string, int> chosen = new Dictionary<string, int>();
        static string game;

        static string RowName(int i) => "PcExtra_" + i;

        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);

        public static bool Owns(ConfigID id) => id == StartMenuRow || ((int)id >= FirstRow && (int)id < FirstRow + PcGameOptions.Defs.Length);

        public static void MoveRowsToEnd(Transform content)
        {
            var st = content.Find(StartRowName);
            if (st != null)
                st.SetAsLastSibling();
            for (int i = 0; i < PcGameOptions.Defs.Length; i++)
            {
                var t = content.Find(RowName(i));
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // after the other PC rows (list position insertAt): one row per option of the game played; returns how many
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            game = PcMods.Game;
            rows.Clear();
            chosen.Clear();
            for (int i = 0; i < PcGameOptions.Defs.Length; i++)
            {
                var t = content.Find(RowName(i));
                if (t != null)
                    t.gameObject.SetActive(false);
            }
            // the Start menu row (on the Game page)
            var old = content.Find(StartRowName);
            if (old != null)
                old.gameObject.SetActive(false);
            startItem = PcDisplayOptions.Row(content, StartRowName, cursor);
            if (startItem != null)
            {
                startChosen = StartIndex;
                startItem.SetupPc(StartMenuRow, PcStartMenuWords.W("Start menu"), new[] { PcStartMenuWords.W("Shown"), PcStartMenuWords.W("Skipped") },
                    startChosen, onValueChanged);
                startItem.gameObject.SetActive(true);
                startItem.transform.SetSiblingIndex(insertAt);
                activeItems.Insert(insertAt, startItem);
                insertAt++;
            }
            var shown = PcGameOptions.Applicable(game);
            int n = 0;
            for (int i = 0; i < PcGameOptions.Defs.Length; i++)
            {
                var d = PcGameOptions.Defs[i];
                if (!shown.Contains(d))
                    continue;
                var item = PcDisplayOptions.Row(content, RowName(i), cursor);
                if (item == null)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] extras options: no row to clone");
                    break;
                }
                int index = PcGameOptions.Index(game, d.Key);
                chosen[d.Key] = index;
                item.SetupPc((ConfigID)(FirstRow + i), PcStartMenuWords.W(d.Label), d.Values.Select(v => PcStartMenuWords.W(v.label)).ToArray(),
                    index, onValueChanged);
                item.gameObject.SetActive(true);
                item.transform.SetSiblingIndex(insertAt + n);
                activeItems.Insert(insertAt + n, item);
                rows.Add((d, item));
                n++;
            }
            UpdateLocks();
            return n;
        }

        // a long title ("Only Double Battles") or value on one line, smaller, instead of two that run into the
        // next row (every PC row: SettingMenuItem.SetupPc)
        public static void OneLine(SettingMenuItem item)
        {
            foreach (var text in item.GetComponentsInChildren<UIText>(true))
                OneLine(text);
        }

        static readonly System.Reflection.FieldInfo SizeId = typeof(UIText).GetField("_sizeId",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        static void OneLine(UIText text)
        {
            // (the size the game gives this text in its language: UIText.Start sets it, after this - the size it has before then as the
            // largest made every such text smaller than its neighbours)
            var font = FontManager.Instance != null ? FontManager.Instance.GetFontAssetInfo() : null;
            float size = font != null && SizeId != null ? font.GetAbsFontSizeBySizeID((MessageEnumData.UIFontSizeID)SizeId.GetValue(text))
                : text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
            text.fontSizeMax = size;
            text.fontSizeMin = size * 0.55f;
            text.enableAutoSizing = true;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        }

        // a Nuzlocke rule greyed out while Nuzlocke is off; a Match option greyed out while hosting or joined (SessionLocked)
        static void UpdateLocks()
        {
            foreach (var (d, item) in rows)
            {
                bool locked = SessionLocked(d);
                if (d.ShownWith != null)
                {
                    var on = PcGameOptions.Find(d.ShownWith);
                    locked |= on != null && chosen.TryGetValue(d.ShownWith, out int i) && on.Values[i].value == "0";
                }
                item.SetPcLocked(locked);
            }
        }

        // a Match option keeps the session's value while hosting or joined (the code using it reads that value,
        // PcGameOptions.EffectiveIndex): changed then, the two sides would disagree
        static bool SessionLocked(PcGameOptions.Def d) => PcGameOptions.SessionLocked(d);

        /// <summary>The open window's row of a game option, or null (tests).</summary>
        public static SettingMenuItem RowOf(string key)
        {
            foreach (var (d, item) in rows)
                if (d.Key == key) return item;
            return null;
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item))
                return false;
            if (item.configId == StartMenuRow)
            {
                startChosen = item.selectIndex;
                return true;
            }
            var d = PcGameOptions.Defs[(int)item.configId - FirstRow];
            chosen[d.Key] = item.selectIndex;
            UpdateLocks();
            return true;
        }

        public static bool Pending => (startItem != null && startChosen != StartIndex)
            || (game != null && rows.Any(r => chosen[r.def.Key] != PcGameOptions.Index(game, r.def.Key)));

        // the shipped "save these settings?" yes
        public static void Accept()
        {
            if (startItem != null && startChosen != StartIndex)
            {
                PcSettingsIni.Set("# the start menu: 1 shown at every start, 0 skipped (the game played last starts at once; the game's Options, Game page, Start menu)",
                    "start_menu=" + (startChosen == 1 ? "0" : "1"));
                UnityEngine.Debug.Log("[PcPlatform] start menu " + (startChosen == 1 ? "skipped" : "shown") + " from now on");
            }
            if (game == null)
                return;
            foreach (var (d, item) in rows)
                if (chosen[d.Key] != PcGameOptions.Index(game, d.Key) && !SessionLocked(d))     // (a session that began with the window open)
                {
                    PcGameOptions.Set(game, d.Key, chosen[d.Key]);
                    // an action (Add money) stores nothing: its row goes back to "-", so a second yes does not do it again
                    int now = PcGameOptions.Index(game, d.Key);
                    if (chosen[d.Key] != now)
                    {
                        chosen[d.Key] = now;
                        if (item != null)
                            item.SetSelectIndex(now, true, false);
                    }
                }
        }

        // the shipped Y reset: every option back to its default
        public static void ResetToDefault()
        {
            if (startItem != null)
            {
                startChosen = 0;
                startItem.SetSelectIndex(0, true, false);
            }
            foreach (var (d, item) in rows)
            {
                if (SessionLocked(d))
                    continue;                   // (the session's rule stays)
                chosen[d.Key] = d.Default;
                item.SetSelectIndex(d.Default, true, false);
            }
            UpdateLocks();
        }

        // the description under the list: what the option does (in English), else its group
        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            if (item.configId == StartMenuRow)
            {
                bool en = PcDisplayOptions.LangCode() == "en";
                return PcDisplayOptions.TextModel(item, optionFile,
                    en ? "Shown: choose the game and its mods first." : PcStartMenuWords.W("Start menu"),
                    en ? "Skipped: the game played last starts at once." : "");
            }
            var d = PcGameOptions.Defs[(int)item.configId - FirstRow];
            if (SessionLocked(d))
                return PcDisplayOptions.TextModel(item, optionFile, PcStartMenuWords.W("Locked while hosting or joined."),
                    PcStartMenuWords.W("The session keeps the value it started with."));
            return PcDisplayOptions.HelpModel(item, optionFile,
                PcDisplayOptions.LangCode() == "en" && d.Help != null ? d.Help : PcStartMenuWords.W(d.Group));
        }
    }
}
#endif
