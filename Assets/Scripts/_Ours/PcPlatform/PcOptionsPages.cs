#if !SWITCH
// PC: the options window in pages (Game / Sound / Display / Graphics / Controls) instead of one long list.
//
// The window builds every row as before (the 14 shipped rows, PcDisplayOptions, PcUpscalingOptions, PcControlsOptions); Open
// then keeps the rows of the current page in the window's list and hides the rest. L / R (the shipped list's page jump - a page
// here is short) or a click / tap on a tab in the title bar switches the page (SettingWindow.PcShowRows). The tabs copy the
// window's own "OPTIONS" title text (font, outlined material, colour). The controls' key / button pages (PcControlsOptions) stay
// sub-pages of the Controls page: no switching while one is open.
using System.Collections.Generic;
using Dpr.UI;
using UnityEngine;

namespace PcPlatform
{
    public static class PcOptionsPages
    {
        enum PageId { Game = 0, Sound = 1, Display = 2, Graphics = 3, Controls = 4, Extras = 5 }
        // (the Multiplayer window - the same window in multiplayer mode, PcMultiplayerOptions - has its own pages)
        static int PageCount => PcMultiplayerOptions.Active ? PcMultiplayerOptions.PageCount : 6;
        static int mpRemembered;

        static int PageIndexOf(SettingMenuItem item) => PcMultiplayerOptions.Active ? PcMultiplayerOptions.PageOf(item) : (int)PageOf(item.configId);

        /// <summary>A window with pages is the one in front (touch: a sideways swipe turns its page - PcTouchControls).</summary>
        public static bool Swipeable
        {
            get
            {
                if (pages.Count < 2 || headerWindow == null || PcControlsOptions.OnPage || !headerWindow.isActiveAndEnabled) return false;
                var ui = UIManager.Instance;
                return ui != null && ui.GetCurrentUIWindow<UIWindow>() == headerWindow;
            }
        }

        /// <summary>A page's rows change while the window is open (the Multiplayer window's LAN sessions and profiles): rows
        /// that leave are hidden, and the page is shown again if it is the one in front (the selection kept where it can be).
        /// The rows' order on screen is their order under the list (siblings): the page's rows are put last there in the list's
        /// order (a row made later - a second live player - or a hidden one used again still shows where the list has it).</summary>
        public static void ReplacePageRows(SettingWindow window, int pageIndex, List<SettingMenuItem> rows)
        {
            int p = ids.IndexOf((PageId)pageIndex);
            if (p < 0 || window == null)
                return;
            foreach (var old in pages[p])
                if (!rows.Contains(old))
                {
                    all.Remove(old);
                    old.Select(false);
                    old.gameObject.SetActive(false);
                }
            foreach (var r in rows)
                if (!all.Contains(r))
                    all.Add(r);
            pages[p] = new List<SettingMenuItem>(rows);
            foreach (var r in rows)
                r.transform.SetAsLastSibling();
            if (p == current)
                window.PcShowRows(pages[p], Mathf.Clamp(window.PcSelectIndex, 0, Mathf.Max(0, rows.Count - 1)), window.PcScrollIndex);
            else
                foreach (var r in rows)
                    r.gameObject.SetActive(false);
        }

        /// <summary>(logs) Why Swipeable is false.</summary>
        public static string SwipeWhy
        {
            get
            {
                if (pages.Count < 2) return "pages " + pages.Count;
                if (headerWindow == null) return "no window";
                if (PcControlsOptions.OnPage) return "a keys page";
                if (!headerWindow.isActiveAndEnabled) return "window inactive";
                var cur = UIManager.Instance != null ? UIManager.Instance.GetCurrentUIWindow<UIWindow>() : null;
                return "in front: " + (cur != null ? cur.GetType().Name : "none");
            }
        }

        /// <summary>The page shown (its index in the window's page set), -1 before the pages are set up.</summary>
        public static int CurrentPageIndex => pages.Count == 0 || current >= ids.Count ? -1 : (int)ids[current];

        static readonly List<SettingMenuItem> all = new List<SettingMenuItem>();
        static readonly List<List<SettingMenuItem>> pages = new List<List<SettingMenuItem>>();
        static readonly List<PageId> ids = new List<PageId>();
        static int current;
        static PageId remembered = PageId.Game;   // the page shown when the window opens again

