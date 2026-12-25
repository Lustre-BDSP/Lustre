#if UNITY_EDITOR
// PC platform layer, EDITOR ONLY: put the game's static state back to its start values when Play mode is entered. NOT shipped.
//
// A player process starts with fresh statics; the editor used to get them by reloading the scripting domain before every Play
// session. Without that reload - Unity's "Enter Play Mode without domain reload", and how Unity 7's CoreCLR editor works - the
// statics of the previous session stay. The game's singleton base (SmartPoint.AssetAssistant.SingletonMonoBehaviour<T>) then
// breaks the second session: OnApplicationQuit leaves isQuit = true and Instance returns null from then on (GameManager's
// OnetimeInitializeOperation: NullReferenceException on UIManager.Instance, the game stays in level0). Unity's documented remedy:
// reset such statics in a RuntimeInitializeOnLoadMethod(SubsystemRegistration), which runs at the start of every Play session.
// NOT ENOUGH YET: with this the singletons come back, but a second Play session without domain reload still stays in level0 -
// the game holds ~1,200 more mutable statics (AssetManager's request lists and bundle caches, SceneBrowser, ...). A full reset
// is open work for Unity 7 (test: BdspPlay with BDSP_PLAY_RUNS=2 BDSP_PLAY_NO_DOMAIN_RELOAD=1). Players are not affected.
using System;
using System.Reflection;
using UnityEngine;

namespace PcPlatform
{
    public static class PcStaticReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            int n = 0;
            var open = typeof(SmartPoint.AssetAssistant.SingletonMonoBehaviour<>);
            foreach (var t in UnityEditor.TypeCache.GetTypesDerivedFrom(open))
            {
                // the closed SingletonMonoBehaviour<T> this type derives from: its static fields (_instance, lastScene, isQuit)
                for (var b = t.BaseType; b != null; b = b.BaseType)
                {
                    if (!b.IsGenericType || b.GetGenericTypeDefinition() != open || b.ContainsGenericParameters)
                        continue;
                    foreach (var f in b.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (!f.IsLiteral && !f.IsInitOnly)
                        {
                            f.SetValue(null, f.FieldType.IsValueType ? Activator.CreateInstance(f.FieldType) : null);
                            n++;
                        }
                    break;
                }
            }
            Debug.Log("[PcStaticReset] " + n + " singleton static fields reset for this Play session");
        }
    }
}
#endif
