// MANUAL (edit layer, ours - bug fix): a window that goes before it has opened. The coroutine that plays a window's opening is the Sequencer's, not the
// window's: with the window destroyed while it still waits for the animator to be switched on, it asked the destroyed animator on and on, an exception
// each time. It ends with its window now. (Once the animation runs, the coroutine looks for that itself and goes on to its callback.)
namespace Dpr.UI
{
    internal static class patch_UIWindow_m264
    {
        public static System.Collections.IEnumerator Open__m264(UIWindow self, UIWindowID prevWindowId, UnityEngine.Events.UnityAction onOpend, System.Collections.IEnumerator result) =>
            WhileThere(self, result);

        static System.Collections.IEnumerator WhileThere(UIWindow self, System.Collections.IEnumerator opening)
        {
            for (bool playing = false; playing || self != null && self._animator != null;)
            {
                playing = playing || self._animator.isActiveAndEnabled;
                if (!opening.MoveNext()) yield break;
                yield return opening.Current;
            }
        }
    }
}
