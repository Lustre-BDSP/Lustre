#if !SWITCH
// PC platform layer: a full page of Lustre's own menus - tabs at the top left, a coloured list below them, a white window at the right, a box under it, the game's key bar - over a window
// borrowed from the game (BackUpReport). NOT shipped code. PcStartScreen, PcMusicScreen and PcMultiplayerScreen fill it.
//
// A screen draws itself anew whenever something changes (Draw; the pictures are used again) and says what can be chosen (Add): the cursor goes to the nearest one in a direction, lists scroll under
// it. L / R turn the tabs (more than fit scroll, with arrows beside them), ZL / ZR a list's page; the mouse and a finger choose directly, the wheel, a swipe or the bar scrolls.
using System;
using System.Collections.Generic;
using Dpr.UI;
using SmartPoint.AssetAssistant;
using UnityEngine;
using static PcPlatform.PcMenuKit;

namespace PcPlatform
{
    public abstract partial class PcMenuScreen
    {
        /// <summary>Something the cursor can be on.</summary>
        protected sealed class Spot
        {
            public string Key;
            public Rect At;                                 // on the 1280 x 720 page, y down
            public int Group;                               // 0 the left list, 1 the window, 2 the box below
            public Action A, X, Y;
            public Action<int> Change;                      // left / right
            public Action Enter;                            // the cursor came here by keys, or it was clicked
            public bool Home;                               // where its group is entered
            public bool Pointer;                            // only for the mouse and a finger
            public bool Quiet;                              // (A makes its own sound, or none)
            public bool Sided;                              // a click on its left half changes it back, on its right half on
            public bool Opens;                              // a click is its A, not only the cursor on it
            public string Says;                             // A's word in the key bar (else the page's own)
        }

        /// <summary>A list that shows `Rows` lines of `Columns` each.</summary>
        protected sealed class Lines
        {
            public string Prefix;
            public int First, Count, Columns = 1, Rows = 1; // First: a line
            public Rect Area, Bar;
            public int Total => (Count + Columns - 1) / Columns;
            public int Last => Mathf.Max(0, Total - Rows);
            public void Clamp() => First = Mathf.Clamp(First, 0, Last);
            public IEnumerable<int> Shown() { for (int i = First * Columns; i < Count && i < (First + Rows) * Columns; i++) yield return i; }
        }

        protected struct Theme
        {
            public Color Top, Bottom, Tile, Ink, TabTop, Tab;
            public Theme(uint tab, uint tabTop, uint top, uint bottom, uint tile, uint ink) { Tab = Hex(tab); TabTop = Hex(tabTop); Top = Hex(top); Bottom = Hex(bottom); Tile = Hex(tile); Ink = Hex(ink); }
        }

        protected static readonly Theme
            Pink = new Theme(0xFF9CC4, 0xFFB3D2, 0xFF9CC4, 0xF77FB0, 0xD2487F, 0x5B1838), Cyan = new Theme(0x73D6E6, 0xA5E8F2, 0x7FDCEA, 0x4DBBD0, 0x1F88A0, 0x08363F),
            Blue = new Theme(0x8FB4F5, 0xC3D8FC, 0x8FB4F5, 0x5E8CE4, 0x3566C4, 0x10275C), Green = new Theme(0x6FCF97, 0xB2E8C8, 0x86DBA8, 0x4DB57B, 0x1F8450, 0x0B3A21),
            Orange = new Theme(0xF2A65A, 0xFFE0BB, 0xFFC98A, 0xF29B4C, 0xC9661C, 0x4D2600),
            Teal = new Theme(0x74D3D0, 0xA6E6E3, 0x74D3D0, 0x3FB0B4, 0x1F8388, 0x0B3436), Purple = new Theme(0xC79BE8, 0xE2CBF6, 0xCDA6EC, 0xA97BD4, 0x7E48B0, 0x2E1148),
            Violet = new Theme(0x7390FB, 0xC2CFFD, 0x9FB3FB, 0x6F88EE, 0x4059C8, 0x101D57), Yellow = new Theme(0xF0D23C, 0xFBEAA2, 0xF7DF7C, 0xEEBF3A, 0xB98412, 0x4A3500);

        protected static readonly Rect LeftPanel = new Rect(22f, 92f, 414f, 586f), Window = new Rect(452f, 52f, 806f, 470f), Box = new Rect(452f, 536f, 806f, 142f), Bar = new Rect(484f, 70f, 742f, 46f);
        /// <summary>The window's lists: lines and their height. On a phone fewer and higher ones, for a finger.</summary>
        protected static readonly int WindowRows = PcTarget.Phone ? 7 : 9;
        protected static readonly float WindowRow = PcTarget.Phone ? 54f : 42f;
        protected static readonly Color Ink = Hex(0x1C1F24), Soft = Hex(0x647080), LineGrey = Hex(0xD9DFE6), RedInk = Hex(0xD2352A);

