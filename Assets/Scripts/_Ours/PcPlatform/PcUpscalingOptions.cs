#if !SWITCH
// PC platform layer: render scale and upscaler as Options rows (after HDR).
//
// Render Scale - the quality modes: Native (100 %, the original: no upscaler, the game's FXAA), Native AA (100 %
// through the upscaler, as anti-aliasing), Ultra Quality (77 %), Quality (67 %), Balanced (59 %), Performance (50 %), Ultra
// Performance (33 %); Upscaler (Auto + the upscalers this machine runs - the same list in every mode), FSR 4 Model (Full / Lite) and
// Sharpness (Off .. 100 %). They are the settings.ini entries render_scale (1 | native_aa | 0.77 ...), upscaler, fsr4_model and
// fsr4_sharpness, applied at once when the player saves the settings (the shipped "save these settings?" yes), like the display
// rows. A row that does not apply is greyed out: the upscaler, model and sharpness at Native, the model unless FSR 4 runs,
// sharpness unless an FSR does.
//
// The rendering side is the URP port's (PcUpscaling sets `Backend`); on the built-in pipeline there is no backend and no rows.
using System;
using System.Collections.Generic;
using System.Linq;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcUpscalingOptions
    {
        // what the rendering side offers and does (PcUpscaling on URP)
        public interface IBackend
        {
            float Scale { get; }                    // in effect (1 = Native or Native AA)
            bool NativeAA { get; }                  // 100 % through the upscaler
            string Upscaler { get; }                // the setting: auto, fsr4, fsr3, ...
            string[] Upscalers { get; }             // the settings this machine runs, auto first
            string Name(string upscaler);           // as shown (Auto is the row's own string)
            bool Fsr(string upscaler, bool nativeAa);    // an FSR of this port's plugin runs (model / sharpness apply)
            bool Fsr4(string upscaler, bool nativeAa);   // FSR 4 runs (the model applies) - at Native AA as Configure resolves it
            bool Lite { get; }
            float Sharpness { get; }
            void Apply(float scale, bool nativeAa, string upscaler, bool lite, float sharpness);   // at once, and saved to settings.ini
        }

        public static IBackend Backend;

        public const ConfigID ScaleRow = (ConfigID)110, UpscalerRow = (ConfigID)111, ModelRow = (ConfigID)112, SharpnessRow = (ConfigID)113;   // (114: PcControlsOptions.QuitRow)
        static readonly string[] RowNames = { "PcRenderScale", "PcUpscaler", "PcFsr4Model", "PcSharpness" };
        // the quality modes: index 0 Native, 1 Native AA (both 100 %), then the lower render scales
        static readonly float[] Scales = { 1f, 1f, 0.77f, 0.67f, 0.59f, 0.5f, 0.33f };
        const int NativeAaIndex = 1;
        static readonly Key[] ModeNames = { Key.Native, Key.NativeAa, Key.UltraQuality, Key.Quality, Key.Balanced, Key.Performance, Key.UltraPerformance };
        static readonly float[] Sharpnesses = { 0f, 0.25f, 0.5f, 0.75f, 1f };

        static string[] upscalers = new string[0];
        static int scaleIndex, upscalerIndex, modelIndex, sharpIndex;    // modelIndex 0 = Full, 1 = Lite
        static SettingMenuItem scaleItem, upscalerItem, modelItem, sharpItem;

        public static bool Owns(SettingMenuItem item)
        {
            if (item == null)
                return false;
            int id = (int)item.configId;
            return id >= (int)ScaleRow && id <= (int)SharpnessRow;
        }

        public static void MoveRowsToEnd(Transform content)
        {
            foreach (var name in RowNames)
            {
                var t = content.Find(name);
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        static int Nearest(float[] values, float v)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
                if (Mathf.Abs(values[i] - v) < Mathf.Abs(values[best] - v))
                    best = i;
            return best;
        }

        // the quality mode in effect
        static int ModeIndex(IBackend b)
        {
            if (b.NativeAA)
                return NativeAaIndex;
            if (b.Scale >= 0.999f)
                return 0;
            int best = NativeAaIndex + 1;
            for (int i = best + 1; i < Scales.Length; i++)
                if (Mathf.Abs(Scales[i] - b.Scale) < Mathf.Abs(Scales[best] - b.Scale))
                    best = i;
            return best;
        }

        // "Quality (67%)"; Native and Native AA without a number (both 100 %)
        static string ModeName(int i) => i <= NativeAaIndex ? S(ModeNames[i]) : S(ModeNames[i]) + " (" + Mathf.RoundToInt(Scales[i] * 100f) + "%)";

        // After the HDR row (list position insertAt): the rows; returns how many were put in (0: no backend)
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            var b = Backend;
            if (b == null)
            {
                foreach (var name in RowNames)
                {
                    var t = content.Find(name);
                    if (t != null)
                        t.gameObject.SetActive(false);
                }
                return 0;
            }
            upscalers = b.Upscalers;
            scaleIndex = ModeIndex(b);
            upscalerIndex = Math.Max(0, Array.IndexOf(upscalers, b.Upscaler));
            modelIndex = b.Lite ? 1 : 0;
            sharpIndex = Nearest(Sharpnesses, b.Sharpness);

            scaleItem = PcDisplayOptions.Row(content, RowNames[0], cursor);
            upscalerItem = PcDisplayOptions.Row(content, RowNames[1], cursor);
            modelItem = PcDisplayOptions.Row(content, RowNames[2], cursor);
            sharpItem = PcDisplayOptions.Row(content, RowNames[3], cursor);
            var rows = new List<SettingMenuItem> { scaleItem, upscalerItem, modelItem, sharpItem };
            if (rows.Any(r => r == null))
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] upscaling options: no row to clone");
                return 0;
            }
            scaleItem.SetupPc(ScaleRow, S(Key.TitleScale), Enumerable.Range(0, Scales.Length).Select(ModeName).ToArray(), scaleIndex, onValueChanged);
            upscalerItem.SetupPc(UpscalerRow, S(Key.TitleUpscaler), upscalers.Select(u => u == "auto" ? S(Key.Auto) : b.Name(u)).ToArray(),
                upscalerIndex, onValueChanged);
            modelItem.SetupPc(ModelRow, S(Key.TitleModel), new[] { S(Key.Full), S(Key.Lite) }, modelIndex, onValueChanged);
            sharpItem.SetupPc(SharpnessRow, S(Key.TitleSharpness),
                Sharpnesses.Select(s => s <= 0f ? S(Key.Off) : Mathf.RoundToInt(s * 100f) + "%").ToArray(), sharpIndex, onValueChanged);
            // a phone runs none of the FSRs that the last two rows are for
            if (PcTarget.Phone && !upscalers.Any(u => b.Fsr(u, false) || b.Fsr(u, true)))
                foreach (var item in new[] { modelItem, sharpItem })
                {
                    rows.Remove(item);
                    item.transform.SetAsLastSibling();
                    item.gameObject.SetActive(false);
                }
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].gameObject.SetActive(true);
                rows[i].transform.SetSiblingIndex(insertAt + i);
            }
            activeItems.InsertRange(insertAt, rows);
            UpdateLocks();
            return rows.Count;
        }

        // greyed out: what does not apply to the choices on the rows above
        static void UpdateLocks()
        {
            var b = Backend;
            if (b == null || scaleItem == null)
                return;
            bool native = scaleIndex == 0;
            string u = upscalers.Length > 0 ? upscalers[Mathf.Clamp(upscalerIndex, 0, upscalers.Length - 1)] : "auto";
            upscalerItem.SetPcLocked(native);
            bool nativeAa = scaleIndex == NativeAaIndex;
            modelItem.SetPcLocked(native || !b.Fsr4(u, nativeAa));
            sharpItem.SetPcLocked(native || !b.Fsr(u, nativeAa));
        }

        public static bool OnValueChanged(SettingMenuItem item)
        {
            if (item.configId == ScaleRow)
                scaleIndex = item.selectIndex;
            else if (item.configId == UpscalerRow)
                upscalerIndex = item.selectIndex;
            else if (item.configId == ModelRow)
                modelIndex = item.selectIndex;
            else if (item.configId == SharpnessRow)
                sharpIndex = item.selectIndex;
            else
                return false;
            UpdateLocks();
            return true;
        }

        public static bool Pending
        {
            get
            {
                var b = Backend;
                if (b == null || scaleItem == null || upscalers.Length == 0)
                    return false;
                return ModeIndex(b) != scaleIndex || upscalers[upscalerIndex] != b.Upscaler || (modelIndex == 1) != b.Lite
                    || Nearest(Sharpnesses, b.Sharpness) != sharpIndex;
            }
        }

        public static void Accept()
        {
            if (Pending)
                Backend.Apply(Scales[scaleIndex], scaleIndex == NativeAaIndex, upscalers[upscalerIndex], modelIndex == 1, Sharpnesses[sharpIndex]);
        }

        // the shipped Y reset: Native, Auto, Full, sharpening 50 % (the FSR default: FSR 4 at 2x came out softer than native)
        public static void ResetToDefault()
        {
            if (Backend == null || scaleItem == null)
                return;
            scaleIndex = 0;
            upscalerIndex = 0;
            modelIndex = 0;
            sharpIndex = 2;
            scaleItem.SetSelectIndex(scaleIndex, true, false);
            upscalerItem.SetSelectIndex(upscalerIndex, true, false);
            modelItem.SetSelectIndex(modelIndex, true, false);
            sharpItem.SetSelectIndex(sharpIndex, true, false);
            UpdateLocks();
        }

        public static MessageTextParseDataModel Description(SettingMenuItem item, MessageMsgFile optionFile)
        {
            if (!Owns(item) || optionFile == null)
                return null;
            Key k1, k2;
            if (item.configId == ScaleRow) { k1 = Key.DescScale1; k2 = Key.DescScale2; }
            else if (item.isPcLocked && item.configId == ModelRow) { k1 = Key.DescModelOff1; k2 = Key.DescModelOff2; }
            else if (item.isPcLocked) { k1 = Key.DescNative1; k2 = Key.DescNative2; }
            else if (item.configId == UpscalerRow) { k1 = Key.DescUpscaler1; k2 = Key.DescUpscaler2; }
            else if (item.configId == ModelRow) { k1 = Key.DescModel1; k2 = Key.DescModel2; }
            else { k1 = Key.DescSharpness1; k2 = Key.DescSharpness2; }
            return PcDisplayOptions.TextModel(item, optionFile, S(k1), S(k2));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key
        {
            TitleScale, TitleUpscaler, TitleModel, TitleSharpness, Auto, Full, Lite, Off,
            DescScale1, DescScale2, DescUpscaler1, DescUpscaler2, DescModel1, DescModel2, DescSharpness1, DescSharpness2,
            DescNative1, DescNative2, DescModelOff1, DescModelOff2,
            Native, NativeAa, UltraQuality, Quality, Balanced, Performance, UltraPerformance,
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
            { "en", new[] { "Render Scale", "Upscaler", "FSR 4 Model", "Sharpness", "Auto", "Full", "Lite", "Off",
                            "Native: the game as made. Lower steps run", "faster, but the picture gets less sharp.",
                            "Used for Native AA and the steps below it.", "Auto picks the best one this PC can run.",
                            "Lite is faster, for PCs without a graphics card.", "Full gives the best picture.",
                            "Makes the upscaled picture sharper.", "Off leaves it as it is.",
                            "Not used at Native.", "",
                            "Only when FSR 4 runs (Native AA and below).", "",
                            "Native", "Native AA", "Ultra Quality", "Quality", "Balanced", "Performance", "Ultra Perf." } },
            { "jp_kanji", new[] { "描画解像度", "アップスケーラー", "FSR 4モデル", "シャープネス", "自動", "フル", "ライト", "オフ",
                            "ネイティブ：ゲーム本来の　画面です。", "下の段階ほど　速く、少し　ぼやけます。",
                            "ネイティブAA以下で　使う　拡大方法です。", "自動は　PCに　合うものを　選びます。",
                            "ライトは　内蔵GPU向けで　速いです。", "フルが　いちばん　きれいです。",
                            "拡大した　画面を　くっきり　させます。", "オフで　拡大した　ままです。",
                            "ネイティブでは　使いません。", "",
                            "FSR 4の　ときだけです（ネイティブAA以下）。", "",
                            "ネイティブ", "ネイティブAA", "ウルトラクオリティ", "クオリティ", "バランス", "パフォーマンス", "ウルトラパフォ" } },
            { "jp_kana", new[] { "びょうがかいぞうど", "アップスケーラー", "FSR 4モデル", "シャープネス", "じどう", "フル", "ライト", "オフ",
                            "ネイティブ：もとの　がめんです。", "したの　だんかいほど　はやく、ぼやけます。",
                            "ネイティブAAいかの　かくだいほうほう。", "じどうは　PCに　あうものです。",
                            "ライトは　ないぞうGPUむけで　はやい。", "フルが　いちばん　きれいです。",
                            "かくだいした　がめんを　くっきり　させます。", "オフで　かくだいした　ままです。",
                            "ネイティブでは　つかいません。", "",
                            "FSR 4の　ときだけです（ネイティブAAいか）。", "",
                            "ネイティブ", "ネイティブAA", "ウルトラクオリティ", "クオリティ", "バランス", "パフォーマンス", "ウルトラパフォ" } },
            { "fr", new[] { "Échelle de rendu", "Upscaler", "Modèle FSR 4", "Netteté", "Auto", "Complet", "Lite", "Désactivée",
                            "Natif : le jeu tel quel, avec son FXAA.", "Natif AA et en dessous passent par l'upscaler.",
                            "Upscaler de Natif AA et des modes suivants.", "Auto choisit le meilleur pour ce PC.",
                            "Lite : modèle FSR 4 rapide pour GPU intégré.", "Complet donne la meilleure image.",
                            "Rend l'image agrandie plus nette.", "Désactivée la laisse telle quelle.",
                            "Inutilisé en mode Natif.", "",
                            "Uniquement avec FSR 4 (Natif AA et en dessous).", "",
                            "Natif", "Natif AA", "Ultra qualité", "Qualité", "Équilibré", "Performance", "Ultra perf." } },
            { "it", new[] { "Scala di rendering", "Upscaler", "Modello FSR 4", "Nitidezza", "Auto", "Completo", "Lite", "Disattiva",
                            "Nativa: il gioco originale, con il suo FXAA.", "Nativa AA e inferiori usano l'upscaler.",
                            "Upscaler per Nativa AA e le modalità sotto.", "Auto sceglie il migliore per questo PC.",
                            "Lite: modello FSR 4 veloce per GPU integrate.", "Completo dà l'immagine migliore.",
                            "Rende più nitida l'immagine ingrandita.", "Disattiva la lascia com'è.",
                            "Non usato in Nativa.", "",
                            "Solo con FSR 4 (Nativa AA e inferiori).", "",
                            "Nativa", "Nativa AA", "Ultra qualità", "Qualità", "Bilanciata", "Prestazioni", "Ultra prestazioni" } },
            { "de", new[] { "Renderskalierung", "Upscaler", "FSR-4-Modell", "Schärfe", "Auto", "Voll", "Lite", "Aus",
                            "Nativ: das Spiel wie gemacht, mit seinem FXAA.", "Ab Nativ AA abwärts über den Upscaler.",
                            "Upscaler für Nativ AA und die Modi darunter.", "Auto wählt das beste für diesen PC.",
                            "Lite: das schnellere FSR-4-Modell für iGPUs.", "Voll liefert das beste Bild.",
                            "Schärft das hochskalierte Bild.", "Aus lässt es unverändert.",
                            "Bei Nativ nicht genutzt.", "",
                            "Nur mit FSR 4 (ab Nativ AA abwärts).", "",
                            "Nativ", "Nativ AA", "Ultra-Qualität", "Qualität", "Ausgewogen", "Leistung", "Ultra-Leistung" } },
            { "es", new[] { "Escala de renderizado", "Escalador", "Modelo de FSR 4", "Nitidez", "Auto", "Completo", "Lite", "Desactivada",
                            "Nativo: el juego original, con su FXAA.", "Nativo AA e inferiores usan el escalador.",
                            "Escalador para Nativo AA y los modos inferiores.", "Auto elige el mejor para este PC.",
                            "Lite: modelo rápido de FSR 4 para GPU integrada.", "Completo da la mejor imagen.",
                            "Hace más nítida la imagen ampliada.", "Desactivada la deja tal cual.",
                            "No se usa en Nativo.", "",
                            "Solo con FSR 4 (Nativo AA e inferiores).", "",
                            "Nativo", "Nativo AA", "Ultra calidad", "Calidad", "Equilibrado", "Rendimiento", "Ultra rend." } },
            { "ko", new[] { "렌더링 배율", "업스케일러", "FSR 4 모델", "선명도", "자동", "풀", "라이트", "끄기",
                            "네이티브: 게임 본래의 화면입니다.", "아래 단계일수록 빠르고 덜 선명합니다.",
                            "네이티브 AA 이하에서 쓰입니다.", "자동은 이 PC에 맞는 것을 고릅니다.",
                            "라이트는 내장 GPU용 빠른 모델입니다.", "풀이 가장 좋은 화질입니다.",
                            "확대된 화면을 선명하게 합니다.", "끄기는 확대한 그대로입니다.",
                            "네이티브에서는 쓰지 않습니다.", "",
                            "FSR 4일 때만입니다 (네이티브 AA 이하).", "",
                            "네이티브", "네이티브 AA", "울트라 퀄리티", "퀄리티", "균형", "성능", "울트라 성능" } },
            { "sch", new[] { "渲染比例", "超分辨率", "FSR 4模型", "锐度", "自动", "完整", "精简", "关",
                            "原生：游戏原本的画面（FXAA）。", "原生AA及以下经由超分辨率处理。",
                            "原生AA及以下模式使用的超分辨率。", "自动会选择本机的最佳方式。",
                            "精简是面向集成显卡的快速模型。", "完整的画质最好。",
                            "使放大后的画面更清晰。", "关则保持放大后的原样。",
                            "原生模式下不使用。", "",
                            "仅用于FSR 4（原生AA及以下）。", "",
                            "原生", "原生AA", "超高画质", "画质", "平衡", "性能", "超高性能" } },
            { "tch", new[] { "渲染比例", "超解析度", "FSR 4模型", "銳利度", "自動", "完整", "精簡", "關",
                            "原生：遊戲原本的畫面（FXAA）。", "原生AA及以下經由超解析度處理。",
                            "原生AA及以下模式使用的超解析度。", "自動會選擇本機的最佳方式。",
                            "精簡是針對內顯的快速模型。", "完整的畫質最好。",
                            "使放大後的畫面更清晰。", "關則保持放大後的原樣。",
                            "原生模式下不使用。", "",
                            "僅用於FSR 4（原生AA及以下）。", "",
                            "原生", "原生AA", "超高畫質", "畫質", "平衡", "效能", "超高效能" } },
        };
    }
}
#endif