        // the header (one per window instance)
        static SettingWindow headerWindow;
        static RectTransform header;
        static readonly List<TMPro.TextMeshProUGUI> tabs = new List<TMPro.TextMeshProUGUI>();
        static UnityEngine.UI.Image keyL, keyR;
        static TMPro.TextMeshProUGUI titleText;
        static Material outlined;      // the title's material with a white face and a black outline (one for every tab)
        static TMPro.TMP_FontAsset outlinedFont;     // the title font it was made for
        static TabsMaterial owner;     // (on the header: destroys the copy with it)

        sealed class TabsMaterial : MonoBehaviour
        {
            public Material material;
            void OnDestroy() { if (material != null) Object.Destroy(material); }
        }
        static UnityEngine.UI.Image pill;   // the dark rounded backing behind the current tab   // the window's "OPTIONS": its font and outlined material once its Start has set them

        static PageId PageOf(ConfigID id)
        {
            switch (id)
            {
                case ConfigID.BgmVolume:
                case ConfigID.SeVolume:
                case ConfigID.VoiceVolume:
                    return PageId.Sound;
                case ConfigID.GyroSensor:
                    return PageId.Controls;
            }
            if (id == PcDisplayOptions.ModeRow || id == PcDisplayOptions.SizeRow || id == PcDisplayOptions.FpsRow
                || id == PcDisplayOptions.VSyncRow || id == PcDisplayOptions.HdrRow)
                return PageId.Display;
            if (PcQualityOptions.OnDisplayPage(id))
                return PageId.Display;          // (PcQualityOptions' display rows: after HDR)
            if (id == PcUpscalingOptions.ScaleRow || id == PcUpscalingOptions.UpscalerRow || id == PcUpscalingOptions.ModelRow
                || id == PcUpscalingOptions.SharpnessRow || PcQualityOptions.Owns(id) || PcWaterOptions.Owns(id) || PcEffectOptions.Owns(id))
                return PageId.Graphics;            // (render scale / upscaler, shadows / mirrors: PcQualityOptions, the image effects: PcEffectOptions)
            if (PcSoundOptions.Owns(id))
                return PageId.Sound;            // (Sound Output: PcSoundOptions, Linux)
            if (id == PcUiOptions.AreaRow)
                return PageId.Display;          // (UI Area: PcUiOptions)
            if (id == PcUiOptions.PromptsRow)
                return PageId.Controls;         // (Button Prompts: PcUiOptions)
            if (id == PcControlsOptions.QuitRow)
                return PageId.Game;
            if (id == PcExtrasOptions.StartMenuRow)
                return PageId.Game;             // (the start menu shown or skipped: the start menu's Start automatically)
            if (PcCameraOptions.Owns(id))
                return PageId.Controls;         // (Field Camera: PcCameraOptions)
            if (PcQolOptions.Owns(id))
                return PcQolOptions.OnControls(id) ? PageId.Controls : PageId.Game;   // (quality of life: PcQolOptions)
            if (PcExtrasOptions.Owns(id))
                return PageId.Extras;           // (the game's options: Luminescent's extras, Nuzlocke)
            if (id == PcControlsOptions.SpeedRow || id == PcControlsOptions.KeyModeRow || id == PcControlsOptions.LayoutRow
                || id == PcControlsOptions.KeyboardRow || id == PcControlsOptions.PadRow)
                return PageId.Controls;
            return PageId.Game;
        }

        // every row of the window (all pages), or `fallback` before the pages are set up
        public static List<SettingMenuItem> AllOr(List<SettingMenuItem> fallback)
        {
            return pages.Count > 0 ? all : fallback;
        }

