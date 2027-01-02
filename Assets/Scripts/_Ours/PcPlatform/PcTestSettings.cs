#if !SWITCH
// -pcinput commands for the options window by mouse and touch (PcMouseUi, PcMouseHover, PcOptionsPages).
// The places are looked up in the open window, so one script runs at every window size.
//   setui point row <n> [label|value|left|right]   the pointer onto the n-th row shown: its name, its value, an arrow
//   setui point choice <n> <k>          onto the k-th choice of a row that shows all of them
//   setui point tab <n>                 onto the n-th page's tab
//   setui point key <A|B|X|Y> [text]    onto a key-guide item: its icon, or its words
//   setui point menu <n>                onto the n-th item of the open yes / no list
//   setui press [seconds] [move <px>]   press there (default 0.08 s), the pointer moving by px (at 1080p) between press and release
//   setui touch on|off                  presses are touch taps from here on
//   setui realmouse on|off              the physical mouse counts in this scripted run: the steps above, `mouse` and `click` only log
//                                       what a program outside is to do with it ("realmouse move x y" / "down" / "up")
//   setui until <open|closed|menu|nomenu> <timeout>   (sounds end late without a sound device: no fixed waits)
//   setui size <w> <h>                  the game window's size
//   setui texts                         every row of the open window (all its pages): its description, name and values, measured
//   setui lang <MsgLangId>              the game in that language from here on (open the window again)
//   setui pads <seconds>                what the real controllers send
//   assert setui row <n> | value <n> <i> | page <n> | scroll <n> | open | closed | menu | nomenu | window <type|none>
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static bool setuiTouch;
        static Vector2 setuiAt;                 // from the top left, as script steps

        static global::Dpr.UI.SettingWindow OpenSettings()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<global::Dpr.UI.SettingWindow>())
                if (w != null && w.isActiveAndEnabled)
                    return w;
            return null;
        }

        static Component SetuiTarget(string[] a, out string why)
        {
            why = null;
            string what = a.Length > 3 ? a[2].ToLowerInvariant() : "";
            if (what == "key")
            {
                foreach (var item in global::KeyguideItem.PcShown)
                    if (item != null && item.isActiveAndEnabled && item.PcButton(out var b) && b.ToString() == a[3])
                        return Private(item, a.Length > 4 ? "_text" : "_button") as Component;
                why = "no such key-guide item (" + global::KeyguideItem.PcShown.Count + " items)";
                return null;
            }
            // (a row also by its option's key)
            int n = char.IsDigit(a[3][0]) ? I(a[3]) : OpenSettings() is { } open && PcExtrasOptions.RowOf(a[3]) is { } row ? open.PcActiveItems.IndexOf(row) : -1;
            if (what == "menu")
            {
                var menu = OpenContextMenu();
                var items = menu != null ? Private(menu, "_items") as List<global::Dpr.UI.ContextMenuItem> : null;
                why = "no such menu item";
                return items != null && n < items.Count ? items[n] : null;
            }
            if (what == "tab")
            {
                why = "no such tab";
                return PcOptionsPages.Tab(n);
            }
            var window = OpenSettings();
            var rows = window != null ? window.PcActiveItems : null;
            if (rows == null || n < 0 || n >= rows.Count) { why = "no such row"; return null; }
            var body = rows[n].transform;
            if (what == "choice")
            {
                why = "no such choice";
                var content = Private(rows[n], "_content") as RectTransform;
                return content != null && I(a[4]) < content.childCount ? content.GetChild(I(a[4])) : null;
            }
            string part = a.Length > 4 ? a[4].ToLowerInvariant() : "label";
            if (part == "label") return body.Find("Body/Text_title_DYN");
            var texts = Private(rows[n], "_texts") as List<global::Dpr.UI.UIText>;
            if (part == "value") return texts != null && texts.Count > 0 ? texts[0] : null;
            // (the arrows, left to right)
            why = "no arrows";
            var param = Private(rows[n], "_windowSelectorParam");
            var arrows = param?.GetType().GetField("arrows")?.GetValue(param) as UnityEngine.UI.Image[];
            if (arrows == null || arrows.Length < 2) return null;
            bool firstIsLeft = arrows[0].transform.position.x < arrows[1].transform.position.x;
            return (part == "left") == firstIsLeft ? arrows[0] : arrows[1];
        }

        static bool SetuiStep(string[] a, float t)
        {
            switch (a[1])
            {
                case "touch":
                    setuiTouch = a[2] == "on";
                    return true;
                case "realmouse":
                    PcMouseUi.RealMouse = a[2] == "on";
                    return true;
                case "pads":
                {
                    // (four looks a second: a stick at rest still trembles, so numbers that never change mean no reports arrive)
                    float until = a.Length > 2 ? F(a[2]) : 0f;
                    if (Mathf.FloorToInt(t * 4f) != Mathf.FloorToInt((t - Time.unscaledDeltaTime) * 4f))
                        Log("setui pads: " + PcSdlPad.Raw());
                    return t >= until;
                }
                case "lang":
                    // (the game's own switch: its texts and fonts, and ours with them)
                    if (t <= 0f) PlayerWork.msgLangID = (global::Dpr.Message.MessageEnumData.MsgLangId)I(a[2]);
                    if (t <= 0f) global::Dpr.Message.MessageManager.Instance.ReloadAllMsbtFile((global::Dpr.Message.MessageEnumData.MsgLangId)I(a[2]), null);
                    return Wait(t > 1f && (int)global::Dpr.Message.MessageManager.Instance.UserLanguageID == I(a[2]), t, 30f, "setui lang " + a[2]);
                case "texts":
                    SetuiTexts();
                    return true;
                case "until":
                {
                    bool now = a[2] == "open" || a[2] == "closed" ? (OpenSettings() != null) == (a[2] == "open") : (OpenContextMenu() != null) == (a[2] == "menu");
                    // (a list of answers is laid out in its first frames)
                    return Wait(now && t > 0.5f, t, F(a[3]), "setui until " + a[2]);
                }
                case "size":
                    Screen.SetResolution(I(a[2]), I(a[3]), FullScreenMode.Windowed);
                    Log("setui size " + a[2] + "x" + a[3]);
                    return true;
                case "point":
                {
                    var target = SetuiTarget(a, out string why);
                    if (target == null) { Check(false, string.Join(" ", a) + ": " + why); return true; }
                    Vector2 p = PcMouseHover.CentreOf(target);
                    setuiAt = new Vector2(p.x, Screen.height - 1 - p.y);
                    if (!setuiTouch) PcMouseUi.ScriptMove(setuiAt.x, setuiAt.y);
                    Log(string.Join(" ", a) + ": " + Mathf.RoundToInt(setuiAt.x) + "," + Mathf.RoundToInt(setuiAt.y) + " of " + Screen.width + "x" + Screen.height);
                    return true;
                }
                case "press":
                {
                    float hold = a.Length > 2 && a[2] != "move" ? F(a[2]) : 0.08f;
                    int m = Array.IndexOf(a, "move");
                    float px = m > 0 ? F(a[m + 1]) * Screen.height / 1080f : 0f;
                    if (setuiTouch)
                    {
                        PcTouchControls.ScriptTouch(9, t >= hold ? "up" : t > 0f ? "move" : "down", setuiAt.x + (t > 0f ? px : 0f), setuiAt.y);
                        return t >= hold;
                    }
                    if (t <= 0f)
                    {
                        PcMouseUi.ScriptButton(false, true);
                        return false;
                    }
                    if (px != 0f) PcMouseUi.ScriptMove(setuiAt.x + px, setuiAt.y);
                    if (t < hold) return false;
                    PcMouseUi.ScriptButton(false, false);
                    return true;
                }
            }
            Check(false, "setui " + a[1] + ": unknown");
            return true;
        }

        static void SetuiAssert(string[] a)
        {
            var window = OpenSettings();
            var rows = window != null ? window.PcActiveItems : null;
            string what = a[2];
            string got;
            bool ok;
            switch (what)
            {
                case "open": case "closed":
                    ok = (window != null) == (what == "open"); got = window != null ? "open" : "closed"; break;
                case "menu": case "nomenu":
                {
                    var menu = OpenContextMenu();
                    ok = (menu != null) == (what == "menu"); got = menu != null ? "menu" : "nomenu"; break;
                }
                case "row": got = window != null ? window.PcSelectIndex.ToString() : "-"; ok = got == a[3]; break;
                case "scroll": got = window != null ? window.PcScrollIndex.ToString() : "-"; ok = got == a[3]; break;
                case "page": got = PcOptionsPages.CurrentPageIndex.ToString(); ok = got == a[3]; break;
                case "value": got = rows != null && I(a[3]) < rows.Count ? rows[I(a[3])].selectIndex.ToString() : "-"; ok = got == a[4]; break;
                case "window": got = PcMouseUi.CurrentWindow != null ? PcMouseUi.CurrentWindow.GetType().Name : "none"; ok = got == a[3]; break;
                default: got = "unknown assert"; ok = false; break;
            }
            Check(ok, string.Join(" ", a, 1, a.Length - 1) + " (is " + got + ")");
        }
    }
}
#endif
