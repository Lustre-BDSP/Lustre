// PcGameRendererFeature (Lustre, 2026-12-11): the renderer feature the renderer data names in place of the game side's one.
//
// The game's URP feature, PcPlatform.PcUrpCameraFeature, lives in the game assembly: the development player compiles it in,
// the generated-DLL Editor (editor_mode) gets it from the generated DLL, and the product player only at its first start
// (generated + grafted Assembly-CSharp). A product build whose renderer names a script it does not have breaks Unity's build:
// URP's shader build preprocessor walks the renderer's features without a null check (RenderingLayerUtils.RequireRenderingLayers),
// the build callbacks fail, and the player is built without URP's runtime settings (UniversalRenderPipeline's constructor then
// throws on every frame). So the renderer data (Assets/RenderPipeline/BdspUrpRenderer.asset, added by BdspUrp.Use) names this
// Lustre.Player feature, which every project and player has, and this feature creates the game's one from the loaded game
// assembly and passes the renderer's calls on to it. The game's feature has no serialized fields; it overrides Create and
// AddRenderPasses only. It also runs the Z-A post chain option's feature (PcZaPostFeature).
using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PcPlatform
{
    public sealed class PcGameRendererFeature : ScriptableRendererFeature
    {
        public const string GameFeature = "PcPlatform.PcUrpCameraFeature";

        ScriptableRendererFeature inner;
        bool created;
        // The Z-A post chain option (PcZaPost.cs, Lustre extension): Player code, so it runs beside the game's feature.
        PcZaPostFeature zaPost;

        /// <summary>The game's feature, made once the game assembly is loaded (null before: the bootstrap's first start).</summary>
        ScriptableRendererFeature Inner()
        {
            if (inner != null) return inner;
            var game = PcGameAssembly.Game;
#if UNITY_EDITOR
            // outside Play PcGameAssembly has not looked yet: the Editor's game assembly is loaded (compiled, or editor_mode's DLL)
            if (game == null)
                game = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == PcGameAssembly.Name);
#endif
            if (game == null) return null;
            Type t = null;
            try { t = game.GetType(GameFeature); }
            catch (Exception x) { Debug.LogException(x); }
            if (t == null || !typeof(ScriptableRendererFeature).IsAssignableFrom(t)) return null;
            inner = (ScriptableRendererFeature)CreateInstance(t);
            inner.name = name;
            inner.hideFlags = HideFlags.DontSave;
            Debug.Log("[PcGameRendererFeature] the game's renderer feature " + GameFeature + " runs in " + name);
            return inner;
        }

        public override void Create()
        {
            created = false;
            if (zaPost == null)
            {
                zaPost = CreateInstance<PcZaPostFeature>();
                zaPost.name = name + " (Z-A post)";
                zaPost.hideFlags = HideFlags.DontSave;
            }
            zaPost.Create();
            var f = Inner();
            if (f == null) return;
            f.Create();
            created = true;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var f = Inner();
            if (f == null) return;
            if (!created) { f.Create(); created = true; }     // (the game assembly came after the renderer was made)
            f.AddRenderPasses(renderer, ref renderingData);
            zaPost?.AddRenderPasses(renderer, ref renderingData);
        }

        protected override void Dispose(bool disposing)
        {
            if (inner != null)
            {
                inner.Dispose();
                if (Application.isPlaying) Destroy(inner); else DestroyImmediate(inner);
                inner = null;
            }
            created = false;
            if (zaPost != null)
            {
                zaPost.Dispose();
                if (Application.isPlaying) Destroy(zaPost); else DestroyImmediate(zaPost);
                zaPost = null;
            }
        }
    }
}
