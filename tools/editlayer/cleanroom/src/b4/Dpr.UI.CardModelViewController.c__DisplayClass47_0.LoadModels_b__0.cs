// Clean-room implementation of the LoadModels asset-request callback of Dpr.UI.CardModelViewController (shipped:
// <>c__DisplayClass47_0.<LoadModels>b__0), written only from
// the clean-room batch 4 spec and
// its interface.
// The compiler-generated names are not legal C#: the closure is written as the nested class DisplayClass47_0 with the
// fields __4__this (<>4__this) and myStatus and the method LoadModels_b__0 (<LoadModels>b__0) - see QUESTIONS 4.

namespace Dpr.UI
{
    public partial class CardModelViewController
    {
        private sealed class DisplayClass47_0
        {
            public CardModelViewController __4__this;
            public global::Dpr.Battle.Logic.MyStatus myStatus;

            /// <summary>Asset-bundle request callback: replaces the player model with the activated GameObject asset.</summary>
            internal void LoadModels_b__0(global::SmartPoint.AssetAssistant.RequestEventType eventType, string assetName, UnityEngine.Object asset)
            {
                // Activated, non-null, exactly a GameObject (GameObject is sealed, so `is` is the exact-type test).
                if (eventType != global::SmartPoint.AssetAssistant.RequestEventType.Activated || !(asset is UnityEngine.GameObject gameObjectAsset))
                {
                    return;
                }

                CardModelViewController controller = __4__this;

                // Unity null test.
                if (controller.modelRoot == null)
                {
                    return;
                }

                // Deferred destroy of the previous model.
                if (controller.playerModelObject != null)
                {
                    UnityEngine.Object.Destroy(controller.playerModelObject);
                }

                // Name set before any component lookup.
                controller.playerModelObject = UnityEngine.Object.Instantiate<UnityEngine.GameObject>(gameObjectAsset, controller.characterRoot);
                controller.playerModelObject.name = controller.playerModelObjectName;

                global::BattleCharacterEntity entity =
                    controller.playerModelObject.GetComponent<global::BattleCharacterEntity>();
                if (entity != null)
                {
                    global::Dpr.Trainer.TrainerType trainerType = myStatus.GetSex() == global::Pml.Sex.MALE
                        ? global::Dpr.Trainer.TrainerType.BOY
                        : global::Dpr.Trainer.TrainerType.GIRL;
                    global::Dpr.Battle.View.TrainerSimpleParam param = global::Dpr.Battle.View.TrainerSimpleParam.Factory(trainerType);
                    param.colorID = myStatus.body_type;

                    entity.Initialize(param, true);

                    controller.playerModelAnimationLayer = entity.GetAnimationPlayer()
                        .GetAnimationLayer(global::Dpr.Playables.BattleAnimationPlayer.LayerIndex.BaseLayer);
                    controller.playerModelWaitAnimationIndex = controller.GetPlayerWaitAnimationIndex(controller.playerModelAnimationLayer);
                }

                // 6.-7.
                controller.playerModelTransform = controller.playerModelObject.transform;
                controller.ResetRotatePlayerModel();

                controller.PlayPlayerModelWaitMotion();

                // No null checks.
                controller.animationController.mainAnimator.Rebind();
            }
        }
    }
}