        protected readonly BackUpReport w;
        protected MenuLayer d;
        readonly Func<Transform, UIText> newText;
        MenuLayer under, mark;
        RectTransform root, cursorAt;
        Transform cursorHome;
        readonly List<Spot> spots = new List<Spot>();
        readonly List<Lines> lists = new List<Lines>();
        string cur;                                         // the chosen spot's key
        string pointed;                                     // a row the mouse has the cursor on that is not opened (Update)
        readonly string[] last = new string[4];             // each group's last one
        Lines held;                                         // the list whose bar is being dragged
        float heldAt;
        bool wasDown, listening;
        Keyguide keyguide;
        string keysShown;
        protected int Tab { get; private set; }
        int firstTab;                                       // the first tab shown, when there are more than fit
        internal static int TabsFit = 6;                    // (with arrows beside them one less; a test lowers it)

        protected PcMenuScreen(BackUpReport w, Func<Transform, UIText> newText) { this.w = w; this.newText = newText; }

        // ------------------------------------------------------------------ what a screen says

        protected abstract string Title { get; }
        protected abstract (string glyph, Theme look)[] Tabs { get; }
        /// <summary>Draws the page and adds its spots.</summary>
        protected abstract void Page();
        /// <summary>The key bar.</summary>
        protected abstract void Keys(List<(SharedSpriteID key, string words)> keys);
        protected abstract void Back();
        protected virtual void TabTurned() { }
        /// <summary>Every frame. True: nothing else happens in it.</summary>
        protected virtual bool Frame(float dt) => false;
        /// <summary>X, Y where the chosen spot has nothing for it; + / -.</summary>
        protected virtual void X() { }
        protected virtual void Y() { }
        protected virtual void Plus() { }
        /// <summary>The cursor went to something else (Cursor), without the page drawn anew.</summary>
        protected virtual void CursorMoved() { }
        /// <summary>A tab with a red dot: something is new there.</summary>
        protected virtual bool Marked(int tab) => false;
        /// <summary>False: the tabs cannot be left now.</summary>
        protected virtual bool CanTurn => true;
        /// <summary>Something lies over the page and has the input (the keyboard).</summary>
        protected virtual bool Held => false;
        /// <summary>Every frame while it is.</summary>
        protected virtual void WhileHeld() { }

        protected Theme Look => Tabs[Tab].look;
        protected Transform Root => root;

        // ------------------------------------------------------------------ opening and closing

