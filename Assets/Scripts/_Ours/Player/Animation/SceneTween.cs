using DG.Tweening;
using DG.Tweening.Core;
using DG.Tweening.Core.Enums;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace Lustre.Animation
{
    /// <summary>A serialized scene action backed by the standard DOTween engine.</summary>
    public sealed class SceneTween : MonoBehaviour
    {
        public enum Property
        {
            AnchoredPosition, LocalScale, CanvasOpacity, ImageColor, ImageOpacity,
            LocalPosition, WorldRotation, LocalRotation, AnchoredShake,
        }

        [SerializeField] Property property;
        [SerializeField] Component subject;
        [SerializeField] Vector3 vectorDestination;
        [SerializeField, Range(0, 1)] float opacityDestination = 1;
        [SerializeField] Color colorDestination = Color.white;
        [SerializeField, Min(0)] float seconds = 0.25f;
        [SerializeField, Min(0)] float wait;
        [SerializeField] Ease easing = Ease.Linear;
        [SerializeField] AnimationCurve easingCurve;
        [SerializeField] bool useEasingCurve;
        [SerializeField] RotateMode rotationMode;
        [SerializeField] int shakeVibrato = 10;
        [SerializeField] float shakeRandomness = 90;
        [SerializeField] bool shakeSnapping;
        [SerializeField] bool playOnStart;
        [SerializeField] bool relative;
        [SerializeField] bool from;
        [SerializeField] bool unscaledTime;
        [SerializeField] bool autoKill = true;
        [SerializeField] string tweenId;
        [SerializeField] int loops = 1;
        [SerializeField] LoopType loopType;
        [SerializeField] UnityEvent completed = new UnityEvent();
        [SerializeField] UnityEvent rewound = new UnityEvent();

        Tween running;

        public float Duration => seconds;
        public float Delay => wait;

        void Start()
        {
            if (playOnStart) Play();
        }

        [Preserve]
        public void Play() => GetTween().PlayForward();

        [Preserve]
        public void Reverse() => GetTween().PlayBackwards();

        [Preserve]
        public void Restart() => GetTween().Restart();

        [Preserve]
        public void Rewind() => GetTween().Rewind();

        [Preserve]
        public void Complete() => GetTween().Complete();

        [Preserve]
        public void Stop() => running?.Kill();

        Tween GetTween()
        {
            if (running != null) return running;

            Tweener next = property switch
            {
                Property.AnchoredPosition when subject is RectTransform rect =>
                    DOTween.To(() => rect.anchoredPosition, v => rect.anchoredPosition = v,
                        new Vector2(vectorDestination.x, vectorDestination.y), seconds),
                Property.LocalScale when subject is Transform transform =>
                    transform.DOScale(vectorDestination, seconds),
                Property.CanvasOpacity when subject is CanvasGroup group =>
                    DOTween.To(() => group.alpha, v => group.alpha = v, opacityDestination, seconds),
                Property.ImageColor when subject is Image image =>
                    DOTween.To(() => image.color, v => image.color = v, colorDestination, seconds),
                Property.ImageOpacity when subject is Image image =>
                    DOTween.ToAlpha(() => image.color, v => image.color = v, opacityDestination, seconds),
                Property.LocalPosition when subject is Transform transform =>
                    transform.DOLocalMove(vectorDestination, seconds),
                Property.WorldRotation when subject is Transform transform =>
                    transform.DORotate(vectorDestination, seconds, rotationMode),
                Property.LocalRotation when subject is Transform transform =>
                    transform.DOLocalRotate(vectorDestination, seconds, rotationMode),
                Property.AnchoredShake when subject is RectTransform rect =>
                    DOTween.Shake(() => rect.anchoredPosition, v => rect.anchoredPosition = v,
                            seconds, new Vector2(vectorDestination.x, vectorDestination.y), shakeVibrato, shakeRandomness,
                            true, ShakeRandomnessMode.Full)
                        .SetSpecialStartupMode(SpecialStartupMode.SetShake).SetOptions(shakeSnapping),
                _ => throw new System.InvalidOperationException($"Scene tween {property} has an incompatible target."),
            };
            next.Pause();
            if (from) next.From(relative);
            else next.SetRelative(relative);

            if (useEasingCurve) next.SetEase(easingCurve);
            else next.SetEase(easing);
            if (!string.IsNullOrEmpty(tweenId)) next.SetId(tweenId);
            var target = subject.gameObject;
            if (target == gameObject && TryGetComponent<SceneTweenLifecycle>(out var lifetime) && lifetime.isActiveAndEnabled)
                lifetime.Bind(next);
            else
                next.SetLink(target);
            running = next.SetTarget(target).SetDelay(wait)
                .SetLoops(loops, loopType).SetAutoKill(autoKill).SetUpdate(UpdateType.Normal, unscaledTime)
                .OnComplete(() => completed.Invoke())
                .OnRewind(() => rewound.Invoke())
                .OnKill(() => { if (running == next) running = null; });
            return running;
        }

        void OnDestroy()
        {
            Stop();
        }
    }
}
