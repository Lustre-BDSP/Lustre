#if !SWITCH
// PC platform layer: the water options as rows of the Options window (Graphics page, after the shadow / mirror rows). NOT shipped
// code. The default is the original look.
//
//   Water Reflections   Off / Subtle / Clear  a planar reflection of the scene in the water surface (PcWater: one mirrored
//                                             camera per frame for the water plane covering most of the view; its size follows
//                                             Mirror Reflections: half the 3D view, High = the full 3D view). Subtle = as real water
//                                             (physical Fresnel: mostly at low angles); Clear = a stylised layer plainly seen from the
//                                             field camera (real water shows little reflection from above)
//   Water Quality       Original / Realistic  Realistic = light through water: clear shallows showing the (refracted) bottom,
//                                             darker blue-green with depth, physical Fresnel, sharp sun glints, a light foam
//                                             band at real shores (PcWater's replacement water shaders), not
//                                             the game's deep sea blue
// Off + Original is the game as made (the default): the game's own water shaders draw, PcWater changes nothing. Phones and the
// IL2CPP / HybridCLR players keep Off + Original: no rows, the settings.ini values are not read there.
// settings.ini: water_reflections=off|subtle|clear ("on" read as subtle), water_quality=original|realistic ("enhanced" read as realistic) (`--set` for one run); applied with the window's
// "save these settings?" yes, from the next frame on.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcWaterOptions
    {
        public const int FirstRow = 270;        // ConfigID 270-271 (the water range 270-279; 200-224 key rows, 300-324 pad rows)
        public const int Count = 2;
        const int ReflectionRow = 0, QualityRow = 1;
        static readonly string[] RowNames = { "PcWaterReflections", "PcWaterQuality" };

        public static bool Supported => PcQualityOptions.Supported;

        static bool loaded;
        static int reflections, quality;        // in effect
        static readonly int[] chosen = new int[Count];
        static readonly SettingMenuItem[] items = new SettingMenuItem[Count];

        public static bool Reflections { get { Load(); return reflections > 0; } }
        /// <summary>0 Off, 1 Subtle (physical: mostly at low angles), 2 Clear (stylised: plainly seen from the field camera).</summary>
        public static int ReflectionLevel { get { Load(); return reflections; } }
        static readonly string[] ReflectionNames = { "Off", "Subtle", "Clear" };
        public static bool Enhanced { get { Load(); return quality > 0; } }      // Water Quality Realistic (the shaders' _PcWaterEnhanced)

        static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            if (!Supported)
                return;
            string r = PcSettingsIni.Get("water_reflections");
            reflections = Parse(r != null && r.Trim().ToLowerInvariant() == "on" ? "subtle" : r, new[] { "off", "subtle", "clear" });
            string q = PcSettingsIni.Get("water_quality");
            quality = Parse(q != null && q.Trim().ToLowerInvariant() == "enhanced" ? "realistic" : q, new[] { "original", "realistic" });
            Apply();
        }

        static int Parse(string v, string[] names)
        {
            if (string.IsNullOrEmpty(v))
                return 0;
            v = v.Trim().ToLowerInvariant();
            int i = Array.IndexOf(names, v);
            if (i >= 0)
                return i;
            return int.TryParse(v, out i) && i >= 0 && i < names.Length ? i : 0;
        }

        static void Apply()
        {
            UnityEngine.Debug.Log("[PcPlatform] water options: reflections " + ReflectionNames[reflections] + ", quality "
                + (quality > 0 ? "Realistic" : "Original"));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Load();

        /// <summary>Both values at once (PcTest's `water` step; the Options rows go through Accept). Not saved.</summary>
        public static void Set(int reflectionLevel, bool enhanced)
        {
            Load();
            if (!Supported)
                return;
            reflections = Mathf.Clamp(reflectionLevel, 0, 2);
            quality = enhanced ? 1 : 0;
            Apply();
        }

        // ---- the Options rows -------------------------------------------------------------------------------------------------------
        public static bool Owns(SettingMenuItem item) => item != null && Owns(item.configId);

        public static bool Owns(ConfigID id) => (int)id >= FirstRow && (int)id < FirstRow + Count;

        public static void MoveRowsToEnd(Transform content)
        {
            foreach (var name in RowNames)
            {
                var t = content.Find(name);
                if (t != null)
                    t.SetAsLastSibling();
            }
        }

        // the rows at list position insertAt (after the shadow / mirror rows); returns how many were put in (0 where unsupported)
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            Load();
            if (!Supported)
            {
                foreach (var name in RowNames)
                {
                    var t = content.Find(name);
                    if (t != null)
                        t.gameObject.SetActive(false);
                }
                return 0;
            }
            chosen[ReflectionRow] = reflections;
            chosen[QualityRow] = quality;
            var values = new[]
            {
                new[] { S(Key.Off), S(Key.Subtle), S(Key.Clear) },
                new[] { S(Key.Original), S(Key.Realistic) },
            };
            var titles = new[] { S(Key.TitleReflections), S(Key.TitleQuality) };
            int n = 0;
            for (int i = 0; i < Count; i++)
            {
                var item = PcDisplayOptions.Row(content, RowNames[i], cursor);
                if (item == null)
                {
                    UnityEngine.Debug.LogWarning("[PcPlatform] water options: no row to clone");
                    break;
                }
                item.SetupPc((ConfigID)(FirstRow + i), titles[i], values[i], chosen[i], onValueChanged);
                PcQualityOptions.FitTitle(item);             // (the shipped title size; one-line autosize only for a too-wide title)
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
                if (!loaded || !Supported)
                    return false;
                return items[ReflectionRow] != null && chosen[ReflectionRow] != reflections
                    || items[QualityRow] != null && chosen[QualityRow] != quality;
            }
        }

        // the shipped "save these settings?" yes: in effect from the next frame, saved
        public static void Accept()
        {
            if (!Pending)
                return;
            if (items[ReflectionRow] != null) reflections = chosen[ReflectionRow];
            if (items[QualityRow] != null) quality = chosen[QualityRow];
            PcSettingsIni.Set("# water (Options > Graphics): off|subtle|clear, original|realistic",
                "water_reflections=" + ReflectionNames[reflections].ToLowerInvariant(),
                "water_quality=" + (quality > 0 ? "realistic" : "original"));
            Apply();
            UnityEngine.Debug.Log("[PcPlatform] water options: saved");
        }

        // the shipped Y reset: Off, Original (applied with the reset's Accept)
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
            return PcDisplayOptions.TextModel(item, optionFile, S(Key.DescReflections1 + 2 * i), S(Key.DescReflections1 + 2 * i + 1));
        }

        // ---- the row texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -------------
        enum Key
        {
            TitleReflections, TitleQuality,
            Off, Subtle, Original, Realistic,
            DescReflections1, DescReflections2, DescQuality1, DescQuality2,
            Clear,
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
            { "en", new[] { "Water Reflections", "Water Quality",
                            "Off", "Subtle", "Original", "Realistic",
                            "Subtle: as real water, mostly at low angles.", "Clear: the scenery plainly mirrored from above.",
                            "Realistic: clear shallows, darker deep water,", "reflections at low angles and sun glints.", "Clear" } },
            { "jp_kanji", new[] { "水面の反射", "水の品質",
                            "オフ", "控えめ", "オリジナル", "リアル",
                            "控えめ：本物の　水のように　映ります。", "くっきり：上からでも　景色が　映ります。",
                            "リアル：浅瀬は　透きとおり、深みは暗く、", "景色が　映り、日差しで　きらめきます。", "くっきり" } },
            { "jp_kana", new[] { "すいめんの　はんしゃ", "みずの　ひんしつ",
                            "オフ", "ひかえめ", "オリジナル", "リアル",
                            "ひかえめ：ほんものの　みずの　ようです。", "くっきり：けしきが　よく　うつります。",
                            "リアル：あさせは　すきとおり、", "ひかりが　きらめきます。", "くっきり" } },
            { "fr", new[] { "Reflets dans l'eau", "Qualité de l'eau",
                            "Non", "Discrets", "Originale", "Réaliste",
                            "Discrets : comme de l'eau réelle, vue de biais.", "Nets : le paysage bien reflété, même de haut.",
                            "Réaliste : eau claire au bord, sombre au large,", "reflets rasants et éclats du soleil.", "Nets" } },
            { "it", new[] { "Riflessi nell'acqua", "Qualità dell'acqua",
                            "No", "Tenui", "Originale", "Realistica",
                            "Tenui: come acqua vera, soprattutto di sbieco.", "Nitidi: il paesaggio riflesso anche dall'alto.",
                            "Realistica: acqua limpida a riva, scura al largo,", "riflessi radenti e scintillii del sole.", "Nitidi" } },
            { "de", new[] { "Wasserspiegelungen", "Wasserqualität",
                            "Aus", "Dezent", "Original", "Realistisch",
                            "Dezent: wie echtes Wasser, vor allem flach.", "Deutlich: klar gespiegelt, auch von oben.",
                            "Realistisch: klares Flachwasser, dunkle Tiefe,", "flache Spiegelungen und Sonnenglitzern.", "Deutlich" } },
            { "es", new[] { "Reflejos en el agua", "Calidad del agua",
                            "No", "Sutiles", "Original", "Realista",
                            "Sutiles: como agua real, sobre todo al ras.", "Nítidos: el paisaje reflejado incluso desde arriba.",
                            "Realista: orillas claras, aguas hondas oscuras,", "reflejos rasantes y destellos del sol.", "Nítidos" } },
            { "ko", new[] { "수면 반사", "물 품질",
                            "끄기", "은은하게", "원본", "사실적",
                            "은은하게: 실제 수면처럼 비칩니다.", "선명하게: 위에서도 경치가 비칩니다.",
                            "사실적: 얕은 물은 맑고 깊은 물은 어둡게,", "낮은 각도의 반사와 햇빛의 반짝임.", "선명하게" } },
            { "sch", new[] { "水面反射", "水面品质",
                            "关", "柔和", "原版", "写实",
                            "柔和：如真实水面，多在低角度可见。", "清晰：从上方也能看清倒影。",
                            "写实：浅水清澈、深水幽暗，", "低角度倒影与阳光闪烁。", "清晰" } },
            { "tch", new[] { "水面反射", "水面品質",
                            "關", "柔和", "原版", "寫實",
                            "柔和：如真實水面，多在低角度可見。", "清晰：從上方也能看清倒影。",
                            "寫實：淺水清澈、深水幽暗，", "低角度倒影與陽光閃爍。", "清晰" } },
        };
    }
}
#endif
