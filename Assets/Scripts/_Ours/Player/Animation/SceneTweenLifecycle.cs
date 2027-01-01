using DG.Tweening;
using UnityEngine;

namespace Lustre.Animation
{
    /// <summary>Keeps local tween playback independent of activation, with disposal at GameObject destruction.</summary>
    [DisallowMultipleComponent]
    public sealed class SceneTweenLifecycle : MonoBehaviour
    {
        internal void Bind(Tween tween) => tween.SetLink(gameObject, LinkBehaviour.KillOnDestroy);
    }
}
