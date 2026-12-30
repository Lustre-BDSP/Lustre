#if !SWITCH
// PC platform layer: Options rows and pages for fast-forward and the key / button bindings.
// Backported from uDPRE (PcControlsOptions of its 0.5.15 player), reproduced as read from that build; its
// two LAN rows (World Pop-ups / World Log) are left out - this tree has no LAN play yet.
//
// Rows after the display rows: Fast-Forward Speed (2x .. 8x), Fast-Forward Key (Hold / Toggle), Button Layout (Switch Positions /
// Xbox Labels [/ Custom]), Keyboard Keys and Controller Buttons (Default / Custom; A opens a page). A page lists one row per action:
// A = bind (press the key / button; Esc or 5 s cancels), X = clear, Left / Right = key 1 or 2, Y = all to default, B = back. A key
// or button taken from another action swaps with it; A, B, X, Y, + and the d-pad keep a binding. Everything applies with the
// window's "save these settings?" yes, like the shipped rows.
using System;
using System.Collections.Generic;
using System.Linq;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcControlsOptions
    {
        public const ConfigID SpeedRow = (ConfigID)104;
        public const ConfigID KeyModeRow = (ConfigID)105;
        public const ConfigID LayoutRow = (ConfigID)106;
        public const ConfigID KeyboardRow = (ConfigID)107;
        public const ConfigID PadRow = (ConfigID)108;
        public const ConfigID QuitRow = (ConfigID)114;          // on the Game page (PcOptionsPages): quit from a controller (109 = HdrRow, 110-113 upscaling)
        const int KeyRowBase = 200;
        const int PadRowBase = 300;

        static readonly string[] MainRowNames = { "PcFastForwardSpeed", "PcFastForwardKey", "PcButtonLayout", "PcKeyboardKeys", "PcControllerButtons" };
        const string QuitRowName = "PcQuitGame";
        static SettingMenuItem quitItem;
        // quitting from a controller (uDPRE issue #10): A arms (the description warns), A again quits; never on iOS
        // (moved to the X menu, an item of its own - PcXMenuQuit)
        static bool QuitOffered => false;
        // the page rows, top to bottom (uDPRE KeyPage / PadPage)
        static readonly PcAction[] KeyPage =
        {
            PcAction.FastForward, PcAction.A, PcAction.B, PcAction.X, PcAction.Y, PcAction.L, PcAction.R, PcAction.ZL, PcAction.ZR,
            PcAction.Plus, PcAction.Minus, PcAction.DpadUp, PcAction.DpadDown, PcAction.DpadLeft, PcAction.DpadRight,
            PcAction.LStickUp, PcAction.LStickDown, PcAction.LStickLeft, PcAction.LStickRight,
            PcAction.RStickUp, PcAction.RStickDown, PcAction.RStickLeft, PcAction.RStickRight, PcAction.LStickPress, PcAction.RStickPress,
        };
        static readonly PcAction[] PadPage = KeyPage.Where(PcBindings.OnPad).ToArray();

        enum Page { Main = 0, Keys = 1, Pad = 2 }

        // sound effects (Wwise event IDs, as uDPRE plays them)
        const uint SeBack = 0xa4eb827e, SeDone = 0x4491b890, SeError = 0x707237c4, SeClear = 0xb7533038, SeOpen = 0x5d95f820;

        static PcBindingTable pending;
        static int keyModeIndex;
        static int[] speeds;                                                // offered now (on a phone only those the frame rate has room for)
        static int speedWanted;
        static SettingMenuItem speedItem, keyModeItem, layoutItem, keyboardItem, padItem;
        static readonly List<SettingMenuItem> keyRows = new List<SettingMenuItem>();
        static readonly List<SettingMenuItem> padRows = new List<SettingMenuItem>();
        static List<SettingMenuItem> mainRows;
        static int mainSelect, mainScroll;
        static Page page;
        // a key / button page is open (the options pages - PcOptionsPages - do not switch then)
        public static bool OnPage { get { return page != Page.Main; } }
        // a row whose A does something here (opens the keys / buttons page, or waits for a key to bind): a click on it is an A
        public static bool TakesA(SettingMenuItem item)
        {
            if (item == null || pending == null)
                return false;
            return page == Page.Main ? item == keyboardItem || item == padItem || (item == quitItem && quitItem != null) : IsKeyRow(item) || IsPadRow(item);
        }
        static bool layoutDirty;
        static string notice1, notice2;
        static SettingMenuItem noticeItem;
        static Transform content, cursor;
        static UnityAction<SettingMenuItem> onChanged;

        public static bool Owns(SettingMenuItem item)
        {
            if (item == null)
                return false;
            int id = (int)item.configId;
            return (id >= (int)SpeedRow && id <= (int)PadRow) || id == (int)QuitRow || IsKeyRow(item) || IsPadRow(item);
        }

        static bool IsKeyRow(SettingMenuItem item) { int id = (int)item.configId; return id >= KeyRowBase && id < KeyRowBase + PcBindingTable.Actions; }
        static bool IsPadRow(SettingMenuItem item) { int id = (int)item.configId; return id >= PadRowBase && id < PadRowBase + PcBindingTable.Actions; }
        static PcAction ActionOf(SettingMenuItem item) { return (PcAction)((int)item.configId - (IsPadRow(item) ? PadRowBase : KeyRowBase)); }

        static IEnumerable<string> PageRowNames()
        {
            return KeyPage.Select(a => "PcKey" + a).Concat(PadPage.Select(a => "PcPad" + a));
        }

        // Before the shipped loop: rows of an earlier opening go back to the end of the list (and pages are hidden).
        public static void MoveRowsToEnd(Transform content)
        {
            foreach (string name in MainRowNames.Concat(new[] { QuitRowName }).Concat(PageRowNames()))
            {
                var t = content.Find(name);
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // After the display rows (at list position insertAt): the five rows.
        public static void Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            PcControlsOptions.content = content;
            PcControlsOptions.cursor = cursor;
            onChanged = onValueChanged;
            pending = PcBindings.Live.Clone();
            page = Page.Main;
            mainRows = null;
            layoutDirty = false;
            ClearNotice();
            keyRows.Clear();
            padRows.Clear();
            foreach (string name in PageRowNames())
            {
                var t = content.Find(name);
                if (t != null)
                    t.gameObject.SetActive(false);
            }
            speedWanted = PcGameSpeed.Speed;
            speeds = PcGameSpeed.SpeedsAt(PcDisplayOptions.RateWanted);
            keyModeIndex = PcGameSpeed.ToggleMode ? 1 : 0;

            speedItem = PcDisplayOptions.Row(content, MainRowNames[0], cursor);
            keyModeItem = PcDisplayOptions.Row(content, MainRowNames[1], cursor);
            layoutItem = PcDisplayOptions.Row(content, MainRowNames[2], cursor);
            keyboardItem = PcDisplayOptions.Row(content, MainRowNames[3], cursor);
            padItem = PcDisplayOptions.Row(content, MainRowNames[4], cursor);
            quitItem = QuitOffered ? PcDisplayOptions.Row(content, QuitRowName, cursor) : null;
            var rows = new List<SettingMenuItem> { speedItem, keyModeItem, layoutItem, keyboardItem, padItem };
            if (rows.Any(r => r == null))
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] controls options: no row to clone");
                return;
            }
            speedItem.SetupPc(SpeedRow, S(0), SpeedValues(), SpeedIndex, onValueChanged);
            keyModeItem.SetupPc(KeyModeRow, S(1), new[] { S(5), S(6) }, keyModeIndex, onValueChanged);
            layoutItem.SetupPc(LayoutRow, S(2), LayoutValues(), PcBindings.Layout(pending), onValueChanged);
            keyboardItem.SetupPc(KeyboardRow, S(3), new[] { KeysStatus() }, 0, onValueChanged);
            padItem.SetupPc(PadRow, S(4), new[] { PadStatus() }, 0, onValueChanged);
            if (quitItem != null)
            {
                quitItem.SetupPc(QuitRow, S(57), new[] { S(58) }, 0, onValueChanged);
                rows.Add(quitItem);
            }
            for (int i = 0; i < rows.Count; i++)
                rows[i].transform.SetSiblingIndex(insertAt + i);
            activeItems.InsertRange(insertAt, rows);
        }

        // ---- the window's input (SettingWindow.OnUpdate, before its own buttons): true = handled this frame -------
        public static bool Update(SettingWindow window, SettingMenuItem selected, bool a, bool b, bool x, bool y)
        {
            if (pending == null)
                return false;
            if (layoutDirty)
            {
                layoutDirty = false;
                RefreshMainRows();
            }
            if (PcBindings.Capturing)
            {
                if (PcBindings.TakeResult(out KeyCode key, out PadControl pad))
                    Captured(window, selected, key, pad);
                return true;
            }
            if (selected == null)
                return false;
            if (page == Page.Main)
            {
                if (noticeItem == quitItem && quitItem != null && selected != quitItem)
                    ClearNotice();                                     // (moved off the armed quit row: armed no more)
                if (a && selected == quitItem && quitItem != null)
                {
                    if (noticeItem == quitItem)
                    {
                        UnityEngine.Debug.Log("[PcPlatform] options: Quit Game");
                        Application.Quit();                            // (PcExitGuard holds it while a save is being written)
                    }
                    else
                    {
                        Se(AK.EVENTS.UI_COMMON_SELECT);
                        SetNotice(quitItem, S(59), S(60));
                        window.PcRefreshDescription();
                    }
                    return true;
                }
                if (!a || (selected != keyboardItem && selected != padItem))
                    return false;
                OpenPage(window, selected == keyboardItem ? Page.Keys : Page.Pad);
                return true;
            }
            if (!IsKeyRow(selected) && !IsPadRow(selected))
                return false;
            PcAction action = ActionOf(selected);
            if (b)
            {
                ClosePage(window);
                return true;
            }
            if (a)
            {
                ClearNotice();
                PcBindings.BeginCapture(page == Page.Pad ? PcBindings.CaptureDevice.Pad : PcBindings.CaptureDevice.Keyboard);
                Se(SeOpen);
                window.PcRefreshDescription();
                return true;
            }
            if (x)
            {
                bool cleared = page == Page.Pad ? PcBindings.ClearPad(pending, action) : PcBindings.ClearKey(pending, action, selected.selectIndex);
                if (cleared)
                {
                    ClearNotice();
                    Se(SeClear);
                }
                else
                {
                    SetNotice(selected, F(page == Page.Pad ? 29 : 28, (int)action), S(30));
                    Se(SeError);
                }
                RefreshPageRows();
                window.PcRefreshDescription();
                return true;
            }
            if (y)
            {
                if (page == Page.Pad)
                    pending.DefaultPad();
                else
                    pending.DefaultKeys();
                ClearNotice();
                Se(SeDone);
                RefreshPageRows();
                window.PcRefreshDescription();
                return true;
            }
            return false;
        }

        // A key / button was pressed (or the capture was canceled) for the selected page row.
        static void Captured(SettingWindow window, SettingMenuItem item, KeyCode key, PadControl pad)
        {
            if (item == null || (!IsKeyRow(item) && !IsPadRow(item)))
                return;
            PcAction action = ActionOf(item);
            bool isPad = IsPadRow(item);
            if (key == KeyCode.None && pad == PadControl.None)
            {
                Se(SeBack);
            }
            else
            {
                PcAction? owner = isPad ? PadOwner(pad) : KeyOwner(key);
                bool ok = isPad ? PcBindings.AssignPad(pending, action, pad, true, out PcAction conflict)
                                : PcBindings.AssignKey(pending, action, item.selectIndex, key, out conflict);
                if (!ok)
                {
                    SetNotice(item, F(isPad ? 29 : 28, (int)conflict), S(30));
                    Se(SeError);
                }
                else
                {
                    if (owner.HasValue && owner.Value != action)
                        SetNotice(item, F(31, (int)owner.Value), null);
                    else
                        ClearNotice();
                    Se(SeDone);
                }
            }
            RefreshPageRows();
            window.PcRefreshDescription();
        }

        static PcAction? KeyOwner(KeyCode k)
        {
            for (int a = 0; a < PcBindingTable.Actions; a++)
                if (pending.keys[a, 0] == k || pending.keys[a, 1] == k)
                    return (PcAction)a;
            return null;
        }

        static PcAction? PadOwner(PadControl c)
        {
            for (int a = 0; a < PcBindingTable.Actions; a++)
                if (pending.pad[a] == c)
                    return (PcAction)a;
            return null;
        }

        // The page replaces the window's rows (rows cloned once per window, kept hidden at the end of the list).
        static void OpenPage(SettingWindow window, Page p)
        {
            List<SettingMenuItem> rows = p == Page.Pad ? padRows : keyRows;
            if (rows.Count == 0)
            {
                foreach (PcAction a in p == Page.Pad ? PadPage : KeyPage)
                {
                    var item = PcDisplayOptions.Row(content, (p == Page.Pad ? "PcPad" : "PcKey") + a, cursor);
                    if (item == null)
                    {
                        UnityEngine.Debug.LogWarning("[PcPlatform] controls options: no row to clone for the page");
                        rows.Clear();
                        return;
                    }
                    item.SetupPc((ConfigID)((p == Page.Pad ? PadRowBase : KeyRowBase) + (int)a), ActionName(a), RowValues(a, p == Page.Pad), 0, onChanged);
                    item.gameObject.SetActive(false);
                    rows.Add(item);
                }
            }
            mainRows = window.PcActiveItems;
            mainSelect = window.PcSelectIndex;
            mainScroll = window.PcScrollIndex;
            page = p;
            ClearNotice();
            RefreshPageRows();
            Se(SeOpen);
            window.PcShowRows(rows, 0, 0);
        }

        static void ClosePage(SettingWindow window)
        {
            page = Page.Main;
            ClearNotice();
            RefreshMainRows();
            Se(SeBack);
            window.PcShowRows(mainRows, mainSelect, mainScroll);
        }

        // ---- row values ------------------------------------------------------------------------------------------------------

        // the value shown: the speed wanted, or the fastest there is room for
        static int SpeedIndex { get { return Math.Max(0, Array.FindLastIndex(speeds, s => s <= speedWanted)); } }
        static string[] SpeedValues() { return speeds.Length > 0 ? speeds.Select(s => s + "x").ToArray() : new[] { S(62) }; }

        /// <summary>What to say where fast-forward has no room at the frame rate chosen in the window; null: it has.</summary>
        public static string NeedsRate => speeds != null && speeds.Length == 0 ? S(63) : null;

        /// <summary>Another frame rate was chosen in the window: on a phone it decides which speeds there are.</summary>
        public static void RateChanged()
        {
            if (!PcTarget.Phone || speedItem == null || speeds == null)
                return;
            speeds = PcGameSpeed.SpeedsAt(PcDisplayOptions.RateWanted);
            speedItem.SetPcValues(SpeedValues(), SpeedIndex);
        }

        static string[] LayoutValues()
        {
            var v = new List<string> { S(7), S(8) };
            if (PcBindings.Layout(pending) == 2)
                v.Add(S(9));
            return v.ToArray();
        }

        static string KeysStatus() { return pending.SameKeys(PcBindings.Defaults()) ? S(10) : S(9); }
        static string PadStatus() { return pending.SamePad(PcBindings.Defaults()) ? S(10) : S(9); }

        // A key row's two values select slot 1 or 2 ("[Z] / X", "Z / [X]"); a pad row has its one control.
        static string[] RowValues(PcAction a, bool pad)
        {
            if (pad)
                return new[] { PcBindings.PadName(pending.pad[(int)a]) };
            string k1 = PcBindings.KeyName(pending.keys[(int)a, 0]), k2 = PcBindings.KeyName(pending.keys[(int)a, 1]);
            return new[] { "[" + k1 + "] / " + k2, k1 + " / [" + k2 + "]" };
        }

        static void RefreshMainRows()
        {
            if (layoutItem == null)
                return;
            layoutItem.SetPcValues(LayoutValues(), PcBindings.Layout(pending));
            keyboardItem.SetPcValues(new[] { KeysStatus() }, 0);
            padItem.SetPcValues(new[] { PadStatus() }, 0);
        }

        static void RefreshPageRows()
        {
            foreach (var item in page == Page.Pad ? padRows : keyRows)
                item.SetPcValues(RowValues(ActionOf(item), page == Page.Pad), item.selectIndex);
        }

        // ---- the shipped window's calls (through PcDisplayOptions) -----------------------------------------------------------

        // SettingWindow.OnMenuItemValueChaged: true = one of these rows (CONFIG untouched)
        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item))
                return false;
            if (item.configId == SpeedRow)
            {
                if (speeds.Length > 0)
                    speedWanted = speeds[item.selectIndex];
            }
            else if (item.configId == KeyModeRow)
                keyModeIndex = item.selectIndex;
            else if (item.configId == LayoutRow && pending != null && item.selectIndex < 2 && PcBindings.Layout(pending) != item.selectIndex)
            {
                PcBindings.SetLayout(pending, item.selectIndex);
                layoutDirty = true;
            }
            if (item == noticeItem)
                ClearNotice();
            return true;
        }

        public static bool Pending
        {
            get
            {
                if (pending == null || speedItem == null)
                    return false;
                return speedWanted != PcGameSpeed.Speed || (keyModeIndex == 1) != PcGameSpeed.ToggleMode
                    || !pending.SameKeys(PcBindings.Live) || !pending.SamePad(PcBindings.Live);
            }
        }

        public static void Accept()
        {
            if (pending == null || speedItem == null)
                return;
            if (speedWanted != PcGameSpeed.Speed)
                PcGameSpeed.SetSpeed(speedWanted, true);
            if ((keyModeIndex == 1) != PcGameSpeed.ToggleMode)
                PcGameSpeed.SetToggleMode(keyModeIndex == 1, true);
            if (resetFrame != Time.frameCount)
                PcBindings.Apply(pending, true);
        }

        // the frame of the main page's Y reset: the Display page applies its reset at once (PcDisplay.ResetToDefault -> Accept),
        // which must not save binding edits the player has not said yes to - they stay staged for the save prompt
        static int resetFrame = -1;

        // the shipped Y reset (main rows): the fast-forward rows back to 4x / Toggle, applied at once; bindings keep (their pages
        // have their own Y)
        public static void ResetToDefault()
        {
            if (speedItem == null || keyModeItem == null)
                return;
            resetFrame = Time.frameCount;
            speedWanted = PcGameSpeed.DefaultSpeed;
            keyModeIndex = 1;
            speedItem.SetSelectIndex(SpeedIndex, true, false);
            keyModeItem.SetSelectIndex(keyModeIndex, true, false);
            if (speedWanted != PcGameSpeed.Speed)
                PcGameSpeed.SetSpeed(speedWanted, true);
            if (!PcGameSpeed.ToggleMode)
                PcGameSpeed.SetToggleMode(true, true);
        }

        // The two description lines under the list.
        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            string l1, l2;
            if (item.configId == SpeedRow)
            {
                l1 = S(11);
                l2 = !PcTarget.Phone ? S(12) : NeedsRate ?? Fill(64, speeds[speeds.Length - 1]);
            }
            else if (item.configId == KeyModeRow) { l1 = S(13); l2 = S(14); }
            else if (item.configId == LayoutRow) { l1 = S(15); l2 = S(16); }
            else if (item.configId == KeyboardRow) { l1 = S(17); l2 = S(18); }
            else if (item.configId == PadRow) { l1 = S(19); l2 = S(18); }
            else if (item.configId == QuitRow)
            {
                bool armed = notice1 != null && noticeItem == item;
                l1 = armed ? notice1 : S(61);
                l2 = S(60);
            }
            else
            {
                bool pad = IsPadRow(item);
                if (PcBindings.Listening)
                {
                    l1 = F(pad ? 26 : 24, (int)ActionOf(item));
                    l2 = S(pad ? 27 : 25);
                }
                else if (notice1 != null && noticeItem == item)
                {
                    l1 = notice1;
                    l2 = notice2 ?? "";
                }
                else
                {
                    l1 = S(pad ? 22 : 20);
                    l2 = S(pad ? 23 : 21);
                }
            }
            return PcDisplayOptions.TextModel(item, optionFile, l1, l2);
        }

        static void SetNotice(SettingMenuItem item, string line1, string line2)
        {
            noticeItem = item;
            notice1 = line1;
            notice2 = line2;
        }

        static void ClearNotice()
        {
            noticeItem = null;
            notice1 = notice2 = null;
        }

        static void Se(uint id)
        {
            if (Audio.AudioManager.Instance != null)
                Audio.AudioManager.Instance.PlaySe(id, null);
        }

        // ---- texts -----------------------------------------------------------------------------------------------------------

        static string Raw(string lang, int i) { return table.TryGetValue(lang, out string[] t) && i < t.Length ? t[i] : table["en"][i]; }

        static string S(int i)
        {
            string lang = PcDisplayOptions.LangCode();
            return lang == "en" ? Raw("en", i) : PcDisplayOptions.Drawable(Raw(lang, i), Raw("en", i));
        }

        // a text with an action name in it
        static string F(int i, int action)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = string.Format(Raw("en", i), Raw("en", action + 32));
            return lang == "en" ? en : PcDisplayOptions.Drawable(string.Format(Raw(lang, i), Raw(lang, action + 32)), en);
        }

        // a text with a number in it
        static string Fill(int i, int number) { return string.Format(S(i), number); }

        static string ActionName(PcAction a) { return S((int)a + 32); }

        // Per language: 0-31 the rows / values / descriptions / notices, 32-56 the action names (PcAction order), then what the lines say.
        // As in uDPRE 0.5.15 (PcControlsOptions).
        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] {
                "Fast-Forward Speed", "Fast-Forward Key", "Button Layout",
                "Keyboard Keys", "Controller Buttons", "Hold",
                "Toggle", "Switch Positions", "Xbox Labels",
                "Custom", "Default", "How fast the game runs in fast-forward.",
                "Contests, Poffins and movies keep their speed.", "Hold: fast-forward while the key is held down.", "Toggle: press once to start, again to stop.",
                "Switch Positions: the button in the Switch's spot.", "Xbox Labels: the button with the same letter.", "Press A to change the keyboard keys.",
                "Changes apply when you save settings.", "Press A to change the controller buttons.", "A: set key  X: clear  Left/Right: key 1 or 2",
                "Y: reset all keys  B: back", "A: set button  X: clear", "Y: reset all buttons  B: back",
                "Press a key for {0}.", "Esc or wait 5 seconds to cancel.", "Press a button for {0}.",
                "Wait 5 seconds to cancel.", "{0} needs at least one key.", "{0} needs a button.",
                "It is used to move through the menus.", "Swapped with {0}.", "A Button",
                "B Button", "X Button", "Y Button",
                "L Button", "R Button", "ZL Button",
                "ZR Button", "+ Button", "- Button",
                "L Stick Press", "R Stick Press", "D-Pad Up",
                "D-Pad Down", "D-Pad Left", "D-Pad Right",
                "L Stick Up", "L Stick Down", "L Stick Left",
                "L Stick Right", "R Stick Up", "R Stick Down",
                "R Stick Left", "R Stick Right", "Fast-Forward",
                "Quit Game", "A", "Press A again to quit the game.", "Progress since your last save is lost.",   // 57-60 the quit row (uDPRE issue #10)
                "Ends the game and closes it.",   // 61 the quit row's description
                "Needs Frame Rate 60", "Choose a Frame Rate of 60 or more for it.", "Up to {0}x at this Frame Rate.",   // 62-64 fast-forward on a phone
            } },
            { "jp_kanji", new[] {
                "早送りの速さ", "早送りキー", "ボタン配置",
                "キーボード設定", "コントローラー設定", "押している間",
                "切り替え", "Switchの位置", "Xboxの表記",
                "カスタム", "標準", "早送り中の　ゲームの速さを　選べます。",
                "コンテストや　ムービーは　等速です。", "押している間：押している間だけ　早送り。", "切り替え：押すたびに　オンとオフ。",
                "Switchの位置：Switchと　同じ位置の　ボタン。", "Xboxの表記：同じ文字の　ボタン。", "Aで　キーボードの　キーを　変更できます。",
                "設定を　保存すると　反映されます。", "Aで　ボタンを　変更できます。", "A：設定　X：解除　左右：キー1／キー2",
                "Y：すべて標準に戻す　B：戻る", "A：ボタン設定　X：解除", "Y：すべて標準に戻す　B：戻る",
                "{0}に　使う　キーを　押してください。", "Escか　5秒で　キャンセル。", "{0}に　使う　ボタンを　押してください。",
                "5秒で　キャンセル。", "{0}には　キーが　必要です。", "{0}には　ボタンが　必要です。",
                "メニューの　操作に　使います。", "{0}と　入れ替えました。", "Aボタン",
                "Bボタン", "Xボタン", "Yボタン",
                "Lボタン", "Rボタン", "ZLボタン",
                "ZRボタン", "+ボタン", "-ボタン",
                "Lスティック押し込み", "Rスティック押し込み", "十字ボタン上",
                "十字ボタン下", "十字ボタン左", "十字ボタン右",
                "Lスティック上", "Lスティック下", "Lスティック左",
                "Lスティック右", "Rスティック上", "Rスティック下",
                "Rスティック左", "Rスティック右", "早送り",
                "ゲームを終了", "A", "もう一度Aを押すとゲームを終了します。", "前のレポートからの進行は失われます。",   // 57-60 the quit row (uDPRE issue #10)
                "ゲームを終了して閉じます。",   // 61 the quit row's description
                "フレームレート60が必要", "フレームレートを　60以上に　してください。", "この　フレームレートでは　{0}倍まで。",   // 62-64 fast-forward on a phone
            } },
            { "jp_kana", new[] {
                "はやおくりの　はやさ", "はやおくりキー", "ボタンはいち",
                "キーボードせってい", "コントローラーせってい", "おしているあいだ",
                "きりかえ", "Switchのいち", "Xboxのひょうき",
                "カスタム", "ひょうじゅん", "はやおくりの　はやさを　えらべます。",
                "コンテストや　ムービーは　ふつうです。", "おしているあいだ：その　あいだだけ。", "きりかえ：おすたびに　オンと　オフ。",
                "Switchのいち：おなじ　いちの　ボタン。", "Xboxのひょうき：おなじ　もじの　ボタン。", "Aで　キーを　へんこうできます。",
                "せっていを　ほぞんすると　かわります。", "Aで　ボタンを　へんこうできます。", "A：せってい　X：けす　さゆう：キー1／2",
                "Y：すべて　もとに　もどす　B：もどる", "A：ボタンせってい　X：かいじょ", "Y：すべて　もとに　もどす　B：もどる",
                "{0}に　つかう　キーを　おしてください。", "Escか　5びょうで　キャンセル。", "{0}に　つかう　ボタンを　おしてください。",
                "5びょうで　キャンセル。", "{0}には　キーが　ひつようです。", "{0}には　ボタンが　ひつようです。",
                "メニューの　そうさに　つかいます。", "{0}と　いれかえました。", "Aボタン",
                "Bボタン", "Xボタン", "Yボタン",
                "Lボタン", "Rボタン", "ZLボタン",
                "ZRボタン", "+ボタン", "-ボタン",
                "Lスティックおしこみ", "Rスティックおしこみ", "じゅうじボタンうえ",
                "じゅうじボタンした", "じゅうじボタンひだり", "じゅうじボタンみぎ",
                "Lスティックうえ", "Lスティックした", "Lスティックひだり",
                "Lスティックみぎ", "Rスティックうえ", "Rスティックした",
                "Rスティックひだり", "Rスティックみぎ", "はやおくり",
                "ゲームを おわる", "A", "もういちど Aで ゲームを おわります。", "レポートの あとの きろくは きえます。",   // 57-60 the quit row (uDPRE issue #10)
                "ゲームを おわって とじます。",   // 61 the quit row's description
                "フレームレート60が　いる", "フレームレートを　60いじょうに　してね。", "この　フレームレートでは　{0}ばいまで。",   // 62-64 fast-forward on a phone
            } },
            { "fr", new[] {
                "Vitesse d'avance rapide", "Touche d'avance rapide", "Disposition des boutons",
                "Touches du clavier", "Boutons de la manette", "Maintenir",
                "Basculer", "Positions Switch", "Lettres Xbox",
                "Personnalisé", "Par défaut", "Vitesse du jeu pendant l'avance rapide.",
                "Concours, Poffins et vidéos : vitesse normale.", "Maintenir : actif tant que la touche est enfoncée.", "Basculer : un appui lance, un autre arrête.",
                "Positions Switch : le bouton au même endroit.", "Lettres Xbox : le bouton portant la même lettre.", "A : changer les touches du clavier.",
                "Appliqué à l'enregistrement des réglages.", "A : changer les boutons de la manette.", "A : définir  X : effacer  G/D : touche 1 ou 2",
                "Y : tout réinitialiser  B : retour", "A : définir  X : effacer", "Y : tout réinitialiser  B : retour",
                "Appuyez sur une touche pour {0}.", "Échap ou 5 secondes pour annuler.", "Appuyez sur un bouton pour {0}.",
                "Attendez 5 secondes pour annuler.", "{0} doit garder au moins une touche.", "{0} doit garder un bouton.",
                "Il sert à naviguer dans les menus.", "Échangé avec {0}.", "Bouton A",
                "Bouton B", "Bouton X", "Bouton Y",
                "Bouton L", "Bouton R", "Bouton ZL",
                "Bouton ZR", "Bouton +", "Bouton -",
                "Stick L (appui)", "Stick R (appui)", "Croix haut",
                "Croix bas", "Croix gauche", "Croix droite",
                "Stick L haut", "Stick L bas", "Stick L gauche",
                "Stick L droite", "Stick R haut", "Stick R bas",
                "Stick R gauche", "Stick R droite", "Avance rapide",
                "Quitter le jeu", "A", "Appuyez à nouveau sur A pour quitter le jeu.", "Ce qui n'est pas sauvegardé sera perdu.",   // 57-60 the quit row (uDPRE issue #10)
                "Quitte le jeu et le ferme.",   // 61 the quit row's description
                "60 FPS requis", "Choisissez 60 images par seconde ou plus.", "Jusqu'à {0}x avec cette fréquence d'images.",   // 62-64 fast-forward on a phone
            } },
            { "it", new[] {
                "Velocità avanti veloce", "Tasto avanti veloce", "Disposizione pulsanti",
                "Tasti della tastiera", "Pulsanti del controller", "Tieni premuto",
                "Attiva/disattiva", "Posizioni Switch", "Lettere Xbox",
                "Personalizzata", "Predefinita", "La velocità del gioco con l'avanti veloce.",
                "Gare, Poffin e filmati restano a velocità normale.", "Tieni premuto: attivo finché lo tieni premuto.", "Attiva/disattiva: premi per avviare o fermare.",
                "Posizioni Switch: il pulsante nello stesso posto.", "Lettere Xbox: il pulsante con la stessa lettera.", "A: cambia i tasti della tastiera.",
                "Le modifiche si applicano al salvataggio.", "A: cambia i pulsanti del controller.", "A: imposta  X: cancella  Sin./Des.: tasto 1 o 2",
                "Y: ripristina tutto  B: indietro", "A: imposta  X: cancella", "Y: ripristina tutto  B: indietro",
                "Premi un tasto per {0}.", "Esc o attendi 5 secondi per annullare.", "Premi un pulsante per {0}.",
                "Attendi 5 secondi per annullare.", "{0} deve avere almeno un tasto.", "{0} deve avere un pulsante.",
                "Serve per muoversi nei menu.", "Scambiato con {0}.", "Pulsante A",
                "Pulsante B", "Pulsante X", "Pulsante Y",
                "Pulsante L", "Pulsante R", "Pulsante ZL",
                "Pulsante ZR", "Pulsante +", "Pulsante -",
                "Pressione stick L", "Pressione stick R", "Croce su",
                "Croce giù", "Croce sinistra", "Croce destra",
                "Stick L su", "Stick L giù", "Stick L sinistra",
                "Stick L destra", "Stick R su", "Stick R giù",
                "Stick R sinistra", "Stick R destra", "Avanti veloce",
                "Esci dal gioco", "A", "Premi di nuovo A per uscire dal gioco.", "I progressi dall'ultimo salvataggio andranno persi.",   // 57-60 the quit row (uDPRE issue #10)
                "Termina il gioco e lo chiude.",   // 61 the quit row's description
                "Servono 60 FPS", "Scegli una frequenza fotogrammi di almeno 60.", "Fino a {0}x con questa frequenza fotogrammi.",   // 62-64 fast-forward on a phone
            } },
            { "de", new[] {
                "Schnellvorlauf-Tempo", "Schnellvorlauf-Taste", "Tastenbelegung",
                "Tastatur-Tasten", "Controller-Knöpfe", "Halten",
                "Umschalten", "Switch-Positionen", "Xbox-Beschriftung",
                "Eigene", "Standard", "Wie schnell das Spiel im Schnellvorlauf läuft.",
                "Wettbewerbe und Videos: normales Tempo.", "Halten: aktiv, solange die Taste gedrückt ist.", "Umschalten: ein Druck startet, einer stoppt.",
                "Switch-Positionen: der Knopf an gleicher Stelle.", "Xbox-Beschriftung: der gleiche Buchstabe.", "A: Tastatur-Tasten ändern.",
                "Änderungen gelten nach dem Speichern.", "A: Controller-Knöpfe ändern.", "A: belegen  X: löschen  Links/Rechts: Taste 1 o. 2",
                "Y: alles zurücksetzen  B: zurück", "A: belegen  X: löschen", "Y: alles zurücksetzen  B: zurück",
                "Drücke eine Taste für {0}.", "Esc oder 5 Sekunden warten zum Abbrechen.", "Drücke einen Knopf für {0}.",
                "5 Sekunden warten zum Abbrechen.", "{0} braucht mindestens eine Taste.", "{0} braucht einen Knopf.",
                "Damit bewegst du dich durch die Menüs.", "Mit {0} getauscht.", "A-Knopf",
                "B-Knopf", "X-Knopf", "Y-Knopf",
                "L-Knopf", "R-Knopf", "ZL-Knopf",
                "ZR-Knopf", "Plus-Knopf", "Minus-Knopf",
                "L-Stick drücken", "R-Stick drücken", "Steuerkreuz oben",
                "Steuerkreuz unten", "Steuerkreuz links", "Steuerkreuz rechts",
                "L-Stick oben", "L-Stick unten", "L-Stick links",
                "L-Stick rechts", "R-Stick oben", "R-Stick unten",
                "R-Stick links", "R-Stick rechts", "Schnellvorlauf",
                "Spiel beenden", "A", "Drücke erneut A, um das Spiel zu beenden.", "Nicht Gespeichertes geht verloren.",   // 57-60 the quit row (uDPRE issue #10)
                "Beendet das Spiel und schließt es.",   // 61 the quit row's description
                "Braucht Bildrate 60", "Wähle dafür eine Bildrate von 60 oder mehr.", "Bei dieser Bildrate bis zu {0}x.",   // 62-64 fast-forward on a phone
            } },
            { "es", new[] {
                "Velocidad de avance rápido", "Tecla de avance rápido", "Disposición de botones",
                "Teclas del teclado", "Botones del mando", "Mantener",
                "Alternar", "Posiciones Switch", "Letras Xbox",
                "Personalizada", "Predeterminada", "La velocidad del juego en avance rápido.",
                "Concursos, Pokochos y vídeos: velocidad normal.", "Mantener: activo mientras mantienes la tecla.", "Alternar: pulsa una vez para activar o desactivar.",
                "Posiciones Switch: el botón en el lugar de Switch.", "Letras Xbox: el botón con la misma letra.", "A: cambiar las teclas del teclado.",
                "Los cambios se aplican al guardar los ajustes.", "A: cambiar los botones del mando.", "A: asignar  X: borrar  Izq./Der.: tecla 1 o 2",
                "Y: restablecer todo  B: volver", "A: asignar  X: borrar", "Y: restablecer todo  B: volver",
                "Pulsa una tecla para {0}.", "Esc o espera 5 segundos para cancelar.", "Pulsa un botón para {0}.",
                "Espera 5 segundos para cancelar.", "{0} necesita al menos una tecla.", "{0} necesita un botón.",
                "Se usa para moverse por los menús.", "Intercambiado con {0}.", "Botón A",
                "Botón B", "Botón X", "Botón Y",
                "Botón L", "Botón R", "Botón ZL",
                "Botón ZR", "Botón +", "Botón -",
                "Pulsar stick L", "Pulsar stick R", "Cruceta arriba",
                "Cruceta abajo", "Cruceta izquierda", "Cruceta derecha",
                "Stick L arriba", "Stick L abajo", "Stick L izquierda",
                "Stick L derecha", "Stick R arriba", "Stick R abajo",
                "Stick R izquierda", "Stick R derecha", "Avance rápido",
                "Salir del juego", "A", "Pulsa A otra vez para salir del juego.", "Se perderá lo que no hayas guardado.",   // 57-60 the quit row (uDPRE issue #10)
                "Sale del juego y lo cierra.",   // 61 the quit row's description
                "Requiere 60 FPS", "Elige una tasa de fotogramas de 60 o más.", "Hasta {0}x con esta tasa de fotogramas.",   // 62-64 fast-forward on a phone
            } },
            { "ko", new[] {
                "빨리 감기 속도", "빨리 감기 키", "버튼 배치",
                "키보드 키", "컨트롤러 버튼", "누르는 동안",
                "전환", "Switch 위치", "Xbox 표기",
                "사용자 설정", "기본", "빨리 감기의 속도를 선택할 수 있습니다.",
                "콘테스트, 포핀, 동영상은 보통 속도입니다.", "누르는 동안: 누르고 있을 때만 빨리 감기.", "전환: 누를 때마다 켜고 끕니다.",
                "Switch 위치: Switch와 같은 위치의 버튼.", "Xbox 표기: 같은 글자가 적힌 버튼.", "A로 키보드 키를 변경할 수 있습니다.",
                "설정을 저장하면 변경 사항이 적용됩니다.", "A로 컨트롤러 버튼을 변경할 수 있습니다.", "A: 키 설정  X: 해제  좌우: 키 1 / 키 2",
                "Y: 모두 기본으로  B: 돌아가기", "A: 버튼 설정  X: 해제", "Y: 모두 기본으로  B: 돌아가기",
                "{0}에 사용할 키를 누르세요.", "Esc 또는 5초 후 취소됩니다.", "{0}에 사용할 버튼을 누르세요.",
                "5초 후 취소됩니다.", "{0}에는 키가 필요합니다.", "{0}에는 버튼이 필요합니다.",
                "메뉴 조작에 사용됩니다.", "{0}와(과) 교체했습니다.", "A 버튼",
                "B 버튼", "X 버튼", "Y 버튼",
                "L 버튼", "R 버튼", "ZL 버튼",
                "ZR 버튼", "+ 버튼", "- 버튼",
                "L 스틱 누르기", "R 스틱 누르기", "십자 버튼 위",
                "십자 버튼 아래", "십자 버튼 왼쪽", "십자 버튼 오른쪽",
                "L 스틱 위", "L 스틱 아래", "L 스틱 왼쪽",
                "L 스틱 오른쪽", "R 스틱 위", "R 스틱 아래",
                "R 스틱 왼쪽", "R 스틱 오른쪽", "빨리 감기",
                "게임 종료", "A", "A를 한 번 더 누르면 게임을 종료합니다.", "저장하지 않은 진행 상황은 사라집니다.",   // 57-60 the quit row (uDPRE issue #10)
                "게임을 끝내고 닫습니다.",   // 61 the quit row's description
                "프레임 레이트 60 필요", "프레임 레이트를 60 이상으로 선택하세요.", "이 프레임 레이트에서는 {0}배까지.",   // 62-64 fast-forward on a phone
            } },
            { "sch", new[] {
                "快进速度", "快进键", "按键布局",
                "键盘按键", "手柄按键", "按住",
                "切换", "Switch位置", "Xbox标识",
                "自定义", "默认", "可以选择快进时的游戏速度。",
                "华丽大赛、宝芬和影片保持正常速度。", "按住：按住按键时快进。", "切换：每按一次开启或关闭快进。",
                "Switch位置：与Switch位置相同的按键。", "Xbox标识：字母相同的按键。", "按A可以更改键盘按键。",
                "保存设置后即会生效。", "按A可以更改手柄按键。", "A：设置　X：清除　左右：按键1／按键2",
                "Y：全部恢复默认　B：返回", "A：设置　X：清除", "Y：全部恢复默认　B：返回",
                "请按下用于{0}的键。", "按Esc或等待5秒取消。", "请按下用于{0}的按键。",
                "等待5秒取消。", "{0}至少需要一个键。", "{0}需要一个按键。",
                "用于操作菜单。", "已与{0}互换。", "A键",
                "B键", "X键", "Y键",
                "L键", "R键", "ZL键",
                "ZR键", "+键", "-键",
                "按下L摇杆", "按下R摇杆", "十字键上",
                "十字键下", "十字键左", "十字键右",
                "L摇杆上", "L摇杆下", "L摇杆左",
                "L摇杆右", "R摇杆上", "R摇杆下",
                "R摇杆左", "R摇杆右", "快进",
                "退出游戏", "A", "再按一次A即可退出游戏。", "上次保存之后的进度将会丢失。",   // 57-60 the quit row (uDPRE issue #10)
                "结束并关闭游戏。",   // 61 the quit row's description
                "需要帧率60", "请选择60或更高的帧率。", "此帧率下最高{0}倍。",   // 62-64 fast-forward on a phone
            } },
            { "tch", new[] {
                "快轉速度", "快轉鍵", "按鍵配置",
                "鍵盤按鍵", "控制器按鍵", "按住",
                "切換", "Switch位置", "Xbox標示",
                "自訂", "預設", "可以選擇快轉時的遊戲速度。",
                "華麗大賽、寶芬和影片維持正常速度。", "按住：按住按鍵時快轉。", "切換：每按一次開啟或關閉快轉。",
                "Switch位置：與Switch位置相同的按鍵。", "Xbox標示：字母相同的按鍵。", "按A可以變更鍵盤按鍵。",
                "儲存設定後即會生效。", "按A可以變更控制器按鍵。", "A：設定　X：清除　左右：按鍵1／按鍵2",
                "Y：全部恢復預設　B：返回", "A：設定　X：清除", "Y：全部恢復預設　B：返回",
                "請按下用於{0}的鍵。", "按Esc或等待5秒取消。", "請按下用於{0}的按鍵。",
                "等待5秒取消。", "{0}至少需要一個鍵。", "{0}需要一個按鍵。",
                "用於操作選單。", "已與{0}互換。", "A鍵",
                "B鍵", "X鍵", "Y鍵",
                "L鍵", "R鍵", "ZL鍵",
                "ZR鍵", "+鍵", "-鍵",
                "按下L搖桿", "按下R搖桿", "十字鍵上",
                "十字鍵下", "十字鍵左", "十字鍵右",
                "L搖桿上", "L搖桿下", "L搖桿左",
                "L搖桿右", "R搖桿上", "R搖桿下",
                "R搖桿左", "R搖桿右", "快轉",
                "退出遊戲", "A", "再按一次A即可退出遊戲。", "上次儲存之後的進度將會遺失。",   // 57-60 the quit row (uDPRE issue #10)
                "結束並關閉遊戲。",   // 61 the quit row's description
                "需要幀率60", "請選擇60或更高的幀率。", "此幀率下最高{0}倍。",   // 62-64 fast-forward on a phone
            } },
        };
    }
}
#endif
