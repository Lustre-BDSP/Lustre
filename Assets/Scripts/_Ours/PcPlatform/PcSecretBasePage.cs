#if !SWITCH
// PC platform layer: the Secret Base's page for placing statues (StatuePlacementEditController) on a screen wider than 16:9.
//
// Its canvases are its own, not windows of UIManager, so PcUiRoot does not find them there; it hands them over here, every frame. The bar
// of the button hints goes on to the screen's edges like every other one (PcUiRoot.Bleed). Choosing a pedestal shows the statue in a square
// view at the left and the list at the right, each made to end at the Switch's screen edge: the list goes to the screen's right edge (its
// text no further than a phone's safe area), and the view is made wider, with the statue in the middle of what the list leaves free.
using UnityEngine;
using UnityEngine.UI;

namespace PcPlatform
{
    static class PcSecretBasePage
    {
        // the shipped layout, in units of the 1280x720 screen
        const float ListLeft = 660f, ListOver = 20f;        // the list's back: from 660 left of the right edge to 20 beyond it
        const float WindowX = -320f;                        // the list itself, from the right edge
        const float ViewX = -325f, ViewSize = 720f;         // the view's middle from the screen's, its width and height
        const float ViewOver = 100f;                        // the view is that much wider than what the list leaves of the screen

        /// <summary>One of the page's own canvases.</summary>
        public static bool Owns(Canvas canvas)
        {
            var parent = canvas.transform.parent;
            return parent != null && parent.GetComponent<global::Dpr.SecretBase.StatuePlacementEditController>() != null;
        }

        public static void Keep(Canvas canvas)
        {
            if (canvas.name == "Pedestal")
                List(canvas.transform.Find("Pedestal") as RectTransform);
            else if (canvas.name == "FieldView" && canvas.transform.Find("FieldView") is Transform view && view.gameObject.activeInHierarchy)
                PcRenderScale.FitSquare(view.GetComponent<RawImage>());
        }

        static float Clear => Mathf.Clamp(Mathf.Min(Screen.width, PcSafeArea.SafeRect.xMax) - PcSafeArea.SwitchRect.xMax, 0f, Screen.width) / PcSafeArea.Scale;

        static void List(RectTransform page)
        {
            var back = page != null ? page.Find("base") as RectTransform : null;
            var window = page != null ? page.Find("PedestalWindow") as RectTransform : null;
            if (back == null || window == null)
                return;
            // (from the page's right edge: the Switch's, or the screen's where the UI has the whole width)
            float edge = (page.TransformPoint(new Vector3(page.rect.xMax, 0f, 0f)).x - PcSafeArea.SwitchRect.xMax) / PcSafeArea.Scale;
            float clear = Clear - edge, end = PcSafeArea.ExtraRight - edge;
            var low = new Vector2(page.rect.width - ListLeft + clear, back.offsetMin.y);
            var high = new Vector2(ListOver + Mathf.Max(0f, end), back.offsetMax.y);
            if ((back.offsetMin - low).sqrMagnitude > 0.01f) back.offsetMin = low;
            if ((back.offsetMax - high).sqrMagnitude > 0.01f) back.offsetMax = high;
            var at = new Vector2(WindowX + clear, window.anchoredPosition.y);
            if ((window.anchoredPosition - at).sqrMagnitude > 0.01f) window.anchoredPosition = at;
        }

        /// <summary>The view's place and width on this screen (its texture gets the same shape: PcRenderScale.FitSquare).</summary>
        public static void Place(RectTransform view)
        {
            if (view.name != "FieldView" || view.anchorMin.x != view.anchorMax.x)
                return;
            float left = -640f - PcSafeArea.ExtraLeft, right = 640f - ListLeft + Clear;             // (from the middle of the Switch's screen)
            bool wider = PcSafeArea.ExtraLeft >= 0.5f || Clear >= 0.5f;
            float width = wider ? Mathf.Max(ViewSize, right - left + ViewOver) : ViewSize, x = wider ? (left + right) * 0.5f + 5f : ViewX;
            var parent = view.parent as RectTransform;
            // (its anchor is the middle of the UI's area, which need not be the middle of the Switch's screen)
            if (parent != null)
                x -= (parent.TransformPoint(new Vector3(Mathf.Lerp(parent.rect.xMin, parent.rect.xMax, view.anchorMin.x), 0f, 0f)).x - PcSafeArea.SwitchRect.center.x) / PcSafeArea.Scale;
            if (Mathf.Abs(view.sizeDelta.x - width) > 0.1f) view.sizeDelta = new Vector2(width, view.sizeDelta.y);
            if (Mathf.Abs(view.anchoredPosition.x - x) > 0.1f) view.anchoredPosition = new Vector2(x, view.anchoredPosition.y);
        }
    }
}
#endif
