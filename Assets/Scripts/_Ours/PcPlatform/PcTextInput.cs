#if !SWITCH
// PC platform layer: the in-game software keyboard. NOT shipped code (the console shows its system keyboard applet).
// Backported from uDPRE 0.5.0 ("In-game keyboard is now available instead of a separate window"): PcTextMode, PcTextRequest,
// PcTextLine, PcTextGrid and PcTextInput of its 0.5.15 player, reproduced as read from that build, with these
// differences:
//   - the pad is read through PcHid.SamplePad (PcPadRaw + PcBindings: any controller), so it
//     works in Linux players too;
//   - only the modal keyboard is ported: the one-line "inline" mode serves uDPRE's LAN chat, which this tree does not have yet;
// Rounded panels and buttons use PcUiPill's circle sprite (uDPRE PcUiPill.Circle).
//
// Use: PcSwkbd.ShowKeyboardAsync opens it for Dpr.UI.SoftwareKeyboard (settings.ini `swkbd=dialog` keeps the old blocking
// dialogs). Keyboard: type, Enter = OK, Esc = cancel, arrows / Home / End / Delete, Ctrl+V pastes. Controller (Switch names):
// stick / d-pad pick a character, A types it, B deletes (B on an empty line cancels), Y types a space, L / R turn the page,
// ZL / ZR move the caret, + = OK, - = cancel. Mouse or finger: a character, a page tab, Space, Delete (held: more than one), OK or Cancel.
// While it is open, and until the keys / buttons that closed it are released, the game gets no keyboard or pad input
// (PcHid.Sample asks Captures).
using System;
using System.Collections.Generic;
using System.Text;
using nn.hid;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    public enum PcTextMode
    {
        Full = 0,
        Numeric = 1,
        Ascii = 2,
        DownloadCode = 3,
    }

    // What to ask for (uDPRE PcTextRequest).
    public class PcTextRequest
    {
        public string Header = "";
        public string Sub = "";
        public string Guide = "";
        public string OkText = "";
        public string Initial = "";
        public bool CaretAtStart;
        public bool Hide;                    // password mode: shown as dots
        public int MaxLength = 16;
        public int MinLength;
        public PcTextMode Mode;
        public int Invalid;                  // nn.swkbd.InvalidChar flags
        public HashSet<int> Legal;           // Full mode: the characters the game's font has (UIManager.GetInputLimitHashSet)
        public bool Inline;
        public Vector2 InlinePos = new Vector2(20f, 20f);
        public float InlineWidth = 600f;
    }

    // The edited line: text + caret (uDPRE PcTextLine).
    public class PcTextLine
    {
        readonly PcTextRequest req;
        public string Text = "";
        public int Caret;

        public PcTextLine(PcTextRequest req)
        {
            this.req = req;
            Insert(req.Initial ?? "");
            Caret = req.CaretAtStart ? 0 : Text.Length;
        }

        // Whether the request allows c.
        public bool Accept(char c)
        {
            if (char.IsControl(c) || char.IsSurrogate(c))
                return false;
            switch (req.Mode)
            {
                case PcTextMode.Numeric:
                    if (c < '0' || c > '9') return false;
                    break;
                case PcTextMode.Ascii:
                    if (c < ' ' || c > '~') return false;
                    break;
                case PcTextMode.DownloadCode:
                    if ((c < '0' || c > '9') && (c < 'A' || c > 'Z')) return false;
                    break;
            }
            int bad = req.Invalid;
            if (((bad & 2) != 0 && (c == ' ' || c == '　'))
                || ((bad & 4) != 0 && (c == '@' || c == '＠'))
                || ((bad & 8) != 0 && (c == '%' || c == '％'))
                || ((bad & 0x10) != 0 && (c == '/' || c == '／'))
                || ((bad & 0x20) != 0 && (c == '\\' || c == '＼'))
                || ((bad & 0x40) != 0 && ((c >= '0' && c <= '9') || (c >= '０' && c <= '９'))))
                return false;
            if (req.Mode == PcTextMode.Full && req.Legal != null && req.Legal.Count > 0 && !req.Legal.Contains(c) && c != ' ')
                return false;
            return true;
        }

        // Download codes are upper case.
        public char Shape(char c)
        {
            return req.Mode == PcTextMode.DownloadCode && c >= 'a' && c <= 'z' ? (char)(c - 0x20) : c;
        }

        // Inserts the accepted characters of s at the caret, up to MaxLength; -> how many.
        public int Insert(string s)
        {
            if (string.IsNullOrEmpty(s))
                return 0;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = Shape(s[i]);          // (download code: a lower-case letter typed or pasted is its capital)
                if (Text.Length + sb.Length >= req.MaxLength)
                    break;
                if (Accept(c))
                    sb.Append(c);
            }
            if (sb.Length == 0)
                return 0;
            Text = Text.Substring(0, Caret) + sb + Text.Substring(Caret);
            Caret += sb.Length;
            return sb.Length;
        }

        public void Backspace()
        {
            if (Caret > 0)
            {
                Text = Text.Remove(Caret - 1, 1);
                Caret--;
            }
        }

        public void Delete()
        {
            if (Caret < Text.Length)
                Text = Text.Remove(Caret, 1);
        }

        public void Move(int d) { Caret = Mathf.Clamp(Caret + d, 0, Text.Length); }
        public void Home() { Caret = 0; }
        public void End() { Caret = Text.Length; }
    }

    // The character pages for pad / mouse typing (uDPRE PcTextGrid).
    public class PcTextGrid
    {
        public const int Cols = 13;
        public const int Rows = 6;
        public const int PerPage = Cols * Rows;
        const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string Lower = "abcdefghijklmnopqrstuvwxyz";
        const string Digits = "0123456789";
        const string Symbols = ".,!?'\"-&()/:;~@#%+*=_<>[]$^…·「」、。♀♂";
        const string Accents = "ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÑÒÓÔÕÖØŒÙÚÛÜÝàáâãäåæçèéêëìíîïñòóôõöøœùúûüýÿß¡¿«»";
        const string Hiragana = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをんがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽぁぃぅぇぉっゃゅょゎー";

        public readonly List<KeyValuePair<string, string>> Pages = new List<KeyValuePair<string, string>>();  // (tab label, chars)
        public int PageIndex;
        public int Cell;

        public PcTextGrid(PcTextLine line, PcTextRequest req)
        {
            var lang = Dpr.UI.UIManager.GetCurrentLangId();
            if (req.Mode == PcTextMode.Numeric)
            {
                Add("0-9", Digits, line);
                return;
            }
            if (req.Mode == PcTextMode.DownloadCode)
            {
                Add("A-Z", Upper, line);
                Add("0-9", Digits, line);
                return;
            }
            if (lang == Dpr.Message.MessageEnumData.MsgLangId.JPN)
            {
                Add("あ", Hiragana, line);
                Add("ア", Katakana(), line);
            }
            Add("ABC", Upper, line);
            Add("abc", Lower, line);
            Add("123!?", Digits + Symbols, line);
            if (req.Mode == PcTextMode.Full && lang != Dpr.Message.MessageEnumData.MsgLangId.JPN)
                Add("Àé", Accents, line);
        }

        static string Katakana()
        {
            var sb = new StringBuilder();
            foreach (char c in Hiragana)
                sb.Append(c >= 'ぁ' && c < 'ぁ' + 0x56 ? (char)(c + 0x60) : c);
            return sb.ToString();
        }

        // The characters the line accepts, once each, in pages of PerPage ("label", "label2", ...).
        void Add(string label, string chars, PcTextLine line)
        {
            var sb = new StringBuilder();
            foreach (char c in chars)
                if (line.Accept(c) && sb.ToString().IndexOf(c) < 0)
                    sb.Append(c);
            for (int at = 0, n = 0; at < sb.Length; at += PerPage, n++)
                Pages.Add(new KeyValuePair<string, string>(n == 0 ? label : label + (n + 1), sb.ToString(at, Math.Min(PerPage, sb.Length - at))));
        }

        public string Chars { get { return Pages.Count > 0 ? Pages[PageIndex].Value : ""; } }

        // Moves the selection by dx / dy cells, wrapping within the page.
        public void Step(int dx, int dy)
        {
            int n = Chars.Length;
            if (n == 0)
                return;
            int row = Cell / Cols, col = Cell % Cols, rows = (n + Cols - 1) / Cols;
            if (dx != 0)
            {
                int inRow = Math.Min(Cols, n - row * Cols);
                col = (col + inRow + dx) % inRow;
            }
            if (dy != 0)
            {
                row = (row + rows + dy) % rows;
                col = Math.Min(col, Math.Min(Cols, n - row * Cols) - 1);
            }
            Cell = row * Cols + col;
        }

        public void TurnPage(int d)
        {
            if (Pages.Count == 0)
                return;
            PageIndex = (PageIndex + Pages.Count + d) % Pages.Count;
            Cell = Math.Max(0, Math.Min(Cell, Chars.Length - 1));
        }
    }

    // A rounded white sprite for tinted panels and buttons (uDPRE PcUiPill.Circle: 34x34, radius 16, 9-sliced at 16).
    public static class PcUiPill
    {
        static Sprite circle;

        public static Sprite CircleSprite()
        {
            if (circle != null)
                return circle;
            const int size = 34;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - 16.5f) - 1f), dy = Mathf.Max(0f, Mathf.Abs(y - 16.5f) - 1f);
                    float a = Mathf.Clamp01(16f - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(int)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            circle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(16f, 16f, 16f, 16f));
            circle.name = "PcUiPillCircle";
            return circle;
        }
    }

    // The keyboard window (uDPRE PcTextInput).
    public class PcTextInput : MonoBehaviour
    {
        static PcTextInput instance;
        static PcTextRequest cur;
        static PcTextLine line;
        static PcTextGrid grid;
        static Func<string, string> onCheck;     // -> null = accepted, else the message to show
        static Action<string> onOk;
        static Action onCancel;
        static string error;
        static bool waitRelease;                 // closed: keep the game's input off until what closed it is released
        static bool keysArmed;                   // the keyboard counts only after a frame with nothing held since opening
        static bool stickBlocked;                // a stick held at opening counts only after it is let go
        static NpadButton padBlocked;            // pad buttons held at opening
        static NpadButton closeIgnore;
        static NpadButton closeHeld;             // the pad buttons down when it closed (the one that closed it among them)
        static int openedFrame = -1;
        static int compEmptyFrames;              // frames with no IME composition (Enter / Esc only act after two)
        static float closedAt;
        static NpadButton padPrev, padRepeatKey;
        static float padRepeatAt;
        static KeyCode[] keyboardKeys;

        float repeatAt;
        KeyCode repeatKey;

        static readonly Color Dim = new Color(0f, 0f, 0f, 0.55f);
        static readonly Color PanelColor = new Color32(24, 30, 40, 240);
        static readonly Color LineColor = new Color32(10, 14, 20, 255);
        static readonly Color CellColor = new Color32(44, 54, 68, 255);
        static readonly Color CellSel = new Color32(92, 226, 198, 255);
        static readonly Color Grey = new Color32(170, 178, 188, 255);
        static readonly Color ErrorColor = new Color32(255, 150, 110, 255);
        static readonly Color DarkText = new Color32(10, 20, 24, 255);
        static readonly string Zw = "​";

        const float PanelW = 900f, Pad_ = 24f, CellW = 62f, CellH = 50f, CellGap = 4f;
        const float ViewW = 728f;
        static float TabH => PcTarget.Phone ? 42f : 28f;       // (for a finger)

        GameObject canvasGo;
        Canvas canvasComp;
        TMP_FontAsset builtFont;
        RectTransform modalRoot, panel, linePlate, gridRoot, lineView;
        float scrollX;
        string renderedKey;
        Image dim, caret;
        TextMeshProUGUI header, sub, lineText, counter, errorText, hint;
        readonly List<Image> cells = new List<Image>();
        readonly List<TextMeshProUGUI> cellText = new List<TextMeshProUGUI>();
        readonly List<Image> tabs = new List<Image>();
        readonly List<TextMeshProUGUI> tabText = new List<TextMeshProUGUI>();
        Image okButton, cancelButton, spaceButton, deleteButton;
        TextMeshProUGUI okText, cancelText, spaceText, deleteText;
        float deleteAt;                          // the held Delete button takes the next character away then; 0: not held
        string shownPageKey;

        public static bool IsOpen { get { return cur != null; } }
        public static bool IsInline { get { return cur != null && cur.Inline; } }
        // The game's keyboard / pad input is off while this is true.
        public static bool Captures { get { return cur != null || waitRelease; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (instance != null)
                return;
            var go = new GameObject("PcTextInput");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PcTextInput>();
        }

        public static void OpenModal(PcTextRequest req, Func<string, string> check, Action<string> ok, Action cancel)
        {
            req.Inline = false;
            Open(req, check, ok, cancel);
        }

        public static void Open(PcTextRequest req, Func<string, string> check, Action<string> ok, Action cancel)
        {
            if (instance == null)
                Install();
            if (cur != null)
                Close();
            req.Inline = false;               // the inline (chat line) mode is not ported
            cur = req;
            line = new PcTextLine(req);
            grid = new PcTextGrid(line, req);
            onCheck = check;
            onOk = ok;
            onCancel = cancel;
            error = null;
            openedFrame = Time.frameCount;
            instance.deleteAt = 0f;
            padBlocked = PcHid.SamplePad(out int lx, out int ly);
            stickBlocked = StickDir(lx, ly) != 0;
            keysArmed = false;
            padPrev = 0;
            padRepeatKey = 0;
            padRepeatAt = 0f;
            compEmptyFrames = 0;
            // Off, where only plain letters or digits count, on Windows alone: on Linux it ends Unity's text input as a whole, and Input.inputString
            // stays empty (a session's password, a join code or a birthday could not be typed). What an input method writes there, Accept turns away.
            Input.imeCompositionMode = req.Mode != PcTextMode.Full && PcSystem.WindowsPlayer ? IMECompositionMode.Off : IMECompositionMode.On;
            instance.Show();
            PcConfig.Log("textinput: keyboard open (max " + req.MaxLength + ", " + req.Mode + ")");
        }

        public static void CloseSilently()
        {
            if (cur != null)
                Close();
        }

        static void Close()
        {
            cur = null;
            onCheck = null;
            onOk = null;
            onCancel = null;
            waitRelease = true;
            closeIgnore = padBlocked;
            closeHeld = PcHid.SamplePad(out _, out _) & ~padBlocked;
            closedAt = Time.unscaledTime;
            Input.imeCompositionMode = IMECompositionMode.Auto;
            if (instance != null && instance.canvasGo != null)
                instance.canvasGo.SetActive(false);
        }

        static void Cancel()
        {
            Action cancel = onCancel;
            Close();
            cancel?.Invoke();
        }

        static void Submit()
        {
            Action<string> ok = onOk;
            PcTextRequest req = cur;
            string text = line.Text;
            string refused = onCheck != null ? onCheck(text) : null;
            if (cur != req)
                return;
            if (refused == null)
            {
                Close();
                ok?.Invoke(text);
            }
            else
            {
                error = refused;
                PcConfig.Log("textinput: refused " + (req.Hide ? "(hidden)" : "'" + text + "'") + ": " + refused);
            }
        }

        void Update()
        {
            if (waitRelease && cur == null)
            {
                NpadButton pad = PcHid.SamplePad(out _, out _);
                closeIgnore &= pad;
                closeHeld &= pad;
                bool held = AnyKeyOrMouse() || (pad & ~closeIgnore) != 0;
                // (after a second other held input is let through, but never what closed it - a held Start would reach the
                // game as Plus - until it is let go)
                bool closing = closeHeld != 0 || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)
                    || Input.GetKey(KeyCode.Escape) || PcMouseButtons.Held(0) || Input.touchCount > 0;
                if (!held || (Time.unscaledTime - closedAt > 1f && !closing))
                    waitRelease = false;
            }
            if (cur == null)
                return;
            PcGameSpeed.RequireNormalSpeed();
            bool composing = !string.IsNullOrEmpty(Input.compositionString);
            compEmptyFrames = composing ? 0 : compEmptyFrames + 1;
            if (!keysArmed)
                keysArmed = !AnyKeyOrMouse();
            if (Time.frameCount != openedFrame)
            {
                if (keysArmed)
                    Keyboard(composing);
                if (cur != null)
                    Pad(composing);
                if (cur != null)
                    Mouse(composing);
            }
            if (cur != null)
                Render();
        }

        // ---- input ---------------------------------------------------------------------------------------------------------

        bool Pressed(KeyCode k)
        {
            if (Input.GetKeyDown(k))
            {
                repeatKey = k;
                repeatAt = Time.unscaledTime + 0.4f;
                return true;
            }
            if (repeatKey == k && Input.GetKey(k) && Time.unscaledTime >= repeatAt)
            {
                repeatAt = Time.unscaledTime + 0.04f;
                return true;
            }
            return false;
        }

        void Keyboard(bool composing)
        {
            bool enter = false;
            foreach (char c in Input.inputString)
            {
                if (c == '\b')
                {
                    if (!composing)
                        line.Backspace();
                }
                else if (c == '\n' || c == '\r')
                    enter = true;
                else
                    line.Insert(c.ToString());
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                enter = true;
            if (composing)
                return;
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.V))
                line.Insert((GUIUtility.systemCopyBuffer ?? "").Replace("\r", "").Replace("\n", " "));
            if (Pressed(KeyCode.LeftArrow))
                line.Move(-1);
            if (Pressed(KeyCode.RightArrow))
                line.Move(1);
            if (Pressed(KeyCode.Delete))
                line.Delete();
            if (Input.GetKeyDown(KeyCode.Home))
                line.Home();
            if (Input.GetKeyDown(KeyCode.End))
                line.End();
            if (Input.GetKeyDown(KeyCode.Escape) && compEmptyFrames > 1)
            {
                Cancel();
                return;
            }
            if (enter && compEmptyFrames > 1)
                Submit();
        }

        static NpadButton StickDir(int x, int y)
        {
            if (Mathf.Abs(x) < 0x4000 && Mathf.Abs(y) < 0x4000)
                return 0;
            if (Mathf.Abs(x) < Mathf.Abs(y))
                return y > 0 ? NpadButton.Up : NpadButton.Down;
            return x > 0 ? NpadButton.Right : NpadButton.Left;
        }

        // A button newly down, or held long enough to repeat (0.35 s, then every 0.07 s).
        static bool PadHit(NpadButton now, NpadButton b)
        {
            if ((now & b) == 0)
                return false;
            if ((padPrev & b) == 0)
            {
                padRepeatKey = b;
                padRepeatAt = Time.unscaledTime + 0.35f;
                return true;
            }
            if (padRepeatKey != b || Time.unscaledTime < padRepeatAt)
                return false;
            padRepeatAt = Time.unscaledTime + 0.07f;
            return true;
        }

        void Pad(bool composing)
        {
            NpadButton raw = PcHid.SamplePad(out int lx, out int ly);
            padBlocked &= raw;
            raw &= ~padBlocked;
            NpadButton stick = StickDir(lx, ly);
            if (stick == 0)
                stickBlocked = false;
            else if (stickBlocked)
                stick = 0;
            NpadButton now = raw | stick;
            if (grid == null)
            {
                if (PadHit(now, NpadButton.Left)) line.Move(-1);
                if (PadHit(now, NpadButton.Right)) line.Move(1);
            }
            else
            {
                if (PadHit(now, NpadButton.Up)) grid.Step(0, -1);
                if (PadHit(now, NpadButton.Down)) grid.Step(0, 1);
                if (PadHit(now, NpadButton.Left)) grid.Step(-1, 0);
                if (PadHit(now, NpadButton.Right)) grid.Step(1, 0);
                if ((now & NpadButton.L) != 0 && (padPrev & NpadButton.L) == 0) grid.TurnPage(-1);
                if ((now & NpadButton.R) != 0 && (padPrev & NpadButton.R) == 0) grid.TurnPage(1);
                if (PadHit(now, NpadButton.A) && grid.Cell < grid.Chars.Length)
                    line.Insert(grid.Chars[grid.Cell].ToString());
            }
            if (PadHit(now, NpadButton.ZL)) line.Move(-1);
            if (PadHit(now, NpadButton.ZR)) line.Move(1);
            if (PadHit(now, NpadButton.Y)) line.Insert(" ");
            bool cancel = false;
            bool bNew = (now & NpadButton.B) != 0 && (padPrev & NpadButton.B) == 0;
            if (PadHit(now, NpadButton.B))
            {
                if (line.Text.Length < 1)
                    cancel = bNew;
                else if (!composing)
                    line.Backspace();
            }
            if ((now & NpadButton.Minus) != 0 && (padPrev & NpadButton.Minus) == 0)
                cancel = true;
            bool submit = (now & NpadButton.Plus) != 0 && (padPrev & NpadButton.Plus) == 0 && !composing;
            padPrev = now;
            if (cancel)
                Cancel();
            else if (submit)
                Submit();
        }

        static bool Hit(RectTransform rt, Vector2 screen)
        {
            return rt != null && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
        }

        void Mouse(bool composing)
        {
            if (cur == null)
                return;
            // a click, or a finger put down (touch screens: PcTouchControls turns Unity's touch-to-mouse simulation off)
            bool down = PcMouseButtons.Down(0);
            Vector2 at = Input.mousePosition;
            if (!down && PcTouchControls.PutDown(out var finger))
            {
                down = true;
                at = finger;
            }
            if (!down)
            {
                HoldDelete(composing);
                return;
            }
            deleteAt = 0f;
            if (okButton != null && Hit(okButton.rectTransform, at))
            {
                if (!composing)
                    Submit();
                return;
            }
            if (cancelButton != null && Hit(cancelButton.rectTransform, at))
            {
                Cancel();
                return;
            }
            if (grid == null)
                return;
            if (Hit(spaceButton.rectTransform, at))
            {
                line.Insert(" ");
                return;
            }
            if (Hit(deleteButton.rectTransform, at))
            {
                if (!composing)
                    line.Backspace();
                deleteAt = Time.unscaledTime + 0.4f;
                return;
            }
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].gameObject.activeSelf && Hit(tabs[i].rectTransform, at))
                {
                    grid.PageIndex = i;
                    grid.TurnPage(0);
                    return;
                }
            for (int i = 0; i < cells.Count && i < grid.Chars.Length; i++)
                if (Hit(cells[i].rectTransform, at))
                {
                    grid.Cell = i;
                    line.Insert(grid.Chars[i].ToString());
                    return;
                }
        }

        void HoldDelete(bool composing)
        {
            if (deleteAt == 0f)
                return;
            bool held = PcMouseButtons.Held(0) && Hit(deleteButton.rectTransform, Input.mousePosition);
            held = held || PcTouchControls.RestsOn(p => Hit(deleteButton.rectTransform, p));
            if (!held)
                deleteAt = 0f;
            else if (!composing && Time.unscaledTime >= deleteAt)
            {
                line.Backspace();
                deleteAt = Time.unscaledTime + 0.1f;
            }
        }

        static bool AnyKeyOrMouse()
        {
            if (keyboardKeys == null)
            {
                var keys = new List<KeyCode>();
                foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
                    if ((int)k >= 1 && (int)k <= 0x142 && !keys.Contains(k))
                        keys.Add(k);
                keyboardKeys = keys.ToArray();
            }
            if (PcMouseButtons.Held(0) || PcMouseButtons.Held(1) || PcMouseButtons.Held(2) || Input.touchCount > 0)
                return true;
            foreach (KeyCode k in keyboardKeys)
                if (Input.GetKey(k))
                    return true;
            return false;
        }

        // ---- view ----------------------------------------------------------------------------------------------------------

        static TMP_FontAsset CurrentFont()
        {
            var fm = Dpr.Message.FontManager.Instance;
            return fm != null ? fm.GetFontAsset() : null;
        }

        // The game's dynamic font gets the glyphs of s (the grid shows characters the game's text may never have drawn yet).
        static void AddGlyphs(string s)
        {
            if (string.IsNullOrEmpty(s))
                return;
            var fm = Dpr.Message.FontManager.Instance;
            var info = fm != null ? fm.GetFontAssetInfo() : null;
            info?.AddCharacters(s);
        }

        // Text shown literally: no rich-text tags from the user's input.
        static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            return "<noparse>" + s.Replace("</", "<" + Zw + "/") + "</noparse>";
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMax = Vector2.zero;
            rt.offsetMin = Vector2.zero;
        }

        // Top-left placement in the panel (pivot and anchors at the top-left corner).
        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.pivot = new Vector2(0f, 1f);
            rt.anchorMax = rt.anchorMin = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static Image Plate(GameObject go, Color c)
        {
            var img = go.AddComponent<Image>();
            img.sprite = PcUiPill.CircleSprite();
            img.type = Image.Type.Sliced;
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        static Image NewImage(Transform parent, string name, Color c)
        {
            var img = NewRect(name, parent).gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI Label(Transform parent, string name, float size, Color c, TextAlignmentOptions align)
        {
            var t = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = CurrentFont();
            if (font != null)
                t.font = font;
            t.fontSize = size;
            t.color = c;
            t.alignment = align;
            t.richText = false;
            t.raycastTarget = false;
#if UNITY_2023_2_OR_NEWER
            t.textWrappingMode = TextWrappingModes.Normal;
#else
            t.enableWordWrapping = true;
#endif
            return t;
        }

        static Image Button(Transform parent, string text, Color c, out TextMeshProUGUI label)
        {
            var rt = NewRect("Button", parent);
            var img = Plate(rt.gameObject, c);
            label = Label(rt, "Text", 22f, Color.white, TextAlignmentOptions.Center);
            label.richText = true;
            Stretch(label.rectTransform);
#if UNITY_2023_2_OR_NEWER
            label.textWrappingMode = TextWrappingModes.NoWrap;
#else
            label.enableWordWrapping = false;
#endif
            label.text = text;
            return img;
        }

        // (a longer word of another language gets smaller, never cut)
        static void Fits(TextMeshProUGUI t, float size) { t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = size * 0.6f; }

        void Build()
        {
            canvasGo = new GameObject("PcTextInputCanvas");
            canvasGo.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(canvasGo);
            canvasComp = canvasGo.AddComponent<Canvas>();
            canvasComp.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasComp.sortingOrder = 32700;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            modalRoot = NewRect("Modal", canvasGo.transform);
            Stretch(modalRoot);
            var behind = NewRect("Dim", modalRoot);
            Stretch(behind);
            behind.offsetMin = new Vector2(-2000f, -2000f);           // (over the whole screen, where the canvas keeps to a phone's 16:9 part)
            behind.offsetMax = new Vector2(2000f, 2000f);
            dim = behind.gameObject.AddComponent<Image>();
            dim.color = Dim;
            dim.raycastTarget = false;

            panel = NewRect("Panel", modalRoot);
            panel.pivot = panel.anchorMax = panel.anchorMin = new Vector2(0.5f, 0.5f);
            Plate(panel.gameObject, PanelColor);
            header = Label(panel, "Header", 28f, Color.white, TextAlignmentOptions.TopLeft);
            sub = Label(panel, "Sub", 20f, Grey, TextAlignmentOptions.TopLeft);

            linePlate = NewRect("Line", panel);
            Plate(linePlate.gameObject, LineColor);
            lineView = NewRect("View", linePlate);
            lineView.gameObject.AddComponent<RectMask2D>();
            lineText = Label(lineView, "Text", 32f, Color.white, TextAlignmentOptions.Left);
            lineText.richText = true;
            caret = NewImage(lineText.rectTransform, "Caret", Color.white);
            counter = Label(linePlate, "Count", 18f, Grey, TextAlignmentOptions.Right);
            errorText = Label(panel, "Error", 20f, ErrorColor, TextAlignmentOptions.TopLeft);
            gridRoot = NewRect("Grid", panel);
            spaceButton = Button(gridRoot, "Space", CellColor, out spaceText);
            deleteButton = Button(gridRoot, "Delete", CellColor, out deleteText);
            Fits(spaceText, 18f); Fits(deleteText, 18f);
            hint = Label(panel, "Hint", 16f, Grey, TextAlignmentOptions.TopLeft);
            Fits(hint, 16f);
            okButton = Button(panel, "OK", CellSel, out okText);
            okText.color = DarkText;
            cancelButton = Button(panel, "Cancel", CellColor, out cancelText);
            Fits(okText, 22f); Fits(cancelText, 22f);
            builtFont = CurrentFont();
        }

        void Show()
        {
            if (canvasGo == null)
                Build();
            TMP_FontAsset font = CurrentFont();
            if (font != null && font != builtFont)
            {
                builtFont = font;
                foreach (var t in canvasGo.GetComponentsInChildren<TMP_Text>(true))
                    t.font = font;
            }
            canvasGo.SetActive(true);
            scrollX = 0f;
            renderedKey = null;
            shownPageKey = null;
            LayoutModal();
        }

        // The panel, top to bottom: header, sub text, the line (text + caret + counter), error, page tabs + grid,
        // hint, Cancel / OK. Its height follows what is shown.
        void LayoutModal()
        {
            float inner = PanelW - 2f * Pad_;
            float y = -Pad_;
            Place(header.rectTransform, Pad_, y, inner, 34f);
            header.text = cur.Header ?? "";
            if (!string.IsNullOrEmpty(cur.Header))
                y -= 38f;
            sub.text = cur.Sub ?? "";
            sub.gameObject.SetActive(!string.IsNullOrEmpty(cur.Sub));
            if (sub.gameObject.activeSelf)
            {
                Place(sub.rectTransform, Pad_, y, inner, 26f);
                y -= 30f;
            }
            Place(linePlate, Pad_, y, inner, 60f);
            lineView.pivot = lineView.anchorMax = lineView.anchorMin = new Vector2(0f, 0.5f);
            lineView.anchoredPosition = new Vector2(14f, 0f);
            lineView.sizeDelta = new Vector2(ViewW, 52f);
            var trt = lineText.rectTransform;
            trt.pivot = trt.anchorMax = trt.anchorMin = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(2f, 0f);
            trt.sizeDelta = new Vector2(4000f, 48f);
#if UNITY_2023_2_OR_NEWER
            lineText.textWrappingMode = TextWrappingModes.NoWrap;
#else
            lineText.enableWordWrapping = false;
#endif
            lineText.overflowMode = TextOverflowModes.Overflow;
            var crt = counter.rectTransform;
            crt.pivot = crt.anchorMax = crt.anchorMin = new Vector2(1f, 0.5f);
            crt.anchoredPosition = new Vector2(-14f, 0f);
            crt.sizeDelta = new Vector2(90f, 30f);
            y -= 66f;
            Place(errorText.rectTransform, Pad_, y, inner, 26f);
            y -= 30f;

            int pages = grid != null ? grid.Pages.Count : 0;
            gridRoot.gameObject.SetActive(pages > 0);
            if (pages > 0)
            {
                Place(gridRoot, Pad_, y, inner, 330f + TabH);
                while (tabs.Count < pages)
                {
                    tabs.Add(Button(gridRoot, "", CellColor, out var t));
                    t.fontSize = 18f;
                    tabText.Add(t);
                }
                for (int i = 0; i < tabs.Count; i++)
                {
                    tabs[i].gameObject.SetActive(i < pages);
                    if (i < pages)
                        Place(tabs[i].rectTransform, i * 92f, 0f, 86f, TabH);
                }
                Place(spaceButton.rectTransform, inner - 204f, 0f, 98f, TabH);
                Place(deleteButton.rectTransform, inner - 98f, 0f, 98f, TabH);
                spaceButton.gameObject.SetActive(line.Accept(' '));
                while (cells.Count < PcTextGrid.PerPage)
                {
                    cells.Add(Button(gridRoot, "", CellColor, out var t));
                    t.fontSize = 26f;
                    cellText.Add(t);
                }
                for (int i = 0; i < cells.Count; i++)
                    Place(cells[i].rectTransform, (i % PcTextGrid.Cols) * (CellW + CellGap), -(TabH + 6f) - (i / PcTextGrid.Cols) * (CellH + CellGap), CellW, CellH);
                y -= 336f + TabH;
            }
            Place(hint.rectTransform, Pad_, y - 8f, 552f, 44f);
            hint.text = HintText();
            okText.text = string.IsNullOrEmpty(cur.OkText) ? "OK" : cur.OkText;
            cancelText.text = PcStartMenuWords.W("Cancel");
            spaceText.text = PcStartMenuWords.W("Space");
            deleteText.text = PcStartMenuWords.W("Backspace");
            AddGlyphs(hint.text + okText.text + cancelText.text + spaceText.text + deleteText.text + cur.Header + cur.Guide);
            Place(okButton.rectTransform, 736f, y, 140f, 44f);
            Place(cancelButton.rectTransform, 586f, y, 140f, 44f);
            panel.sizeDelta = new Vector2(PanelW, -(y - 68f));
            panel.anchoredPosition = Vector2.zero;
            // (a phone's screen is small: as large as fits)
            panel.localScale = Vector3.one * (PcTarget.Phone ? Mathf.Clamp(704f / panel.sizeDelta.y, 1f, 1.3f) : 1f);
        }

        // The controller's buttons as they are bound (PcBindings).
        static string HintText()
        {
            if (PcTarget.Phone)
                return PcStartMenuWords.W("Tap the letters. Hold {0} to take more than one away.", PcStartMenuWords.W("Backspace"));
            PadControl[] p = PcBindings.Live.pad;
            Func<PcAction, string> n = a => PcBindings.PadName(p[(int)a]);
            return PcStartMenuWords.W("Keyboard: type, Enter = OK, Esc = cancel") + "\n" + PcStartMenuWords.W("Controller: {0} type, {1} delete, {2} space, {3} page, {4} OK, {5} cancel",
                n(PcAction.A), n(PcAction.B), n(PcAction.Y), n(PcAction.L) + "/" + n(PcAction.R), n(PcAction.Plus), n(PcAction.Minus));
        }

        void Render()
        {
            string comp = Input.compositionString ?? "";
            string text = cur.Hide ? new string('•', line.Text.Length) : line.Text;
            int caretAt = Mathf.Clamp(line.Caret, 0, text.Length);
            string key = text + "\u0001" + caretAt + "\u0001" + comp + "\u0001" + error + "\u0001" + (grid != null ? grid.PageIndex + ":" + grid.Cell : "");
            if (key != renderedKey)
            {
                renderedKey = key;
                AddGlyphs(text + comp);
                string before = Plain(text.Substring(0, caretAt));
                string composition = comp.Length > 0 ? "<color=#ffd54a><u>" + Plain(comp) + "</u></color>" : "";
                string after = Plain(text.Substring(caretAt));
                if (text.Length == 0 && comp.Length == 0 && !string.IsNullOrEmpty(cur.Guide))
                    lineText.text = "<color=#7d8794>" + Plain(cur.Guide) + "</color>";
                else
                    lineText.text = before + composition + after;
                counter.text = line.Text.Length + "/" + cur.MaxLength;
                errorText.text = error ?? "";

                // keep the caret in the view: measure the text in front of it
                float caretX = (before.Length > 0 || composition.Length > 0) ? lineText.GetPreferredValues(before + composition).x : 0f;
                if (text.Length == 0 && comp.Length == 0)
                    caretX = 0f;
                if (caretX - scrollX > ViewW - 8f)
                    scrollX = caretX - (ViewW - 8f);
                if (caretX - scrollX < 0f)
                    scrollX = caretX;
                lineText.rectTransform.anchoredPosition = new Vector2(2f - scrollX, 0f);
                var c = caret.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0f, 0.5f);
                c.pivot = new Vector2(0f, 0.5f);
                c.sizeDelta = new Vector2(2f, 36f);
                c.anchoredPosition = new Vector2(caretX, 0f);
                RenderGrid();
            }
            caret.enabled = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
            if (canvasComp != null)
            {
                Vector3 p = caret.rectTransform.position;
                Input.compositionCursorPos = new Vector2(p.x, Screen.height - p.y);
            }
        }

        void RenderGrid()
        {
            if (grid == null || grid.Pages.Count == 0)
                return;
            string chars = grid.Chars;
            string pageKey = grid.PageIndex + "|" + chars;
            if (pageKey != shownPageKey)
            {
                shownPageKey = pageKey;
                AddGlyphs(chars);
                for (int i = 0; i < cells.Count; i++)
                {
                    bool on = i < chars.Length;
                    cells[i].gameObject.SetActive(on);
                    if (on)
                    {
                        cellText[i].richText = true;
                        cellText[i].text = Plain(chars[i].ToString());
                    }
                }
                for (int i = 0; i < grid.Pages.Count && i < tabs.Count; i++)
                {
                    tabText[i].richText = true;
                    tabText[i].text = Plain(grid.Pages[i].Key);
                }
            }
            for (int i = 0; i < chars.Length && i < cells.Count; i++)
            {
                bool sel = i == grid.Cell;
                cells[i].color = sel ? CellSel : CellColor;
                cellText[i].color = sel ? DarkText : Color.white;
            }
            for (int i = 0; i < grid.Pages.Count && i < tabs.Count; i++)
            {
                bool sel = i == grid.PageIndex;
                tabs[i].color = sel ? CellSel : CellColor;
                tabText[i].color = sel ? DarkText : Color.white;
            }
        }
    }
}
#endif
