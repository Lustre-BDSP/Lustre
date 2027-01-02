#if !SWITCH
// PC platform layer: the pointer selecting what it is over, per window (see PcMouseUi).
// A window's update asks Index(items) at its top, before its own button checks: the item under the pointer when the mouse moved
// (or a button went down) since the last frames, else -1; it then selects that item the way its D-pad does (its SetSelectIndex
// and its cursor sound). So a click straight onto an item selects it and the same frame's A decides it.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public static class PcMouseHover
    {
        static int frame = -10;
        static Vector2 pos;

        // the pointer moved (or a button went down) in a menu: hover is due this frame and the next (a window's update may run
        // before or after the pad sample)
        internal static void Update(Vector2 position)
        {
            pos = position;
            frame = Time.frameCount;
        }

        static bool Due => PcMouseUi.Enabled && Time.frameCount - frame <= 1;

        // hover is due this frame (the pointer moved or a button went down in a menu)
        public static bool HoverDue => Due;

        // the pointer at the last hover (Unity screen pixels, origin bottom left)
        public static Vector2 Pointer => pos;

        // the left button is the touch screen here (a window that reads touch): no A from it
        // The open Badge Case: rubbing polishes a badge, a long press takes it out, the clasp closes the case. Every press was an A as well,
        // and that closed the case. Shut, a click opens it as before.
        public static bool LeftIsTouch
        {
            get
            {
                var card = PcMouseUi.CurrentWindow as Dpr.UI.UICard;
                if (card == null || card.modelViewController == null || !card.modelViewController.IsShowBadgeCase) return false;
                var box = card.modelViewController.badgeCaseObject;
                return box != null && box.IsReady && box.IsOpen;
            }
        }

        // a scene without windows whose choices the game places by numbers (the starter's three balls): the one under the pointer when
        // hover is due, else -1. `cursor` is what the game moves to `places`; the choice itself lies `below` it. A click or a tap beside
        // all of them then does nothing (PcMouseUi)
        public static int Place(RectTransform cursor, Vector2[] places, float below, float reach)
        {
            asked = Time.frameCount;
            if (!Due || cursor == null || !(cursor.parent is RectTransform parent))
                return -1;
            PlaceFrame = Time.frameCount;
            var canvas = cursor.GetComponentInParent<Canvas>();
            var cam = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pos, cam, out var at))
                return -1;
            at -= (Vector2)cursor.localPosition - cursor.anchoredPosition;
            at.y += below;
            int best = -1;
            for (int i = 0; i < places.Length; i++)
                if ((places[i] - at).magnitude < reach && (best < 0 || (places[i] - at).sqrMagnitude < (places[best] - at).sqrMagnitude))
                    best = i;
            if (best >= 0)
                HitFrame = Time.frameCount;
            return best;
        }
        internal static int PlaceFrame { get; private set; } = -10;
        static int asked = -10;

        /// <summary>Such a scene is choosing now: a swipe goes one place on, however long it is (PcTouchControls).</summary>
        internal static bool ChoosingPlace => Time.frameCount - asked <= 2;

        // the index of the item under the pointer when hover is due, else -1 (inactive items skipped)
        public static int Index<T>(IList<T> items) where T : Component
        {
            return Due ? IndexAt(items, pos) : -1;
        }

        // Index for a list outside the windows (the statues of a Secret Base): a click or a tap beside every item then does nothing
        public static int Choice<T>(IList<T> items) where T : Component
        {
            if (Due)
                PlaceFrame = Time.frameCount;
            return Index(items);
        }

        // a page that shows something about its selected entry and asks nothing before it takes it (the contest's pages): the tap that
        // selected another entry only selects, the next tap on it takes it. A mouse has pointed at the entry before its click
        public static void TapSelects()
        {
            if (PcTouchControls.PointerActive)
                PcMouseUi.DropPress();
        }

        // touch shows no cursor frame, as a tap acts at once - except on the pages that keep one entry selected and show its details
        // or ask about it: there the frame is all that tells which entry that is
        public static bool HidesCursor(Component cursor)
        {
            if (!PcTouchControls.PointerActive)
                return false;
            var w = cursor.GetComponentInParent<Dpr.UI.UIWindow>();
            return !(w is Dpr.UI.UIWazaManage || w is Dpr.UI.UIContPokeSelect || w is Dpr.UI.UIContWazaSelect || w is Dpr.UI.UIContCapsuleSelect
                || w is Dpr.UI.UIContBoutique || w is Dpr.UI.UIPofinCase || w is Dpr.UI.TvRankingWindow || w is Dpr.UI.UIBagUG);
        }

        // the index of the item at a point, whether or not the mouse moved (click handlers)
        public static int IndexAt<T>(IList<T> items, Vector2 point) where T : Component
        {
            if (items == null)
                return -1;
            for (int i = 0; i < items.Count; i++)
                if (OverPoint(items[i], point))
                    return i;
            return -1;
        }

        // ---- a window's own handling of a left click (an arrow, a tab): asked before the click becomes A; true = handled, no A
        static object clickOwner;
        static Func<Vector2, bool> clickHandler;

        // the handler counts while its owner (a UIWindow, or any object) is the current window / for a non-window owner, always
        public static void SetClickHandler(object owner, Func<Vector2, bool> handler)
        {
            clickOwner = owner;
            clickHandler = handler;
        }

        /// <summary>The handler set last is this window's (a window sets its own once).</summary>
        public static bool ClicksOf(object owner) => ReferenceEquals(clickOwner, owner);

        internal static bool HandleClick(Vector2 point)
        {
            if (clickHandler == null)
                return false;
            if (clickOwner is Dpr.UI.UIWindow w && !ReferenceEquals(PcMouseUi.CurrentWindow, w))
                return false;
            pos = point;
            return clickHandler(point);
        }

        // ---- a window's own scrolling: asked before a wheel notch or a finger's swipe becomes Up / Down steps; rows > 0: further down the
        // list. True = handled
        static object scrollOwner;
        static Func<Vector2, int, bool> scrollHandler;

        public static void SetScrollHandler(object owner, Func<Vector2, int, bool> handler)
        {
            scrollOwner = owner;
            scrollHandler = handler;
        }

        internal static bool HandleScroll(Vector2 point, int rows) =>
            scrollHandler != null && !(scrollOwner is Dpr.UI.UIWindow w && !ReferenceEquals(PcMouseUi.CurrentWindow, w)) && scrollHandler(point, rows);

        public static bool Over(Component item) => OverPoint(item, pos);

        // the button of the key-guide item ("A Confirm", "B Back" ...) at a point: a click / tap there presses it. The key guide's
        // own items first (KeyguideItem), then any key icon a screen draws itself (the battle's "Y Move Info", the box's X / Y,
        // the GMS screen's L): an active image with one of the game's key sprites, the click on it or on the small group that
        // holds it and its label.
        internal static bool KeyguideAt(Vector2 point, out nn.hid.NpadButton button)
        {
            button = nn.hid.NpadButton.None;
            var shown = global::KeyguideItem.PcShown;
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                var item = shown[i];
                if (item != null && item.PcOver(point) && item.PcButton(out button))
                    return true;
            }
            foreach (var img in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Image>())
            {
                if (img == null || img.sprite == null || !img.isActiveAndEnabled || img.canvasRenderer.GetInheritedAlpha() < 0.05f)
                    continue;
                if (!KeySprites.TryGetValue(SpriteName(img.sprite), out var b))
                    continue;
                if (OverPoint(img, point) || OverGroup(img, point))
                {
                    button = b;
                    return true;
                }
            }
            return false;
        }

        // the game's key icons (SharedUI cmn_ico_txt_keyguide_01_01..08 = A B X Y R + L RS; the battle's X / Y; the box's
        // X / Y; the GMS screen's L)
        static readonly Dictionary<string, nn.hid.NpadButton> KeySprites = new Dictionary<string, nn.hid.NpadButton>
        {
            { "cmn_ico_txt_keyguide_01_01", nn.hid.NpadButton.A },
            { "cmn_ico_txt_keyguide_01_02", nn.hid.NpadButton.B },
            { "cmn_ico_txt_keyguide_01_03", nn.hid.NpadButton.X },
            { "cmn_ico_txt_keyguide_01_04", nn.hid.NpadButton.Y },
            { "cmn_ico_txt_keyguide_01_05", nn.hid.NpadButton.R },
            { "cmn_ico_txt_keyguide_01_06", nn.hid.NpadButton.Plus },
            { "cmn_ico_txt_keyguide_01_07", nn.hid.NpadButton.L },
            { "cmn_ico_txt_keyguide_01_08", nn.hid.NpadButton.StickR },
            { "btl_pl_ico_keyguide_01_01", nn.hid.NpadButton.X },
            { "btl_pl_ico_keyguide_01_02", nn.hid.NpadButton.Y },
            { "box_ico_txt_box_subkey_01_02", nn.hid.NpadButton.X },
            { "box_ico_txt_box_subkey_01_01", nn.hid.NpadButton.Y },
            { "GMS_ico_keyguide_l", nn.hid.NpadButton.L },
            // panels whose key stands inside their text, not as a picture of its own: the menu's Save and the Safari Zone's
            // Retire (R), its note about the map (+)
            { "menu_pl_sub_01_01", nn.hid.NpadButton.R },
            { "menu_pl_sub_01_02", nn.hid.NpadButton.R },
            { "menu_pl_notice_01", nn.hid.NpadButton.Plus },
            // (the tips page, shown when the player is given the Pokétch: B Close is its only way out)
            { "fld_key_tips_01", nn.hid.NpadButton.B },
        };

        // (a sprite taken from an atlas is a copy: "cmn_ico_txt_keyguide_01_02(Clone)")
        static string SpriteName(Sprite s)
        {
            string n = s.name;
            return n.EndsWith("(Clone)", StringComparison.Ordinal) ? n.Substring(0, n.Length - 7) : n;
        }

        // the icon's parent when it is a small group (the icon and its label in a row), not a whole panel
        static bool OverGroup(UnityEngine.UI.Image icon, Vector2 point)
        {
            var parent = icon.transform.parent as RectTransform;
            var own = icon.transform as RectTransform;
            if (parent == null || own == null)
                return false;
            Vector2 ps = parent.rect.size, os = own.rect.size;
            if (os.y <= 0f || ps.y > os.y * 2.5f || ps.x > os.y * 14f)
                return false;
            return OverPoint(parent, point);
        }

        // the active child (with a T) of these roots under the pointer when hover is due: the one whose rectangle contains it, else the
        // one whose centre is nearest if within half a cell's diagonal (0.71 x the spacing of two neighbours; anchors without a
        // size), else null - for cursors that move between anchor points (the box's slots)
        public static T NearestChild<T>(params Transform[] roots) where T : Component
        {
            if (!Due)
                return null;
            T best = null;
            float bestDist = float.MaxValue, spacing = float.MaxValue;
            foreach (var root in roots)
            {
                if (root == null || !root.gameObject.activeInHierarchy)
                    continue;
                Vector2 prev = new Vector2(float.NaN, float.NaN);
                for (int i = 0; i < root.childCount; i++)
                {
                    var child = root.GetChild(i);
                    var c = child.GetComponent<T>();
                    if (c == null || !child.gameObject.activeInHierarchy)
                        continue;
                    if (child is RectTransform rt && rt.rect.width > 1f && OverPoint(c, pos))
                        return c;
                    Vector2 sp = ScreenPoint(child);
                    if (!float.IsNaN(prev.x))
                        spacing = Mathf.Min(spacing, (sp - prev).magnitude);
                    prev = sp;
                    float d = (sp - pos).magnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = c;
                    }
                }
            }
            if (spacing == float.MaxValue || spacing < 1f)
                spacing = 64f;
            return bestDist <= spacing * 0.71f ? best : null;
        }

        // (debugging) the screen points of a root's first children and the pointer
        public static void LogChildren(string what, Transform root, int count)
        {
            if (root == null)
                return;
            var sb = new System.Text.StringBuilder("[PcPlatform] mouse " + what + ": pointer " + pos + ", active " + root.gameObject.activeInHierarchy + ":");
            for (int i = 0; i < root.childCount && i < count; i++)
            {
                var c = root.GetChild(i);
                var r = c as RectTransform;
                sb.Append(" [" + i + " " + ScreenPoint(c) + (r != null ? " size " + r.rect.size : "") + (c.gameObject.activeInHierarchy ? "" : " off") + "]");
            }
            UnityEngine.Debug.Log(sb.ToString());
        }

        /// <summary>The middle of an item's rectangle on screen.</summary>
        public static Vector2 CentreOf(Component item)
        {
            var canvas = item.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(cam, item.transform is RectTransform r ? r.TransformPoint(r.rect.center) : item.transform.position);
        }

        static Vector2 ScreenPoint(Transform t)
        {
            var canvas = t.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = canvas.rootCanvas.worldCamera;
            return RectTransformUtility.WorldToScreenPoint(cam, t.position);
        }

        // the point over this item's rectangle (its RectTransform, on whatever canvas it is drawn), inside every mask above it
        // (a scrolled list's hidden rows do not count)
        public static bool OverPoint(Component item, Vector2 point)
        {
            if (!Contains(item, point))
                return false;
            for (var t = item.transform.parent; t != null; t = t.parent)
            {
                // (a mask with padding shows more or less than its rectangle; one that is off hides nothing)
                var mask = t.GetComponent<UnityEngine.UI.RectMask2D>();
                if (mask != null ? mask.enabled && !Contains(t, point, mask.padding) : t.GetComponent<UnityEngine.UI.Mask>() is UnityEngine.UI.Mask m && m != null && m.enabled && !Contains(t, point))
                    return false;
            }
            // (a window's hover found an item at the hover point: a touch tap there is on something - PcMouseUi)
            if (Due && (point - pos).sqrMagnitude < 1f)
                HitFrame = Time.frameCount;
            return true;
        }

        // the last frame a window's hover check found an item under the pointer (a touch tap's A needs one: PcMouseUi)
        public static int HitFrame { get; private set; } = -10;

        // OverPoint with the item's rectangle grown by a factor around its pivot (small arrows)
        public static bool OverPointGrown(Component item, Vector2 point, float factor) => OverPointGrown(item, point, factor, factor);

        public static bool OverPointGrown(Component item, Vector2 point, float wide, float high)
        {
            if (item == null)
                return false;
            var t = item.transform;
            var scale = t.localScale;
            t.localScale = new Vector3(scale.x * wide, scale.y * high, scale.z);
            bool over = OverPoint(item, point);
            t.localScale = scale;
            return over;
        }

        // (inset: left, bottom, right, top)
        static bool Contains(Component item, Vector2 point, Vector4 inset = default)
        {
            if (item == null || !item.gameObject.activeInHierarchy)
                return false;
            var rect = item.transform as RectTransform;
            if (rect == null)
                return false;
            var canvas = item.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null)
            {
                var root = canvas.rootCanvas;
                if (root.renderMode != RenderMode.ScreenSpaceOverlay)
                    cam = root.worldCamera;
            }
            return RectTransformUtility.RectangleContainsScreenPoint(rect, point, cam, inset);
        }
    }
}
#endif
