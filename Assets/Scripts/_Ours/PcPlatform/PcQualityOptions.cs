#if !SWITCH
// PC platform layer: the graphics quality rows of the Options window (Graphics page after the upscaling rows, before the image
// effects; Display page rows after HDR). The reflections are MirrorPlane's
// 512 texture raised with the render resolution, not URP's SSR.
//
//   Shadow Quality      Original / High / Ultra     PcShadowSettings.SetQuality: High = 4 cascades, a 4096 shadow map at least and
//                                                   the High soft-shadow filter; Ultra = High + PCSS (soft edges that harden near
//                                                   the caster). ~+0.1 ms (High), +0.5-1 ms (Ultra) at 2560x1440 on an RX 7900 XTX
//   Shadow Distance     x1 / x1.5 / x2              the game's per-scene shadow distance times this (0 indoors stays 0)
//   Mirror Reflections  Original / High             MirrorPlane (the mirror floors - Pokemon Centers, the League - and the water
//                                                   reflections): Original 512 x 512 as shipped; High = the 3D view's resolution
//                                                   (the screen's x render scale), at most 2048 on the long side (FitMirror)
//   Texture Filtering   Original / Trilinear / 4x / 8x / 16x   PcTextureFiltering: the game's textures are bilinear with
//                                                   anisotropy 1 (mip bands on slanted ground); Trilinear blends the mip levels, 4x-16x
//                                                   add anisotropic filtering (with trilinear). Cost ~0 on a desktop GPU
// Original everywhere is the game as made (the default). Phones have the same rows, all but the two of the HDR output, which no phone has yet.
// settings.ini: shadow_quality=original|high|ultra, shadow_distance=1|1.5|2, mirror_quality=original|high,
// texture_filtering=original|trilinear|4x|8x|16x (`--set` for one run);
// applied with the window's "save these settings?" yes, from the next frame on.
using System;
using System.Collections.Generic;
using System.Globalization;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcQualityOptions
    {
        // ConfigID: the graphics ranges 180-189 (Graphics page) and 260-269 (Display page rows)
        public const int FirstRow = 180, DisplayFirstRow = 260;
        public const int MirrorMaxSize = 2048;

        // one row: its settings.ini key and values (index 0 = Original, the default), the shown values, its page
        sealed class Opt
        {
            public string Name, Ini, Log;
            public string[] IniValues;
            public Key Title, Desc;                 // Desc and Desc + 1: the two description lines
            public Func<string[]> Labels;
            public bool DisplayPage;                // Display page (else Graphics)
            public bool Hdr;                        // greyed out without HDR output (the HDR row's own rule, PcHdr.RowEnabled); no row on phones
            public bool Offered => !Hdr || !PcTarget.Phone;
            public int Id;                          // ConfigID (set in the static constructor)
            public int Default;                     // the original value's index (the game / the port as before)
            public int Current, Chosen;
            public SettingMenuItem Item;
        }

        static readonly float[] Distances = { 1f, 1.5f, 2f };
        static readonly int[] Anisotropy = { 0, 0, 4, 8, 16 };      // per Texture Filtering value (0: none of ours)
        const int ShadowOpt = 0, DistanceOpt = 1, MirrorOpt = 2, TextureOpt = 3, PhotoOpt = 4, PaperOpt = 5, PeakOpt = 6, BrightOpt = 7, FlashOpt = 8;
        static readonly Opt[] Opts =
        {
            new Opt { Name = "PcShadowQuality", Ini = "shadow_quality", IniValues = new[] { "original", "high", "ultra" }, Log = "shadows",
                      Title = Key.TitleShadows, Desc = Key.DescShadows1, Labels = () => new[] { S(Key.Original), S(Key.High), S(Key.Ultra) } },
            new Opt { Name = "PcShadowDistance", Ini = "shadow_distance", IniValues = new[] { "1", "1.5", "2" }, Log = "shadow distance",
                      Title = Key.TitleDistance, Desc = Key.DescDistance1, Labels = () => new[] { "x1", "x1.5", "x2" } },
            new Opt { Name = "PcMirrorQuality", Ini = "mirror_quality", IniValues = new[] { "original", "high" }, Log = "mirrors",
                      Title = Key.TitleMirrors, Desc = Key.DescMirrors1, Labels = () => new[] { S(Key.Original), S(Key.High) } },
            new Opt { Name = "PcTextureFiltering", Ini = "texture_filtering", IniValues = new[] { "original", "trilinear", "4x", "8x", "16x" },
                      Log = "texture filtering", Title = Key.TitleTextures, Desc = Key.DescTextures1,
                      Labels = () => new[] { S(Key.Original), S(Key.Trilinear), "4x", "8x", "16x" } },
            new Opt { Name = "PcPhotoMode", Ini = "photo_mode", IniValues = new[] { "off", "on" }, Log = "photo mode",
                      Title = Key.TitlePhoto, Desc = Key.DescPhoto1, Labels = () => new[] { S(Key.Off), S(Key.On) } },
            // Display page, after HDR: the Linux HDR output's calibration (PcHdrLinux: hdr_nits / hdr_peak_nits; defaults 203 / 600)
            new Opt { Name = "PcHdrPaperWhite", Ini = "hdr_nits", IniValues = new[] { "80", "100", "150", "203", "250", "300", "400" }, Default = 3,
                      Log = "HDR paper white", Title = Key.TitlePaperWhite, Desc = Key.DescPaperWhite1, DisplayPage = true, Hdr = true,
                      Labels = () => Array.ConvertAll(Opts[PaperOpt].IniValues, v => v + " nits") },
            new Opt { Name = "PcHdrPeak", Ini = "hdr_peak_nits", IniValues = new[] { "0", "400", "600", "800", "1000", "1500", "2000" }, Default = 2,
                      Log = "HDR highlights", Title = Key.TitlePeak, Desc = Key.DescPeak1, DisplayPage = true, Hdr = true,
                      Labels = () => Array.ConvertAll(Opts[PeakOpt].IniValues, v => v == "0" ? S(Key.Off) : v + " nits") },
            // Display page: the 3D views' brightness (a gamma curve) and the flash limiter (PcScreenAdjust)
            new Opt { Name = "PcBrightness", Ini = "brightness", IniValues = new[] { "-2", "-1", "0", "1", "2" }, Default = PcScreenAdjust.BrightnessDefault,
                      Log = "brightness", Title = Key.TitleBrightness, Desc = Key.DescBrightness1, DisplayPage = true,
                      Labels = () => new[] { "-2", "-1", "0", "+1", "+2" } },
            new Opt { Name = "PcReduceFlashing", Ini = "reduce_flashing", IniValues = new[] { "off", "on" }, Log = "reduce flashing",
                      Title = Key.TitleFlashing, Desc = Key.DescFlashing1, DisplayPage = true, Labels = () => new[] { S(Key.Off), S(Key.On) } },
        };

        public static int Count => Opts.Length;

        static PcQualityOptions()
        {
            int g = FirstRow, d = DisplayFirstRow;
            foreach (var o in Opts)
                o.Id = o.DisplayPage ? d++ : g++;
        }

        static Opt OptOf(ConfigID id)
        {
            foreach (var o in Opts)
                if (o.Id == (int)id)
                    return o;
            return null;
        }

        static bool loaded;

        public static int ShadowQuality { get { Load(); return Opts[ShadowOpt].Current; } }
        public static float ShadowDistance { get { Load(); return Distances[Opts[DistanceOpt].Current]; } }
        public static bool MirrorHigh { get { Load(); return Opts[MirrorOpt].Current > 0; } }
        public static int TextureFiltering { get { Load(); return Opts[TextureOpt].Current; } }

        static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            foreach (var o in Opts)
                o.Current = o.Offered ? Parse(o, PcSettingsIni.Get(o.Ini)) : o.Default;
            Apply();
        }

        // an ini value: one of the row's values (case-insensitive; numbers compared as numbers, "x2" = "2"), or its index
        static int Parse(Opt o, string v)
        {
            if (string.IsNullOrEmpty(v))
                return o.Default;
            v = v.Trim().ToLowerInvariant();
            int i = Array.IndexOf(o.IniValues, v);
            if (i >= 0)
                return i;
            if (float.TryParse(v.TrimStart('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                for (int k = 0; k < o.IniValues.Length; k++)
                    if (float.TryParse(o.IniValues[k].TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out float g) && Mathf.Abs(f - g) < 0.01f)
                        return k;
            return int.TryParse(v, out i) && i >= 0 && i < o.IniValues.Length ? i : o.Default;
        }

        // the values in effect -> the renderer (mirrors read MirrorHigh each time they render)
        static void Apply()
        {
            PcShadowSettings.SetQuality(Opts[ShadowOpt].Current, Distances[Opts[DistanceOpt].Current]);
            PcTextureFiltering.Set(Opts[TextureOpt].Current >= 1, Anisotropy[Opts[TextureOpt].Current]);
            PcScreenAdjust.Set(Opts[BrightOpt].Current, Opts[FlashOpt].Current > 0);
            PcPhotoMode.SetEnabled(Opts[PhotoOpt].Current > 0);
            var parts = new List<string>();
            foreach (var o in Opts)
                parts.Add(o.Log + " " + o.IniValues[o.Current]);
            UnityEngine.Debug.Log("[PcPlatform] quality options: " + string.Join(", ", parts));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Load();

        /// <summary>Sets one row's value by its settings.ini key (PcTest's `gfx` steps; the Options rows go through Accept).
        /// False: no such key here.</summary>
        public static bool Set(string ini, string value)
        {
            Load();
            foreach (var o in Opts)
                if (o.Ini == ini && o.Offered)
                {
                    o.Current = Parse(o, value);
                    Apply();
                    return true;
                }
            return false;
        }

        /// <summary>Sets the shadow / mirror values at once (PcTest's `gfx` step).</summary>
        public static void Set(int shadows, float distance, bool mirrorHigh)
        {
            Load();
            Opts[ShadowOpt].Current = Mathf.Clamp(shadows, 0, 2);
            Opts[DistanceOpt].Current = Parse(Opts[DistanceOpt], distance.ToString(CultureInfo.InvariantCulture));
            Opts[MirrorOpt].Current = mirrorHigh ? 1 : 0;
            Apply();
        }

        // ---- the mirrors (PcUrpCameras.RenderInto, before MirrorPlane's reflection camera renders) ---------------------------------
        static readonly Dictionary<RenderTexture, Vector2Int> mirrorOwnSize = new Dictionary<RenderTexture, Vector2Int>();
        static readonly List<RenderTexture> mirrorGone = new List<RenderTexture>();

        /// <summary>MirrorPlane's texture ("__MirrorReflection&lt;id&gt;", made _textureSize square by the game: 512) sized for the Mirror
        /// Reflections setting before its reflection camera renders into it: High = the view's 3D resolution (capped, never below the
        /// game's size), Original = the game's own size. The texture object stays the game's (its material property block keeps
        /// pointing at it).</summary>
        public static void FitMirror(Camera reflectionCamera, RenderTexture target)
        {
            if (target == null || target.name == null || !target.name.StartsWith("__MirrorReflection", StringComparison.Ordinal))
                return;
            if (!mirrorOwnSize.TryGetValue(target, out Vector2Int own))
            {
                if (mirrorOwnSize.Count >= 32)
                {
                    mirrorGone.Clear();
                    foreach (var t in mirrorOwnSize.Keys)
                        if (t == null)
                            mirrorGone.Add(t);
                    foreach (var t in mirrorGone)
                        mirrorOwnSize.Remove(t);
                }
                own = new Vector2Int(target.width, target.height);
                mirrorOwnSize[target] = own;
            }
            int w = own.x, h = own.y;
            if (MirrorHigh)
            {
                // the view the reflection is seen in: the screen x the render scale (the mirror is sampled in screen space)
                float scale = PcUpscaling.RenderScale;
                int vw = Mathf.RoundToInt(Screen.width * scale), vh = Mathf.RoundToInt(Screen.height * scale);
                int longSide = Mathf.Max(vw, vh);
                if (longSide > MirrorMaxSize)
                {
                    vw = Mathf.RoundToInt(vw * (float)MirrorMaxSize / longSide);
                    vh = Mathf.RoundToInt(vh * (float)MirrorMaxSize / longSide);
                }
                w = Mathf.Max(own.x, vw);
                h = Mathf.Max(own.y, vh);
            }
            if (target.width == w && target.height == h)
                return;
            bool wasTarget = reflectionCamera != null && reflectionCamera.targetTexture == target;
            if (wasTarget)
                reflectionCamera.targetTexture = null;
            target.Release();
            target.width = w;
            target.height = h;
            target.Create();
            if (wasTarget)
                reflectionCamera.targetTexture = target;
            UnityEngine.Debug.Log("[PcPlatform] mirror reflections: " + target.name + " " + w + " x " + h + (MirrorHigh ? " (High)" : " (Original)"));
        }

        // ---- the Options rows -------------------------------------------------------------------------------------------------------
        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);

        public static bool Owns(ConfigID id) => OptOf(id) != null;

        /// <summary>The page a row of ours belongs on (PcOptionsPages): Display (true) or Graphics.</summary>
        public static bool OnDisplayPage(ConfigID id) => OptOf(id)?.DisplayPage == true;

        public static void MoveRowsToEnd(Transform content)
        {
            foreach (var o in Opts)
            {
                var t = content.Find(o.Name);
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // the rows at list position insertAt (after the upscaling rows; PcOptionsPages sorts them onto their pages); returns how many
        // were put in
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            Load();
            int n = 0;
            for (int i = 0; i < Opts.Length; i++)
            {
                var o = Opts[i];
                if (!o.Offered)
                    continue;
                var item = PcDisplayOptions.Row(content, o.Name, cursor);
                if (item == null)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] quality options: no row to clone");
                    break;
                }
                o.Chosen = o.Current;
                item.SetupPc((ConfigID)o.Id, S(o.Title), o.Labels(), o.Chosen, onValueChanged);
                FitTitle(item);
                if (o.Hdr)
                    item.SetPcLocked(!PcHdr.RowEnabled);
                item.gameObject.SetActive(true);
                item.transform.SetSiblingIndex(insertAt + n);
                activeItems.Insert(insertAt + n, item);
                o.Item = item;
                n++;
            }
            return n;
        }

        /// <summary>A new row's title at the shipped rows' size (no one-line autosize, which drew short
        /// titles smaller); only a title too wide for its field (some languages) gets the one-line autosize
        /// (PcExtrasOptions.OneLine) instead of wrapping into the next row. Also PcQolOptions' rows.</summary>
        internal static void FitTitle(SettingMenuItem item)
        {
            var t = item != null ? item.transform.Find("Body/Text_title_DYN") : null;
            var text = t != null ? t.GetComponent<TMPro.TMP_Text>() : null;
            if (text == null)
                return;
            if (text.enableAutoSizing)
            {
                text.enableAutoSizing = false;               // (a row cloned from one that had it)
                text.fontSize = text.fontSizeMax;
            }
            float width = text.rectTransform.rect.width;
            float needed = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity).x;
            if (width > 0f && needed > width)
                PcExtrasOptions.OneLine(item);
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item))
                return false;
            var o = OptOf(item.configId);
            if (o.Hdr && !PcHdr.RowEnabled)
            {
                item.SetSelectIndex(o.Chosen, true, false);     // (greyed out: no HDR here)
                return true;
            }
            o.Chosen = item.selectIndex;
            return true;
        }

        public static bool Pending
        {
            get
            {
                if (!loaded)
                    return false;
                foreach (var o in Opts)
                    if (o.Item != null && o.Chosen != o.Current)
                        return true;
                return false;
            }
        }

        // the shipped "save these settings?" yes: in effect from the next frame, saved
        public static void Accept()
        {
            if (!Pending)
                return;
            var entries = new List<string>();
            bool hdrChanged = false;
            foreach (var o in Opts)
            {
                if (o.Item == null)
                    continue;
                if (o.Current == o.Chosen)
                    continue;                                    // (only what changed: a hand-written ini value stays)
                hdrChanged |= o.Hdr;
                o.Current = o.Chosen;
                entries.Add(o.Ini + "=" + o.IniValues[o.Current]);
            }
            PcSettingsIni.Set("# graphics quality (Options > Graphics / Display), first value = the original: shadow_quality original|high|ultra, "
                + "shadow_distance 1|1.5|2, mirror_quality original|high, texture_filtering original|trilinear|4x|8x|16x, hdr_nits / hdr_peak_nits (HDR, 0 = no highlights), brightness -2..2 (0), reduce_flashing off|on, photo_mode off|on", entries.ToArray());
            Apply();
            if (hdrChanged)
                PcHdr.Set(PcHdr.Wanted, false);              // (the HDR output reads its calibration again)
            UnityEngine.Debug.Log("[PcPlatform] quality options: saved");
        }

        // the shipped Y reset: every row back to Original (applied with the reset's Accept)
        public static void ResetToDefault()
        {
            foreach (var o in Opts)
            {
                o.Chosen = o.Default;
                if (o.Item != null)
                    o.Item.SetSelectIndex(o.Default, true, false);
            }
        }

        // ---- the HDR test pattern: shown under the Options list while an HDR calibration row is selected ----------------------------
        // three patches: mid grey (50 %), white (paper white: menus, text) and a bright saturated colour (lifted towards the
        // highlights level by the HDR encode, PcHdrLinux). Part of the Options window (its child): it goes with the window.
        static GameObject pattern;

        /// <summary>The Options cursor is on `item` (PcDisplayOptions.Description, asked for every selected row).</summary>
        public static void Selected(SettingMenuItem item)
        {
            var o = item != null ? OptOf(item.configId) : null;
            bool show = o != null && o.Hdr && PcHdr.Active;
            if (!show)
            {
                if (pattern != null)
                    pattern.SetActive(false);
                return;
            }
            var canvas = item.GetComponentInParent<Canvas>();
            if (canvas == null)
                return;
            if (pattern == null || pattern.transform.parent != canvas.transform)
            {
                if (pattern != null)
                    UnityEngine.Object.Destroy(pattern);
                pattern = new GameObject("PcHdrTestPattern", typeof(RectTransform));
                var rt = (RectTransform)pattern.transform;
                rt.SetParent(canvas.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(-20f, 50f);           // (right of the description box)
                rt.sizeDelta = new Vector2(3 * 56f + 2 * 8f, 56f);
                var colours = new[] { new Color(0.5f, 0.5f, 0.5f), Color.white, new Color(1f, 0.55f, 0.05f) };
                for (int i = 0; i < colours.Length; i++)
                {
                    var patch = new GameObject("Patch" + i, typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    var prt = (RectTransform)patch.transform;
                    prt.SetParent(rt, false);
                    prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0f, 0f);
                    prt.anchoredPosition = new Vector2(i * 64f, 0f);
                    prt.sizeDelta = new Vector2(56f, 56f);
                    var img = patch.GetComponent<UnityEngine.UI.Image>();
                    img.color = colours[i];
                    img.raycastTarget = false;
                }
            }
            pattern.transform.SetAsLastSibling();
            pattern.SetActive(true);
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            var o = OptOf(item.configId);
            var desc = o == Opts[PhotoOpt] && PcTouchControls.TouchDriven ? Key.DescPhotoTouch1 : o.Desc;
            return PcDisplayOptions.TextModel(item, optionFile, S(desc), S(desc + 1));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key
        {
            TitleShadows, TitleDistance, TitleMirrors,
            Original, High, Ultra,
            DescShadows1, DescShadows2, DescDistance1, DescDistance2, DescMirrors1, DescMirrors2,
            TitleTextures, Trilinear, DescTextures1, DescTextures2,
            TitlePaperWhite, TitlePeak, Off, DescPaperWhite1, DescPaperWhite2, DescPeak1, DescPeak2,
            TitleBrightness, TitleFlashing, On, DescBrightness1, DescBrightness2, DescFlashing1, DescFlashing2,
            TitlePhoto, DescPhoto1, DescPhoto2, DescPhotoTouch1, DescPhotoTouch2,
        }

        static string S(Key k)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = table["en"][(int)k];
            string[] row;
            if (lang == "en" || !table.TryGetValue(lang, out row))
                return en;
            return PcDisplayOptions.Drawable(row[(int)k], en);
        }

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] { "Shadow Quality", "Shadow Distance", "Mirror Reflections",
                            "Original", "High", "Ultra",
                            "High: sharper, smoother shadows.", "Ultra: also softer edges away from objects.",
                            "How far away shadows are drawn,", "times the game's own distance for each place.",
                            "Reflections on shiny floors and water.", "High: sharper ones.",
                            "Texture Filtering", "Trilinear", "Sharper ground and floors in the distance.", "16x is the sharpest.",
                            "HDR Paper White", "HDR Highlights", "Off", "How bright white menus and text are in HDR.", "203 suits most displays.", "How bright the brightest colors get in HDR.", "Off keeps them at paper white.",
                            "Brightness", "Reduce Flashing", "On", "Makes the 3D scenes darker or brighter.", "0 is the original. Menus stay the same.", "Holds back sudden bright flashes on screen", "(some move animations). Fades are unchanged.",
                            "Photo Mode", "In battles: F8 or hold the right stick. Sticks", "move the camera, A takes a photo, B goes back.",
                            "In battles: the menu key at the top left. Drag", "to turn, pinch to zoom, round button: photo." } },
            { "jp_kanji", new[] { "影の品質", "影の描画距離", "鏡面反射",
                            "オリジナル", "高", "最高",
                            "高：影が　くっきり　なめらかです。", "最高：影の　ふちも　やわらかです。",
                            "影を　描く　距離です。", "場所ごとの　ゲーム本来の　距離に　かけます。",
                            "鏡のような　床や　水面の　映りこみです。", "高：３Ｄ画面の　解像度で　描きます。",
                            "テクスチャフィルタリング", "トライリニア", "遠くの　地面や　床を　くっきりさせます。", "16xが　いちばん　くっきりです。",
                            "HDR　ペーパーホワイト", "HDR　ハイライト", "オフ", "HDRでの　白い　メニューの　明るさです。", "多くの　画面では　203が　合います。", "HDRの　いちばん　明るい　色です。", "オフ：ペーパーホワイトの　ままです。",
                            "明るさ", "フラッシュを　おさえる", "オン", "3D画面の　明るさを　変えます。", "0が　オリジナル。メニューは　そのままです。", "急に　明るくなる　画面を　おさえます", "（一部の　技の　演出など）。",
                            "フォトモード", "バトル中に　F8か　右スティック長押し。", "スティック：カメラ　A：撮影　B：戻る",
                            "バトル中に　左上の　メニューから。", "1本指：回転　2本指：ズーム　丸ボタン：撮影" } },
            { "jp_kana", new[] { "かげの　ひんしつ", "かげの　きょり", "かがみの　はんしゃ",
                            "オリジナル", "ハイ", "ウルトラ",
                            "ハイ：かげが　くっきり　なめらかです。", "ウルトラ：かげの　ふちも　やわらかです。",
                            "かげを　えがく　きょりです。", "ばしょごとの　もとの　きょりに　かけます。",
                            "ゆかや　すいめんの　うつりこみです。", "ハイ：もっと　くっきり　うつります。",
                            "テクスチャフィルタリング", "トライリニア", "とおくの　じめんを　くっきりさせます。", "16xが　いちばん　くっきりです。",
                            "HDR　ペーパーホワイト", "HDR　ハイライト", "オフ", "HDRでの　しろい　メニューや　もじの　あかるさです。", "ディスプレイに　あわせます。", "HDRの　あかるい　いろの　つよさです。", "オフ：ペーパーホワイトの　ままです。",
                            "あかるさ", "フラッシュを　おさえる", "オン", "3Dがめんの　あかるさを　かえます。", "0が　オリジナルです。", "きゅうな　フラッシュを　おさえます。", "（いちぶの　わざの　えんしゅつ）",
                            "フォトモード", "バトルちゅう：F8か　みぎスティック　ながおし。", "Aで　さつえい、Bで　もどります。",
                            "バトルちゅうに　ひだりうえの　メニューから。", "ゆび1ぽん：まわす　2ほん：ズーム　まる：さつえい" } },
            { "fr", new[] { "Qualité des ombres", "Distance des ombres", "Reflets miroir",
                            "Originale", "Élevée", "Ultra",
                            "Élevée : ombres plus nettes et plus lisses.", "Ultra : bords plus doux loin des objets.",
                            "Distance d'affichage des ombres,", "multipliant celle du jeu pour chaque lieu.",
                            "Les reflets des sols miroirs et de l'eau.", "Élevée : à la résolution de la vue 3D.",
                            "Filtrage des textures", "Trilinéaire", "Textures plus nettes sur les sols en biais.", "4x-16x : filtrage anisotrope (avec trilinéaire).",
                            "Blanc de référence HDR", "Hautes lumières HDR", "Désactivé", "Luminosité des menus et textes blancs en HDR.", "203 convient à la plupart des écrans.", "Luminosité des couleurs les plus vives en HDR.", "Désactivé : au niveau du blanc de référence.",
                            "Luminosité", "Réduire les flashs", "Activé", "Éclaircit ou assombrit les tons moyens de la 3D.", "0 = le jeu d'origine. Les menus ne changent pas.", "Atténue les flashs lumineux soudains", "(certaines attaques). Les fondus ne changent pas.",
                            "Mode photo", "En combat : F8 ou stick droit maintenu.", "Sticks : caméra. A : photo. B : retour.",
                            "En combat : menu en haut à gauche. Un doigt :", "tourner ; deux : zoom ; bouton rond : photo." } },
            { "it", new[] { "Qualità ombre", "Distanza ombre", "Riflessi a specchio",
                            "Originale", "Alta", "Ultra",
                            "Alta: ombre più nitide e uniformi.", "Ultra: bordi più morbidi lontano dagli oggetti.",
                            "La distanza a cui si vedono le ombre,", "moltiplicando quella del gioco per ogni luogo.",
                            "I riflessi su pavimenti a specchio e acqua.", "Alta: alla risoluzione della vista 3D.",
                            "Filtro texture", "Trilineare", "Texture più nitide su terreni e pavimenti obliqui.", "4x-16x: filtro anisotropico (con trilineare).",
                            "Bianco carta HDR", "Luci HDR", "Disattivo", "Luminosità di menu e testo bianchi in HDR.", "Regolala sul tuo schermo (203 nit lo standard).", "Luminosità dei colori più brillanti in HDR.", "Disattivo: al livello del bianco carta.",
                            "Luminosità", "Riduci i lampi", "Attivo", "Schiarisce o scurisce i toni medi delle scene 3D.", "0 = il gioco originale. I menu non cambiano.", "Attenua i lampi improvvisi sullo schermo", "(alcune mosse). Le dissolvenze non cambiano.",
                            "Modalità foto", "In lotta: F8 o tieni premuto lo stick destro.", "Stick: camera. A: foto. B: indietro.",
                            "In lotta: menu in alto a sinistra. Un dito gira,", "due fanno zoom, pulsante rotondo: foto." } },
            { "de", new[] { "Schattenqualität", "Schattendistanz", "Spiegelungen",
                            "Original", "Hoch", "Ultra",
                            "Hoch: schärfere, glattere Schatten.", "Ultra: dazu weichere Ränder fern von Objekten.",
                            "Wie weit Schatten gezeichnet werden,", "mal der Distanz des Spiels für jeden Ort.",
                            "Spiegelungen auf spiegelnden Böden und Wasser.", "Hoch: in der Auflösung der 3D-Ansicht.",
                            "Texturfilterung", "Trilinear", "Schärfere Texturen auf schrägen Böden.", "4x-16x: anisotrope Filterung (mit trilinear).",
                            "HDR-Papierweiß", "HDR-Spitzlichter", "Aus", "Wie hell weiße Menüs und Texte in HDR sind.", "Passend zum Bildschirm (Standard 203 Nits).", "Wie hell die hellsten Farben in HDR werden.", "Aus: auf Papierweiß.",
                            "Helligkeit", "Blitze abschwächen", "An", "Hellt die Mitteltöne der 3D-Szenen auf oder ab.", "0 = das Original. Menüs bleiben unverändert.", "Schwächt plötzliche helle Blitze ab", "(manche Attacken). Überblendungen bleiben.",
                            "Fotomodus", "Im Kampf: F8 oder rechten Stick halten.", "Sticks: Kamera. A: Foto. B: zurück.",
                            "Im Kampf: Menü oben links. Ein Finger dreht,", "zwei zoomen, runder Knopf: Foto." } },
            { "es", new[] { "Calidad de sombras", "Distancia de sombras", "Reflejos de espejo",
                            "Original", "Alta", "Ultra",
                            "Alta: sombras más nítidas y suaves.", "Ultra: bordes más suaves lejos de los objetos.",
                            "Hasta dónde se dibujan las sombras,", "por la distancia del juego en cada lugar.",
                            "Los reflejos en suelos espejados y agua.", "Alta: a la resolución de la vista 3D.",
                            "Filtrado de texturas", "Trilineal", "Texturas más nítidas en suelos inclinados.", "4x-16x: filtrado anisotrópico (con trilineal).",
                            "Blanco de papel HDR", "Luces HDR", "Desactivado", "Brillo de los menús y textos blancos en HDR.", "Ajústalo a tu pantalla (203 nits es el estándar).", "Brillo de los colores más brillantes en HDR.", "Desactivado: al nivel del blanco de papel.",
                            "Brillo", "Reducir destellos", "Activado", "Aclara u oscurece los tonos medios del 3D.", "0 es el juego original. Los menús no cambian.", "Atenúa los destellos brillantes repentinos", "(algunos movimientos). Los fundidos no cambian.",
                            "Modo foto", "En combate: F8 o mantén el stick derecho.", "Sticks: cámara. A: foto. B: volver.",
                            "En combate: menú arriba a la izquierda. Un dedo", "gira, dos hacen zoom, botón redondo: foto." } },
            { "ko", new[] { "그림자 품질", "그림자 거리", "거울 반사",
                            "원본", "높음", "최고",
                            "높음: 더 선명하고 매끄러운 그림자.", "최고: 물체에서 먼 그림자 가장자리도 부드럽게.",
                            "그림자를 그리는 거리입니다.", "장소마다 게임 본래의 거리에 곱합니다.",
                            "거울 같은 바닥과 수면의 반사입니다.", "높음: 3D 화면의 해상도로 그립니다.",
                            "텍스처 필터링", "트라이리니어", "멀리 있는 땅과 바닥을 선명하게 합니다.", "16x가 가장 선명합니다.",
                            "HDR 페이퍼 화이트", "HDR 하이라이트", "끄기", "HDR에서 흰 메뉴와 글자의 밝기입니다.", "디스플레이에 맞춥니다 (표준 203니트).", "HDR에서 가장 밝은 색의 밝기입니다.", "끄기: 페이퍼 화이트 그대로.",
                            "밝기", "번쩍임 줄이기", "켜기", "3D 화면을 밝게 또는 어둡게 합니다.", "0이 원본입니다. 메뉴는 그대로입니다.", "화면의 갑작스러운 밝은 번쩍임을 줄입니다", "(일부 기술 연출). 페이드는 그대로입니다.",
                            "포토 모드", "배틀 중: F8 또는 오른쪽 스틱 길게 누르기.", "스틱: 카메라, A: 촬영, B: 돌아가기.",
                            "배틀 중 왼쪽 위 메뉴에서. 한 손가락: 회전,", "두 손가락: 확대. 둥근 버튼: 촬영." } },
            { "sch", new[] { "阴影质量", "阴影距离", "镜面反射",
                            "原版", "高", "极高",
                            "高：阴影更清晰、更平滑。", "极高：远离物体的阴影边缘也更柔和。",
                            "绘制阴影的距离，", "为各地点游戏原本距离的倍数。",
                            "镜面般的地板与水面的倒影。", "高：以3D画面的分辨率绘制。",
                            "纹理过滤", "三线性", "使倾斜的地面与地板纹理更清晰。", "4x-16x：各向异性过滤（含三线性）。",
                            "HDR纸白", "HDR高光", "关", "HDR下白色菜单与文字的亮度。", "请配合显示器调整（标准为203尼特）。", "HDR下最亮色彩的亮度。", "关：保持纸白亮度。",
                            "亮度", "减少闪烁", "开", "调亮或调暗3D画面的中间调。", "0为原版。菜单不变。", "减弱画面上突然的强烈闪光", "（部分招式演出）。淡入淡出不变。",
                            "拍照模式", "对战中：按F8或长按右摇杆。", "摇杆移动镜头，A拍照，B返回。",
                            "对战中从左上角菜单进入。单指旋转视角，", "双指缩放，圆形按钮拍照。" } },
            { "tch", new[] { "陰影品質", "陰影距離", "鏡面反射",
                            "原版", "高", "極高",
                            "高：陰影更清晰、更平滑。", "極高：遠離物體的陰影邊緣也更柔和。",
                            "繪製陰影的距離，", "為各地點遊戲原本距離的倍數。",
                            "鏡面般的地板與水面的倒影。", "高：以3D畫面的解析度繪製。",
                            "紋理過濾", "三線性", "使傾斜的地面與地板紋理更清晰。", "4x-16x：各向異性過濾（含三線性）。",
                            "HDR紙白", "HDR高光", "關", "HDR下白色選單與文字的亮度。", "請配合顯示器調整（標準為203尼特）。", "HDR下最亮色彩的亮度。", "關：保持紙白亮度。",
                            "亮度", "減少閃爍", "開", "調亮或調暗3D畫面的中間調。", "0為原版。選單不變。", "減弱畫面上突然的強烈閃光", "（部分招式演出）。淡入淡出不變。",
                            "拍照模式", "對戰中：按F8或長按右搖桿。", "搖桿移動鏡頭，A拍照，B返回。",
                            "對戰中從左上角選單進入。單指旋轉視角，", "雙指縮放，圓形按鈕拍照。" } },
        };
    }
}
#endif
