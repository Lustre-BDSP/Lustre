// The edit layer's api_retarget helpers (editlayer/api_retarget/api_retarget.tsv: redirect_call descriptors, every generated game
// method): each replaces an engine member Unity 7 marks [Obsolete] with the current API, with the same stack shape (an instance
// member's receiver first) and - per the game's use of it - the same behaviour. Where the
// behaviour can differ the method says so. The shadow settings go to PcPlatform.PcShadowSettings directly (no helper here).
using System;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace Lustre.Compat
{
    public static class ApiRetarget
    {
        // Application.productName: the game names its bundle manifest and cache folder after it (AssetAssistant/Dpr.bin in the dump
        // and in the converted data), while the player's own product name is Lustre
        public static string GameProductName() => "Dpr";

        // Object.GetInstanceID() [Obsolete(error)]: "Use GetEntityId instead". a23's own GetInstanceID is the low 32 bits of the
        // entity id; this is the same number (MirrorPlane: a debug object name; BattlePokemonEntity while its field_type waits)
        public static int GetInstanceID(UnityEngine.Object o)
        {
            if ((object)o == null) throw new NullReferenceException();
            return unchecked((int)EntityId.ToULong(o.GetEntityId()));
        }

        // UnityWebRequest.isHttpError / isNetworkError: "Use (UnityWebRequest.result == Result.ProtocolError / ConnectionError)"
        public static bool IsHttpError(UnityWebRequest r) => r.result == UnityWebRequest.Result.ProtocolError;
        public static bool IsNetworkError(UnityWebRequest r) => r.result == UnityWebRequest.Result.ConnectionError;

        // UnityWebRequest.Post(string, string): the form string URL-encoded and sent as a URL-encoded form - what
        // PostWwwForm does (the obsolete overload's documented successor)
        public static UnityWebRequest Post(string uri, string postData) => UnityWebRequest.PostWwwForm(uri, postData);

        // ParticleSystemRenderer.BakeMesh / BakeTrailsMesh(mesh, useTransform): the options overloads, as the obsolete overloads
        // themselves map it (a23's UnityEngine.ParticleSystemModule IL: useTransform ? 1 : 0) - true bakes the rotation and scale
        // only (BakeRotationAndScale = 1; BakePosition = 2 is not part of it); false: neither
        public static void BakeMesh(ParticleSystemRenderer r, Mesh mesh, bool useTransform) => r.BakeMesh(mesh, Options(useTransform));
        public static void BakeTrailsMesh(ParticleSystemRenderer r, Mesh mesh, bool useTransform) => r.BakeTrailsMesh(mesh, Options(useTransform));
        static ParticleSystemBakeMeshOptions Options(bool useTransform) => useTransform
            ? ParticleSystemBakeMeshOptions.BakeRotationAndScale : 0;

        // Physics2D.RaycastNonAlloc(origin, direction, results): "use Raycast". The legacy query = DefaultRaycastLayers, all depths,
        // triggers per Physics2D.queriesHitTriggers, infinite distance - the same filter, through Raycast's ContactFilter2D overload
        public static int RaycastNonAlloc(Vector2 origin, Vector2 direction, RaycastHit2D[] results)
        {
            var filter = new ContactFilter2D();
            filter.SetLayerMask(Physics2D.DefaultRaycastLayers);
            filter.SetDepth(float.NegativeInfinity, float.PositiveInfinity);
            filter.useTriggers = Physics2D.queriesHitTriggers;
            return Physics2D.Raycast(origin, direction, filter, results, float.PositiveInfinity);
        }

        // AnimationMixerPlayable.Create(graph, inputCount, normalizeWeights): "normalizeWeights is obsolete. It has no effect"
        public static UnityEngine.Animations.AnimationMixerPlayable CreateMixer(UnityEngine.Playables.PlayableGraph graph, int inputCount, bool normalizeWeights)
            => UnityEngine.Animations.AnimationMixerPlayable.Create(graph, inputCount);

        // Camera.onPreCull (a static delegate field, deprecated: the built-in pipeline called it; URP does not): the game's
        // handlers (GameManager.OnCameraPreCull) run from RenderPipelineManager.beginCameraRendering - before each camera culls and
        // renders, as onPreCull did. GameManager.Initialize's `onPreCull -= h; onPreCull += h` go through these two, and its
        // Camera.CameraCallback (obsolete in Unity 7) is made, tested and held as Action<Camera> (api_retarget.tsv `retype`), so
        // the getter gives an Action<Camera> and the setter gets the Delegate.Combine / Remove of those (one handler list, in order).
        static Action<Camera> preCull;
        static bool subscribed;
        public static Action<Camera> get_onPreCull() => preCull;
        public static void set_onPreCull(Delegate value)
        {
            preCull = value as Action<Camera>;
            if (value != null && preCull == null)       // (any other delegate type: the same targets and methods, in order)
                foreach (var d in value.GetInvocationList())
                    preCull += (Action<Camera>)Delegate.CreateDelegate(typeof(Action<Camera>), d.Target, d.Method);
            if (!subscribed) { RenderPipelineManager.beginCameraRendering += (ctx, cam) => preCull?.Invoke(cam); subscribed = true; }
        }

        // Object.FindObjectOfType<T>() / FindObjectsOfType<T>() (obsolete: "use FindAnyObjectByType / FindObjectsByType"). The engine's
        // own FindObjectsOfType(Type) lists the active objects in ascending entity-id order (the whole 64-bit id: measured on b2 on
        // the field and in a battle, GameObject / Transform / MonoBehaviour / Camera / Canvas / Renderer lists, = the obsolete
        // FindObjectsSortMode.InstanceID; the id's low 32 bits alone do not give it - ids from 0x1_xxxxxxxx and 0x3_xxxxxxxx mix),
        // and FindObjectOfType<T>() is the first of them. FindObjectsByType<T>() is unsorted, so the order is rebuilt from the ids.
        // Game callers: SingletonMonoBehaviour<T>.Instance, UgFieldManager (the mini map), the Fureai debug managers' EventSystem
        // (one instance each) and Sequencer.LateUpdate's viewport-change broadcast to every GameObject (the handlers' order kept)
        public static T FindObjectOfType<T>() where T : UnityEngine.Object
        {
            T best = null; ulong bestId = 0;
            foreach (var o in UnityEngine.Object.FindObjectsByType<T>())
            {
                ulong id = EntityId.ToULong(o.GetEntityId());
                if (best == null || id < bestId) { best = o; bestId = id; }
            }
            return best;
        }
        public static T[] FindObjectsOfType<T>() where T : UnityEngine.Object
        {
            var all = UnityEngine.Object.FindObjectsByType<T>();
            var ids = new ulong[all.Length];
            for (int i = 0; i < all.Length; i++) ids[i] = EntityId.ToULong(all[i].GetEntityId());
            Array.Sort(ids, all);
            return all;
        }

        // members Unity 7 no longer has (not [Obsolete]: gone or retyped - the plan's member rows):
        // FaceInfo.pointSize is a float now (the game sets whole point sizes: the same value)
        public static void FaceInfo_set_pointSize(ref UnityEngine.TextCore.FaceInfo faceInfo, int value) => faceInfo.pointSize = value;
        // TMP_Text.SetText(string, bool syncTextInputBox): the bool only synced TMP's old input box; the text is set the same way
        public static void TMP_SetText(TMPro.TMP_Text text, string value, bool syncTextInputBox) => text.SetText(value);
        // FaceInfo.pointSize read as the int it was (whole sizes: the same value)
        public static int FaceInfo_get_pointSize(ref UnityEngine.TextCore.FaceInfo faceInfo) => (int)faceInfo.pointSize;
        // TMP_FontAsset.m_FaceInfo / TMP_Asset.material: fields the shipped code reads directly (IL2CPP inlined the property). a23's TMP
        // declares the face info on the base TMP_Asset (a field reference naming TMP_FontAsset no longer resolves: MissingFieldException
        // in FontAssetInfo's constructor, e2e bd180) and keeps the material as m_Material: through the public properties, which
        // read / write those same fields and nothing else
        public static UnityEngine.TextCore.FaceInfo TMP_FontAsset_get_m_FaceInfo(TMPro.TMP_FontAsset font) => font.faceInfo;
        public static void TMP_FontAsset_set_m_FaceInfo(TMPro.TMP_FontAsset font, UnityEngine.TextCore.FaceInfo value) => font.faceInfo = value;
        public static UnityEngine.Material TMP_Asset_get_material(TMPro.TMP_Asset asset) => asset.material;

        // DOTween: the project's DOTween is newer than the one the shipped game was compiled against; overloads that gained a parameter
        // (its default keeps the old behaviour). From(fromValue, setImmediately) -> isRelative false; DOShakePosition(..., snapping,
        // fadeOut) -> ShakeRandomnessMode.Full
        public static DG.Tweening.Core.TweenerCore<T1, T2, TPlugOptions> DOTween_From<T1, T2, TPlugOptions>(DG.Tweening.Core.TweenerCore<T1, T2, TPlugOptions> t,
            T2 fromValue, bool setImmediately) where TPlugOptions : struct, DG.Tweening.Plugins.Options.IPlugOptions
            => DG.Tweening.TweenSettingsExtensions.From(t, fromValue, setImmediately, false);
        public static DG.Tweening.Core.TweenerCore<Color, Color, DG.Tweening.Plugins.Options.ColorOptions> DOTween_FromAlpha(
            DG.Tweening.Core.TweenerCore<Color, Color, DG.Tweening.Plugins.Options.ColorOptions> t, float fromAlphaValue, bool setImmediately)
            => DG.Tweening.TweenSettingsExtensions.From(t, fromAlphaValue, setImmediately, false);
        public static DG.Tweening.Tweener DOTween_DOShakePosition(Transform target, float duration, float strength, int vibrato, float randomness, bool snapping, bool fadeOut)
            => DG.Tweening.ShortcutExtensions.DOShakePosition(target, duration, strength, vibrato, randomness, snapping, fadeOut, DG.Tweening.ShakeRandomnessMode.Full);

        // (r170) GridLayoutGroup.m_Spacing: protected in the UI package; the shipped UIScrollView.Awake reads it through an inlined
        // public `spacing` getter (ldflda + .x / .y), FieldAccessException on a23 without IgnoresAccessChecksTo. The field itself, by
        // reference (the same storage the getter reads; GridAccess is never instantiated - only its protected access is borrowed)
        public static ref Vector2 GridLayoutGroup_m_Spacing(UnityEngine.UI.GridLayoutGroup grid) => ref GridAccess.Spacing(grid);
        sealed class GridAccess : UnityEngine.UI.GridLayoutGroup
        {
            GridAccess() { }
            public static ref Vector2 Spacing(UnityEngine.UI.GridLayoutGroup grid) => ref System.Runtime.CompilerServices.Unsafe.As<GridAccess>(grid).m_Spacing;
        }
    }
}
