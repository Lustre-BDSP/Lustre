#if !SWITCH
// PC platform layer: the Field Camera option as a row of the Options window (Controls page). A
// camera like The Ranchers' (turn it by dragging, zoom a little); the default is the original's.
//
//   ConfigID  page      row            settings.ini   values
//   280       Controls  Field Camera   camera_mode       original | free | wide   (PcFieldOrbit)
// (ConfigID range 280-284: the camera rows. Taken: 100-115 PC rows, 500 on extras, 160-169 QoL, 170-177 effects, 180-189 +
// 260-269 graphics, 190-199 UI, 200-224 key rows, 270-279 water, 300-324 pad rows, 400-499 multiplayer.)
// Every player has the row (phones: two fingers turn it, a pinch zooms, a two-finger double tap resets). Applied with the window's
// "save these settings?" yes; `--set camera_mode=free` for one run.
using System;
using System.Collections.Generic;
using Dpr.Message;
using Dpr.UI;
using UnityEngine;
using UnityEngine.Events;

namespace PcPlatform
{
    public static class PcCameraOptions
    {
        public const int FirstRow = 280;
        public const int Count = 1;
        const string RowName = "PcFieldCamera";
        static readonly string[] Names = { "original", "free", "wide" };

        // every player, phones and the IL2CPP / HybridCLR players too (touch: two fingers turn / pinch; PcFieldOrbit's Lite bounds check)
        public static bool Supported => true;

        static bool loaded;
        static int mode;                        // in effect
        static int chosen;
        static SettingMenuItem item;