        /// <summary>Makes the page in the window (nothing listens yet).</summary>
        public void Build(Transform window)
        {
            var go = new GameObject(GetType().Name, typeof(RectTransform));
            root = (RectTransform)go.transform;
            root.SetParent(window, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(1280f, 720f);
            var all = new Rect(0f, 0f, 1280f, 720f);
            under = new MenuLayer(root, "Under", all, newText);
            mark = new MenuLayer(root, "Mark", new Rect(LeftPanel.x + 6f, LeftPanel.y + 6f, LeftPanel.width - 12f, LeftPanel.height - 12f), newText, true);
            d = new MenuLayer(root, "Page", all, newText);
            var at = new GameObject("Cursor", typeof(RectTransform));
            cursorAt = (RectTransform)at.transform;
            cursorAt.SetParent(root, false);
            cursorAt.anchorMin = cursorAt.anchorMax = cursorAt.pivot = new Vector2(0f, 1f);
            cursorHome = w.PcCursor != null ? w.PcCursor.transform.parent : null;
            Draw();
        }

        static PcMenuScreen front;                          // the page that listens
        /// <summary>A page with tabs is in front, and a sideways swipe from that point turns them (touch: PcTouchControls).</summary>
        public static bool SwipesFrom(Vector2 screen) => front != null && front.root != null && front.CanTurn && !front.Held && front.OnPage(screen, out var p) && !front.Turns(p);
        /// <summary>A drag from there turns something of the page itself.</summary>
        protected virtual bool Turns(Vector2 p) => false;

        public void Listen()
        {
            listening = true;
            front = this;
            keysShown = null;
            PcMouseHover.SetClickHandler(w, Click);
            PcMouseHover.SetScrollHandler(w, Wheel);
            Sequencer.update += Update;
            Draw();
        }

        public virtual void Close()
        {
            listening = false;
            if (front == this) front = null;
            Sequencer.update -= Update;
            PcMouseHover.SetClickHandler(null, null);
            PcMouseHover.SetScrollHandler(null, null);
            HideKeys();
        }

        /// <summary>Gone from the window (its cursor goes back where it was).</summary>
        public void Remove()
        {
            if (w.PcCursor != null && cursorHome != null) w.PcCursor.transform.SetParent(cursorHome, false);
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }

        // ------------------------------------------------------------------ drawing

        protected void Draw()
        {
            if (root == null) return;
            // (from the top each time: what was chosen is found again by its name)
            int at = Now();
            var before = at >= 0 ? spots[at].At : new Rect(LeftPanel.x, LeftPanel.y, 1f, 1f);
            spots.Clear();
            lists.Clear();
            under.Begin(); mark.Begin(); d.Begin();
            var tabs = Tabs;
            var look = tabs[Tab].look;
            // the header, wider than the page (a wide screen), with the page's symbol faint in it
            var strip = under.Pic(new Rect(-1000f, 0f, 3280f, 38f), PcMenuKit.Lines, Color.white);
            strip.type = UnityEngine.UI.Image.Type.Tiled;
            PastThePage(strip);
            PastThePage(under.Pic(new Rect(-1000f, 38f, 3280f, 3f), null, Hex(0x3F7CC8)));
            Backdrop();
            under.Icon(tabs[Tab].glyph, 14f, -4f, 48f, new Color(1f, 1f, 1f, 0.5f));
            under.Say(new Rect(66f, 2f, 900f, 35f), Title, 22f, Color.white);
            // the tabs: the others behind the panel, the open one in it; more than fit: an arrow at a side that has more
            float k = tabs.Length > 4 ? 0.8f : 1f, x = 38f, open = -1f;
            int fit = tabs.Length <= TabsFit ? tabs.Length : TabsFit - 1;
            firstTab = Mathf.Clamp(firstTab, 0, tabs.Length - fit);
            if (fit < tabs.Length)
            {
                x = 58f;
                TabArrow(false, new Rect(28f, 52f, 26f, 40f), firstTab > 0);
                TabArrow(true, new Rect(404f, 52f, 26f, 40f), firstTab + fit < tabs.Length);
            }
            for (int i = firstTab; i < firstTab + fit; i++)
            {
                bool on = i == Tab;
                float wide = (on ? 92f : 74f) * k;
                if (on) open = x;
                else
                {
                    var r = new Rect(x, 50f, wide, 54f);
                    under.Pic(r, Top, Hex(0x56606D), 12f);
                    under.Pic(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, r.height - 3f), Top, Color.Lerp(tabs[i].look.Tab, Hex(0x5A6472), 0.22f), 9.5f);
                    under.Icon(tabs[i].glyph, r.center.x - 12f, 61f, 24f, Color.white);
                    if (Marked(i))
                    {
                        under.Pic(new Rect(r.xMax - 17f, 45f, 17f, 17f), Disc, Color.white);
                        under.Pic(new Rect(r.xMax - 14.5f, 47.5f, 12f, 12f), Disc, Hex(0xE5443A));
                    }
                }
                Add(new Spot { Key = "tab " + i, At = new Rect(x, 46f, wide, 46f), Group = 3, Pointer = true, A = Turn(i), Quiet = true });
                x += wide + (on ? 8f : 6f) * k;
            }
            under.Frame(LeftPanel, 14f, look.Top, look.Bottom);
            mark.Turned(new Rect(LeftPanel.xMax - 266f, LeftPanel.yMax - 292f, 330f, 330f), Glyph(tabs[Tab].glyph), new Color(1f, 1f, 1f, 0.19f), 14f);
            if (open >= 0f)                                     // (not scrolled away)
            {
                d.Pic(new Rect(open, 43f, 92f * k, 55f), Top, MenuLayer.Edge, 16f);
                d.Grade(new Rect(open + 6f, 49f, 92f * k - 12f, 51f), Top, look.TabTop, look.Top, 11f);
                d.Icon(tabs[Tab].glyph, open + 46f * k - 14f, 59f, 28f, Color.white);
            }
            Page();
            under.End(); mark.End(); d.End();
            // the cursor's place: the same thing, else the nearest to where it was
            if (cur == null) cur = spots.Find(x => x.Group == 0 && x.Home)?.Key;            // (a tab just opened: on what is open in it)
            if (Now() < 0 && spots.Count > 0)
            {
                float best = float.MaxValue;
                foreach (var s in spots)
                {
                    float far = (s.At.center - before.center).sqrMagnitude;
                    if (!s.Pointer && far < best) { best = far; cur = s.Key; }
                }
                // (on the left: what is open there, not the row that happens to be nearest)
                if (Here?.Group == 0 && spots.Find(x => x.Group == 0 && x.Home) is Spot home) cur = home.Key;
            }
            Place();
        }