        // SettingWindow.OpOpen, after every row is set up: `activeItems` keeps the current page's rows, the others are hidden
        public static void Open(SettingWindow window, List<SettingMenuItem> activeItems)
        {
            all.Clear();
            all.AddRange(activeItems);
            pages.Clear();
            ids.Clear();
            for (int p = 0; p < PageCount; p++)
            {
                var rows = new List<SettingMenuItem>();
                foreach (var item in all)
                    if (PageIndexOf(item) == p)
                        rows.Add(item);
                if (rows.Count == 0)
                    continue;   // (no Graphics page without the upscaling rows)
                int quit = rows.FindIndex(r => r.configId == PcControlsOptions.QuitRow);
                if (quit >= 0 && quit != rows.Count - 1)
                {
                    var q = rows[quit];                    // Quit Game last on its page (and in the list's layout)
                    rows.RemoveAt(quit);
                    rows.Add(q);
                    q.transform.SetAsLastSibling();
                }
                pages.Add(rows);
                ids.Add((PageId)p);
            }
            // (the Multiplayer window opens on its Host page while a first-time joiner waits for the host's answer - MpJoinNotice -
            // and on its Players page while another player's invite waits for this player's answer - MpTalk)
            int mpPage = Udpr.Multiplayer.MpJoinNotice.Waiting ? 0 : Udpr.Multiplayer.MpTalk.Pending != null ? 2 : mpRemembered;
            current = Mathf.Max(0, ids.IndexOf(PcMultiplayerOptions.Active ? (PageId)mpPage : remembered));
            if (pages.Count == 0)
                return;
            foreach (var item in all)
            {
                bool shown = pages[current].Contains(item);
                if (!shown)
                    item.Select(false);
                item.gameObject.SetActive(shown);
            }
            activeItems.Clear();
            activeItems.AddRange(pages[current]);
            BuildHeader(window);
            ShowTabs();
        }

        // SettingWindow.OnUpdate, before the list's own buttons: L / R switch the page (true = taken)
        public static bool Update(SettingWindow window, bool l, bool r)
        {
            if (pages.Count == 0)
                return false;
            if (headerWindow != window || header == null)
            {
                BuildHeader(window);
                ShowTabs();
            }
            MatchTitleFont();
            // the key icons for a pad / keyboard; a touch taps the tabs
            bool icons = !PcTouchControls.PointerActive;
            if (keyL != null && keyL.gameObject.activeSelf != icons)
            {
                keyL.gameObject.SetActive(icons);
                keyR.gameObject.SetActive(icons);
            }
            if (PcControlsOptions.OnPage || pages.Count < 2 || (!l && !r))
                return false;
            Switch(window, (current + (r ? 1 : pages.Count - 1)) % pages.Count);
            return true;
        }