        static void Load()
        {
            if (loaded)
                return;
            loaded = true;
            if (!Supported)
                return;
            string v = PcSettingsIni.Get("camera_mode");
            if (!string.IsNullOrEmpty(v))
            {
                v = v.Trim().ToLowerInvariant();
                int i = Array.IndexOf(Names, v);
                if (i < 0 && int.TryParse(v, out int n) && n >= 0 && n < Names.Length)
                    i = n;
                mode = i < 0 ? 0 : i;
            }
            PcFieldOrbit.SetMode(mode);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Load();

        /// <summary>PcTest's `orbit ... <mode>`: the mode at once (not saved).</summary>
        public static void Set(int m)
        {
            Load();
            if (!Supported)
                return;
            mode = Mathf.Clamp(m, 0, Names.Length - 1);
            PcFieldOrbit.SetMode(mode);
        }

        // ---- the Options row ----------------------------------------------------------------------------------------------------
        public static bool Owns(SettingMenuItem it) => it != null && Owns(it.configId);

        public static bool Owns(ConfigID id) => (int)id >= FirstRow && (int)id < FirstRow + Count;

        public static void MoveRowsToEnd(Transform content)
        {
            var t = content.Find(RowName);
            if (t != null)
                t.SetAsLastSibling();
        }

        // the row at list position insertAt; returns how many were put in (0 where unsupported)
        public static int Open(Transform content, List<SettingMenuItem> activeItems, UnityAction<SettingMenuItem> onValueChanged, Transform cursor,
            int insertAt)
        {
            Load();
            item = null;
            if (!Supported)
            {
                var t = content.Find(RowName);
                if (t != null)
                    t.gameObject.SetActive(false);
                return 0;
            }
            var row = PcDisplayOptions.Row(content, RowName, cursor);
            if (row == null)
            {
                UnityEngine.Debug.LogWarning("[PcPlatform] camera options: no row to clone");
                return 0;
            }
            chosen = mode;
            row.SetupPc((ConfigID)FirstRow, S(Key.Title), new[] { S(Key.Original), S(Key.Free), S(Key.Wide) }, chosen, onValueChanged);
            PcQualityOptions.FitTitle(row);
            row.gameObject.SetActive(true);
            row.transform.SetSiblingIndex(insertAt);
            activeItems.Insert(insertAt, row);
            item = row;
            return 1;
        }

        public static bool OnValueChanged(SettingMenuItem it)
        {
            if (!Owns(it))
                return false;
            chosen = it.selectIndex;
            return true;
        }

        public static bool Pending => loaded && Supported && item != null && chosen != mode;

        // the shipped "save these settings?" yes
        public static void Accept()
        {
            if (!Pending)
                return;
            mode = chosen;
            PcSettingsIni.Set("# field camera (Options > Controls): original|free|wide", "camera_mode=" + Names[mode]);
            PcFieldOrbit.SetMode(mode);
            UnityEngine.Debug.Log("[PcPlatform] camera options: camera_mode=" + Names[mode] + " (saved)");
        }

        // the shipped Y reset: Original
        public static void ResetToDefault()
        {
            chosen = 0;
            if (item != null)
                item.SetSelectIndex(0, true, false);
        }

        public static MessageTextParseDataModel Description(SettingMenuItem it, MessageMsgFile optionFile)
        {
            if (!Owns(it) || optionFile == null)
                return null;
            if (PcTouchControls.TouchDriven)
                return PcDisplayOptions.TextModel(it, optionFile, S(Key.Touch1), S(Key.Touch2));
            return PcDisplayOptions.TextModel(it, optionFile, S(Key.Desc1), S(Key.Desc2));
        }

        // ---- texts in the game's nine languages (+ Japanese kana mode); English where the font cannot draw one -----------------
        enum Key { Title, Original, Free, Wide, Desc1, Desc2, Touch1, Touch2 }

        static string S(Key k)
        {
            string lang = PcDisplayOptions.LangCode();
            string en = table["en"][(int)k];
            string[] row;
            if (lang == "en" || !table.TryGetValue(lang, out row) || (int)k >= row.Length || string.IsNullOrEmpty(row[(int)k]))
                return en;
            return PcDisplayOptions.Drawable(row[(int)k], en);
        }

        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>
        {
            { "en", new[] { "Field Camera", "Original", "Free", "Free + wide",
                "Free: turn it with the right stick or middle mouse,", "zoom with the wheel. R3 or H: as it was.",
                "Free: turn it with two fingers, pinch to zoom.", "Double tap: as it was." } },
            { "jp_kanji", new[] { "フィールドのカメラ", "オリジナル", "自由", "自由＋広角",
                "自由：右スティックか　中ボタンで　回転、", "ホイールで　ズーム。R3かHで　戻す。",
                "自由：2本指で　回転、つまんで　ズーム。", "ダブルタップで　戻す。" } },
            { "jp_kana", new[] { "フィールドの　カメラ", "オリジナル", "じゆう", "じゆう＋こうかく",
                "じゆう：みぎスティックで　かいてん、", "ホイールで　ズーム。R3かHで　もどす。",
                "じゆう：2ほんの　ゆびで　かいてん、", "つまんで　ズーム。2かいタップで　もどす。" } },
            { "fr", new[] { "Caméra du terrain", "Originale", "Libre", "Libre + grand angle",
                "Libre : tournez-la au stick droit ou clic molette,", "zoomez à la molette. R3 ou H : retour.",
                "Libre : tournez-la à deux doigts, pincez pour", "zoomer. Double tape : retour." } },
            { "it", new[] { "Camera sul campo", "Originale", "Libera", "Libera + grandangolo",
                "Libera: gira con levetta destra o tasto centrale,", "zoom con la rotella. R3 o H: come prima.",
                "Libera: gira con due dita, pizzica per lo zoom.", "Doppio tocco: come prima." } },
            { "de", new[] { "Feldkamera", "Original", "Frei", "Frei + Weitwinkel",
                "Frei: drehen mit rechtem Stick, mittlerer", "Maustaste; Zoom: Mausrad. R3 / H: zurück.",
                "Frei: mit zwei Fingern drehen, Zoom mit zwei", "Fingern auf und zu. Doppeltippen: zurück." } },
            { "es", new[] { "Cámara del mapa", "Original", "Libre", "Libre + gran angular",
                "Libre: gira con el stick derecho o botón central,", "zoom con la rueda. R3 o H: como antes.",
                "Libre: gira con dos dedos, pellizca para el zoom.", "Doble toque: como antes." } },
            { "ko", new[] { "필드 카메라", "원본", "자유", "자유 + 광각",
                "자유: 오른쪽 스틱이나 가운데 버튼으로", "회전, 휠로 줌. R3 또는 H: 원래대로.",
                "자유: 두 손가락으로 회전, 오므려서 줌.", "두 번 탭: 원래대로." } },
            { "sch", new[] { "野外镜头", "原版", "自由", "自由＋广角",
                "自由：用右摇杆或鼠标中键旋转镜头，", "滚轮缩放。R3或H：复原。",
                "自由：双指旋转镜头，捏合缩放。", "双击：复原。" } },
            { "tch", new[] { "野外鏡頭", "原版", "自由", "自由＋廣角",
                "自由：用右搖桿或滑鼠中鍵旋轉鏡頭，", "滾輪縮放。R3或H：復原。",
                "自由：雙指旋轉鏡頭，捏合縮放。", "點兩下：復原。" } },
        };
    }
}
#endif
