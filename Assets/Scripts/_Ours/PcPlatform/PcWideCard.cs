// The Trainer Card on a screen wider than 16:9: when the Badge Case opens, the card and the picture of the case slide off just far enough for
// 16:9, so their edges stayed visible at both sides. They slide on by what the screen is wider; the way they take is still the animation's.
// (The picture the model's view draws over the page stays 16:9: made wider, it shows the player's model that waits beside it.)
using UnityEngine;

namespace PcPlatform
{
    [DefaultExecutionOrder(1000)]
    public sealed class PcWideCard : MonoBehaviour
    {
        const float Laid = 640;               // half the width the page is laid out for
        const float Middle = 100;             // the card this near to the middle is at rest

        sealed class Slide
        {
            public RectTransform what;
            public float rest, still, put, from;        // rest and still: on the canvas, from its middle
            public bool moved;
        }
        Slide[] slides;

        /// <summary>The page has been made (m272).</summary>
        internal static void On(Dpr.UI.UICard page, RectTransform card, RectTransform badgeCase)
        {
            if (page == null || badgeCase == null || page.TryGetComponent<PcWideCard>(out _)) return;
            var front = card == null ? null : card.Find("CardWindow/Front") as RectTransform;      // (the two sides are what moves, on the page and
            var back = card == null ? null : card.Find("CardWindow/Back") as RectTransform;        // in the model's view, which is lent the card)
            if (front == null || back == null) return;
            page.gameObject.AddComponent<PcWideCard>().slides = new[]
            {
                new Slide { what = front, still = Middle },
                new Slide { what = back, still = Middle },
                new Slide { what = badgeCase, rest = badgeCase.anchoredPosition.x },
            };
        }

        void LateUpdate()                     // after the Animators
        {
            if (slides == null) return;
            foreach (var one in slides)
            {
                if (one.what == null) continue;
                var canvas = one.what.GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                var all = (RectTransform)canvas.rootCanvas.transform;
                var home = one.what.parent;
                var at = one.what.anchoredPosition;
                float x = one.moved && at.x == one.put ? one.from : at.x;       // (an Animator that stands still does not write)
                float own = all.InverseTransformVector(home.TransformVector(new Vector3(at.x - x, 0, 0))).x;
                float way = all.InverseTransformPoint(one.what.position).x - all.rect.center.x - own - one.rest;
                float half = one.what.rect.width / 2;
                float gone = (way < 0 ? Laid + half + one.rest : Laid + half - one.rest) - one.still;      // out of a 16:9 screen
                float more = Mathf.Sign(way) * Mathf.Clamp01((Mathf.Abs(way) - one.still) / gone) * Mathf.Max(0, all.rect.width / 2 - Laid);
                at.x = x + (more == 0 ? 0 : home.InverseTransformVector(all.TransformVector(new Vector3(more, 0, 0))).x);
                one.moved = true; one.from = x; one.put = at.x;
                if (one.what.anchoredPosition != at) one.what.anchoredPosition = at;
            }
        }
    }
}