        // out of the clip that the window's holder has at the Switch's screen (PcUiRoot.ClipToSwitchScreen)
        static void PastThePage(UnityEngine.UI.MaskableGraphic g)
        {
            if (!g.maskable) return;
            g.maskable = false;
            g.RecalculateClipping();
        }

        // the window's own backdrop reaches all four edges of the screen: beside a page of 16:9 a phone (or a wide screen) showed black
        // (found once: the window is kept and used again, by then it has the screen's size)
        static BackUpReport backsOf;
        static readonly List<UnityEngine.UI.Image> backs = new List<UnityEngine.UI.Image>();

        void Backdrop()
        {
            var canvas = w.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            if (backsOf != w)
            {
                backsOf = w;
                backs.Clear();
                foreach (var i in w.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                    if (!i.transform.IsChildOf(root) && i.transform.childCount == 0 && Mathf.Abs(i.rectTransform.rect.width - 1280f) < 2f && Mathf.Abs(i.rectTransform.rect.height - 720f) < 2f) backs.Add(i);
            }
            var corners = new Vector3[4];
            ((RectTransform)canvas.rootCanvas.transform).GetWorldCorners(corners);
            foreach (var i in backs)
            {
                if (i == null) continue;
                PastThePage(i);
                var t = i.rectTransform;
                Vector2 a = t.parent.InverseTransformPoint(corners[0]), b = t.parent.InverseTransformPoint(corners[2]);
                t.anchorMin = t.anchorMax = t.pivot = new Vector2(0.5f, 0.5f);
                t.localPosition = new Vector3((a.x + b.x) / 2f, (a.y + b.y) / 2f, t.localPosition.z);
                t.sizeDelta = b - a;
            }
        }

        void TabArrow(bool right, Rect r, bool more)
        {
            if (!more) return;
            under.Pic(new Rect(r.x, r.y + 2f, r.width, r.height - 4f), Round, new Color(1f, 1f, 1f, 0.75f), 8f);
            under.Arrow(new Rect(r.x + 4f, r.y + 9f, r.width - 8f, r.height - 18f), right);
            Add(new Spot { Key = right ? "tabs on" : "tabs back", At = r, Group = 3, Pointer = true, Quiet = true, A = () => { Se(AK.EVENTS.UI_COMMON_SELECT); firstTab += right ? 1 : -1; } });
        }

        // (the open tab in sight)
        void ShowTab()
        {
            int n = Tabs.Length;
            if (n > TabsFit) firstTab = Mathf.Clamp(firstTab, Tab - (TabsFit - 1) + 1, Tab);
        }

        Action Turn(int tab) => () => { if (tab != Tab) TurnTo(tab); };

        protected void Add(Spot s) => spots.Add(s);

        protected bool On(string key) => cur == key;
        protected string Cursor => cur;

        /// <summary>The cursor goes there with the next drawing.</summary>
        protected void Go(string key) => cur = key;

        /// <summary>A list's place, its scroll bar; which of its entries show is Lines.Shown.</summary>
        protected void Listed(Lines l)
        {
            // (the cursor's line stays in it)
            l.Clamp();
            lists.Add(l);
            if (l.Total <= l.Rows) return;
            d.Pic(l.Bar, Round, Hex(0xC3CDE0), l.Bar.width / 2f);
            d.Pic(Thumb(l), Round, Hex(0x4E6FD0), l.Bar.width / 2f);
        }

        static Rect Thumb(Lines l)
        {
            float h = Mathf.Max(36f, l.Bar.height * l.Rows / l.Total);
            return new Rect(l.Bar.x, l.Bar.y + (l.Bar.height - h) * l.First / Mathf.Max(1, l.Last), l.Bar.width, h);
        }

        /// <summary>The white row of the chosen entry (the red frame is the cursor's).</summary>
        protected void Chosen(Rect r) => d.Pic(r, Round, Color.white, 7f);

        // ------------------------------------------------------------------ the cursor

        int Now() => spots.FindIndex(s => s.Key == cur);

        void Place()
        {
            // (a question holds only while the cursor stays on it)
            if (asked != null && cur != asked) { asked = null; Draw(); return; }
            int i = Now();
            var c = w.PcCursor;
            if (i < 0 || c == null) return;
            var s = spots[i];
            if (s.Group < last.Length) last[s.Group] = s.Key;
            cursorAt.anchoredPosition = new Vector2(s.At.x, -s.At.y);
            cursorAt.sizeDelta = s.At.size;
            cursorAt.SetAsLastSibling();
            if (c.transform.parent != cursorAt) c.transform.SetParent(cursorAt, false);
            bool shown = !PcTouchControls.TouchDriven;
            if (c.gameObject.activeSelf != shown) c.gameObject.SetActive(shown);
            ShowKeys();
        }

        // by keys: what it is on may answer (a list on the left opens what it stands on)
        void MoveTo(Spot s)
        {
            Se(AK.EVENTS.UI_COMMON_SELECT);
            cur = s.Key;
            pointed = null;
            if (s.Enter != null) { s.Enter(); Draw(); }
            else { Place(); CursorMoved(); }
        }

        void Step(int dx, int dy)
        {
            int at = Now();
            if (at < 0) return;
            var from = spots[at];
            if (dx != 0 && from.Change != null) { Se(AK.EVENTS.UI_COMMON_SELECT); from.Change(dx); Draw(); return; }
            if (dy != 0 && ListOf(from.Key, out var l, out int n))
            {
                int to = n + dy * l.Columns;
                if (to >= l.Count && n / l.Columns < l.Total - 1) to = l.Count - 1;         // (a last line that is not full)
                bool round = l.Columns == 1 && from.Group == 0 && l.Count > 1;
                if (round && (to < 0 || to >= l.Count)) to = to < 0 ? l.Count - 1 : 0;
                if (to >= 0 && to < l.Count)
                {
                    int line = to / l.Columns;
                    int first = Mathf.Clamp(l.First, line - l.Rows + 1, line);
                    if (first != l.First) { l.First = first; cur = l.Prefix + to; Draw(); }
                    int found = spots.FindIndex(s => s.Key == l.Prefix + to);
                    if (found >= 0) MoveTo(spots[found]);
                    return;
                }
            }
            Spot best = null;
            float least = float.MaxValue;
            foreach (var s in spots)
            {
                if (s.Pointer || s == from) continue;
                if (dy != 0 && (s.Group == 0) != (from.Group == 0)) continue;             // (up and down stay on their side)
                float ahead = dx > 0 ? s.At.xMin - from.At.xMax : dx < 0 ? from.At.xMin - s.At.xMax : dy > 0 ? s.At.yMin - from.At.yMax : from.At.yMin - s.At.yMax;
                if (ahead < -6f) continue;
                float beside = dx != 0 ? Mathf.Max(0f, Mathf.Max(s.At.yMin - from.At.yMax, from.At.yMin - s.At.yMax)) : Mathf.Max(0f, Mathf.Max(s.At.xMin - from.At.xMax, from.At.xMin - s.At.xMax));
                float off = dx != 0 ? Mathf.Abs(s.At.center.y - from.At.center.y) : Mathf.Abs(s.At.center.x - from.At.center.x);
                float far = Mathf.Max(0f, ahead) + beside * 3f + off * 0.2f;
                if (far < least) { least = far; best = s; }
            }
            if (best == null) return;
            if (best.Group != from.Group && best.Group == 0)
            {
                var home = spots.Find(s => s.Group == 0 && s.Home) ?? spots.Find(s => s.Key == last[0]);
                if (home != null) best = home;
                Se(AK.EVENTS.UI_COMMON_SELECT);
                cur = best.Key;                             // (back on what is open: it is not opened anew)
                Place();
                CursorMoved();
                return;
            }
            MoveTo(best);
        }

        bool ListOf(string key, out Lines l, out int n)
        {
            n = -1;
            l = lists.Find(x => key.StartsWith(x.Prefix, StringComparison.Ordinal));
            return l != null && int.TryParse(key.Substring(l.Prefix.Length), out n);
        }

        void TurnTo(int tab)
        {
            if (!CanTurn) return;
            Se(AK.EVENTS.UI_COMMON_SELECT);
            Tab = tab;
            ShowTab();
            cur = null;
            Array.Clear(last, 0, last.Length);
            TabTurned();
            Draw();
        }

        /// <summary>The tabs changed (some came or went): the open one's place among them now.</summary>
        protected void KeepTab(int tab) { Tab = tab; ShowTab(); }

        /// <summary>Another tab from within the page.</summary>
        protected void OpenTab(int tab) { Tab = tab; ShowTab(); cur = null; TabTurned(); }

        // ------------------------------------------------------------------ input

        protected static void Se(uint ev) { if (Audio.AudioManager.Instance != null) Audio.AudioManager.Instance.PlaySe(ev, null); }

        void Press(Action a, bool quiet)
        {
            if (a == null) return;
            if (!quiet) Se(AK.EVENTS.UI_COMMON_DECIDE);
            a();
            if (listening) Draw();
        }

        bool Pushed(int button, bool repeats = false) => w.PcPush(button) || repeats && w.PcRepeat(button);

        void Update(float dt)
        {
            if (!listening) return;
            if (root == null) { Close(); return; }                                      // (the window went without asking: nothing may go on for it)
            if (Held) { WhileHeld(); return; }
            if (Frame(dt)) return;
            if (Dragging()) return;
            if (PcMouseHover.HoverDue && !PcTouchControls.PointerActive && Under(PcMouseHover.Pointer) is Spot over && over.Key != cur && over.Group != 3)
            {
                Se(AK.EVENTS.UI_COMMON_SELECT);
                cur = pointed = over.Key;
                Place();
                CursorMoved();
            }
            int at = Now();
            var on = at >= 0 ? spots[at] : null;
            // (a row the mouse only points at is not open yet: a button for it opens it first)
            if (on != null && pointed == on.Key && on.Enter != null && !on.Home && w.PcPush(UIManager.ButtonA | UIManager.ButtonX | UIManager.ButtonY))
            {
                pointed = null;
                on.Enter();
                Draw();
                at = Now();
                on = at >= 0 ? spots[at] : null;
            }
            if (w.PcPush(UIManager.ButtonA)) { if (on != null) Press(on.A, on.Quiet); }
            else if (w.PcPush(UIManager.ButtonB)) { Se(AK.EVENTS.UI_COMMON_CANCEL); Back(); if (listening) Draw(); }
            else if (w.PcPush(UIManager.ButtonY)) { if (on?.Y != null) Press(on.Y, false); else { Y(); if (listening) Draw(); } }
            else if (w.PcPush(UIManager.ButtonX)) { if (on?.X != null) Press(on.X, false); else { X(); if (listening) Draw(); } }
            else if (w.PcPush(UIManager.ButtonPlusMinus)) Plus();
            else if (w.PcPush(GameController.ButtonMask.L)) TurnTo((Tab + Tabs.Length - 1) % Tabs.Length);
            else if (w.PcPush(GameController.ButtonMask.R)) TurnTo((Tab + 1) % Tabs.Length);
            else if (Pushed(GameController.ButtonMask.ZL, true)) Leaf(-1);
            else if (Pushed(GameController.ButtonMask.ZR, true)) Leaf(1);
            else if (Pushed(UIManager.StickLUp, true)) Step(0, -1);
            else if (Pushed(UIManager.StickLDown, true)) Step(0, 1);
            else if (Pushed(UIManager.StickLLeft)) Step(-1, 0);
            else if (Pushed(UIManager.StickLRight)) Step(1, 0);
        }

        // a page of the list the cursor is in, or of the longest there is
        void Leaf(int by)
        {
            Lines l = null;
            if (cur == null || !ListOf(cur, out l, out _) || l.Total <= l.Rows) l = lists.Find(x => x.Total > x.Rows);
            if (l == null) return;
            Se(AK.EVENTS.UI_COMMON_SELECT);
            string from = cur;
            ScrollTo(l, l.First + by * l.Rows);
            if (cur != from && Here is Spot s && s.Enter != null && !s.Home) { pointed = null; s.Enter(); Draw(); }        // (by keys: opened, as with Step)
        }

        // the list from that line on; the cursor stays where it is on the screen
        void ScrollTo(Lines l, int first)
        {
            first = Mathf.Clamp(first, 0, l.Last);
            if (first == l.First) return;
            int by = (first - l.First) * l.Columns;
            l.First = first;
            if (cur != null && ListOf(cur, out var mine, out int n) && mine == l) cur = pointed = l.Prefix + Mathf.Clamp(n + by, 0, l.Count - 1);
            Draw();
        }

        // ---- the mouse and a finger

        protected bool OnPage(Vector2 screen, out Vector2 p)
        {
            var canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            bool there = RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out p);
            p = new Vector2(p.x + 640f, 360f - p.y);
            return there;
        }

