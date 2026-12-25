#if !SWITCH
// PC platform layer: the UI's two rows of the Options window. Both default to the original.
//   Display page   UI Area         16:9 (default: the shipped layout in a 16:9 area, PcSafeArea) / Full Width     ConfigID 190
//   Controls page  Button Prompts  Auto / Switch (default: the game's icons) / Xbox / PlayStation / Keyboard       ConfigID 191
// Applied with the window's "save these settings?" yes (as every PC row), saved to settings.ini (ui_area, button_prompts).
// Phones: no Button Prompts row (touch: the game's own icons, which a tap presses; PcButtonPrompts keeps the saved style).
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcUiOptions
    {
        public const ConfigID AreaRow = (ConfigID)190, PromptsRow = (ConfigID)191;     // (190-199: this file)
        const string AreaName = "PcUiArea", PromptsName = "PcButtonPrompts";

        static SettingMenuItem areaItem, promptsItem;
        static int areaIndex, promptsIndex;

        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);
        public static bool Owns(ConfigID id) => id == AreaRow || id == PromptsRow;

        static bool PromptsOffered => !Application.isMobilePlatform;

        public static void MoveRowsToEnd(Transform content)
        {
            foreach (var name in new[] { AreaName, PromptsName })
            {
                var t = content.Find(name);
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // after every other PC row is set up: UI Area after the HDR row, Button Prompts after the controller-buttons row
        public static void Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor)
        {
            areaItem = PcDisplayOptions.Row(content, AreaName, cursor);
            promptsItem = PromptsOffered ? PcDisplayOptions.Row(content, PromptsName, cursor) : null;
            if (areaItem == null)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] UI options: no row to clone");
                return;
            }
            areaIndex = PcSafeArea.FullWidth ? 1 : 0;
            areaItem.SetupPc(AreaRow, S(Key.TitleArea), new[] { S(Key.Area169), S(Key.AreaFull) }, areaIndex, onValueChanged);
            InsertAfter(activeItems, areaItem, PcDisplayOptions.HdrRow);
            if (promptsItem != null)
            {
                promptsIndex = (int)PcButtonPrompts.Current;
                promptsItem.SetupPc(PromptsRow, S(Key.TitlePrompts),
                    new[] { S(Key.Auto), "Switch", "Xbox", "PlayStation", S(Key.Keyboard) }, promptsIndex, onValueChanged);
                InsertAfter(activeItems, promptsItem, PcControlsOptions.PadRow);
            }
        }

        // in the list right after the row `after` (else at the end), and the same in the window's rows
        static void InsertAfter(List<SettingMenuItem> activeItems, SettingMenuItem item, ConfigID after)
        {
            item.gameObject.SetActive(true);
            int at = activeItems.FindIndex(i => i != null && i.configId == after);
            if (at < 0)
            {
                item.transform.SetAsLastSibling();
                activeItems.Add(item);
                return;
            }
            item.transform.SetSiblingIndex(activeItems[at].transform.GetSiblingIndex() + 1);
            activeItems.Insert(at + 1, item);
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (item == null)
                return false;
            if (item.configId == AreaRow)
                areaIndex = item.selectIndex;
            else if (item.configId == PromptsRow)
                promptsIndex = item.selectIndex;
            else
                return false;
            return true;
        }

        public static bool Pending =>
            (areaItem != null && (areaIndex == 1) != PcSafeArea.FullWidth)
            || (promptsItem != null && promptsIndex != (int)PcButtonPrompts.Current);

        // the shipped "save these settings?" yes
        public static void Accept()
        {
            if (areaItem != null && (areaIndex == 1) != PcSafeArea.FullWidth)
            {
                PcSafeArea.SetFullWidth(areaIndex == 1);
                PcSettingsIni.Set("# UI area: 16:9 (the shipped layout in a 16:9 area) / full (the whole width; Options > Display)",
                    "ui_area=" + (areaIndex == 1 ? "full" : "16:9"));
            }
            if (promptsItem != null && promptsIndex != (int)PcButtonPrompts.Current)
                PcButtonPrompts.Set((PcButtonPrompts.Style)promptsIndex, true);
        }

        // the shipped Y reset: the originals (16:9, the Switch's icons)
        public static void ResetToDefault()
        {
            areaIndex = 0;
            if (areaItem != null)
                areaItem.SetSelectIndex(0, true, false);
            promptsIndex = (int)PcButtonPrompts.Style.Switch;
            if (promptsItem != null)
                promptsItem.SetSelectIndex(promptsIndex, true, false);
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            return item.configId == AreaRow
                ? PcDisplayOptions.TextModel(item, optionFile, S(Key.DescArea1), S(Key.DescArea2))
                : PcDisplayOptions.TextModel(item, optionFile, S(Key.DescPrompts1), S(Key.DescPrompts2));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key { TitleArea, Area169, AreaFull, DescArea1, DescArea2, TitlePrompts, Auto, Keyboard, DescPrompts1, DescPrompts2 }

        static string S(Key k)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = table["en"][(int)k];
            if (lang == "en" || !table.TryGetValue(lang, out var row))
                return en;
            return PcDisplayOptions.Drawable(row[(int)k], en);
        }

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] { "UI Area", "16:9", "Full Width", "Full Width spreads menus and battles across", "a screen wider than 16:9.",
                            "Button Prompts", "Auto", "Keyboard", "The buttons the on-screen help shows. Auto follows", "the keyboard or controller you used last." } },
            { "jp_kanji", new[] { "UI表示範囲", "16:9", "画面全体", "画面全体：横長の　画面で　メニューや", "バトルの　表示が　横に　広がります。",
                            "ボタン表示", "自動", "キーボード", "操作説明に　表示する　ボタンです。", "自動は　最後に　使った　機器に　合わせます。" } },
            { "jp_kana", new[] { "UIひょうじはんい", "16:9", "がめんぜんたい", "よこながの　がめんで　メニューや", "バトルの　ひょうじが　よこに　ひろがります。",
                            "ボタンひょうじ", "じどう", "キーボード", "そうさせつめいに　だす　ボタンです。", "じどうは　さいごに　つかった　ものです。" } },
            { "fr", new[] { "Zone d'interface", "16:9", "Pleine largeur", "Pleine largeur étend les menus et les combats", "sur un écran plus large que 16:9.",
                            "Boutons affichés", "Auto", "Clavier", "Les boutons montrés par l'aide à l'écran. Auto suit", "le clavier ou la manette utilisés en dernier." } },
            { "it", new[] { "Area interfaccia", "16:9", "Larghezza piena", "Larghezza piena estende menu e lotte", "su uno schermo più largo di 16:9.",
                            "Tasti mostrati", "Auto", "Tastiera", "I tasti mostrati dai suggerimenti a schermo. Auto segue", "la tastiera o il controller usati per ultimi." } },
            { "de", new[] { "UI-Bereich", "16:9", "Volle Breite", "Volle Breite verteilt Menüs und Kämpfe über", "einen Bildschirm, der breiter als 16:9 ist.",
                            "Tastensymbole", "Auto", "Tastatur", "Die Tasten, die die Hilfen zeigen. Auto folgt der", "zuletzt benutzten Tastatur oder dem Controller." } },
            { "es", new[] { "Área de interfaz", "16:9", "Ancho completo", "Ancho completo extiende menús y combates", "en una pantalla más ancha que 16:9.",
                            "Botones mostrados", "Auto", "Teclado", "Los botones que muestra la ayuda en pantalla.", "Auto sigue lo que usaste por última vez." } },
            { "ko", new[] { "UI 표시 영역", "16:9", "전체 너비", "전체 너비는 16:9보다 넓은 화면에서", "메뉴와 배틀 화면을 가로로 넓힙니다.",
                            "버튼 표시", "자동", "키보드", "조작 안내에 표시되는 버튼입니다.", "자동은 마지막에 쓴 기기를 따릅니다." } },
            { "sch", new[] { "UI显示范围", "16:9", "全宽", "全宽会在宽于16:9的屏幕上", "将菜单和对战画面横向铺满。",
                            "按键提示", "自动", "键盘", "操作说明中显示的按键。", "自动会跟随最后使用的键盘或手柄。" } },
            { "tch", new[] { "UI顯示範圍", "16:9", "全寬", "全寬會在寬於16:9的螢幕上", "將選單和對戰畫面橫向鋪滿。",
                            "按鍵提示", "自動", "鍵盤", "操作說明中顯示的按鍵。", "自動會跟隨最後使用的鍵盤或手把。" } },
        };
    }
}
#endif
