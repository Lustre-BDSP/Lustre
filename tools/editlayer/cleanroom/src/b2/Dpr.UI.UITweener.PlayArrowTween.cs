// Clean-room implementation of Dpr.UI.UITweener.PlayArrowTween(RectTransform, ArrowDirection), written only from
// the clean-room batch 2 spec and its interface.

namespace Dpr.UI
{
    public static partial class UITweener
    {
        /// <summary>Nudges an arrow 20 units in its direction and back once (0.05 s each way).</summary>
        public static void PlayArrowTween(UnityEngine.RectTransform rectTransform, ArrowDirection direction)
        {
            // Unity null (destroyed counts as null).
            if (rectTransform == null)
            {
                return;
            }

            // Without callbacks.
            global::DG.Tweening.ShortcutExtensions.DOComplete(rectTransform, false);

            UnityEngine.Vector3 offset;
            switch (direction)
            {
                case ArrowDirection.Up:
                    offset = new UnityEngine.Vector3(0f, ArrowTweenMoveValue, 0f);
                    break;
                case ArrowDirection.Down:
                    offset = new UnityEngine.Vector3(0f, -ArrowTweenMoveValue, 0f);
                    break;
                case ArrowDirection.Left:
                    offset = new UnityEngine.Vector3(-ArrowTweenMoveValue, 0f, 0f);
                    break;
                case ArrowDirection.Right:
                    offset = new UnityEngine.Vector3(ArrowTweenMoveValue, 0f, 0f);
                    break;
                default:
                    offset = new UnityEngine.Vector3(0f, 0f, 0f);
                    break;
            }

            // Relative local move, snapping off, 2 Yoyo loops; the tween is not kept.
            global::DG.Tweening.TweenSettingsExtensions.SetLoops(
                global::DG.Tweening.TweenSettingsExtensions.SetRelative(
                    global::DG.Tweening.ShortcutExtensions.DOLocalMove(rectTransform, offset, ArrowTweenMoveDuration, false)),
                2, global::DG.Tweening.LoopType.Yoyo);
        }
    }
}
