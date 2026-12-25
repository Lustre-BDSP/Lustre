#if !SWITCH
// PC platform layer: the game's eight image effects as On / Off rows of the Options window (Graphics page, after the upscaling
// rows).
//
//   Anti-Aliasing (FXAA)   SmartPoint.Rendering.Fxaa        every 3D view (field, battle, menus' 3D, demos)
//   Bloom                  SmartPoint.Rendering.Bloom       every 3D view
//   Depth of Field         SmartPoint.Rendering.DepthOfField  field, battle, contests, demos
//   Radial Blur            Dpr.Rendering.RadialBlur          move animations (battle, contests); also in the Underground dig's
//   Chromatic Aberration   Dpr.Rendering.ChromaticAberration  chain (DigFossilController), with its materials' fixed values
//   Feedback Blur          Dpr.Rendering.FeedbackBlur        "
//   Color Effects          Dpr.Rendering.BtlvPfx             move animations (colour correction: hue, sepia, inversion ...)
//   Screen Tint            Dpr.Rendering.ColorFilter         move animations (the battle camera's colour filter)
// All On by default (the shipped look). An effect switched Off draws nothing of its own: the picture passes through unchanged
// (what stays: Bloom's pass keeps the fog it also draws, Depth of Field keeps its haze term
// (PcEffectFrame.BlitAddScaled) and the blurred copy the menus show behind them, FXAA's pass keeps the game's colour grading it also draws: the same shader with every
// anti-aliasing tap on the centre pixel, PcEffectFrame.BlitWithTexelSize).
// settings.ini fx_<name>=0 / 1 (fx_fxaa, fx_bloom, fx_dof, fx_radialblur, fx_chromatic, fx_feedbackblur, fx_colorfx,
// fx_tint; `--set fx_bloom=0` for one run); applied with the window's "save these settings?" yes, from the next frame on.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public enum PcEffectKind
    {
        Fxaa = 0,
        Bloom = 1,
        DepthOfField = 2,
        RadialBlur = 3,
        ChromaticAberration = 4,
        FeedbackBlur = 5,
        BtlvPfx = 6,
        ColorFilter = 7,
    }

    public static class PcEffectOptions
    {
        public const int Count = 8;
        public const int FirstRow = 170;        // ConfigID 170-177, in PcEffectKind order (500 on: PcExtrasOptions, 180-182: PcQualityOptions, 200+: keys)
        static readonly string[] Keys = { "fx_fxaa", "fx_bloom", "fx_dof", "fx_radialblur", "fx_chromatic", "fx_feedbackblur", "fx_colorfx", "fx_tint" };

        static bool[] on;                       // in effect (lazy: settings.ini on first use)
        static readonly int[] chosen = new int[Count];      // rows: 0 On, 1 Off
        static readonly SettingMenuItem[] items = new SettingMenuItem[Count];

        /// <summary>Whether the effect draws (Options > Graphics). Read by the effects every frame they record.</summary>
        public static bool IsOn(PcEffectKind kind)
        {
            Load();
            int i = (int)kind;
            if (kind == PcEffectKind.Fxaa && PcUpscaling.NativeAA)
                return false;               // (Native AA - PcUpscaling: the upscaler is the anti-aliasing at 100 %; FXAA keeps its colour grade only)
            return i < 0 || i >= Count || on[i];
        }

        static void Load()
        {
            if (on != null)
                return;
            on = new bool[Count];
            for (int i = 0; i < Count; i++)
                on[i] = PcSettingsIni.Get(Keys[i]) != "0";
            for (int i = 0; i < Count; i++)
                if (!on[i])
                    UnityEngine.Debug.Log("[PcPlatform] image effects: " + (PcEffectKind)i + " off (settings.ini " + Keys[i] + "=0)");
        }

        static string RowName(int i) => "PcEffect_" + i;

        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);

        public static bool Owns(ConfigID id) => (int)id >= FirstRow && (int)id < FirstRow + Count;

        public static void MoveRowsToEnd(Transform content)
        {
            for (int i = 0; i < Count; i++)
            {
                var t = content.Find(RowName(i));
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // the rows at list position insertAt (after the upscaling rows); returns how many were put in
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            Load();
            string onText = S(Key.On), offText = S(Key.Off);
            int n = 0;
            for (int i = 0; i < Count; i++)
            {
                var item = PcDisplayOptions.Row(content, RowName(i), cursor);
                if (item == null)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] image effect options: no row to clone");
                    break;
                }
                chosen[i] = on[i] ? 0 : 1;
                item.SetupPc((ConfigID)(FirstRow + i), S(Key.TitleFxaa + i), new[] { onText, offText }, chosen[i], onValueChanged);
                PcExtrasOptions.OneLine(item);
                item.gameObject.SetActive(true);
                item.transform.SetSiblingIndex(insertAt + n);
                activeItems.Insert(insertAt + n, item);
                items[i] = item;
                n++;
            }
            return n;
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (!Owns(item))
                return false;
            chosen[(int)item.configId - FirstRow] = item.selectIndex;
            return true;
        }

        public static bool Pending
        {
            get
            {
                if (on == null)
                    return false;
                for (int i = 0; i < Count; i++)
                    if (items[i] != null && (chosen[i] == 0) != on[i])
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
            for (int i = 0; i < Count; i++)
            {
                if (items[i] == null)
                    continue;
                on[i] = chosen[i] == 0;
                entries.Add(Keys[i] + "=" + (on[i] ? "1" : "0"));
            }
            PcSettingsIni.Set("# image effects, 1 on / 0 off (Options > Graphics)", entries.ToArray());
            var off = new List<string>();
            for (int i = 0; i < Count; i++)
                if (!on[i])
                    off.Add(((PcEffectKind)i).ToString());
            UnityEngine.Debug.Log("[PcPlatform] image effects: " + (off.Count == 0 ? "all on" : "off: " + string.Join(", ", off)) + " (saved)");
        }

        // the shipped Y reset: every effect On (applied with the reset's Accept)
        public static void ResetToDefault()
        {
            for (int i = 0; i < Count; i++)
            {
                chosen[i] = 0;
                if (items[i] != null)
                    items[i].SetSelectIndex(0, true, false);
            }
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            int i = (int)item.configId - FirstRow;
            return PcDisplayOptions.TextModel(item, optionFile, S(Key.DescFxaa1 + 2 * i), S(Key.DescFxaa1 + 2 * i + 1));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key
        {
            TitleFxaa, TitleBloom, TitleDof, TitleRadial, TitleChromatic, TitleFeedback, TitleColorFx, TitleTint,
            On, Off,
            DescFxaa1, DescFxaa2, DescBloom1, DescBloom2, DescDof1, DescDof2, DescRadial1, DescRadial2,
            DescChromatic1, DescChromatic2, DescFeedback1, DescFeedback2, DescColorFx1, DescColorFx2, DescTint1, DescTint2,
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
            { "en", new[] { "Anti-Aliasing (FXAA)", "Bloom", "Depth of Field", "Radial Blur", "Chromatic Aberration", "Feedback Blur", "Color Effects", "Screen Tint",
                            "On", "Off",
                            "On: smooths jagged edges.", "Off: sharper, with jagged edges.",
                            "The glow around bright lights and effects.", "Off keeps the fog.",
                            "Blurs what is far from the camera's focus.", "Off keeps the haze and blurred menu backgrounds.",
                            "The zoom blur in some move animations.", "",
                            "The colored fringes in some move animations.", "",
                            "The trailing echo images in some", "move animations.",
                            "The color changes (sepia, inverted colors ...)", "in some move animations.",
                            "The colored tint over the whole screen", "in some move animations." } },
            { "jp_kanji", new[] { "アンチエイリアス（FXAA）", "ブルーム", "被写界深度", "放射ブラー", "色収差", "残像ブラー", "色の効果", "画面の色付け",
                            "オン", "オフ",
                            "ギザギザを　なめらかに　します。", "オフでも　色合いは　変わりません。",
                            "明るい　光や　エフェクトの　まわりの　輝きです。", "オフでも　霧は　残ります。",
                            "ピントの　外を　ぼかします。オフでも", "もやと　メニューの　背景は　残ります。",
                            "一部の　技の　演出の　放射状の　ブラーです。", "",
                            "一部の　技の　演出の　色の　にじみです。", "",
                            "一部の　技の　演出の　残像です。", "",
                            "一部の　技の　演出の　色の　変化です。", "（セピア　色の　反転　など）",
                            "一部の　技の　演出で　画面全体に", "かかる　色です。" } },
            { "jp_kana", new[] { "アンチエイリアス（FXAA）", "ブルーム", "ひしゃかいしんど", "ほうしゃブラー", "いろしゅうさ", "ざんぞうブラー", "いろの　こうか", "がめんの　いろづけ",
                            "オン", "オフ",
                            "ギザギザを　なめらかに　します。", "オフでも　いろあいは　かわりません。",
                            "ひかりや　エフェクトの　かがやきです。", "オフでも　きりは　のこります。",
                            "ピントの　そとを　ぼかします。", "オフでも　もやは　のこります。",
                            "いちぶの　わざの　えんしゅつの　ブラーです。", "",
                            "いちぶの　わざの　えんしゅつの　いろの　にじみです。", "",
                            "いちぶの　わざの　えんしゅつの　ざんぞうです。", "",
                            "いちぶの　わざでの　いろの　へんかです。", "（セピア　いろの　はんてん　など）",
                            "いちぶの　わざの　えんしゅつで　がめんぜんたいに", "かかる　いろです。" } },
            { "fr", new[] { "Anticrénelage (FXAA)", "Flou lumineux", "Profondeur de champ", "Flou radial", "Aberration chromatique", "Flou de rémanence", "Effets de couleur", "Teinte de l'écran",
                            "Activé", "Désactivé",
                            "Adoucit les bords crénelés.", "Désactivé, les couleurs restent les mêmes.",
                            "Le halo autour des lumières et des effets.", "Désactivé, le brouillard reste.",
                            "Floute ce qui est loin de la mise au point.", "Désactivé : la brume reste.",
                            "Le flou radial de certaines attaques.", "",
                            "Les franges colorées de certaines attaques.", "",
                            "Les images rémanentes de certaines attaques.", "",
                            "Les changements de couleur (sépia, inversion ...)", "de certaines attaques.",
                            "La teinte colorée sur tout l'écran", "pendant certaines attaques." } },
            { "it", new[] { "Antialiasing (FXAA)", "Bagliore", "Profondità di campo", "Sfocatura radiale", "Aberrazione cromatica", "Sfocatura a scia", "Effetti di colore", "Tinta dello schermo",
                            "Attivo", "Disattivo",
                            "Smussa i bordi seghettati.", "Disattivo: i colori restano gli stessi.",
                            "Il bagliore attorno a luci ed effetti.", "Disattivo lascia la nebbia.",
                            "Sfoca ciò che è lontano dal punto a fuoco.", "Disattivo: la foschia resta.",
                            "La sfocatura radiale di alcune mosse.", "",
                            "Le frange colorate di alcune mosse.", "",
                            "Le immagini a scia di alcune mosse.", "",
                            "I cambi di colore (seppia, colori invertiti ...)", "di alcune mosse.",
                            "La tinta colorata su tutto lo schermo", "durante alcune mosse." } },
            { "de", new[] { "Kantenglättung (FXAA)", "Bloom", "Tiefenschärfe", "Radiale Unschärfe", "Chromatische Aberration", "Nachzieh-Unschärfe", "Farbeffekte", "Bildschirmtönung",
                            "An", "Aus",
                            "Glättet gezackte Kanten.", "Bei Aus bleiben die Farben gleich.",
                            "Das Leuchten um helle Lichter und Effekte.", "Aus lässt den Nebel bestehen.",
                            "Macht unscharf, was weit vom Fokus entfernt ist.", "Aus: der Dunst bleibt.",
                            "Die radiale Unschärfe mancher Attacken.", "",
                            "Die Farbsäume mancher Attacken.", "",
                            "Die nachziehenden Bilder mancher Attacken.", "",
                            "Die Farbänderungen (Sepia, Umkehrung ...)", "mancher Attacken.",
                            "Die farbige Tönung des ganzen Bildschirms", "bei manchen Attacken." } },
            { "es", new[] { "Antialiasing (FXAA)", "Resplandor", "Profundidad de campo", "Desenfoque radial", "Aberración cromática", "Desenfoque de estela", "Efectos de color", "Tinte de pantalla",
                            "Activado", "Desactivado",
                            "Suaviza los bordes dentados.", "Desactivado: los colores no cambian.",
                            "El brillo alrededor de luces y efectos.", "Desactivado mantiene la niebla.",
                            "Desenfoca lo que está lejos del enfoque.", "Desactivado: la bruma sigue.",
                            "El desenfoque radial de algunos movimientos.", "",
                            "Los bordes de color de algunos movimientos.", "",
                            "Las imágenes de estela de algunos movimientos.", "",
                            "Los cambios de color (sepia, colores invertidos ...)", "de algunos movimientos.",
                            "El tinte de color sobre toda la pantalla", "en algunos movimientos." } },
            { "ko", new[] { "안티에일리어싱 (FXAA)", "블룸", "피사계 심도", "방사형 블러", "색수차", "잔상 블러", "색 효과", "화면 색조",
                            "켜기", "끄기",
                            "계단 현상을 부드럽게 합니다.", "꺼도 색감은 그대로입니다.",
                            "밝은 빛과 이펙트 주위의 빛 번짐입니다.", "꺼도 안개는 남습니다.",
                            "초점에서 먼 곳을 흐리게 합니다.", "꺼도 안개 효과와 흐린 메뉴 배경은 남습니다.",
                            "일부 기술 연출의 방사형 블러입니다.", "",
                            "일부 기술 연출의 색 번짐입니다.", "",
                            "일부 기술 연출의 잔상입니다.", "",
                            "일부 기술 연출의 색 변화입니다.", "(세피아, 색 반전 등)",
                            "일부 기술 연출에서 화면 전체에", "입혀지는 색입니다." } },
            { "sch", new[] { "抗锯齿（FXAA）", "泛光", "景深", "径向模糊", "色差", "残影模糊", "色彩效果", "画面着色",
                            "开", "关",
                            "使锯齿边缘平滑。", "关闭后色调保持不变。",
                            "明亮光源与特效周围的光晕。", "关闭后雾仍会保留。",
                            "模糊远离焦点的部分。", "关闭后雾气与模糊的菜单背景仍会保留。",
                            "部分招式演出中的径向模糊。", "",
                            "部分招式演出中的色彩边缘。", "",
                            "部分招式演出中的残影。", "",
                            "部分招式演出中的色彩变化", "（棕褐色、反色等）。",
                            "部分招式演出中", "覆盖整个画面的颜色。" } },
            { "tch", new[] { "反鋸齒（FXAA）", "泛光", "景深", "徑向模糊", "色差", "殘影模糊", "色彩效果", "畫面著色",
                            "開", "關",
                            "使鋸齒邊緣平滑。", "關閉後色調保持不變。",
                            "明亮光源與特效周圍的光暈。", "關閉後霧仍會保留。",
                            "模糊遠離焦點的部分。", "關閉後霧氣與模糊的選單背景仍會保留。",
                            "部分招式演出中的徑向模糊。", "",
                            "部分招式演出中的色彩邊緣。", "",
                            "部分招式演出中的殘影。", "",
                            "部分招式演出中的色彩變化", "（棕褐色、反色等）。",
                            "部分招式演出中", "覆蓋整個畫面的顏色。" } },
        };
    }
}
#endif
