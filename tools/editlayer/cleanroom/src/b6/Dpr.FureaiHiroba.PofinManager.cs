// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the coroutine Dpr.FureaiHiroba.PofinManager.Start(), written only from
// the clean-room batch 6 spec and its interface.
// A C# iterator method; replaces the compiler state machine <Start>d__29 (its <tw>5__2 is the local tw) and the lambdas
// <Start>b__29_1.._7 and <>c.<Start>b__29_0 (ordinary lambdas here).

using System.Linq;

namespace Dpr.FureaiHiroba
{
    public partial class PofinManager
    {
        /// <summary>Sets up the Poffin cooking scene, waits for effects / camera / UI start, then enables cooking and hooks the calc callbacks.</summary>
        public System.Collections.IEnumerator Start()
        {
            global::ExtensionMethods.SetActive(DebugText, false);

            global::FieldManager.Instance.SetBgmEvent(0x0236625Au);

            kakimazeSE = global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Audio.AudioManager>.Instance.CreateSe(0xAB77AA8Eu, 0u);

            CameraReset();

            BlendValue = 0f;

            // Pot prefab, then batter prefab.
            UnityEngine.Object potPrefab =
                global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.SubContents.PoffinCookingSceneManager>.Instance.Cook_Pot;
            UnityEngine.Object pofinPrefab =
                global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.SubContents.PoffinCookingSceneManager>.Instance.Cook_Pofin;

            UnityEngine.GameObject pot = UnityEngine.Object.Instantiate(potPrefab, PofinMachineParent.transform) as UnityEngine.GameObject;

            PofinKiji = (UnityEngine.Object.Instantiate(pofinPrefab, PofinMachineParent.transform) as UnityEngine.GameObject).transform;

            // Constant scale 0.9.
            PofinKiji.localPosition = new UnityEngine.Vector3(0f, PofinHeightMin, 0f);
            PofinKiji.localScale = new UnityEngine.Vector3(0.9f, 0.9f, 0.9f);

            pofinMat = PofinKiji.Find(global::PcPlatform.PcGameText.Lit(17573)).GetComponent<UnityEngine.MeshRenderer>().sharedMaterial;

            pofinMat.shader = global::SmartPoint.AssetAssistant.AssetManager.FindShader(global::PcPlatform.PcGameText.Lit(17574));
            pofinMat.SetFloat(global::PcPlatform.PcGameText.Lit(15166), 0f);

            UnityEngine.GameObject koge = new UnityEngine.GameObject(global::PcPlatform.PcGameText.Lit(17575));
            UnityEngine.GameObject kobore = new UnityEngine.GameObject(global::PcPlatform.PcGameText.Lit(17576));
            UnityEngine.GameObject smoke = new UnityEngine.GameObject(global::PcPlatform.PcGameText.Lit(17577));

            koge.transform.SetParent(PofinKiji, false);
            smoke.transform.SetParent(PofinKiji, false);
            kobore.transform.SetParent(pot.transform, false);

            effectMng = new global::PofinEffectManager(koge.transform, kobore.transform, smoke.transform);

            LEDMat = pot.transform.Find(global::PcPlatform.PcGameText.Lit(17578))
                .GetComponent<UnityEngine.MeshRenderer>().sharedMaterial;

            // Empty array throws before either write.
            UnityEngine.Color ledColor = LEDColors[0];
            LEDMat.SetColor(global::PcPlatform.PcGameText.Lit(5364), ledColor);
            nowLEDColor = ledColor;

            // YIELD 1.
            yield return effectMng.LoadEffect();

            // YIELD 2.
            yield return new UnityEngine.WaitForSeconds(1f);

            PofinUI = (UnityEngine.Object.Instantiate(
                    global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Dpr.SubContents.PoffinCookingSceneManager>.Instance.uiPofinPlaying)
                as UnityEngine.GameObject).GetComponent<global::UIPofinPlaying>();

            DG.Tweening.Tweener tw = CameraMove();

            // YIELD 3 (checked before every yield).
            while (DG.Tweening.TweenExtensions.IsPlaying(tw))
            {
                yield return null;
            }

            PofinUI.PlayStart(kinomiList.Select(x => x.Id).ToArray(), () => effectMng.KinomiInEffect(PofinKiji));

            // YIELD 4.
            while (!PofinUI.isStart)
            {
                yield return null;
            }

            isEnableUpdate = true;

            // Replace (not combine); fields read when the lambdas run.
            calc.OnSearZone = () => PofinUI.PlayMessage(global::UIPofinPlaying.MessageType.LittleSlow);
            calc.OnSmoke = () =>
            {
                global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Audio.AudioManager>.Instance.PlaySe(0xAB77AA81u,
                    (UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);
                PofinUI.PlayMessage(global::UIPofinPlaying.MessageType.TooSlow);
                effectMng.SmokeEffect();
            };
            calc.OnSear = () =>
            {
                global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Audio.AudioManager>.Instance.PlaySe(0x3D7F4C64u,
                    (UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);
                if (pokeManager != null)
                {
                    pokeManager.KogeAction();
                }
                PofinUI.PlayMessage(global::UIPofinPlaying.MessageType.VerySlow);
                effectMng.KogeEffect();
            };
            calc.OnSpillZone = () => PofinUI.PlayMessage(global::UIPofinPlaying.MessageType.LittleFast);
            calc.OnSpill = () =>
            {
                if (pokeManager != null)
                {
                    pokeManager.KoboshiAction();
                }
                global::SmartPoint.AssetAssistant.SingletonMonoBehaviour<global::Audio.AudioManager>.Instance.PlaySe(0xAB77AA8Fu,
                    (UnityEngine.Events.UnityAction<global::Audio.AudioInstance>)null);
                PofinUI.PlayMessage(global::UIPofinPlaying.MessageType.TooFast);
                effectMng.KoboreEffect(PofinKiji);
            };
            calc.OnNoMiss = () =>
            {
                if (pokeManager != null)
                {
                    pokeManager.NoMissAction();
                }
            };

        }
    }
}
