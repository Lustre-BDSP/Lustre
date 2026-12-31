// The pictures between the field and a battle (EncEffectSequenceController: grass, water, a Trainer's portrait on the speed lines) on a screen wider
// than 16:9. They have a flat camera of their own and are laid out for exactly 16:9: the field stayed visible at both sides, and a portrait
// that waits just outside of the picture stood there in the open. So that camera's 16:9 picture is drawn over the whole screen, and the
// portraits, the only parts whose shape matters, get their own width back.
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcWideWipe : MonoBehaviour
    {
        const float Laid = 16f / 9f;
        Camera eye;
        float wide = 1;                       // how much wider than laid out the picture is drawn now
        readonly List<ParticleSystem> people = new List<ParticleSystem>();

        /// <summary>The intro begins (m268).</summary>
        internal static void On(GameObject effect, Camera eye)
        {
            if (effect == null || eye == null || effect.TryGetComponent<PcWideWipe>(out _)) return;
            if (!eye.orthographic) return;
            var wipe = effect.AddComponent<PcWideWipe>();
            wipe.eye = eye;
            foreach (var part in effect.GetComponentsInChildren<ParticleSystem>(true))
                if (part.name.StartsWith("chr", System.StringComparison.Ordinal)) wipe.people.Add(part);
            wipe.Fit();
        }

        void LateUpdate() => Fit();           // (the window's size can change meanwhile)

        void Fit()
        {
            if (eye == null || eye.pixelHeight <= 0) return;
            float now = Mathf.Max(1, (float)eye.pixelWidth / eye.pixelHeight / Laid);
            if (now > 1) eye.aspect = Laid;
            else if (wide > 1) eye.ResetAspect();
            if (Mathf.Approximately(now, wide)) return;
            foreach (var one in people)
            {
                if (one == null) continue;
                var main = one.main;
                if (!main.startSize3D)
                {
                    var size = main.startSize;
                    main.startSize3D = true;
                    main.startSizeX = main.startSizeY = main.startSizeZ = size;
                }
                main.startSizeXMultiplier *= wide / now;
            }
            wide = now;
        }

        void OnDisable()
        {
            if (eye != null && wide > 1) eye.ResetAspect();
        }
        void OnEnable()
        {
            if (eye != null) Fit();
        }
    }
}