        // a click / tap in the window: on a tab, that page (true = taken)
        public static bool Click(SettingWindow window, Vector2 point)
        {
            if (pages.Count < 2 || PcControlsOptions.OnPage)
                return false;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i] == null || !PcMouseHover.OverPoint(tabs[i].transform.parent, point))
                    continue;
                if (i != current)
                    Switch(window, i);
                return true;
            }
            return false;
        }

        /// <summary>Tests (PcTest optrow): the open window on the page of this row, the row selected - as L / R and the cursor
        /// would leave it. False without an open paged window or when no page holds the row.</summary>
        public static bool ShowRow(SettingMenuItem item)
        {
            var window = headerWindow;
            if (window == null || item == null) return false;
            for (int p = 0; p < pages.Count; p++)
            {
                int i = pages[p].IndexOf(item);
                if (i < 0) continue;
                if (p != current) Switch(window, p);
                window.PcShowRows(pages[p], i, i);
                return true;
            }
            return false;
        }

        /// <summary>Tests: a page's tab, or null.</summary>
        internal static Component Tab(int i) => i >= 0 && i < tabs.Count ? tabs[i].transform.parent : null;

        static void Switch(SettingWindow window, int page)
        {
            current = page;
            if (PcMultiplayerOptions.Active) mpRemembered = (int)ids[page]; else remembered = ids[page];
            UnityEngine.Debug.Log("[PcOptionsPages] page " + (int)ids[page] + " (" + Names()[(int)ids[page]] + ")");
            global::Audio.AudioManager.Instance.PlaySe(AK.EVENTS.UI_COMMON_SELECT, null);
            ShowTabs();
            window.PcShowRows(pages[page], 0, 0);
        }

        // ---- the tabs ------------------------------------------------------------------------------------------------------

        static void BuildHeader(SettingWindow window)
        {
            headerWindow = window;
            tabs.Clear();
            header = null;
            keyL = keyR = null;
            var title = window.transform.Find("Window/Title") as RectTransform;
            titleText = title != null ? title.Find("Text_title")?.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (title == null || titleText == null)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] options pages: no title bar for the tabs");
                return;
            }
            var old = title.Find("PcPageTabs");
            if (old != null)
                Object.Destroy(old.gameObject);

            var go = new GameObject("PcPageTabs", typeof(RectTransform));
            header = (RectTransform)go.transform;
            header.SetParent(title, false);
            owner = go.AddComponent<TabsMaterial>();
            header.anchorMin = new Vector2(0f, 0f);
            header.anchorMax = new Vector2(1f, 1f);
            header.offsetMin = Vector2.zero;
            header.offsetMax = Vector2.zero;

            string[] names = Names();
            const float size = 30f;
            var font = global::Dpr.Message.FontManager.Instance != null ? global::Dpr.Message.FontManager.Instance.GetFontAsset() : titleText.font;

            // the labels, then placed right-aligned (Layout): [L]  Game  Sound  Display  Graphics  Controls  [R]
            foreach (var id in ids)
            {
                var cell = new GameObject("Tab" + id, typeof(RectTransform));
                cell.transform.SetParent(header, false);
                var textGo = new GameObject("Text", typeof(RectTransform));
                textGo.transform.SetParent(cell.transform, false);
                var t = textGo.AddComponent<TMPro.TextMeshProUGUI>();
                t.raycastTarget = false;
                t.font = font;
                t.fontSize = size;
                t.color = titleText.color;
#if UNITY_2023_2_OR_NEWER
                t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
#else
                t.enableWordWrapping = false;
#endif
                t.alignment = TMPro.TextAlignmentOptions.Center;
                t.text = names[(int)id];
                var tr = (RectTransform)t.transform;
                tr.anchorMin = Vector2.zero;
                tr.anchorMax = Vector2.one;
                tr.offsetMin = new Vector2(0f, 2f);
                tr.offsetMax = Vector2.zero;
                tabs.Add(t);
            }
            keyL = Key(header, "cmn_ico_txt_keyguide_01_07", "KeyL", 0f, KeySize);
            keyR = Key(header, "cmn_ico_txt_keyguide_01_05", "KeyR", 0f, KeySize);

            // the current tab's backing (behind the labels)
            var pillGo = new GameObject("Current", typeof(RectTransform));
            pillGo.transform.SetParent(header, false);
            pillGo.transform.SetAsFirstSibling();
            pill = pillGo.AddComponent<UnityEngine.UI.Image>();
            pill.sprite = PcTouchControls.HintBacking;
            pill.type = UnityEngine.UI.Image.Type.Sliced;
            pill.pixelsPerUnitMultiplier = 2f;
            pill.color = new Color(0f, 0.08f, 0.25f, 0.45f);
            pill.raycastTarget = false;
            var pr = (RectTransform)pillGo.transform;
            pr.anchorMin = new Vector2(0f, 0f);
            pr.anchorMax = new Vector2(0f, 1f);
            pr.pivot = new Vector2(0f, 0.5f);

            outlined = null;           // (the previous header's copy goes with it: TabsMaterial)
            outlinedFont = null;
            MatchTitleFont();
            Layout();
        }

        const float KeySize = 30f, Gap = 10f, PadX = 16f, Right = 1280f - 24f;

        // the tabs right-aligned in the bar by their text widths, the key icons either side
        static void Layout()
        {
            var widths = new List<float>();
            float total = 0f;
            foreach (var t in tabs)
            {
                float w = t.GetPreferredValues(t.text, 1000f, 100f).x + PadX * 2f;
                widths.Add(w);
                total += w;
            }
            total += Gap * (widths.Count - 1);
            float x = Right - KeySize - 8f - total;
            if (keyL != null)
                ((RectTransform)keyL.transform).anchoredPosition = new Vector2(x - 8f - KeySize, 0f);
            for (int i = 0; i < tabs.Count; i++)
            {
                Place((RectTransform)tabs[i].transform.parent, x, widths[i], 44f);
                x += widths[i] + Gap;
            }
            if (keyR != null)
                ((RectTransform)keyR.transform).anchoredPosition = new Vector2(x - Gap + 8f, 0f);
        }

        // a cell of the bar: x from the bar's left edge, full bar height
        static void Place(RectTransform r, float x, float width, float height)
        {
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(x, 0f);
            r.sizeDelta = new Vector2(width, 0f);
        }

        static UnityEngine.UI.Image Key(RectTransform parent, string sprite, string name, float x, float size)
        {
            Sprite s = null;
            try { s = global::Dpr.UI.UIManager.Instance != null ? global::Dpr.UI.UIManager.Instance.GetAtlasSprite(SpriteAtlasID.SHAREDUI, sprite) : null; }
            catch { s = null; }
            if (s == null)
                return null;
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.sprite = s;
            img.preserveAspect = true;
            img.raycastTarget = false;
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(x, 0f);
            r.sizeDelta = new Vector2(size, size);
            return img;
        }

        // the title's font and material (UIText.Start sets the language's font after the window opens)
        static void MatchTitleFont()
        {
            if (titleText == null || titleText.font == null)
                return;
            bool changed = false;
            // one copy per header and title font: the tabs move to a new one before the one before it is destroyed
            Material prev = null;
            if (outlined == null || outlinedFont != titleText.font)
            {
                prev = outlined;
                outlined = Outlined(titleText.fontSharedMaterial);
                outlinedFont = titleText.font;
                if (owner != null)
                    owner.material = outlined;
            }
            foreach (var t in tabs)
            {
                if (t == null || (t.font == titleText.font && t.fontSharedMaterial == outlined))
                    continue;
                t.font = titleText.font;
                t.fontSharedMaterial = outlined;
                changed = true;
            }
            if (prev != null && prev != outlined)
                Object.Destroy(prev);
            if (!changed)
                return;
            Layout();
            ShowTabs();
        }

        // white face, black outline (a distance-field outline eats into the letters: the face is widened to keep them full)
        static Material Outlined(Material from)
        {
            if (from == null)
                return null;
            var m = new Material(from);
            m.name = from.name + " (PC tabs)";
            if (m.HasProperty(TMPro.ShaderUtilities.ID_FaceColor))
                m.SetColor(TMPro.ShaderUtilities.ID_FaceColor, Color.white);
            if (m.HasProperty(TMPro.ShaderUtilities.ID_OutlineColor))
                m.SetColor(TMPro.ShaderUtilities.ID_OutlineColor, Color.black);
            if (m.HasProperty(TMPro.ShaderUtilities.ID_OutlineWidth))
                m.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, 0.25f);
            if (m.HasProperty(TMPro.ShaderUtilities.ID_FaceDilate))
                m.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, 0.35f);
            m.EnableKeyword(TMPro.ShaderUtilities.Keyword_Outline);
            return m;
        }

        // the current tab white on a dark backing, the others light grey
        static void ShowTabs()
        {
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i] != null)
                    tabs[i].color = i == current ? Color.white : new Color32(0xC4, 0xCE, 0xDA, 0xFF);
            if (current < tabs.Count && tabs[current] != null)
            {
                var cell = (RectTransform)tabs[current].transform.parent;
                if (pill != null)
                {
                    var pr = (RectTransform)pill.transform;
                    pr.anchoredPosition = new Vector2(cell.anchoredPosition.x + 2f, 0f);
                    pr.sizeDelta = new Vector2(cell.sizeDelta.x - 4f, -6f);
                }
            }
        }

        static string[] Names()
        {
            if (PcMultiplayerOptions.Active)
                return PcMultiplayerOptions.PageNames;
            switch (PcDisplayOptions.LangCode())
            {
                case "jp_kanji": return new[] { "ゲーム", "サウンド", "画面", "グラフィック", "操作", "エクストラ" };
                case "jp_kana": return new[] { "ゲーム", "サウンド", "がめん", "グラフィック", "そうさ", "エクストラ" };
                case "fr": return new[] { "Jeu", "Son", "Affichage", "Graphismes", "Commandes", "Extras" };
                case "it": return new[] { "Gioco", "Audio", "Schermo", "Grafica", "Comandi", "Extra" };
                case "de": return new[] { "Spiel", "Ton", "Anzeige", "Grafik", "Steuerung", "Extras" };
                case "es": return new[] { "Juego", "Sonido", "Pantalla", "Gráficos", "Controles", "Extras" };
                case "ko": return new[] { "게임", "사운드", "화면", "그래픽", "조작", "추가 기능" };
                case "sch": return new[] { "游戏", "声音", "画面", "图形", "操作", "额外" };
                case "tch": return new[] { "遊戲", "聲音", "畫面", "圖形", "操作", "額外" };
                default: return new[] { "Game", "Sound", "Display", "Graphics", "Controls", "Extras" };
            }
        }
    }
}
#endif