        const float Finger = 18f;

        // (the smaller things lie on the larger ones, and are added after them)
        Spot Under(Vector2 screen)
        {
            if (!OnPage(screen, out var p)) return null;
            for (int i = spots.Count - 1; i >= 0; i--) if (spots[i].At.Contains(p)) return spots[i];
            if (!PcTouchControls.PointerActive) return null;
            // (a finger is wider than a button on a phone: the nearest one within about two millimetres of it)
            Spot near = null;
            float least = Finger * Finger;
            foreach (var s in spots)
            {
                float x = Mathf.Max(0f, Mathf.Max(s.At.xMin - p.x, p.x - s.At.xMax)), y = Mathf.Max(0f, Mathf.Max(s.At.yMin - p.y, p.y - s.At.yMax)), far = x * x + y * y;
                if (far < least) { least = far; near = s; }
            }
            return near;
        }

        bool Click(Vector2 screen)
        {
            if (!listening || root == null) return false;
            if (Held) return true;
            if (OnPage(screen, out var p) && BarAt(p) != null) return true;             // (Dragging)
            var s = Under(screen);
            if (s == null) return true;
            if (!s.Pointer) cur = s.Key;
            if (s.Opens) Press(s.A, s.Quiet);
            else if (s.Enter != null && !s.Home) { Se(AK.EVENTS.UI_COMMON_DECIDE); s.Enter(); Draw(); }
            else if (s.Change != null && (s.A == null || s.Sided)) { Se(AK.EVENTS.UI_COMMON_SELECT); s.Change(p.x < s.At.center.x ? -1 : 1); Draw(); }
            else if (s.Enter == null) Press(s.A, s.Quiet);
            else Place();
            return true;
        }

