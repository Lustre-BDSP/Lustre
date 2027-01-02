#if !SWITCH
// PC platform layer: display mode, resolution and frame rate, as the FIRST THREE rows of the in-game Options menu,
// + V-Sync as the fourth row (without it the screen tears visibly, e.g. in the opening video). NOT shipped code - the Switch game has a fixed output and 30 fps.
//
// Stored in <user folder>/settings.ini (PcSettingsIni, PcPaths): `display=windowed|borderless|fullscreen`, `resolution=<w>x<h>` and
// the frame-rate cap `fps=<n>` (0 = unlimited, PcFrameRate). NOT in the save data (CONFIG keeps the shipped layout). At boot the
// display entries are applied unless the command line sets the screen itself (-screen-fullscreen / -screen-width / -screen-height /
// -window-mode / -popupwindow); without them the player starts as Unity does (ProjectSettings: borderless full screen at the desktop
// resolution, or Unity's last-run memory).
//
// The Options rows (PcDisplayOptions) are clones of the shipped "WindowChange" row (arrow selector), so they look, move and sound like
// the shipped rows; SettingWindow / SettingMenuItem call in under `#if !SWITCH`. The clones are kept at the END of the list's children
// while the shipped loop maps child index -> ConfigID, then moved to the top. Their values are applied when the player saves the
// settings (the shipped "save these settings?" yes), discarded on "no"; the Y reset applies Borderless / desktop resolution /
// unlimited at once, like the shipped reset applies CONFIG at once. Pseudo ConfigIDs 100-102 mark the rows; they never reach CONFIG.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcDisplay
    {
        public enum Mode : int
        {
            Windowed = 0,
            Borderless = 1,
            FullScreen = 2,
        }

        public static Mode DefaultMode { get { return Mode.Borderless; } }   // = ProjectSettings fullscreenMode FullScreenWindow
        public static Vector2Int DefaultSize { get { return NativeSize; } }
        public static Vector2Int NativeSize { get { return new Vector2Int(Display.main.systemWidth, Display.main.systemHeight); } }

        static readonly string[] CommandLineScreenArgs = { "-screen-fullscreen", "-screen-width", "-screen-height", "-window-mode", "-popupwindow" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Mode mode;
            Vector2Int size;
            bool haveMode, haveSize;
            Read(out mode, out haveMode, out size, out haveSize);
            var args = Environment.GetCommandLineArgs();
            // our flags (PcArgs): --fullscreen / --borderless / --windowed, --width / --height - for this run, not saved
            bool flagMode = PcArgs.Has("--fullscreen") || PcArgs.Has("--borderless") || PcArgs.Has("--windowed");
            int fw = PcArgs.Int("--width", 0), fh = PcArgs.Int("--height", 0);
            if (flagMode || (fw > 0 && fh > 0))
            {
                Mode fm = PcArgs.Has("--fullscreen") ? Mode.FullScreen : PcArgs.Has("--windowed") ? Mode.Windowed
                    : PcArgs.Has("--borderless") ? Mode.Borderless : (haveMode ? mode : Current);
                var fs = fw > 0 && fh > 0 ? new Vector2Int(fw, fh) : (haveSize ? size : CurrentSize);
                PcConfig.Log("display: the command line sets " + Describe(fm, fs) + " for this run (settings.ini left as it is)");
                Apply(fm, fs, false);
                return;
            }
            string fromCommandLine = CommandLineScreenArgs.FirstOrDefault(a => args.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase)));
            if (fromCommandLine != null)
            {
                PcConfig.Log("display: the command line sets the screen (" + fromCommandLine + ") - settings.ini display / resolution not applied");
                return;
            }
            if (!haveMode && !haveSize)
            {
                PcConfig.Log("display: " + Describe(Current, CurrentSize) + " (settings.ini has no display / resolution; Options > Display Mode / Resolution sets them)");
                return;
            }
            Apply(haveMode ? mode : Current, haveSize ? size : CurrentSize, false);
        }

        // what the screen is now (a maximized window counts as Windowed)
        public static Mode Current
        {
            get
            {
                switch (Screen.fullScreenMode)
                {
                    case FullScreenMode.ExclusiveFullScreen: return Mode.FullScreen;
                    case FullScreenMode.FullScreenWindow: return Mode.Borderless;
                    default: return Mode.Windowed;
                }
            }
        }

        public static Vector2Int CurrentSize { get { return new Vector2Int(Screen.width, Screen.height); } }

        static FullScreenMode ToUnity(Mode mode)
        {
            switch (mode)
            {
                case Mode.FullScreen: return FullScreenMode.ExclusiveFullScreen;
                case Mode.Borderless: return FullScreenMode.FullScreenWindow;
                default: return FullScreenMode.Windowed;
            }
        }

        public static string Describe(Mode mode, Vector2Int size)
        {
            return mode + " " + size.x + "x" + size.y;
        }

        public static void Apply(Mode mode, Vector2Int size, bool save)
        {
            if (size.x <= 0 || size.y <= 0)
                size = NativeSize;
            Screen.SetResolution(size.x, size.y, ToUnity(mode));
            PcConfig.Log("display: " + Describe(mode, size) + (save ? " (saved to settings.ini)" : " (settings.ini)"));
            if (save)
                PcSettingsIni.Set("# display: windowed | borderless | fullscreen; resolution: <width>x<height> (Options > Display Mode / Resolution)",
                    "display=" + (mode == Mode.Windowed ? "windowed" : mode == Mode.Borderless ? "borderless" : "fullscreen"),
                    "resolution=" + size.x + "x" + size.y);
        }

        // every selectable size: the monitor's modes from 1280x720 up + the common 16:9 sizes that fit + the desktop size, ascending
        public static List<Vector2Int> Sizes(Vector2Int keep)
        {
            var native = NativeSize;
            var set = new HashSet<Vector2Int>();
            foreach (var r in Screen.resolutions)
                if (r.width >= 1280 && r.height >= 720 && r.width <= native.x && r.height <= native.y)
                    set.Add(new Vector2Int(r.width, r.height));
            foreach (var s in new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440),
                                      new Vector2Int(3200, 1800), new Vector2Int(3840, 2160) })
                if (s.x <= native.x && s.y <= native.y)
                    set.Add(s);
            set.Add(native);
            if (keep.x > 0 && keep.y > 0)
                set.Add(keep);
            return set.OrderBy(v => v.x).ThenBy(v => v.y).ToList();
        }

        static void Read(out Mode mode, out bool haveMode, out Vector2Int size, out bool haveSize)
        {
            mode = DefaultMode;
            size = Vector2Int.zero;
            haveMode = haveSize = false;
            string v = PcSettingsIni.Get("display");
            if (v != null)
            {
                haveMode = true;
                v = v.ToLowerInvariant();
                if (v == "windowed") mode = Mode.Windowed;
                else if (v == "borderless") mode = Mode.Borderless;
                else if (v == "fullscreen") mode = Mode.FullScreen;
                else haveMode = false;
            }
            v = PcSettingsIni.Get("resolution");
            if (v != null)
            {
                var p = v.ToLowerInvariant().Split('x');
                int w, h;
                if (p.Length == 2 && int.TryParse(p[0].Trim(), out w) && int.TryParse(p[1].Trim(), out h) && w >= 640 && h >= 360)
                {
                    size = new Vector2Int(w, h);
                    haveSize = true;
                }
            }
        }
    }

    // The three Options rows (called by Dpr.UI.SettingWindow under #if !SWITCH).
    public static class PcDisplayOptions
    {
        public const ConfigID ModeRow = (ConfigID)100;
        public const ConfigID SizeRow = (ConfigID)101;
        public const ConfigID FpsRow = (ConfigID)102;
        public const ConfigID VSyncRow = (ConfigID)103;
        public const ConfigID HdrRow = (ConfigID)109;      // (104-108: PcControlsOptions)
        const string TemplateRow = "WindowChange";   // the shipped arrow-selector row (ConfigID.WindowType)
        static readonly string[] RowNames = { "PcDisplayMode", "PcResolution", "PcFrameRate", "PcVSync", "PcHdr" };

        static List<Vector2Int> sizes = new List<Vector2Int>();
        static List<int> rates = new List<int>();     // frame-rate caps, 0 = unlimited (last)
        static int modeIndex, sizeIndex, rateIndex, vsyncIndex, hdrIndex;   // vsyncIndex / hdrIndex 0 = On, 1 = Off
        static SettingMenuItem modeItem, sizeItem, rateItem, vsyncItem, hdrItem;

        public static bool IsPcRow(SettingMenuItem item)
        {
            return item != null && (item.configId == ModeRow || item.configId == SizeRow || item.configId == FpsRow || item.configId == VSyncRow
                || item.configId == HdrRow);
        }

        static int CurrentCap
        {
            get
            {
#if PC_UNLOCKED_FPS
                return PcFrameRate.Cap;
#else
                return PcFrameClock.LogicRate;   // the shipped 30 fps: the row shows it and changes nothing
#endif
            }
        }

        /// <summary>The frame rate chosen in the open window (0: unlimited).</summary>
        public static int RateWanted => rateIndex < rates.Count ? rates[rateIndex] : CurrentCap;

        static bool CurrentVSync
        {
            get
            {
#if PC_UNLOCKED_FPS
                return PcFrameRate.VSync;
#else
                return true;   // the shipped pace runs on vSync (vSyncCount 2): the row shows On and changes nothing
#endif
            }
        }

        // (never on a phone: its screen can change while the page is open - a folding one - and that is no choice of the player's)
        static bool WindowChosen => !PcTarget.Phone && ((PcDisplay.Mode)modeIndex != PcDisplay.Current || sizes[sizeIndex] != PcDisplay.CurrentSize);

        // something chosen that is not in effect yet
        public static bool Pending
        {
            get
            {
                if (sizes.Count == 0 || rates.Count == 0)
                    return false;
                return WindowChosen || rates[rateIndex] != CurrentCap
                    || (vsyncIndex == 0) != CurrentVSync || (hdrIndex == 0) != PcHdr.Wanted || PcControlsOptions.Pending
                    || PcUpscalingOptions.Pending || PcQualityOptions.Pending || PcWaterOptions.Pending || PcEffectOptions.Pending || PcExtrasOptions.Pending || PcQolOptions.Pending || PcCameraOptions.Pending
                    || PcUiOptions.Pending || PcSoundOptions.Pending;
            }
        }

        // Before the shipped loop (child index = ConfigID): the PC rows of an earlier opening go back to the end of the list.
        public static void MoveRowsToEnd(Transform content)
        {
            foreach (var name in RowNames)
            {
                var t = content.Find(name);
                if (t != null)
                    t.SetAsLastSibling();
            }
            PcUpscalingOptions.MoveRowsToEnd(content);
            PcQualityOptions.MoveRowsToEnd(content);
            PcWaterOptions.MoveRowsToEnd(content);
            PcEffectOptions.MoveRowsToEnd(content);
            PcControlsOptions.MoveRowsToEnd(content);
            PcExtrasOptions.MoveRowsToEnd(content);
            PcQolOptions.MoveRowsToEnd(content);
            PcCameraOptions.MoveRowsToEnd(content);
            PcUiOptions.MoveRowsToEnd(content);
            PcSoundOptions.MoveRowsToEnd(content);
        }

        // After the shipped loop: creates (once per window instance) and sets up the four rows, puts them at the top of the list and
        // at the front of `activeItems`.
        public static void Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor)
        {
            var current = PcDisplay.CurrentSize;
            sizes = PcDisplay.Sizes(current);
            modeIndex = (int)PcDisplay.Current;
            sizeIndex = Math.Max(0, sizes.IndexOf(current));
            rates = Rates();
            rateIndex = Math.Max(0, rates.IndexOf(CurrentCap));
            vsyncIndex = CurrentVSync ? 0 : 1;
            hdrIndex = PcHdr.Wanted ? 0 : 1;

            modeItem = Row(content, RowNames[0], cursor);
            sizeItem = Row(content, RowNames[1], cursor);
            rateItem = Row(content, RowNames[2], cursor);
            vsyncItem = Row(content, RowNames[3], cursor);
            hdrItem = Row(content, RowNames[4], cursor);
            if (modeItem == null || sizeItem == null || rateItem == null || vsyncItem == null || hdrItem == null)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] display options: no '" + TemplateRow + "' row to clone");
                return;
            }
            var lang = Strings.Lang();
            modeItem.SetupPc(ModeRow, Strings.Get(lang, Strings.Key.TitleMode),
                new[] { Strings.Get(lang, Strings.Key.Windowed), Strings.Get(lang, Strings.Key.Borderless), Strings.Get(lang, Strings.Key.FullScreen) },
                modeIndex, onValueChanged);
            sizeItem.SetupPc(SizeRow, Strings.Get(lang, Strings.Key.TitleResolution), sizes.Select(s => s.x + " x " + s.y).ToArray(), sizeIndex, onValueChanged);
            string unlimited = Strings.Get(lang, Strings.Key.Unlimited);
            rateItem.SetupPc(FpsRow, Strings.Get(lang, Strings.Key.TitleFps), rates.Select(r => r > 0 ? r + " FPS" : unlimited).ToArray(), rateIndex, onValueChanged);
            vsyncItem.SetupPc(VSyncRow, Strings.Get(lang, Strings.Key.TitleVSync), new[] { Strings.Get(lang, Strings.Key.On), Strings.Get(lang, Strings.Key.Off) },
                vsyncIndex, onValueChanged);
            // HDR: greyed out (and shown Off) where the system reports no HDR display - the setting is kept for a display that does
            bool hdr = PcHdr.RowEnabled;
            hdrItem.SetupPc(HdrRow, Strings.Get(lang, Strings.Key.TitleHdr), new[] { Strings.Get(lang, Strings.Key.On), Strings.Get(lang, Strings.Key.Off) },
                hdr ? hdrIndex : 1, onValueChanged);
            hdrItem.SetPcLocked(!hdr);

            // a phone has no window, one screen size, always swaps with its screen, and HDR was never tried on one: the frame rate only
            var display = PcTarget.Phone ? new[] { rateItem } : new[] { modeItem, sizeItem, rateItem, vsyncItem, hdrItem };
            foreach (var item in new[] { modeItem, sizeItem, rateItem, vsyncItem, hdrItem })
                if (Array.IndexOf(display, item) < 0)
                {
                    item.transform.SetAsLastSibling();
                    item.gameObject.SetActive(false);
                }
            for (int i = 0; i < display.Length; i++)
                display[i].transform.SetSiblingIndex(i);
            activeItems.InsertRange(0, display);
            // render scale / upscaler (the URP port), then the fast-forward and binding rows (uDPRE 0.5.15)
            int upscaling = PcUpscalingOptions.Open(content, activeItems, onValueChanged, cursor, display.Length);
            upscaling += PcQualityOptions.Open(content, activeItems, onValueChanged, cursor, display.Length + upscaling);    // (Graphics page: shadows, mirrors)
            upscaling += PcWaterOptions.Open(content, activeItems, onValueChanged, cursor, display.Length + upscaling);      // (Graphics page: water)
            upscaling += PcEffectOptions.Open(content, activeItems, onValueChanged, cursor, display.Length + upscaling);     // (Graphics page: image effects)
            PcControlsOptions.Open(content, activeItems, onValueChanged, cursor, display.Length + upscaling);
            PcQolOptions.Open(content, activeItems, onValueChanged, cursor, activeItems.Count);       // (Game / Controls pages: quality of life)
            PcCameraOptions.Open(content, activeItems, onValueChanged, cursor, activeItems.Count);    // (Controls page: Field Camera)
            PcExtrasOptions.Open(content, activeItems, onValueChanged, cursor, activeItems.Count);    // (their own page: Extras)
            PcUiOptions.Open(content, activeItems, onValueChanged, cursor);     // (UI Area after HDR, Button Prompts after the controls rows)
            PcSoundOptions.Open(content, activeItems, onValueChanged, cursor);  // (Linux: Sound Output after the volume rows)
        }

        // 30 (the shipped pace), the common display rates, the monitor's own rate, the current cap, then Unlimited
        static List<int> Rates()
        {
#if PC_UNLOCKED_FPS
            if (PcTarget.Android)
                return new List<int> { 30, 60, 90, 120, 0 };
            var set = new HashSet<int> { 30, 60, 120, 144, 165, 240 };
            int refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            if (refresh > 30)
                set.Add(refresh);
            if (PcTarget.Phone)
                set.RemoveWhere(r => r > Mathf.Max(60, refresh));
            if (PcFrameRate.Cap > 0)
                set.Add(PcFrameRate.Cap);
            var list = set.OrderBy(x => x).ToList();
            list.Add(0);
            return list;
#else
            return new List<int> { PcFrameClock.LogicRate };
#endif
        }

        // a clone of the shipped arrow-selector row named `name` (found again when the window opens a second time)
        public static SettingMenuItem Row(Transform content, string name, Transform cursor)
        {
            var existing = content.Find(name);
            if (existing != null)
                return existing.GetComponent<SettingMenuItem>();
            var template = content.Find(TemplateRow);
            if (template == null)
                return null;
            // the menu cursor is parented to the selected row: never clone it along
            Transform cursorParent = null;
            if (cursor != null && cursor.IsChildOf(template))
            {
                cursorParent = cursor.parent;
                cursor.SetParent(content.parent, false);
            }
            var go = UnityEngine.Object.Instantiate(template.gameObject, content, false);
            if (cursorParent != null)
                cursor.SetParent(cursorParent, false);
            go.name = name;
            go.transform.SetAsLastSibling();
            go.SetActive(true);
            return go.GetComponent<SettingMenuItem>();
        }

        // SettingWindow.OnMenuItemValueChaged: true = a PC row (CONFIG untouched)
        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (item.configId == ModeRow)
                modeIndex = item.selectIndex;
            else if (item.configId == SizeRow)
                sizeIndex = item.selectIndex;
            else if (item.configId == FpsRow)
            {
                rateIndex = item.selectIndex;
                PcControlsOptions.RateChanged();
            }
            else if (item.configId == VSyncRow)
                vsyncIndex = item.selectIndex;
            else if (item.configId == HdrRow)
            {
                if (PcHdr.RowEnabled)              // (greyed out it shows Off: a saved hdr=1 is kept for a display that has HDR)
                    hdrIndex = item.selectIndex;
            }
            else if (PcUpscalingOptions.OnValueChanged(item))
                return true;
            else if (PcQualityOptions.OnValueChanged(item))
                return true;
            else if (PcWaterOptions.OnValueChanged(item))
                return true;
            else if (PcEffectOptions.OnValueChanged(item))
                return true;
            else if (PcExtrasOptions.OnValueChanged(item))
                return true;
            else if (PcQolOptions.OnValueChanged(item))
                return true;
            else if (PcCameraOptions.OnValueChanged(item))
                return true;
            else if (PcUiOptions.OnValueChanged(item))
                return true;
            else if (PcSoundOptions.OnValueChanged(item))
                return true;
            else
                return PcControlsOptions.OnValueChanged(item);
            return true;
        }

        // the shipped "save these settings?" yes
        public static void Accept()
        {
            PcControlsOptions.Accept();
            PcUpscalingOptions.Accept();
            PcQualityOptions.Accept();
            PcWaterOptions.Accept();
            PcEffectOptions.Accept();
            PcExtrasOptions.Accept();
            PcQolOptions.Accept();
            PcCameraOptions.Accept();
            PcUiOptions.Accept();
            PcSoundOptions.Accept();
            if (sizes.Count == 0 || rates.Count == 0)
                return;
            if (WindowChosen)
                PcDisplay.Apply((PcDisplay.Mode)modeIndex, sizes[sizeIndex], true);
#if PC_UNLOCKED_FPS
            if (rates[rateIndex] != PcFrameRate.Cap)
                PcFrameRate.SetCap(rates[rateIndex], true);
            if ((vsyncIndex == 0) != PcFrameRate.VSync)
                PcFrameRate.SetVSync(vsyncIndex == 0, true);
#endif
            if ((hdrIndex == 0) != PcHdr.Wanted)
                PcHdr.Set(hdrIndex == 0, true);
        }

        // the shipped Y reset: Borderless, the desktop resolution, Unlimited, V-Sync on - applied at once
        public static void ResetToDefault()
        {
            PcControlsOptions.ResetToDefault();
            PcUpscalingOptions.ResetToDefault();
            PcQualityOptions.ResetToDefault();
            PcWaterOptions.ResetToDefault();
            PcEffectOptions.ResetToDefault();
            PcExtrasOptions.ResetToDefault();
            PcQolOptions.ResetToDefault();
            PcCameraOptions.ResetToDefault();
            PcUiOptions.ResetToDefault();
            PcSoundOptions.ResetToDefault();
            if (modeItem == null || sizeItem == null || rateItem == null || vsyncItem == null || sizes.Count == 0 || rates.Count == 0)
                return;
            if (PcTarget.Phone)
            {
                rateIndex = Math.Max(0, rates.IndexOf(60));            // (PcFrameRate's own start on a phone)
                rateItem.SetSelectIndex(rateIndex, true, false);
                PcControlsOptions.RateChanged();
                Accept();
                return;
            }
            modeIndex = (int)PcDisplay.DefaultMode;
            int i = sizes.IndexOf(PcDisplay.DefaultSize);
            sizeIndex = i >= 0 ? i : sizes.Count - 1;
            rateIndex = rates.Count - 1;   // Unlimited (the default); the shipped-pace build has the one entry 30
            modeItem.SetSelectIndex(modeIndex, true, false);
            sizeItem.SetSelectIndex(sizeIndex, true, false);
            rateItem.SetSelectIndex(rateIndex, true, false);
            vsyncIndex = 0;
            vsyncItem.SetSelectIndex(vsyncIndex, true, false);
            hdrIndex = 1;     // HDR off
            if (hdrItem != null)
                hdrItem.SetSelectIndex(hdrIndex, true, false);
            Accept();
        }

        // the description under the list for a PC row (null = a shipped row): a text model built like a shipped two-line option
        // description (style + attributes of SS_option_005; word widths -1 = measured at runtime with the current font)
        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            PcQualityOptions.Selected(item);            // (the HDR test pattern follows the cursor)
            if (PcControlsOptions.Owns(item))
                return PcControlsOptions.Description(item, optionFile);
            if (PcUpscalingOptions.Owns(item))
                return PcUpscalingOptions.Description(item, optionFile);
            if (PcQualityOptions.Owns(item))
                return PcQualityOptions.Description(item, optionFile);
            if (PcWaterOptions.Owns(item))
                return PcWaterOptions.Description(item, optionFile);
            if (PcEffectOptions.Owns(item))
                return PcEffectOptions.Description(item, optionFile);
            if (PcExtrasOptions.Owns(item))
                return PcExtrasOptions.Description(item, optionFile);
            if (PcQolOptions.Owns(item))
                return PcQolOptions.Description(item, optionFile);
            if (PcCameraOptions.Owns(item))
                return PcCameraOptions.Description(item, optionFile);
            if (PcUiOptions.Owns(item))
                return PcUiOptions.Description(item, optionFile);
            if (PcSoundOptions.Owns(item))
                return PcSoundOptions.Description(item, optionFile);
            if (!IsPcRow(item) || optionFile == null)
                return null;
            var lang = Strings.Lang();
            Strings.Key k1, k2;
            if (item.configId == ModeRow) { k1 = Strings.Key.DescMode1; k2 = Strings.Key.DescMode2; }
            else if (item.configId == SizeRow) { k1 = Strings.Key.DescRes1; k2 = Strings.Key.DescRes2; }
            else if (item.configId == FpsRow)
            {
                if (PcTarget.Android)
                {
                    describedRefresh = PcFrameRate.Refresh();
                    return TextModel(item, optionFile, string.Format(Strings.Get(lang, Strings.Key.DescScreenRate), describedRefresh),
                        string.Format(Strings.Get(lang, Strings.Key.DescRateLimit), PcFrameRate.MobileLimit(RateWanted, describedRefresh).ToString("0.#")));
                }
                k1 = Strings.Key.DescFps1;
                k2 = Strings.Key.DescFps2;
            }
            else if (item.configId == HdrRow)
            {
                if (item.isPcLocked) { k1 = Strings.Key.DescHdrNone1; k2 = Strings.Key.DescHdrNone2; }
                else { k1 = Strings.Key.DescHdr1; k2 = Strings.Key.DescHdr2; }
            }
            else { k1 = Strings.Key.DescVSync1; k2 = Strings.Key.DescVSync2; }
            return TextModel(item, optionFile, Strings.Get(lang, k1), Strings.Get(lang, k2));
        }

        static int describedRefresh;

        internal static void RefreshRateDescription(SettingWindow window, SettingMenuItem item)
        {
            if (PcTarget.Android && item != null && item.configId == FpsRow && describedRefresh != PcFrameRate.Refresh())
                window.PcRefreshDescription();
        }

        internal static string OffLabel => Strings.Get(Strings.Lang(), Strings.Key.Off);

        // the shipped description the PC rows' ones are made like: its text size, width and attributes
        static LabelData Shipped(MessageMsgFile optionFile)
        {
            return optionFile.GetAllLabelDataArray().FirstOrDefault(x => x != null && x.labelName == "SS_option_005");
        }

        /// <summary>A line's width in the description box, in the font it is drawn with, and the width the box has (the game shrinks
        /// the letters of a box with a wider line).</summary>
        public static Func<string, float> LineWidth(MessageMsgFile optionFile, out float max)
        {
            var style = Shipped(optionFile)?.styleInfo;
            var lang = optionFile.LanguageID;
            var info = FontManager.Instance != null ? FontManager.Instance.GetFontAssetInfoByLangId(lang) : null;
            max = style != null ? style.maxWidth : 0f;
            if (style == null || max <= 0f || info == null || info.fontAsset == null || info.fontAsset.creationSettings.pointSize <= 0)
                return null;
            float scale = style.fontSize / (float)info.fontAsset.creationSettings.pointSize;
            return s => string.IsNullOrEmpty(s) ? 0f : Mathf.Floor(MessageHelper.CheckMessageWidth(info, s, scale));
        }

        /// <summary>A description of one text, on the box's two lines (PcTextLines).</summary>
        public static MessageTextParseDataModel HelpModel(SettingMenuItem item, MessageMsgFile optionFile, string text)
        {
            return TextModel(item, optionFile, text, "");
        }

        // A two-line description text model built like a shipped option description (style + attributes of SS_option_005; word
        // widths -1 = measured at runtime with the current font). Lines too wide for the box are broken anew.
        public static MessageTextParseDataModel TextModel(SettingMenuItem item, MessageMsgFile optionFile, string line1, string line2)
        {
            var src = Shipped(optionFile);
            var width = LineWidth(optionFile, out float max);
            if (width != null)
                PcTextLines.Lay(ref line1, ref line2, max, width);
            var label = new LabelData
            {
                labelIndex = src != null ? src.labelIndex : 0,
                arrayIndex = src != null ? src.arrayIndex : 0,
                labelName = "PC_" + item.configId,
                styleInfo = src != null ? src.styleInfo : new StyleInfo { fontSize = 54, maxWidth = 1080, colorIndex = -1 },
                attributeValueArray = src != null ? src.attributeValueArray : new int[0],
                tagDataArray = new TagData[0],
                // one line when there is no second: the message window's text view throws on an empty last line (and then never
                // finishes, so the options window takes no more input)
                wordDataArray = string.IsNullOrEmpty(line2)
                    ? new[] { new WordData { patternID = MessageEnumData.WordDataPatternID.Str, eventID = MessageEnumData.MsgEventID.End, str = line1 ?? "", strWidth = -1f } }
                    : new[]
                    {
                        new WordData { patternID = MessageEnumData.WordDataPatternID.Event, eventID = MessageEnumData.MsgEventID.NewLine, str = line1 ?? "", strWidth = -1f },
                        new WordData { patternID = MessageEnumData.WordDataPatternID.Str, eventID = MessageEnumData.MsgEventID.End, str = line2, strWidth = -1f },
                    },
            };
            var model = new MessageTextParseDataModel();
            model.SetLabelData(label, optionFile.LanguageID);
            return model;
        }

        // The string-table code of the game's current language (Japanese: kana or kanji, as the game's setting).
        public static string LangCode() { return Strings.Code(Strings.Lang()); }

        // s, or `fallback` (English) when the current font cannot draw s.
        public static string Drawable(string s, string fallback)
        {
            try
            {
                if (FontManager.Instance != null && MessageHelper.ExistMissingChara(Strings.Lang(), s))
                    return fallback;
            }
            catch (Exception)
            {
                return fallback;
            }
            return s;
        }

        // The row texts in the game's nine languages (+ Japanese kana mode). A string the current font cannot draw falls back to English.
        static class Strings
        {
            public enum Key
            {
                TitleMode, TitleResolution, Windowed, Borderless, FullScreen, DescMode1, DescMode2, DescRes1, DescRes2,
                TitleFps, Unlimited, DescFps1, DescFps2,
                TitleVSync, On, Off, DescVSync1, DescVSync2,
                TitleHdr, DescHdr1, DescHdr2, DescHdrNone1, DescHdrNone2,
                DescScreenRate, DescRateLimit,                                // (Android: the screen's rate now, and what it leaves of the choice)
            }

            static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
            {
                { "en", new[] { "Display Mode", "Resolution", "Windowed", "Borderless Window", "Full Screen",
                                "Choose whether the game is shown in a window,", "a borderless window, or full screen.",
                                "Choose the resolution the game is shown at.", "Display changes apply when you save settings.",
                                "Frame Rate", "Unlimited",
                                "Choose the frame rate limit. 30 FPS matches", "the original game; higher rates look smoother.",
                                "V-Sync", "On", "Off",
                                "On: the picture never tears when things move.", "Off: the game answers a little faster.",
                                "HDR", "Uses the HDR mode of your display.", "Applies when you save settings.", "Not available: the system reports", "no HDR display support.",
                                "The screen now runs at {0} Hz.", "The game can reach {0} FPS at this setting." } },
                { "jp_kanji", new[] { "画面モード", "解像度", "ウィンドウ", "ボーダーレスウィンドウ", "フルスクリーン",
                                "ウィンドウ、ボーダーレス、フルスクリーンの", "どれで　表示するか　選べます。",
                                "ゲーム画面の　解像度を　選べます。", "設定を　保存すると　画面に　反映されます。",
                                "フレームレート", "無制限",
                                "フレームレートの　上限を　選べます。", "30 FPSが　もとの　ゲームと　同じです。",
                                "垂直同期", "オン", "オフ",
                                "モニターに　合わせて　表示し　画面の", "ずれ（ティアリング）を　防ぎます。",
                                "HDR", "ディスプレイの　HDRモードを　使います。", "設定を　保存すると　反映されます。", "使用できません：　システムが", "HDR表示に　対応していません。",
                                "現在の　画面は　{0} Hzです。", "この設定では　最大{0} FPSです。" } },
                { "jp_kana", new[] { "がめんモード", "かいぞうど", "ウィンドウ", "ボーダーレスウィンドウ", "フルスクリーン",
                                "ウィンドウ、ボーダーレス、フルスクリーンの", "どれで　ひょうじするか　えらべます。",
                                "がめんの　かいぞうどを　えらべます。", "せっていを　ほぞんすると　かわります。",
                                "フレームレート", "むせいげん",
                                "フレームレートの　じょうげんです。", "30 FPSが　もとの　ゲームと　おなじ。",
                                "すいちょくどうき", "オン", "オフ",
                                "モニターに　あわせて　ひょうじし、", "がめんの　ずれを　ふせぎます。",
                                "HDR", "がめんの　HDRモードを　つかいます。", "せっていを　ほぞんすると　かわります。", "つかえません：　システムが", "HDRひょうじに　たいおうしていません。",
                                "いまの　がめんは　{0} Hzです。", "この　せっていでは　さいだい{0} FPSです。" } },
                { "fr", new[] { "Mode d'affichage", "Résolution", "Fenêtré", "Fenêtre sans bordure", "Plein écran",
                                "Choisissez d'afficher le jeu dans une fenêtre,", "une fenêtre sans bordure ou en plein écran.",
                                "Choisissez la résolution d'affichage du jeu.", "Appliquée à l'enregistrement des réglages.",
                                "Fréquence d'images", "Illimitée",
                                "Choisissez la fréquence d'images maximale.", "30 FPS correspond au jeu d'origine.",
                                "Synchro verticale", "Activée", "Désactivée",
                                "Synchronise l'image avec l'écran pour", "éviter les déchirures d'image.",
                                "HDR", "Utilise le mode HDR de l'écran.", "Appliqué à l'enregistrement des réglages.", "Indisponible : le système ne signale", "aucune prise en charge de l'affichage HDR.",
                                "L'écran est actuellement à {0} Hz.", "Le jeu peut atteindre {0} FPS avec ce réglage." } },
                { "it", new[] { "Modalità schermo", "Risoluzione", "In finestra", "Finestra senza bordi", "Schermo intero",
                                "Scegli se mostrare il gioco in una finestra,", "in una finestra senza bordi o a schermo intero.",
                                "Scegli la risoluzione del gioco.", "Le modifiche si applicano al salvataggio.",
                                "Frequenza fotogrammi", "Illimitata",
                                "Scegli la frequenza massima dei fotogrammi.", "30 FPS corrisponde al gioco originale.",
                                "V-Sync", "Attivo", "Disattivo",
                                "Sincronizza le immagini con lo schermo", "per evitare lo screen tearing.",
                                "HDR", "Usa la modalità HDR dello schermo.", "Le modifiche si applicano al salvataggio.", "Non disponibile: il sistema non segnala", "il supporto per gli schermi HDR.",
                                "Lo schermo è ora a {0} Hz.", "Con questa opzione il gioco arriva a {0} FPS." } },
                { "de", new[] { "Anzeigemodus", "Auflösung", "Fenster", "Randloses Fenster", "Vollbild",
                                "Wähle, ob das Spiel in einem Fenster, in einem", "randlosen Fenster oder im Vollbild läuft.",
                                "Wähle die Auflösung, in der das Spiel läuft.", "Änderungen gelten nach dem Speichern.",
                                "Bildrate", "Unbegrenzt",
                                "Wähle die maximale Bildrate.", "30 FPS entspricht dem Originalspiel.",
                                "V-Sync", "An", "Aus",
                                "Gleicht die Bilder an den Monitor an,", "damit kein Screen-Tearing entsteht.",
                                "HDR", "Nutzt den HDR-Modus des Bildschirms.", "Änderungen gelten nach dem Speichern.", "Nicht verfügbar: Das System meldet", "keine Unterstützung für HDR-Anzeige.",
                                "Der Bildschirm läuft gerade mit {0} Hz.", "Damit sind bis zu {0} FPS möglich." } },
                { "es", new[] { "Modo de pantalla", "Resolución", "Ventana", "Ventana sin bordes", "Pantalla completa",
                                "Elige si quieres ver el juego en una ventana,", "en una ventana sin bordes o a pantalla completa.",
                                "Elige la resolución con la que se ve el juego.", "Los cambios se aplican al guardar los ajustes.",
                                "Tasa de fotogramas", "Ilimitada",
                                "Elige la tasa máxima de fotogramas.", "30 FPS es la del juego original.",
                                "V-Sync", "Activada", "Desactivada",
                                "Sincroniza la imagen con el monitor", "para evitar cortes en la pantalla.",
                                "HDR", "Usa el modo HDR de la pantalla.", "Los cambios se aplican al guardar los ajustes.", "No disponible: el sistema no indica", "compatibilidad con pantallas HDR.",
                                "La pantalla funciona ahora a {0} Hz.", "Con este ajuste el juego llega a {0} FPS." } },
                { "ko", new[] { "화면 모드", "해상도", "창 모드", "테두리 없는 창", "전체 화면",
                                "창 모드, 테두리 없는 창, 전체 화면 중", "어떻게 표시할지 선택할 수 있습니다.",
                                "게임 화면의 해상도를 선택할 수 있습니다.", "설정을 저장하면 변경 사항이 적용됩니다.",
                                "프레임 레이트", "제한 없음",
                                "프레임 레이트의 상한을 선택할 수 있습니다.", "30 FPS가 원래 게임과 같습니다.",
                                "수직 동기화", "켜기", "끄기",
                                "모니터와 화면을 동기화하여", "화면 찢어짐을 방지합니다.",
                                "HDR", "디스플레이의 HDR 모드를 사용합니다.", "설정을 저장하면 변경 사항이 적용됩니다.", "사용할 수 없음: 시스템에서", "HDR 디스플레이 지원이 확인되지 않습니다.",
                                "현재 화면은 {0} Hz입니다.", "이 설정에서는 최대 {0} FPS입니다." } },
                { "sch", new[] { "显示模式", "分辨率", "窗口", "无边框窗口", "全屏",
                                "可以选择以窗口、无边框窗口或全屏", "的方式显示游戏。",
                                "可以选择游戏画面的分辨率。", "保存设置后即会生效。",
                                "帧率", "无限制",
                                "可以选择帧率上限。", "30 FPS与原版游戏相同。",
                                "垂直同步", "开", "关",
                                "使画面与显示器同步，", "防止画面撕裂。",
                                "HDR", "使用显示器的HDR模式。", "保存设置后即会生效。", "无法使用：系统未报告", "支持HDR显示。",
                                "屏幕当前为{0} Hz。", "此设置下最高可达{0} FPS。" } },
                { "tch", new[] { "顯示模式", "解析度", "視窗", "無邊框視窗", "全螢幕",
                                "可以選擇以視窗、無邊框視窗或全螢幕", "的方式顯示遊戲。",
                                "可以選擇遊戲畫面的解析度。", "儲存設定後即會生效。",
                                "幀率", "無限制",
                                "可以選擇幀率上限。", "30 FPS與原版遊戲相同。",
                                "垂直同步", "開", "關",
                                "使畫面與螢幕同步，", "防止畫面撕裂。",
                                "HDR", "使用螢幕的HDR模式。", "儲存設定後即會生效。", "無法使用：系統未回報", "支援HDR顯示。",
                                "螢幕目前為{0} Hz。", "此設定下最高可達{0} FPS。" } },
            };

            public static MessageEnumData.MsgLangId Lang()
            {
                return UIManager.GetCurrentLangId();
            }

            public static string Code(MessageEnumData.MsgLangId lang)
            {
                string code;
                switch (lang)
                {
                    case MessageEnumData.MsgLangId.JPN:
                        code = MessageManager.Instance != null && !MessageManager.Instance.IsKanji ? "jp_kana" : "jp_kanji";
                        break;
                    case MessageEnumData.MsgLangId.FRA: code = "fr"; break;
                    case MessageEnumData.MsgLangId.ITA: code = "it"; break;
                    case MessageEnumData.MsgLangId.DEU: code = "de"; break;
                    case MessageEnumData.MsgLangId.ESP: code = "es"; break;
                    case MessageEnumData.MsgLangId.KOR: code = "ko"; break;
                    case MessageEnumData.MsgLangId.SCH: code = "sch"; break;
                    case MessageEnumData.MsgLangId.TCH: code = "tch"; break;
                    default: code = "en"; break;
                }
                return code;
            }

            public static string Get(MessageEnumData.MsgLangId lang, Key key)
            {
                string code = Code(lang);
                string s = table[code][(int)key];
                if (code != "en")
                {
                    try
                    {
                        if (FontManager.Instance != null && MessageHelper.ExistMissingChara(lang, s))
                            s = table["en"][(int)key];
                    }
                    catch (Exception)
                    {
                        s = table["en"][(int)key];
                    }
                }
                return s;
            }
        }
    }
}
#endif
