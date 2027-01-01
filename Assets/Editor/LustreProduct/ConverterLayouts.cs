// The converter's script layouts of THIS Unity version (2026-12-19, Unity 7000.0.0b2 move): one asset bundle, written beside the
// product player (converter_layouts/layouts, never shipped: release.py leaves the folder out), holding an empty object of every
// package script and engine class the converter's scripts.pack carries. Its type trees are this editor's own, so release.py
// (udpr_convert.scripts relayout) brings the pack it makes from a development build - possibly built by an older Unity - to the
// product's layouts: b2 added TMP_FontAsset.m_DynamicDataPersistence, which an a23 pack lacks.
// Nothing of the game is in it: package components on empty GameObjects, an empty font asset and timeline, a one-curve clip.
// The list follows the pack's entries (Unity.TextMeshPro, Unity.Timeline, UnityEngine.UI scripts; class 74 AnimationClip);
// release.py refuses a pack entry the bundle does not hold.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Timeline;
using UnityEngine.UI;

namespace LustreProduct
{
    internal static class ConverterLayouts
    {
        internal const string Folder = "converter_layouts";       // beside the player's files (release.py SKIP_TOP)
        internal const string BundleName = "layouts";
        const string Temp = "Assets/LustreProductLayouts";

        static readonly Type[] UiComponents = {
            typeof(Button), typeof(Image), typeof(LayoutElement), typeof(RawImage), typeof(RectMask2D), typeof(ScrollRect),
            typeof(Scrollbar), typeof(Slider), typeof(Text), typeof(HorizontalLayoutGroup), typeof(VerticalLayoutGroup),
            typeof(TMPro.TextMeshProUGUI), typeof(TMPro.TMP_SubMeshUI), typeof(Lustre.Animation.SceneTween),
            typeof(Lustre.Animation.SceneTweenLifecycle) };

        internal static string Build(string playerDir, BuildTarget target)
        {
            string outDir = Path.Combine(playerDir, Folder);
            try
            {
                AssetDatabase.DeleteAsset(Temp);
                Directory.CreateDirectory(Temp);
                AssetDatabase.Refresh();
                var root = new GameObject("layouts", typeof(RectTransform));
                root.AddComponent<Canvas>();
                root.AddComponent<CanvasScaler>();
                root.AddComponent<StandaloneInputModule>();
                foreach (var t in UiComponents)
                {
                    // inactive, so no OnEnable runs: TMP_SubMeshUI's sets DontSave (the object would be left out of the bundle),
                    // TextMeshProUGUI's makes sub-objects
                    var c = new GameObject(t.Name, typeof(RectTransform));
                    c.SetActive(false);
                    c.transform.SetParent(root.transform, false);
                    c.AddComponent(t);
                }
                PrefabUtility.SaveAsPrefabAsset(root, Temp + "/layouts.prefab");
                UnityEngine.Object.DestroyImmediate(root);
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<TMPro.TMP_FontAsset>(), Temp + "/font.asset");
                var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, Temp + "/timeline.playable");
                timeline.CreateTrack<ControlTrack>(null, "control").CreateClip<ControlPlayableAsset>();
                EditorUtility.SetDirty(timeline);
                var clip = new AnimationClip();
                clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
                AssetDatabase.CreateAsset(clip, Temp + "/clip.anim");
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory(outDir);
                var build = new AssetBundleBuild
                {
                    assetBundleName = BundleName,
                    assetNames = new[] { Temp + "/layouts.prefab", Temp + "/font.asset", Temp + "/timeline.playable", Temp + "/clip.anim" },
                };
                var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build }, BuildAssetBundleOptions.UncompressedAssetBundle, target);
                if (manifest == null || !File.Exists(Path.Combine(outDir, BundleName)))
                    throw new Exception("the converter layouts bundle was not built");
                // (BuildAssetBundles also writes a manifest bundle named after the folder; release.py reads only `layouts`)
                Debug.Log("[LustreProduct] converter layouts (Unity " + Application.unityVersion + "): " + Path.Combine(outDir, BundleName));
                return Path.Combine(outDir, BundleName);
            }
            finally
            {
                AssetDatabase.DeleteAsset(Temp);
            }
        }
    }
}