        Lines BarAt(Vector2 p) => lists.Find(l => l.Total > l.Rows && new Rect(l.Bar.x - 10f, l.Bar.y, l.Bar.width + 20f, l.Bar.height).Contains(p));

        bool Dragging()
        {
            bool down = PcMouseUi.Enabled && PcMouseUi.Left, pressed = down && !wasDown;
            wasDown = down;
            if (!down) { held = null; return false; }
            if (!OnPage(PcMouseUi.Position, out var p)) return held != null;
            if (pressed)
            {
                held = BarAt(p);
                if (held != null) { var t = Thumb(held); heldAt = p.y >= t.y && p.y <= t.yMax ? p.y - t.y : t.height / 2f; }
            }
            if (held == null) return false;
            float free = held.Bar.height - Thumb(held).height;
            ScrollTo(held, Mathf.RoundToInt((p.y - heldAt - held.Bar.y) / Mathf.Max(1f, free) * held.Last));
            return true;
        }

        bool Wheel(Vector2 screen, int by)
        {
            if (!listening || root == null || Held || !OnPage(screen, out var p)) return false;
            if (p.y < LeftPanel.y && p.x < LeftPanel.xMax) { firstTab += Math.Sign(by); Draw(); return true; }
            var l = lists.Find(x => x.Area.Contains(p));
            if (l == null) return true;                                                 // (no steps of the cursor from it)
            ScrollTo(l, l.First + by);
            return true;
        }

