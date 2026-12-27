#if !SWITCH
// Multiplayer stage 3: the chat box and feed (MpChat is the network half).
//
// Bottom left, over the game: the newest lines (chat, joins / leaves, other players' catches ...), each on a dark plate,
// fading out FadeAfter seconds after it came. T (when no keyboard / menu has the keys - PcTextInput, a text request) opens the
// game's own keyboard (PcTextInput, the one the game uses for names; Enter sends, Esc cancels): while it is open the last
// lines stay visible. All text is shown with rich text off (docs/MULTIPLAYER_SECURITY.md rule 6), in the game's font.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Udpr.Multiplayer
{
    public sealed class MpChatBox : MonoBehaviour
    {
        const int Shown = 6;
        const float FadeAfter = 12f, FadeTime = 1.5f;
        const float Width = 640f, RowH = 24f, Left = 16f, OverGame = 96f, OverMessage = 196f;

        static MpChatBox instance;
        GameObject canvasGo;
        readonly List<(RectTransform row, Image plate, TMPro.TextMeshProUGUI text)> rows = new List<(RectTransform, Image, TMPro.TextMeshProUGUI)>();
        // the pinned row while a first-time joiner waits for this host (MpJoinNotice) or an invite waits for this player's answer
        // (MpTalk.PinnedInvite): at the bottom, the lines one row up; it never fades
        (RectTransform row, Image plate, TMPro.TextMeshProUGUI text) pin;
        float pinnedAt;
        string pinnedText;
        bool dirty = true;

        /// <summary>The lowest row's height: above the game's message box while one is open.</summary>
        static float Bottom
        {
            get
            {
                var windows = Dpr.MsgWindow.MsgWindowManager.Instance;
                return windows != null && windows.MsgWindow != null && windows.MsgWindow.IsOpen ? OverMessage : OverGame;
            }
        }

        static void Log(string s) { UnityEngine.Debug.Log("[MpChatBox] " + s); }

        internal static void Install()
        {
            if (instance != null) return;
            var go = new GameObject("MpChatBox");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MpChatBox>();
            MpChat.Added += instance.OnAdded;
        }

        internal static void Uninstall()
        {
            if (instance == null) return;
            MpChat.Added -= instance.OnAdded;
            Destroy(instance.gameObject);
            instance = null;
        }

        void OnAdded() { dirty = true; }

        /// <summary>The chat key: opens the keyboard for a line (also PcTest chatopen).</summary>
        public static bool OpenKeyboard()
        {
            if (MpSession.Current == null || PcPlatform.PcTextInput.IsOpen) return false;
            var req = new PcPlatform.PcTextRequest
            {
                Header = "Chat",
                Guide = "Everyone in the session sees this line.",
                OkText = "Send",
                MaxLength = MpChat.MaxChars,
                Mode = PcPlatform.PcTextMode.Full,
            };
            var ui = Dpr.UI.UIManager.Instance;
            if (ui != null) req.Legal = ui.GetInputLimitHashSet();
            opened = true;
            PcPlatform.PcTextInput.OpenModal(req, null, text => { opened = false; MpChat.Say(text); }, () => opened = false);
            return true;
        }
        static bool opened;

        static bool CanOpen()
        {
            if (PcPlatform.PcTextInput.Captures || PcPlatform.PcInput.Scripted) return false;
            var fm = FieldManager.Instance;
            return fm != null;                                       // (the field: the title / intro have no session play)
        }

        void Update()
        {
            if (MpSession.Current == null) { Hide(); return; }
            try
            {
                if (Input.GetKeyDown(KeyCode.T) && CanOpen() && !BoundT()) OpenKeyboard();
                Draw();
            }
            catch (Exception e) { Log("update: " + e.GetType().Name + " " + e.Message); }
        }

        // (T is free in the default bindings; a player who bound it to a button keeps the button)
        static bool BoundT()
        {
            var t = PcPlatform.PcBindings.Live;
            if (t == null) return false;
            for (int a = 0; a < t.keys.GetLength(0); a++) if (t.keys[a, 0] == KeyCode.T || t.keys[a, 1] == KeyCode.T) return true;
            return false;
        }

        void Hide() { if (canvasGo != null && canvasGo.activeSelf) canvasGo.SetActive(false); }

        void Build()
        {
            canvasGo = new GameObject("MpChatBox canvas", typeof(RectTransform));
            DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32600;                            // (under the keyboard 32700 and the touch controls)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            for (int i = 0; i <= Shown; i++)
            {
                var go = new GameObject(i < Shown ? "line " + i : "join request", typeof(RectTransform));
                var rt = (RectTransform)go.transform;
                rt.SetParent(canvasGo.transform, false);
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = Vector2.zero;
                rt.anchoredPosition = new Vector2(Left, OverGame + i * (RowH + 2f));
                rt.sizeDelta = new Vector2(Width, RowH);
                var plate = go.AddComponent<Image>();
                plate.color = new Color(0f, 0f, 0f, 0.55f);
                plate.raycastTarget = false;
                var tgo = new GameObject("text", typeof(RectTransform));
                var trt = (RectTransform)tgo.transform;
                trt.SetParent(rt, false);
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(8f, 0f); trt.offsetMax = new Vector2(-8f, 0f);
                var t = tgo.AddComponent<TMPro.TextMeshProUGUI>();
                var fm = Dpr.Message.FontManager.Instance;
                if (fm != null && fm.GetFontAsset() != null) t.font = fm.GetFontAsset();
                t.richText = false;
                t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                t.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
                t.fontSize = 18f;
                t.raycastTarget = false;
                if (i < Shown) rows.Add((rt, plate, t));
                else pin = (rt, plate, t);
            }
        }

        void Draw()
        {
            var all = MpChat.Lines;
            float now = Time.realtimeSinceStartup;
            bool typing = opened && PcPlatform.PcTextInput.IsOpen;
            // the newest Shown lines that are still visible (all of them while typing)
            int first = Math.Max(0, all.Count - Shown);
            bool any = false;
            for (int i = first; i < all.Count; i++) if (typing || now - all[i].At < FadeAfter + FadeTime) { any = true; break; }
            if (now >= pinnedAt) { pinnedAt = now + 0.25f; pinnedText = MpJoinNotice.Pinned() ?? MpTalk.PinnedInvite(); }   // (not built every frame)
            string pinned = pinnedText;
            if (!any && pinned == null) { Hide(); return; }
            if (canvasGo == null) Build();
            if (!canvasGo.activeSelf) canvasGo.SetActive(true);
            int off = pinned != null ? 1 : 0;
            float bottom = Bottom;
            pin.row.anchoredPosition = new Vector2(Left, bottom);
            pin.row.gameObject.SetActive(pinned != null);
            if (pinned != null && pin.text.text != pinned)
            {
                AddGlyphs(pinned);
                pin.text.text = pinned;
                pin.text.color = new Color(1f, 0.85f, 0.45f);
                pin.plate.color = new Color(0f, 0f, 0f, 0.75f);
                pin.row.sizeDelta = new Vector2(Mathf.Min(pin.text.GetPreferredValues(pinned).x + 16f, Width), RowH);
            }
            for (int r = 0; r < Shown; r++)
            {
                int i = all.Count - 1 - r;                           // row 0 = the newest, at the bottom (above the pinned row)
                var (row, plate, text) = rows[r];
                row.anchoredPosition = new Vector2(Left, bottom + (r + off) * (RowH + 2f));
                if (i < first || i < 0) { row.gameObject.SetActive(false); continue; }
                var l = all[i];
                float age = now - l.At;
                float alpha = typing ? 1f : Mathf.Clamp01(1f - (age - FadeAfter) / FadeTime);
                if (alpha <= 0f) { row.gameObject.SetActive(false); continue; }
                row.gameObject.SetActive(true);
                if (dirty || text.text.Length == 0 || row.name != "line " + i)
                {
                    row.name = "line " + i;
                    string s = Format(l);
                    AddGlyphs(s);
                    text.text = s;
                    text.color = ColorOf(l.Kind);
                    // the plate fits the line
                    row.sizeDelta = new Vector2(Mathf.Min(text.GetPreferredValues(s).x + 16f, Width), RowH);
                }
                plate.color = new Color(0f, 0f, 0f, 0.55f * alpha);
                var c = text.color; c.a = alpha; text.color = c;
            }
            dirty = false;
        }

        static string Format(MpChat.Line l)
        {
            switch (l.Kind)
            {
                case MpChat.LineKind.Joined: return l.Name + " joined the session.";
                case MpChat.LineKind.Left: return l.Name + " left the session.";
                case MpChat.LineKind.Event: return l.Text.StartsWith("'") ? l.Name + l.Text : l.Name + " " + l.Text;
                case MpChat.LineKind.Notice: return l.Text;
                default: return l.Name + ": " + l.Text;
            }
        }

        static Color ColorOf(MpChat.LineKind k)
        {
            switch (k)
            {
                case MpChat.LineKind.Joined:
                case MpChat.LineKind.Left: return new Color(0.75f, 0.8f, 0.85f);
                case MpChat.LineKind.Event: return new Color(1f, 0.85f, 0.45f);
                case MpChat.LineKind.Mine: return new Color(0.7f, 0.95f, 1f);
                case MpChat.LineKind.Notice: return new Color(1f, 0.6f, 0.55f);
                default: return Color.white;
            }
        }

        // the game's dynamic font gets the glyphs of other players' text (as PcTextInput does for its grid)
        static void AddGlyphs(string s)
        {
            try { Dpr.Message.FontManager.Instance?.GetFontAssetInfo()?.AddCharacters(s); } catch (Exception) { }
        }

        void OnDestroy() { if (canvasGo != null) Destroy(canvasGo); }
    }
}
#endif
