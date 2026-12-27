#if !SWITCH
// PC platform layer: the name of the song that starts, over the running game (option "songnames", the Music page's Next song). NOT shipped code.
//
// Only for songs PcMusicPlayer plays: the game's own have no names of ours. It slides in at the top left, under the place's name, stays a few
// seconds and takes no input; over the Music page it is at the lower right, where the page is empty.
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public sealed class PcSongNotice : MonoBehaviour
    {
        const float Seconds = 4f, Slide = 0.3f, Width = 400f, Height = 58f, Edge = 24f;

        static PcSongNotice instance;
        GameObject canvas;
        RectTransform row;
        CanvasGroup group;
        TextMeshProUGUI title, game;
        float since;

        /// <summary>What it says now, null: nothing (tests).</summary>
        public static string Showing => instance != null && instance.canvas != null && instance.canvas.activeSelf ? instance.title.text + " / " + instance.game.text : null;

        public static void Show(string song, string from)
        {
            if (instance == null)
            {
                var go = new GameObject("PcSongNotice") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<PcSongNotice>();
            }
            instance.Begin(song, from);
        }

        public static void Hide() { if (instance != null && instance.canvas != null) instance.canvas.SetActive(false); }

        void Begin(string song, string from)
        {
            var fonts = Dpr.Message.FontManager.Instance;
            if (fonts == null || fonts.GetFontAsset() == null) return;
            if (canvas == null) Build();
            title.font = game.font = fonts.GetFontAsset();
            try { fonts.GetFontAssetInfo()?.AddCharacters(song + from); } catch (System.Exception) { }
            title.text = song;
            game.text = from;
            float wide = Mathf.Max(title.GetPreferredValues(song).x, game.GetPreferredValues(from).x);
            row.sizeDelta = new Vector2(Mathf.Clamp(wide + 34f, 160f, Width), Height);
            since = Time.realtimeSinceStartup;
            canvas.SetActive(true);
            Place(0f);
        }

        void Update()
        {
            if (canvas == null || !canvas.activeSelf) return;
            float t = Time.realtimeSinceStartup - since;
            if (t >= Seconds) { canvas.SetActive(false); return; }
            Place(Mathf.SmoothStep(0f, 1f, Mathf.Min(t, Seconds - t) / Slide));
        }

        void Place(float shown)
        {
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0f, 1f);
            float away = (1f - shown) * 60f;
            row.anchoredPosition = new Vector2(Edge - away, -96f);
            group.alpha = shown;
        }

        void Build()
        {
            canvas = new GameObject("PcSongNotice canvas", typeof(RectTransform));
            DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32590;                                 // (under the chat)
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var go = new GameObject("song", typeof(RectTransform));
            row = (RectTransform)go.transform;
            row.SetParent(canvas.transform, false);
            group = go.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            var plate = go.AddComponent<Image>();
            plate.color = new Color(0f, 0f, 0f, 0.65f);
            plate.raycastTarget = false;
            var line = new GameObject("line", typeof(RectTransform));       // (the pink of the X menu's Music button)
            var lr = (RectTransform)line.transform;
            lr.SetParent(row, false);
            lr.anchorMin = Vector2.zero; lr.anchorMax = new Vector2(0f, 1f);
            lr.pivot = new Vector2(0f, 0.5f);
            lr.sizeDelta = new Vector2(5f, 0f);
            var colour = line.AddComponent<Image>();
            colour.color = new Color(0.98f, 0.55f, 0.72f);
            colour.raycastTarget = false;
            title = Line("title", 0.44f, 1f, 21f, Color.white);
            game = Line("game", 0f, 0.48f, 15f, new Color(0.8f, 0.85f, 0.9f));
        }

        TextMeshProUGUI Line(string name, float from, float to, float size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(row, false);
            r.anchorMin = new Vector2(0f, from); r.anchorMax = new Vector2(1f, to);
            r.offsetMin = new Vector2(18f, 0f); r.offsetMax = new Vector2(-14f, 0f);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.richText = false;                                     // (a file's name is shown as it is)
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.fontSize = size;
            t.color = colour;
            t.raycastTarget = false;
            return t;
        }

        void OnDestroy() { if (canvas != null) Destroy(canvas); }
    }
}
#endif