        // ------------------------------------------------------------------ the key bar

        readonly List<(SharedSpriteID key, string words)> keys = new List<(SharedSpriteID, string)>();

        protected Spot Here { get { int i = Now(); return i >= 0 ? spots[i] : null; } }

        void ShowKeys()
        {
            if (!listening) return;
            keys.Clear();
            Keys(keys);
            string now = string.Join("|", keys);
            if (now == keysShown) return;
            keysShown = now;
            if (keyguide == null) keyguide = UIManager.Instance.GetKeyguide(w.transform, true);
            if (keyguide == null) return;
            var param = new Keyguide.Param();
            foreach (var (key, words) in keys) param.itemParams.Add(new KeyguideItem.Param { pcButton = key, pcText = words });
            keyguide.gameObject.SetActive(true);
            keyguide.transform.SetAsLastSibling();
            keyguide.Setup(param);
        }

        void HideKeys()
        {
            if (keyguide != null && keyguide.gameObject.activeSelf) keyguide.Close(null);
            keyguide = null;
        }

        // ------------------------------------------------------------------ pieces of pages

        /// <summary>The gold bar with its symbol, name and a small word after it.</summary>
        protected void Heading(string glyph, string name, string after, float free = 0f)
        {
            d.Gold(Bar);
            if (glyph != null) d.Icon(glyph, Bar.x + 13f, Bar.y + 10f, 26f, Hex(0x3A2C00));
            float x = Bar.x + (glyph != null ? 50f : 14f), room = Bar.width - (x - Bar.x) - free - 14f;
            float forAfter = string.IsNullOrEmpty(after) ? 0f : Mathf.Min(170f, room * 0.4f);
            var t = d.Say(new Rect(x, Bar.y, room - forAfter, Bar.height), name, 25f, Hex(0x3A2C00));
            if (forAfter > 0f) d.Say(new Rect(x + Mathf.Min(t.preferredWidth, room - forAfter) + 12f, Bar.y + 2f, forAfter - 12f, Bar.height), after, 16.5f, Hex(0x6D5400));
        }

        /// <summary>A choice between arrows, on a light field.</summary>
        protected void Selector(Rect r, string value, string key, Action<int> change, int group = 1)
        {
            d.Pic(r, Round, Hex(0xFFFBE9), 7f);
            d.Arrow(new Rect(r.x + 8f, r.y + 5f, 18f, r.height - 10f), false);
            d.Arrow(new Rect(r.xMax - 26f, r.y + 5f, 18f, r.height - 10f), true);
            d.Say(new Rect(r.x + 30f, r.y, r.width - 60f, r.height), value, 19.5f, RedInk, TMPro.TextAlignmentOptions.Center, false, 0.6f);
            if (PcTarget.Phone) r = new Rect(r.x, r.y - 6f, r.width, r.height + 12f);
            Add(new Spot { Key = key, At = r, Group = group, Change = change, A = () => change(1), Sided = true, Says = "Change" });
        }

        /// <summary>The box below: cream, its strip with a word on it.</summary>
        protected void Strip(string words, float from)
        {
            d.Frame(Box, 16f, Hex(0xFFFDF6), Hex(0xFFFDF6));
            if (words == null) return;
            var r = new Rect(Box.x + 5f, Box.y + 5f, Box.width - 10f, 31f);
            d.Grade(r, Top, Color.Lerp(Look.Top, Look.Tile, 0.35f), Look.Tile, 11f);
            d.Say(new Rect(Box.x + from, r.y, Box.width - from - 20f, r.height), words, 17.5f, Color.white);
        }

        protected void Button(Rect r, string words, string key, MenuLayer.Tone tone, Action act, string glyph = null, float size = 18f)
        {
            d.Button(r, words, act == null ? MenuLayer.Tone.Off : tone, glyph, size);
            if (act != null) Add(new Spot { Key = key, At = r, Group = r.y >= Box.y ? 2 : 1, A = act });
        }

        /// <summary>The window's words, from under the gold bar on.</summary>
        protected void Paragraph(string words, float from = 132f, float size = 20f) =>
            d.Say(new Rect(Bar.x + 14f, from, Bar.width - 28f, 508f - from), words, size, Ink, TMPro.TextAlignmentOptions.TopLeft, true, 0.6f);

        /// <summary>A small name with its value under it.</summary>
        protected void Fact(Rect r, string name, string value)
        {
            d.Say(new Rect(r.x, r.y, r.width, 22f), name, 15.5f, Soft);
            if (value != null) d.Say(new Rect(r.x, r.y + 21f, r.width, 34f), value, 24f, Ink);
            d.Pic(new Rect(r.x, r.yMax, r.width, 1.5f), null, LineGrey);
        }

        /// <summary>The box's words: over its buttons, or (all) in all of it.</summary>
        protected void BoxWords(string words, bool all = false) =>
            d.Say(new Rect(Box.x + 24f, Box.y + 40f, Box.width - 48f, all ? 88f : PcTarget.Phone ? 41f : 46f), words, 17.5f, Ink, all ? TMPro.TextAlignmentOptions.TopLeft : TMPro.TextAlignmentOptions.MidlineLeft, true, 0.7f);

        /// <summary>Buttons in the box's lower line, one after the other.</summary>
        protected void BoxButtons(params (string words, string key, MenuLayer.Tone tone, Action act)[] list)
        {
            float x = Box.x + 22f, wide = Mathf.Min(196f, (Box.width - 44f - 12f * (list.Length - 1)) / list.Length);
            foreach (var (words, key, tone, act) in list)
            {
                Button(PcTarget.Phone ? new Rect(x, Box.y + 83f, wide, 49f) : new Rect(x, Box.y + 91f, wide, 34f), words, key, tone, act, null, 17f);
                x += wide + 12f;
            }
        }

        // a button that asks once more: true at its second press (the question holds while the cursor stays on it)
        protected string asked;
        protected bool Sure(string key) { if (asked == key) { asked = null; return true; } asked = key; return false; }
    }
}
#endif
